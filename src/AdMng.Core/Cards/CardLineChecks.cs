namespace AdMng.Core.Cards;

/// <summary>A finding of <see cref="CardLineChecks"/> (design note docs/dev/phase3-card-assignment.md D6).</summary>
public enum CardLineIssue
{
    /// <summary>Hex input, and the last two accepted lines were digits only: ask "is the reader sending decimal?".</summary>
    DigitsOnlyQuestion,

    /// <summary>Accepted UIDs of different lengths (4 and 7 bytes) in one walk – an attention note.</summary>
    MixedLengths,

    /// <summary>
    /// The last two lines rejected for an invalid character start with the same foreign text (<see cref="CardLineFinding.Affix"/>).
    /// </summary>
    RepeatedPrefix,

    /// <summary>
    /// The last two lines rejected for an invalid character end with the same foreign text (<see cref="CardLineFinding.Affix"/>).
    /// </summary>
    RepeatedSuffix,

    /// <summary>A line of 8 or 14 bytes: two cards joined – does the reader send a line end?</summary>
    JoinedCards,
}

/// <summary>One finding about the last line.</summary>
/// <param name="Issue">What was found.</param>
public sealed record CardLineFinding(CardLineIssue Issue)
{
    /// <summary>The repeated prefix or suffix (reader output such as <c>x</c>, not a card value).</summary>
    public string Affix { get; init; } = string.Empty;

    /// <summary>Names the issue only: in decimal input an affix can hold hex letters of the card (rule 2).</summary>
    public override string ToString() => $"CardLineFinding {{ Issue = {Issue} }}";
}

/// <summary>
/// Checks across the scans of one walk (D6), pure: over the walk's accepted and rejected lines, the last one is checked
/// against the earlier ones. Repeated reads the walk drops are not lines.
/// </summary>
public static class CardLineChecks
{
    /// <summary>The findings the last of <paramref name="lines"/> brings (empty when there are none).</summary>
    /// <param name="lines">The parse results of the walk's lines, oldest first.</param>
    /// <param name="encoding">The input encoding the lines were read with.</param>
    /// <param name="hexConfirmed">A check scan, or an earlier answer, confirmed hex: the digits-only question is not asked.</param>
    public static IReadOnlyList<CardLineFinding> Check(IReadOnlyList<CardParseResult> lines, CardInputEncoding encoding, bool hexConfirmed)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count == 0)
        {
            return [];
        }

        var last = lines[^1];
        var earlier = lines.Take(lines.Count - 1).ToList();
        var findings = new List<CardLineFinding>();
        if (last.IsAccepted)
        {
            // Two digits-only lines in a row among the accepted ones (rejected lines between do not break the row).
            if (encoding == CardInputEncoding.Hex && !hexConfirmed && last.DigitsOnly
                && earlier.LastOrDefault(l => l.IsAccepted) is { DigitsOnly: true })
            {
                findings.Add(new CardLineFinding(CardLineIssue.DigitsOnlyQuestion));
            }

            // Reported once: when the accepted lengths become mixed with this line.
            var before = earlier.Where(l => l.IsAccepted).Select(l => l.ByteCount).Distinct().ToList();
            if (before.Count == 1 && before[0] != last.ByteCount)
            {
                findings.Add(new CardLineFinding(CardLineIssue.MixedLengths));
            }
        }
        else if (last.Error == CardParseError.InvalidCharacter
            && earlier.LastOrDefault(l => l.Error == CardParseError.InvalidCharacter) is { } previous)
        {
            var (prefix, suffix) = ForeignAffixes(last.Text, encoding);
            var (previousPrefix, previousSuffix) = ForeignAffixes(previous.Text, encoding);
            if (prefix.Length > 0 && string.Equals(prefix, previousPrefix, StringComparison.Ordinal))
            {
                findings.Add(new CardLineFinding(CardLineIssue.RepeatedPrefix) { Affix = prefix });
            }

            if (suffix.Length > 0 && string.Equals(suffix, previousSuffix, StringComparison.Ordinal))
            {
                findings.Add(new CardLineFinding(CardLineIssue.RepeatedSuffix) { Affix = suffix });
            }
        }

        if (last.LooksJoined)
        {
            findings.Add(new CardLineFinding(CardLineIssue.JoinedCards));
        }

        return findings;
    }

    /// <summary>
    /// The leading and trailing runs of characters that are no digit of <paramref name="encoding"/> (and, in hex, no
    /// separator): the reader's prefix and suffix, offered as "Remove prefix" by the check scan. Text that is foreign
    /// throughout is all prefix.
    /// </summary>
    public static (string Prefix, string Suffix) ForeignAffixes(string text, CardInputEncoding encoding)
    {
        ArgumentNullException.ThrowIfNull(text);
        bool IsOwn(char c) => encoding == CardInputEncoding.Decimal
            ? char.IsAsciiDigit(c)
            : char.IsAsciiHexDigit(c) || CardUidParser.IsHexSeparator(c);

        var start = 0;
        while (start < text.Length && !IsOwn(text[start]))
        {
            start++;
        }

        if (start == text.Length)
        {
            return (text, string.Empty);
        }

        var end = text.Length;
        while (end > start && !IsOwn(text[end - 1]))
        {
            end--;
        }

        return (text[..start], text[end..]);
    }
}
