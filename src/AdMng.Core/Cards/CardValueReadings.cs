namespace AdMng.Core.Cards;

/// <summary>How a stored value was read as a UID (design note docs/dev/phase3-card-assignment.md D12).</summary>
public enum CardReadingKind
{
    /// <summary>Hex digits, in the order written.</summary>
    Hex,

    /// <summary>Hex digits, the bytes reversed.</summary>
    HexReversed,

    /// <summary>A decimal number, in the order written.</summary>
    Decimal,

    /// <summary>A decimal number, the bytes reversed (the number many access systems print on the card).</summary>
    DecimalReversed,
}

/// <summary>One UID a stored value could mean.</summary>
public sealed record CardReading(CardUid Uid, CardReadingKind Kind)
{
    /// <summary>The stable token of <see cref="Kind"/> (<see cref="CardValueReadings.TokenOf"/>).</summary>
    public string Token => CardValueReadings.TokenOf(Kind);
}

/// <summary>
/// Turns a stored value into the UIDs it could mean, whatever format wrote it (D12). Pure and synchronous.
/// </summary>
/// <remarks>
/// The separators space, <c>:</c>, <c>-</c> and <c>.</c> are removed and case is ignored. A value of hex digits only gets a
/// hex reading (an odd count gets a leading zero; fewer than 4 bytes are left-padded to 4, 5–6 to 7 and 8–9 to 10, which
/// covers a writer that dropped leading zeros; more than 10 bytes give none). A value of digits only also gets a decimal
/// reading (below 2^80, in the smallest of 4, 7 or 10 bytes). Every reading comes in both byte orders, in the order
/// hex, hex reversed, decimal, decimal reversed.
/// </remarks>
public static class CardValueReadings
{
    /// <summary>The stable token of a reading kind: <c>hex</c>, <c>hex-reversed</c>, <c>decimal</c>, <c>decimal-reversed</c>.</summary>
    public static string TokenOf(CardReadingKind kind) => kind switch
    {
        CardReadingKind.Hex => "hex",
        CardReadingKind.HexReversed => "hex-reversed",
        CardReadingKind.Decimal => "decimal",
        CardReadingKind.DecimalReversed => "decimal-reversed",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>A separator removed before a stored value is read: space, <c>:</c>, <c>-</c> or <c>.</c>.</summary>
    public static bool IsSeparator(char c) => c is ' ' or ':' or '-' or '.';

    /// <summary>The readings of a stored value (empty when it is neither hex nor decimal).</summary>
    public static IReadOnlyList<CardReading> Of(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var text = Normalize(value);
        var readings = new List<CardReading>(4);
        if (text.Length is > 0 and <= CardUidParser.MaxHexDigits && text.All(char.IsAsciiHexDigit))
        {
            var bytes = CardNumbers.HexToBytes(text);
            var padded = new byte[PaddedLength(bytes.Length)];
            bytes.CopyTo(padded, padded.Length - bytes.Length);
            AddBothOrders(readings, padded, CardReadingKind.Hex, CardReadingKind.HexReversed);
        }

        if (text.Length is > 0 and <= CardUidParser.MaxDecimalDigits && text.All(char.IsAsciiDigit)
            && CardNumbers.DecimalToBytes(text) is { } number)
        {
            AddBothOrders(readings, number, CardReadingKind.Decimal, CardReadingKind.DecimalReversed);
        }

        return readings;
    }

    /// <summary>The value without separators, upper case: the text the readings are made from.</summary>
    internal static string Normalize(string value) =>
        string.Concat(value.Where(c => !IsSeparator(c))).ToUpperInvariant();

    /// <summary>Fewer than 4 bytes are padded to 4, 5–6 to 7 and 8–9 to 10 (a writer that dropped leading zeros).</summary>
    private static int PaddedLength(int length) => length switch
    {
        <= 4 => 4,
        <= 7 => 7,
        _ => 10,
    };

    private static void AddBothOrders(List<CardReading> readings, byte[] bytes, CardReadingKind straight, CardReadingKind reversed)
    {
        readings.Add(new CardReading(new CardUid(bytes), straight));
        readings.Add(new CardReading(new CardUid(CardNumbers.Reversed(bytes)), reversed));
    }
}
