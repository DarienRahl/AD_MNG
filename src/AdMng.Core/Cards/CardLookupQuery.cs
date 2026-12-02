namespace AdMng.Core.Cards;

/// <summary>Why <see cref="CardLookupQuery.Parse"/> found no card number in a line.</summary>
public enum CardLookupError
{
    None,

    /// <summary>Nothing but separators after the prefix and suffix are removed.</summary>
    Empty,

    /// <summary>A character other than a digit, A–F or a separator: not a card number.</summary>
    NotANumber,

    /// <summary>Digits and separators only, but more than any card has (over 10 bytes in hex, 2^80 or more in decimal).</summary>
    TooLong,
}

/// <summary>One number a looked-up line may mean, with the encoding it was read in (L4, T7).</summary>
/// <param name="Uid">The bytes, in the order written (the search tries both orders).</param>
/// <param name="Encoding">Read as hex or as a decimal number.</param>
public sealed record CardLookupNumber(CardUid Uid, CardInputEncoding Encoding)
{
    /// <summary>Names the encoding and length only: a card value is never logged (rule 1).</summary>
    public override string ToString() => $"CardLookupNumber {{ Encoding = {Encoding}, Length = {Uid.Length} }}";
}

/// <summary>
/// A scanned or typed line of <em>Find card owner</em> read as up to two numbers (design note docs/dev/phase3-card-lookup.md
/// L4). Pure and synchronous.
/// </summary>
/// <remarks>
/// The reader's prefix and suffix are removed when present (a typed number has none). What is left is read as a stored
/// value is read (<see cref="CardValueReadings"/>, D12): the separators space, <c>:</c>, <c>-</c> and <c>.</c> are removed
/// and case is ignored; hex digits give the hex reading (1–10 bytes, padded to 4, 7 or 10 bytes), digits only also give the
/// decimal reading (below 2^80) – both whatever the input setting, each with the encoding it came from. Byte order does not
/// matter here (every number is searched in both orders), and the 4/7/10-byte rule of the walk does not apply: a lookup
/// writes nothing. The query holds card values: <see cref="ToString"/> names counts only (rule 1).
/// </remarks>
public sealed record CardLookupQuery
{
    /// <summary>The line without the prefix and suffix (a card value: shown, never logged).</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>The hex reading, then the decimal reading; empty when the line is not a card number.</summary>
    public IReadOnlyList<CardLookupNumber> Numbers { get; init; } = [];

    public CardLookupError Error { get; init; }

    /// <summary>At least one number to look up.</summary>
    public bool IsValid => Error == CardLookupError.None && Numbers.Count > 0;

    /// <summary>Reads <paramref name="line"/> (the line end already removed) with the prefix and suffix of <paramref name="input"/>.</summary>
    public static CardLookupQuery Parse(string line, CardInputFormat input)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(input);
        var text = line;
        if (input.Prefix.Length > 0 && text.StartsWith(input.Prefix, StringComparison.Ordinal))
        {
            text = text[input.Prefix.Length..];
        }

        if (input.Suffix.Length > 0 && text.EndsWith(input.Suffix, StringComparison.Ordinal))
        {
            text = text[..^input.Suffix.Length];
        }

        if (!text.Any(c => !CardValueReadings.IsSeparator(c)))
        {
            return new CardLookupQuery { Text = text, Error = CardLookupError.Empty };
        }

        if (!text.All(c => char.IsAsciiHexDigit(c) || CardValueReadings.IsSeparator(c)))
        {
            return new CardLookupQuery { Text = text, Error = CardLookupError.NotANumber };
        }

        var numbers = CardValueReadings.Of(text)
            .Where(r => r.Kind is CardReadingKind.Hex or CardReadingKind.Decimal)
            .Select(r => new CardLookupNumber(r.Uid, r.Kind == CardReadingKind.Hex ? CardInputEncoding.Hex : CardInputEncoding.Decimal))
            .ToList();
        return numbers.Count == 0
            ? new CardLookupQuery { Text = text, Error = CardLookupError.TooLong }
            : new CardLookupQuery { Text = text, Numbers = numbers };
    }

    /// <summary>Names the error and the number count only: the line is a card value (rule 1).</summary>
    public override string ToString() => $"CardLookupQuery {{ Error = {Error}, Numbers = {Numbers.Count} }}";
}
