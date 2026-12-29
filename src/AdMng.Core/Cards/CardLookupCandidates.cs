using AdMng.Core.Schema;

namespace AdMng.Core.Cards;

/// <summary>
/// The forms a looked-up card number is searched in (design note docs/dev/phase3-card-lookup.md L5, T3): every way the
/// program and the usual writers store a card, so one server-side search of equality terms finds it. Pure and synchronous.
/// </summary>
/// <remarks>
/// <para>Per number and per byte order (as read, reversed): hex in upper and lower case with no separator, <c>:</c>, space,
/// <c>-</c> and <c>.</c> (20); hex without leading zeros in upper and lower case (4); decimal without padding and at the full
/// width of the number's length, 10/17/25 digits (4); decimal at the card settings' fixed width when the stored format pads
/// to one (2) – at most <see cref="MaxFormsPerNumber"/> per number, duplicates dropped. Both cases are always sent: the
/// stored case is unknown, and AD and Samba match PrintableString and IA5 case-exactly (assignment note D12 as built).</para>
/// <para>Each attribute gets only the forms its kind takes and its syntax and length range accept
/// (<see cref="ValuesFor"/>): a value that is not valid for the syntax is never sent. The candidates hold card values:
/// <see cref="ToString"/> names counts only (rule 1).</para>
/// </remarks>
public sealed class CardLookupCandidates
{
    /// <summary>The most forms one number gets (the signed 32-bit forms of unit 5 come on top of these).</summary>
    public const int MaxFormsPerNumber = 32;

    private static readonly string[] Separators = [string.Empty, ":", " ", "-", "."];

    private readonly List<(CardLookupNumber Number, IReadOnlyList<string> Forms)> _byNumber;

    private CardLookupCandidates(List<(CardLookupNumber Number, IReadOnlyList<string> Forms)> byNumber)
    {
        _byNumber = byNumber;
        Numbers = [.. byNumber.Select(n => n.Number)];
        Forms = [.. byNumber.SelectMany(n => n.Forms).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>The numbers of the query, in its order.</summary>
    public IReadOnlyList<CardLookupNumber> Numbers { get; }

    /// <summary>Every form of every number, each once, in the order the numbers and families make them.</summary>
    public IReadOnlyList<string> Forms { get; }

    /// <summary>
    /// The candidates of <paramref name="query"/>. <paramref name="storedFormat"/> is the card settings' output format: its
    /// fixed width adds the fixed-width forms when it pads decimal values to one.
    /// </summary>
    public static CardLookupCandidates For(CardLookupQuery query, CardOutputFormat storedFormat)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(storedFormat);
        int? fixedWidth = storedFormat is { Encoding: CardOutputEncoding.Decimal, Padding: CardDecimalPadding.Fixed }
            ? Math.Clamp(storedFormat.FixedWidth, CardOutputFormat.MinFixedWidth, CardOutputFormat.MaxFixedWidth)
            : null;
        return new CardLookupCandidates([.. query.Numbers.Select(n => (n, FormsOf(n.Uid, fixedWidth)))]);
    }

    /// <summary>The forms of one number of the query, in their family order.</summary>
    public IReadOnlyList<string> FormsOf(CardLookupNumber number)
    {
        ArgumentNullException.ThrowIfNull(number);
        return _byNumber.FirstOrDefault(n => n.Number == number).Forms ?? [];
    }

    /// <summary>
    /// The forms <paramref name="definition"/> can hold, in the order of <see cref="Forms"/>: every form for a text attribute,
    /// the digit-only forms for a Numeric String, none for an unsupported kind – and of those only the ones
    /// <see cref="ValueRules.Validate"/> accepts (characters and length range).
    /// </summary>
    public IReadOnlyList<string> ValuesFor(AttributeDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var kind = CardAttributeKinds.Of(definition);
        return kind switch
        {
            CardAttributeKind.Text => [.. Forms.Where(f => ValueRules.Validate(definition, f).IsValid)],
            CardAttributeKind.Digits => [.. Forms.Where(f => f.All(char.IsAsciiDigit) && ValueRules.Validate(definition, f).IsValid)],
            _ => [],
        };
    }

    /// <summary>The first number one of whose forms is <paramref name="value"/>, case ignored; null when none is.</summary>
    public CardLookupNumber? NumberOf(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return _byNumber.FirstOrDefault(n => n.Forms.Contains(value, StringComparer.OrdinalIgnoreCase)).Number;
    }

    /// <summary>Names counts only: the forms are card values (rule 1).</summary>
    public override string ToString() => $"CardLookupCandidates {{ Numbers = {_byNumber.Count}, Forms = {Forms.Count} }}";

    private static List<string> FormsOf(CardUid uid, int? fixedWidth)
    {
        var orders = new[] { uid.ToArray(), uid.Reverse().ToArray() };
        var forms = new List<string>(MaxFormsPerNumber);

        void Add(string form)
        {
            if (!forms.Contains(form, StringComparer.Ordinal))
            {
                forms.Add(form);
            }
        }

        foreach (var bytes in orders)
        {
            foreach (var hex in Cases(Convert.ToHexString(bytes)))
            {
                foreach (var separator in Separators)
                {
                    Add(separator.Length == 0 ? hex : string.Join(separator, Enumerable.Range(0, bytes.Length).Select(i => hex.Substring(i * 2, 2))));
                }
            }
        }

        foreach (var bytes in orders)
        {
            foreach (var hex in Cases(Convert.ToHexString(bytes)))
            {
                Add(hex.TrimStart('0') is { Length: > 0 } trimmed ? trimmed : "0");
            }
        }

        foreach (var bytes in orders)
        {
            var digits = CardNumbers.BytesToDecimal(bytes);
            Add(digits);
            Add(digits.PadLeft(CardUidFormatter.FullDecimalWidth(bytes.Length), '0'));
        }

        if (fixedWidth is { } width)
        {
            foreach (var bytes in orders)
            {
                if (CardNumbers.BytesToDecimal(bytes) is var digits && digits.Length <= width)
                {
                    Add(digits.PadLeft(width, '0'));
                }
            }
        }

        return forms;
    }

    private static string[] Cases(string hex) => [hex, hex.ToLowerInvariant()];
}
