namespace AdMng.Core.Cards;

/// <summary>How the reader writes the UID (design note docs/dev/phase3-card-assignment.md D7).</summary>
public enum CardInputEncoding
{
    /// <summary>Hex digits (the default), case ignored; the separators space, <c>:</c> and <c>-</c> are removed.</summary>
    Hex,

    /// <summary>A decimal number below 2^80, read as the smallest of 4, 7 or 10 bytes that holds it.</summary>
    Decimal,
}

/// <summary>Byte order of a UID's text (input of the typed entry, output of <see cref="CardUidFormatter"/>).</summary>
public enum CardByteOrder
{
    /// <summary>The order the reader sent the bytes in (the default).</summary>
    AsRead,

    /// <summary>The bytes reversed: the decimal number many access systems print on the card is the reversed one.</summary>
    Reversed,
}

/// <summary>
/// What a reader line holds and how <see cref="CardUidParser"/> reads it: the encoding, an exact prefix and suffix to remove
/// (a line without them is rejected) and whether UID lengths other than 4, 7 or 10 bytes are accepted (D7, D8).
/// </summary>
/// <remarks>
/// <see cref="ByteOrder"/> is for the typed entry (D4: "Decimal by default, in either byte order"): the reader's own input
/// is <see cref="CardByteOrder.AsRead"/>, and its byte order is chosen on the output (<see cref="CardOutputFormat"/>).
/// A format holds choices only, never a card value, so the settings may keep it (D16).
/// </remarks>
public sealed record CardInputFormat
{
    /// <summary>The default: hex, no prefix or suffix, 4/7/10 bytes only.</summary>
    public static CardInputFormat Default { get; } = new();

    public CardInputEncoding Encoding { get; init; } = CardInputEncoding.Hex;

    /// <summary>Exact text every line starts with (removed before parsing); empty = none.</summary>
    public string Prefix { get; init; } = string.Empty;

    /// <summary>Exact text every line ends with (removed before parsing); empty = none.</summary>
    public string Suffix { get; init; } = string.Empty;

    /// <summary>Accept UID lengths other than 4, 7 or 10 bytes (marked "Unusual length"; off by default).</summary>
    public bool AcceptOtherLengths { get; init; }

    /// <summary><see cref="CardByteOrder.Reversed"/>: the bytes of the text are reversed into the order a reader sends.</summary>
    public CardByteOrder ByteOrder { get; init; } = CardByteOrder.AsRead;
}
