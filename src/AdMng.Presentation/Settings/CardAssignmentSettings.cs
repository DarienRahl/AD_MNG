using System.Text.Json.Serialization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Cards;
using AdMng.Presentation.BatchEditing.Cards;

namespace AdMng.Presentation.Settings;

/// <summary>
/// The reader's input and the stored output of the card walk (design note docs/dev/phase3-card-assignment.md D7, D8): the
/// choices of the settings pane that the check scan confirms (D6). Choices only, never a card value (D16). An unknown enum
/// name in the file (written by a later version) reads as the default instead of spoiling the whole file.
/// </summary>
public sealed class CardFormatSettings
{
    /// <summary>The longest prefix or suffix kept (a reader's fixed text such as <c>x</c> or <c>ID:</c>).</summary>
    public const int MaxAffixLength = 16;

    [JsonConverter(typeof(TolerantEnumJsonConverter<CardInputEncoding>))]
    public CardInputEncoding InputEncoding { get; set; } = CardInputEncoding.Hex;

    /// <summary>Exact text every line starts with, removed before parsing; empty = none.</summary>
    public string Prefix { get; set; } = string.Empty;

    /// <summary>Exact text every line ends with, removed before parsing; empty = none.</summary>
    public string Suffix { get; set; } = string.Empty;

    /// <summary><em>Accept other lengths</em> than 4, 7 or 10 bytes (off by default).</summary>
    public bool AcceptOtherLengths { get; set; }

    /// <summary><em>End lines after a pause</em> (300 ms) for a reader that sends no line end (off by default, D4).</summary>
    public bool EndLinesAfterPause { get; set; }

    [JsonConverter(typeof(TolerantEnumJsonConverter<CardOutputEncoding>))]
    public CardOutputEncoding OutputEncoding { get; set; } = CardOutputEncoding.HexUpper;

    [JsonConverter(typeof(TolerantEnumJsonConverter<CardByteOrder>))]
    public CardByteOrder ByteOrder { get; set; } = CardByteOrder.AsRead;

    [JsonConverter(typeof(TolerantEnumJsonConverter<CardHexSeparator>))]
    public CardHexSeparator Separator { get; set; } = CardHexSeparator.None;

    [JsonConverter(typeof(TolerantEnumJsonConverter<CardDecimalPadding>))]
    public CardDecimalPadding Padding { get; set; } = CardDecimalPadding.None;

    /// <summary>The digits of <see cref="CardDecimalPadding.Fixed"/>.</summary>
    public int FixedWidth { get; set; } = 10;

    /// <summary>The settings of these formats (the reader's input is always as read; the typed entry has its own order).</summary>
    public static CardFormatSettings From(CardInputFormat input, CardOutputFormat output, bool endLinesAfterPause)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        return new CardFormatSettings
        {
            InputEncoding = input.Encoding,
            Prefix = input.Prefix,
            Suffix = input.Suffix,
            AcceptOtherLengths = input.AcceptOtherLengths,
            EndLinesAfterPause = endLinesAfterPause,
            OutputEncoding = output.Encoding,
            ByteOrder = output.ByteOrder,
            Separator = output.Separator,
            Padding = output.Padding,
            FixedWidth = output.FixedWidth,
        };
    }

    /// <summary>What the parser reads the reader's lines with.</summary>
    public CardInputFormat ToInputFormat() => new()
    {
        Encoding = InputEncoding,
        Prefix = Prefix ?? string.Empty,
        Suffix = Suffix ?? string.Empty,
        AcceptOtherLengths = AcceptOtherLengths,
    };

    /// <summary>What the formatter writes the values with.</summary>
    public CardOutputFormat ToOutputFormat() => new()
    {
        Encoding = OutputEncoding,
        ByteOrder = ByteOrder,
        Separator = Separator,
        Padding = Padding,
        FixedWidth = FixedWidth,
    };

    /// <summary>A copy (the confirmed choices of D6).</summary>
    public CardFormatSettings Clone() => (CardFormatSettings)MemberwiseClone();

    /// <summary>
    /// The same choices (the input, the output and <see cref="EndLinesAfterPause"/>). <see cref="FixedWidth"/> counts only
    /// with <see cref="CardDecimalPadding.Fixed"/>, the one padding that uses it.
    /// </summary>
    public bool SameChoicesAs(CardFormatSettings? other) =>
        other is not null
        && ToInputFormat() == other.ToInputFormat()
        && ComparedOutput() == other.ComparedOutput()
        && EndLinesAfterPause == other.EndLinesAfterPause;

    /// <summary>Repairs a hand-edited or older settings file.</summary>
    public void Normalize()
    {
        InputEncoding = Enum.IsDefined(InputEncoding) ? InputEncoding : CardInputEncoding.Hex;
        Prefix = Affix(Prefix);
        Suffix = Affix(Suffix);
        OutputEncoding = Enum.IsDefined(OutputEncoding) ? OutputEncoding : CardOutputEncoding.HexUpper;
        ByteOrder = Enum.IsDefined(ByteOrder) ? ByteOrder : CardByteOrder.AsRead;
        Separator = Enum.IsDefined(Separator) ? Separator : CardHexSeparator.None;
        Padding = Enum.IsDefined(Padding) ? Padding : CardDecimalPadding.None;
        FixedWidth = Math.Clamp(FixedWidth, CardOutputFormat.MinFixedWidth, CardOutputFormat.MaxFixedWidth);
    }

    /// <summary>The choices only.</summary>
    public override string ToString() =>
        $"CardFormatSettings {{ Input = {InputEncoding}, Output = {OutputEncoding}, ByteOrder = {ByteOrder}, Prefix = {Prefix?.Length ?? 0}, Suffix = {Suffix?.Length ?? 0} }}";

    // A line from the scan box holds no control characters (Enter and Tab end it), so a prefix with them could never match.
    private static string Affix(string? text)
    {
        var kept = string.Concat((text ?? string.Empty).Where(c => !char.IsControl(c)));
        return kept.Length > MaxAffixLength ? kept[..MaxAffixLength] : kept;
    }

    // The width matters only to the fixed padding (CardUidFormatter), so it is compared only then.
    private CardOutputFormat ComparedOutput() =>
        Padding == CardDecimalPadding.Fixed ? ToOutputFormat() : ToOutputFormat() with { FixedWidth = CardOutputFormat.Default.FixedWidth };
}

/// <summary>
/// What the card walk remembers (design note docs/dev/phase3-card-assignment.md D16, on the pattern of
/// <see cref="ComparisonSettings"/>): the attribute and <em>Also people who already have a card</em>, the input and output
/// formats with the copy the check scan confirmed (D6), the typed entry's format, <em>Sounds</em> and the scan gap (a timing,
/// D4), and the choices of <em>Find card owner</em> (docs/dev/phase3-card-lookup.md T8: <em>Also look in</em>, <em>Show
/// photos</em>). Never a scan, a UID, the last preview, a DN-to-card pair, a photo, a lookup or its result or a window title
/// (rule 1). Later it will also keep the source kind, the PC/SC reader name and the COM port (D17).
/// </summary>
public sealed class CardAssignmentSettings
{
    /// <summary>The longest attribute name kept.</summary>
    public const int MaxAttributeLength = 256;

    /// <summary>How many attributes <em>Also look in</em> keeps besides <see cref="Attribute"/> (T8).</summary>
    public const int MaxLookupAttributes = 2;

    /// <summary>
    /// The attribute last chosen (an LDAP display name): the walk writes the cards there and <em>Find card owner</em> always
    /// searches it. The walk checks it against the schema: when it cannot be used it says why and uses <c>serialNumber</c>,
    /// else <c>employeeNumber</c> (D9, docs/dev/phase3-card-lookup.md T6); the lookup never replaces it.
    /// </summary>
    public string Attribute { get; set; } = Attr.SerialNumber;

    /// <summary><em>Also people who already have a card</em> (off: they are skipped, D3).</summary>
    public bool IncludePeopleWithCard { get; set; }

    /// <summary>The reader's input and the stored output.</summary>
    public CardFormatSettings Format { get; set; } = new();

    /// <summary>The copy of <see cref="Format"/> the last check scan confirmed (D6); null = never confirmed.</summary>
    public CardFormatSettings? Confirmed { get; set; }

    /// <summary>
    /// The input of <em>Type a number…</em>: decimal by default (the number printed on a card, D4); an unknown or missing
    /// value in the file reads as decimal too, not as the enum's first member.
    /// </summary>
    [JsonConverter(typeof(TypedEncodingJsonConverter))]
    public CardInputEncoding TypedEncoding { get; set; } = CardInputEncoding.Decimal;

    /// <summary>The byte order of a typed number (the printed number is often the reversed one).</summary>
    [JsonConverter(typeof(TolerantEnumJsonConverter<CardByteOrder>))]
    public CardByteOrder TypedByteOrder { get; set; } = CardByteOrder.AsRead;

    /// <summary><em>Sounds</em> (on by default, D4).</summary>
    public bool Sounds { get; set; } = true;

    /// <summary>The largest gap between the characters of a scan in milliseconds (the check scan learns it, D4, D6).</summary>
    public int ScanGap { get; set; } = KeyboardLineClassifier.DefaultScanGap;

    /// <summary>
    /// <em>Also look in</em> (docs/dev/phase3-card-lookup.md T8): at most <see cref="MaxLookupAttributes"/> more attributes
    /// <em>Find card owner</em> searches besides <see cref="Attribute"/>, empty by default. Only read there: the walk writes
    /// <see cref="Attribute"/> alone. Normalized like <see cref="Attribute"/>, without repeats or <see cref="Attribute"/>.
    /// </summary>
    public List<string> LookupAttributes { get; set; } = [];

    /// <summary><em>Show photos</em> of <em>Find card owner</em> (on by default, T8).</summary>
    public bool ShowPhotos { get; set; } = true;

    /// <summary>
    /// The walk starts with a check scan (D6): the input and output were never confirmed, or changed since the last
    /// confirmation. (A method, so the settings file does not get it.)
    /// </summary>
    public bool NeedsCheck() => !(Format ?? new()).SameChoicesAs(Confirmed);

    /// <summary>The check scan confirmed the current input and output (D6): a copy of the choices is kept.</summary>
    public void Confirm()
    {
        Format ??= new();
        Confirmed = Format.Clone();
    }

    /// <summary>What <em>Type a number…</em> reads with: its own encoding and byte order, no prefix or suffix (D4).</summary>
    public CardInputFormat TypedInputFormat() => new()
    {
        Encoding = TypedEncoding,
        ByteOrder = TypedByteOrder,
        AcceptOtherLengths = Format?.AcceptOtherLengths ?? false,
    };

    /// <summary>The classifier of the remembered scan gap.</summary>
    public KeyboardLineClassifier Classifier() => new(ScanGap);

    /// <summary>Repairs a hand-edited or older settings file.</summary>
    public void Normalize()
    {
        Attribute = IsAttributeName(Attribute?.Trim()) ? Attribute!.Trim() : Attr.SerialNumber;
        Format ??= new();
        Format.Normalize();
        Confirmed?.Normalize();
        TypedEncoding = Enum.IsDefined(TypedEncoding) ? TypedEncoding : CardInputEncoding.Decimal;
        TypedByteOrder = Enum.IsDefined(TypedByteOrder) ? TypedByteOrder : CardByteOrder.AsRead;
        ScanGap = Math.Clamp(ScanGap, KeyboardLineClassifier.MinScanGap, KeyboardLineClassifier.MaxScanGap);
        var lookup = new List<string>();
        foreach (var name in (LookupAttributes ?? []).Select(n => n?.Trim()))
        {
            if (IsAttributeName(name)
                && !string.Equals(name, Attribute, StringComparison.OrdinalIgnoreCase)
                && !lookup.Contains(name!, StringComparer.OrdinalIgnoreCase)
                && lookup.Count < MaxLookupAttributes)
            {
                lookup.Add(name!);
            }
        }

        LookupAttributes = lookup;
    }

    /// <summary>The choices only.</summary>
    public override string ToString() =>
        $"CardAssignmentSettings {{ Attribute = {Attribute}, ScanGap = {ScanGap}, Confirmed = {Confirmed is not null}, LookupAttributes = {LookupAttributes?.Count ?? 0} }}";

    // An LDAP descriptor (RFC 4512 keystring): a letter, then letters, digits and hyphens.
    private static bool IsAttributeName(string? name) =>
        name is { Length: > 0 and <= MaxAttributeLength }
        && char.IsAsciiLetter(name[0])
        && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
}

/// <summary>
/// Reads <see cref="CardAssignmentSettings.TypedEncoding"/> tolerantly with its own default: an unknown or missing value is
/// <see cref="CardInputEncoding.Decimal"/> (D4), not <see cref="CardInputEncoding.Hex"/>, the enum's first member.
/// </summary>
public sealed class TypedEncodingJsonConverter : TolerantEnumJsonConverter<CardInputEncoding>
{
    public TypedEncodingJsonConverter()
        : base(CardInputEncoding.Decimal)
    {
    }
}
