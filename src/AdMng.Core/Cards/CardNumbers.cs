using System.Globalization;

namespace AdMng.Core.Cards;

/// <summary>The number conversions shared by <see cref="CardUidParser"/>, <see cref="CardValueReadings"/> and <see cref="CardUidFormatter"/>.</summary>
internal static class CardNumbers
{
    /// <summary>2^80: decimal values from here on have more than 10 bytes.</summary>
    public static readonly UInt128 DecimalLimit = UInt128.One << 80;

    /// <summary>
    /// The bytes of a decimal number below 2^80, big-endian, in the smallest of 4, 7 or 10 bytes that holds it; null when
    /// it is 2^80 or more. <paramref name="digits"/> holds ASCII digits only, at most 25 of them.
    /// </summary>
    public static byte[]? DecimalToBytes(ReadOnlySpan<char> digits)
    {
        if (!UInt128.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value >= DecimalLimit)
        {
            return null;
        }

        var length = value <= uint.MaxValue ? 4 : value < (UInt128.One << 56) ? 7 : 10;
        var bytes = new byte[length];
        for (var i = length - 1; i >= 0; i--)
        {
            bytes[i] = (byte)(value & 0xFF);
            value >>= 8;
        }

        return bytes;
    }

    /// <summary>The bytes as one big-endian unsigned number in decimal.</summary>
    public static string BytesToDecimal(ReadOnlySpan<byte> bytes)
    {
        var value = UInt128.Zero;
        foreach (var b in bytes)
        {
            value = (value << 8) | b;
        }

        return value.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The bytes of an even or odd number of hex digits (an odd count gets one leading zero).</summary>
    public static byte[] HexToBytes(string digits) => Convert.FromHexString(digits.Length % 2 == 0 ? digits : "0" + digits);

    /// <summary>
    /// The bytes left-padded with zeros to the next MIFARE length: fewer than 4 bytes to 4, 5–6 to 7 and 8–9 to 10 (a
    /// writer that dropped leading zeros); 4, 7 and 10 bytes are returned unchanged, in a new array. At most 10 bytes.
    /// </summary>
    public static byte[] LeftPadded(ReadOnlySpan<byte> bytes)
    {
        var padded = new byte[bytes.Length switch { <= 4 => 4, <= 7 => 7, _ => 10 }];
        bytes.CopyTo(padded.AsSpan(padded.Length - bytes.Length));
        return padded;
    }

    /// <summary>The bytes reversed, in a new array.</summary>
    public static byte[] Reversed(ReadOnlySpan<byte> bytes)
    {
        var reversed = bytes.ToArray();
        Array.Reverse(reversed);
        return reversed;
    }
}
