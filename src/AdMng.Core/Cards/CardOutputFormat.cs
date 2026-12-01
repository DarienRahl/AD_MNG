namespace AdMng.Core.Cards;

/// <summary>How a card value is written to the attribute (design note docs/dev/phase3-card-assignment.md D8).</summary>
public enum CardOutputEncoding
{
    /// <summary>Upper-case hex (the default), e.g. <c>04A1B2C3</c>.</summary>
    HexUpper,

    /// <summary>Lower-case hex, e.g. <c>04a1b2c3</c>.</summary>
    HexLower,

    /// <summary>The bytes as one decimal number, e.g. <c>77705923</c>.</summary>
    Decimal,

    /// <summary>The line unchanged after the prefix and suffix are removed: no parsing, only the attribute's character rules.</summary>
    AsSent,
}

/// <summary>The separator between the bytes of a hex value.</summary>
public enum CardHexSeparator
{
    None,
    Colon,
    Space,
    Dash,
}

/// <summary>Leading zeros of a decimal value.</summary>
public enum CardDecimalPadding
{
    /// <summary>No leading zeros (the default).</summary>
    None,

    /// <summary>The digits of the largest value of the UID's length: 10 for 4 bytes, 17 for 7, 25 for 10.</summary>
    FullWidth,

    /// <summary><see cref="CardOutputFormat.FixedWidth"/> digits; a longer value is rejected, never cut.</summary>
    Fixed,
}

/// <summary>The output settings of the card walk (D8). Choices only, never a card value (D16).</summary>
public sealed record CardOutputFormat
{
    /// <summary>The smallest and largest fixed decimal width.</summary>
    public const int MinFixedWidth = 1;

    /// <inheritdoc cref="MinFixedWidth"/>
    public const int MaxFixedWidth = 64;

    /// <summary>The default: hex upper, as read, no separator.</summary>
    public static CardOutputFormat Default { get; } = new();

    public CardOutputEncoding Encoding { get; init; } = CardOutputEncoding.HexUpper;

    /// <summary>Applies to hex and decimal.</summary>
    public CardByteOrder ByteOrder { get; init; } = CardByteOrder.AsRead;

    /// <summary>Applies to hex.</summary>
    public CardHexSeparator Separator { get; init; } = CardHexSeparator.None;

    /// <summary>Applies to decimal.</summary>
    public CardDecimalPadding Padding { get; init; } = CardDecimalPadding.None;

    /// <summary>The digits of <see cref="CardDecimalPadding.Fixed"/> (<see cref="MinFixedWidth"/>–<see cref="MaxFixedWidth"/>).</summary>
    public int FixedWidth { get; init; } = 10;
}
