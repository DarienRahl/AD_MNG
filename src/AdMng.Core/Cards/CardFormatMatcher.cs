namespace AdMng.Core.Cards;

/// <summary>An output format that writes a card as one of the stored values, and the value it writes.</summary>
/// <param name="Output">The output format.</param>
/// <param name="Value">The value it writes (a card value: shown, never logged).</param>
public sealed record CardFormatMatch(CardOutputFormat Output, string Value)
{
    /// <summary>The format only: the value is a card value (rule 1).</summary>
    public override string ToString() =>
        $"CardFormatMatch {{ Encoding = {Output.Encoding}, ByteOrder = {Output.ByteOrder}, Separator = {Output.Separator}, Padding = {Output.Padding} }}";
}

/// <summary>
/// Finds the output formats that reproduce a stored value from a card (design note docs/dev/phase3-card-lookup.md T7): the
/// search part of the walk's <em>Compare with a stored card</em> (docs/dev/phase3-card-assignment.md D6), used by it and by
/// <em>Find card owner</em> to say how a hit was stored. Naming the formats stays with the caller. Pure and synchronous.
/// </summary>
public static class CardFormatMatcher
{
    /// <summary>
    /// The lengths of <paramref name="stored"/> that can be a fixed decimal width (<see cref="CardOutputFormat.MinFixedWidth"/>–
    /// <see cref="CardOutputFormat.MaxFixedWidth"/>), each once, in their order.
    /// </summary>
    public static IReadOnlyList<int> WidthsOf(IEnumerable<string> stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        return [.. stored.Select(v => v.Length).Where(l => l is >= CardOutputFormat.MinFixedWidth and <= CardOutputFormat.MaxFixedWidth).Distinct()];
    }

    /// <summary>
    /// The output formats <paramref name="kind"/> takes (<see cref="CardFormatRules.Allows"/>) that write <paramref name="uid"/>
    /// exactly as one of <paramref name="stored"/>: hex upper and lower case with each separator, decimal with each padding
    /// (a fixed width of each of <paramref name="widths"/>), in both byte orders – in that order.
    /// </summary>
    public static IReadOnlyList<CardFormatMatch> Reproducing(
        CardUid uid, IReadOnlyCollection<string> stored, CardAttributeKind kind, IReadOnlyCollection<int> widths)
    {
        ArgumentNullException.ThrowIfNull(uid);
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(widths);
        var wanted = new HashSet<string>(stored, StringComparer.Ordinal);
        var found = new List<CardFormatMatch>();
        foreach (var output in AllOutputs(widths))
        {
            if (CardFormatRules.Allows(kind, output) && CardUidFormatter.TryFormat(uid, output, out var value) && wanted.Contains(value))
            {
                found.Add(new CardFormatMatch(output, value));
            }
        }

        return found;
    }

    /// <summary>Every output format: hex upper and lower in both orders with each separator, decimal in both orders with each padding.</summary>
    private static IEnumerable<CardOutputFormat> AllOutputs(IReadOnlyCollection<int> widths)
    {
        foreach (var order in Enum.GetValues<CardByteOrder>())
        {
            foreach (var encoding in new[] { CardOutputEncoding.HexUpper, CardOutputEncoding.HexLower })
            {
                foreach (var separator in Enum.GetValues<CardHexSeparator>())
                {
                    yield return new CardOutputFormat { Encoding = encoding, ByteOrder = order, Separator = separator };
                }
            }

            yield return new CardOutputFormat { Encoding = CardOutputEncoding.Decimal, ByteOrder = order };
            yield return new CardOutputFormat { Encoding = CardOutputEncoding.Decimal, ByteOrder = order, Padding = CardDecimalPadding.FullWidth };
            foreach (var width in widths)
            {
                yield return new CardOutputFormat { Encoding = CardOutputEncoding.Decimal, ByteOrder = order, Padding = CardDecimalPadding.Fixed, FixedWidth = width };
            }
        }
    }
}
