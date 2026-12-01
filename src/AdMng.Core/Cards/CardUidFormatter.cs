using System.Diagnostics.CodeAnalysis;

namespace AdMng.Core.Cards;

/// <summary>
/// Writes a UID in the output format of the walk (design note docs/dev/phase3-card-assignment.md D8). Pure and synchronous.
/// </summary>
public static class CardUidFormatter
{
    /// <summary>
    /// The digits of the largest value of <paramref name="byteCount"/> bytes: 10 for 4 bytes, 17 for 7, 25 for 10 (the
    /// width of <see cref="CardDecimalPadding.FullWidth"/>).
    /// </summary>
    public static int FullDecimalWidth(int byteCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(byteCount, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(byteCount, CardUid.MaxLength);
        Span<byte> largest = stackalloc byte[byteCount];
        largest.Fill(0xFF);
        return CardNumbers.BytesToDecimal(largest).Length;
    }

    /// <summary>Formats a UID in hex or decimal. <see cref="CardOutputEncoding.AsSent"/> needs the sent text: use the other overload.</summary>
    /// <returns>False when the decimal value is longer than <see cref="CardOutputFormat.FixedWidth"/> (never cut).</returns>
    /// <exception cref="ArgumentException"><see cref="CardOutputEncoding.AsSent"/>.</exception>
    public static bool TryFormat(CardUid uid, CardOutputFormat format, [NotNullWhen(true)] out string? value)
    {
        ArgumentNullException.ThrowIfNull(uid);
        ArgumentNullException.ThrowIfNull(format);
        var bytes = format.ByteOrder == CardByteOrder.Reversed ? CardNumbers.Reversed(uid.Bytes) : uid.ToArray();
        switch (format.Encoding)
        {
            case CardOutputEncoding.HexUpper or CardOutputEncoding.HexLower:
                var hex = Convert.ToHexString(bytes);
                if (format.Encoding == CardOutputEncoding.HexLower)
                {
                    hex = hex.ToLowerInvariant();
                }

                value = SeparatorOf(format.Separator) is { } separator
                    ? string.Join(separator, Enumerable.Range(0, bytes.Length).Select(i => hex.Substring(i * 2, 2)))
                    : hex;
                return true;
            case CardOutputEncoding.Decimal:
                var digits = CardNumbers.BytesToDecimal(bytes);
                var width = format.Padding switch
                {
                    CardDecimalPadding.FullWidth => FullDecimalWidth(bytes.Length),
                    CardDecimalPadding.Fixed => Math.Clamp(format.FixedWidth, CardOutputFormat.MinFixedWidth, CardOutputFormat.MaxFixedWidth),
                    _ => 0,
                };
                if (format.Padding == CardDecimalPadding.Fixed && digits.Length > width)
                {
                    value = null;
                    return false;
                }

                value = digits.PadLeft(width, '0');
                return true;
            default:
                throw new ArgumentException("As sent writes the sent text: use the overload with the text.", nameof(format));
        }
    }

    private static string? SeparatorOf(CardHexSeparator separator) => separator switch
    {
        CardHexSeparator.Colon => ":",
        CardHexSeparator.Space => " ",
        CardHexSeparator.Dash => "-",
        _ => null,
    };

    /// <summary>
    /// Formats a scan in any encoding: <see cref="CardOutputEncoding.AsSent"/> returns <paramref name="sentText"/> (the line
    /// after the prefix and suffix are removed) unchanged; the others format <paramref name="uid"/>.
    /// </summary>
    /// <returns>False when the encoding needs a UID and there is none, or when a fixed width is exceeded.</returns>
    public static bool TryFormat(CardUid? uid, string sentText, CardOutputFormat format, [NotNullWhen(true)] out string? value)
    {
        ArgumentNullException.ThrowIfNull(sentText);
        ArgumentNullException.ThrowIfNull(format);
        if (format.Encoding == CardOutputEncoding.AsSent)
        {
            value = sentText;
            return true;
        }

        if (uid is null)
        {
            value = null;
            return false;
        }

        return TryFormat(uid, format, out value);
    }
}
