namespace AdMng.Core.Cards;

/// <summary>Why <see cref="CardUidParser"/> rejected a line.</summary>
public enum CardParseError
{
    None,

    /// <summary>Nothing is left after the prefix and suffix are removed.</summary>
    Empty,

    /// <summary>The line does not start with the configured prefix.</summary>
    MissingPrefix,

    /// <summary>The line does not end with the configured suffix.</summary>
    MissingSuffix,

    /// <summary>A character that is not a digit of the encoding (nor a hex separator).</summary>
    InvalidCharacter,

    /// <summary>Decimal input with the hex digits A–F: offer "Read input as hex".</summary>
    HexInDecimal,

    /// <summary>Hex input of 9 or 10 digits only: a decimal number, most likely – offer "Read input as decimal".</summary>
    LooksDecimal,

    /// <summary>More digits than any UID has (hex: 28, which is two 7-byte UIDs joined; decimal: 25).</summary>
    TooManyDigits,

    /// <summary>A decimal value of 2^80 or more (more than 10 bytes).</summary>
    ValueTooLarge,

    /// <summary>
    /// A byte count other than 4, 7 or 10 (<see cref="CardParseResult.ByteCount"/>), or one over 10 bytes even with
    /// <see cref="CardInputFormat.AcceptOtherLengths"/>.
    /// </summary>
    UnsupportedLength,
}

/// <summary>The result of <see cref="CardUidParser.Parse"/>.</summary>
/// <remarks><see cref="Text"/> and <see cref="Uid"/> hold the card value: <see cref="ToString"/> leaves them out (rule 1).</remarks>
public sealed record CardParseResult
{
    /// <summary>The UID when the line was accepted, in the order the reader sent it (reversed for a reversed input format).</summary>
    public CardUid? Uid { get; init; }

    public CardParseError Error { get; init; }

    /// <summary>The text after the prefix and suffix are removed (the line itself when one of them is missing).</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>The digits read (hex digits after the separators are removed, or decimal digits).</summary>
    public int DigitCount { get; init; }

    /// <summary>The bytes the digits make (0 when the line has no number).</summary>
    public int ByteCount { get; init; }

    /// <summary>Hex input that has only the digits 0–9 (accepted, marked "Digits only"; the walk asks after two in a row).</summary>
    public bool DigitsOnly { get; init; }

    /// <summary>Accepted with <see cref="CardInputFormat.AcceptOtherLengths"/> at a length other than 4, 7 or 10 bytes.</summary>
    public bool UnusualLength { get; init; }

    public bool IsAccepted => Error == CardParseError.None && Uid is not null;

    /// <summary>8 or 14 bytes: two cards joined, most likely (the reader sends no line end).</summary>
    public bool LooksJoined => ByteCount is 8 or 14;

    public override string ToString() => $"CardParseResult {{ Error = {Error}, ByteCount = {ByteCount} }}";
}

/// <summary>
/// Reads the UID from one reader line (design note docs/dev/phase3-card-assignment.md D7). Pure and synchronous.
/// </summary>
/// <remarks>
/// <para>Hex: the separators space, <c>:</c> and <c>-</c> are removed, then 1–20 hex digits are required (case ignored);
/// an odd count gets one leading zero. Decimal: 1–25 digits and a value below 2^80, read as the smallest of 4, 7 or 10
/// bytes that holds it (4294967295 gives 4 bytes, 4294967296 gives 7).</para>
/// <para>Only 4, 7 or 10 bytes are accepted unless <see cref="CardInputFormat.AcceptOtherLengths"/> is on. In hex, a line
/// of 9 or 10 digits only is rejected as <see cref="CardParseError.LooksDecimal"/> (with other lengths accepted it is an
/// ordinary 5-byte value). Hex lines of 21–28 digits are read only to name their byte count – 14 bytes is
/// <see cref="CardParseResult.LooksJoined"/> – and are never accepted.</para>
/// </remarks>
public static class CardUidParser
{
    /// <summary>The most hex digits a UID has (10 bytes).</summary>
    public const int MaxHexDigits = 20;

    /// <summary>The most decimal digits read (2^80 has 25 digits).</summary>
    public const int MaxDecimalDigits = 25;

    /// <summary>The most hex digits read to name a byte count (two 7-byte UIDs joined).</summary>
    private const int MaxCountedHexDigits = 28;

    /// <summary>A separator removed from hex input: space, <c>:</c> or <c>-</c>.</summary>
    public static bool IsHexSeparator(char c) => c is ' ' or ':' or '-';

    /// <summary>Removes the exact prefix and suffix of <paramref name="format"/>.</summary>
    /// <returns>False with <see cref="CardParseError.MissingPrefix"/> or <see cref="CardParseError.MissingSuffix"/> when one is missing.</returns>
    public static bool TryStripAffixes(string line, CardInputFormat format, out string text, out CardParseError error)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(format);
        text = line;
        if (!line.StartsWith(format.Prefix, StringComparison.Ordinal))
        {
            error = CardParseError.MissingPrefix;
            return false;
        }

        var body = line[format.Prefix.Length..];
        if (!body.EndsWith(format.Suffix, StringComparison.Ordinal))
        {
            error = CardParseError.MissingSuffix;
            return false;
        }

        text = body[..^format.Suffix.Length];
        error = CardParseError.None;
        return true;
    }

    /// <summary>Parses one line (the line end already removed).</summary>
    public static CardParseResult Parse(string line, CardInputFormat format)
    {
        if (!TryStripAffixes(line, format, out var text, out var affixError))
        {
            return new CardParseResult { Error = affixError, Text = text };
        }

        var result = format.Encoding == CardInputEncoding.Decimal ? ParseDecimal(text) : ParseHex(text, format);
        if (result.Uid is { } uid && format.ByteOrder == CardByteOrder.Reversed)
        {
            result = result with { Uid = uid.Reverse() };
        }

        return result;
    }

    private static CardParseResult ParseHex(string text, CardInputFormat format)
    {
        var digits = new System.Text.StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (IsHexSeparator(c))
            {
                continue;
            }

            if (!char.IsAsciiHexDigit(c))
            {
                return new CardParseResult { Error = CardParseError.InvalidCharacter, Text = text };
            }

            digits.Append(char.ToUpperInvariant(c));
        }

        var count = digits.Length;
        var result = new CardParseResult { Text = text, DigitCount = count, ByteCount = (count + 1) / 2 };
        if (count == 0)
        {
            return result with { Error = CardParseError.Empty, ByteCount = 0 };
        }

        if (count > MaxCountedHexDigits)
        {
            return result with { Error = CardParseError.TooManyDigits };
        }

        var digitsOnly = digits.ToString().All(char.IsAsciiDigit);
        if (digitsOnly && count is 9 or 10 && !format.AcceptOtherLengths)
        {
            return result with { Error = CardParseError.LooksDecimal, DigitsOnly = true };
        }

        var mifare = CardUid.IsMifareByteCount(result.ByteCount);
        if (count > MaxHexDigits || (!mifare && !format.AcceptOtherLengths))
        {
            return result with { Error = CardParseError.UnsupportedLength, DigitsOnly = digitsOnly };
        }

        return result with
        {
            Uid = new CardUid(CardNumbers.HexToBytes(digits.ToString())),
            DigitsOnly = digitsOnly,
            UnusualLength = !mifare,
        };
    }

    private static CardParseResult ParseDecimal(string text)
    {
        if (text.Length == 0)
        {
            return new CardParseResult { Error = CardParseError.Empty, Text = text };
        }

        if (!text.All(char.IsAsciiDigit))
        {
            // Hex as the hex input takes it (separators included) with at least one A–F: offer "Read input as hex".
            var error = text.All(c => char.IsAsciiHexDigit(c) || IsHexSeparator(c)) && text.Any(c => char.IsAsciiHexDigit(c) && !char.IsAsciiDigit(c))
                ? CardParseError.HexInDecimal
                : CardParseError.InvalidCharacter;
            return new CardParseResult { Error = error, Text = text };
        }

        var result = new CardParseResult { Text = text, DigitCount = text.Length };
        if (text.Length > MaxDecimalDigits)
        {
            return result with { Error = CardParseError.TooManyDigits };
        }

        return CardNumbers.DecimalToBytes(text) is { } bytes
            ? result with { Uid = new CardUid(bytes), ByteCount = bytes.Length }
            : result with { Error = CardParseError.ValueTooLarge };
    }
}
