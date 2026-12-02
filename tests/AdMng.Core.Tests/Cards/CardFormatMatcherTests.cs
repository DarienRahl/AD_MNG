using AdMng.Core.Cards;

namespace AdMng.Core.Tests.Cards;

/// <summary>
/// The settings that reproduce a stored value from a card (design note docs/dev/phase3-card-lookup.md T7): the search
/// part of <em>Compare with a stored card</em> (docs/dev/phase3-card-assignment.md D6), moved to Core.
/// </summary>
public class CardFormatMatcherTests
{
    private static readonly CardUid Card = new(Convert.FromHexString("04A1B2C3"));

    private static List<(CardOutputEncoding Encoding, CardByteOrder Order, CardHexSeparator Separator, CardDecimalPadding Padding, string Value)> Matches(
        CardUid uid, CardAttributeKind kind, params string[] stored) =>
        [.. CardFormatMatcher.Reproducing(uid, stored, kind, CardFormatMatcher.WidthsOf(stored))
            .Select(m => (m.Output.Encoding, m.Output.ByteOrder, m.Output.Separator, m.Output.Padding, m.Value))];

    [Fact]
    public void ALowerCaseHexWithColons_IsReproducedByExactlyThatFormat()
    {
        Assert.Equal(
            [(CardOutputEncoding.HexLower, CardByteOrder.AsRead, CardHexSeparator.Colon, CardDecimalPadding.None, "04:a1:b2:c3")],
            Matches(Card, CardAttributeKind.Text, "04:a1:b2:c3"));
    }

    [Fact]
    public void TheReversedDecimal_IsReproducedWithEveryPaddingThatGivesIt()
    {
        // 3283263748 has 10 digits: no padding, the full width of 4 bytes and a fixed width of 10 all write it.
        var matches = Matches(Card, CardAttributeKind.Text, "3283263748");

        Assert.Equal(
            [CardDecimalPadding.None, CardDecimalPadding.FullWidth, CardDecimalPadding.Fixed],
            matches.Select(m => m.Padding));
        Assert.All(matches, m => Assert.Equal((CardOutputEncoding.Decimal, CardByteOrder.Reversed), (m.Encoding, m.Order)));
    }

    [Fact]
    public void AFixedWidth_IsTakenFromTheStoredValuesLength()
    {
        var match = Assert.Single(CardFormatMatcher.Reproducing(Card, ["000077705923"], CardAttributeKind.Text, CardFormatMatcher.WidthsOf(["000077705923"])));

        Assert.Equal((CardOutputEncoding.Decimal, CardDecimalPadding.Fixed, 12), (match.Output.Encoding, match.Output.Padding, match.Output.FixedWidth));
    }

    [Fact]
    public void WidthsOf_TheStoredLengths_FromOneTo64_EachOnce()
    {
        Assert.Equal([12, 8], CardFormatMatcher.WidthsOf(["000077705923", "77705923", "", new string('0', 65), "12345678"]));
    }

    [Fact]
    public void ADigitsAttribute_IsReproducedByDecimalFormatsOnly()
    {
        var hexOfDigits = new CardUid(Convert.FromHexString("77705923"));

        Assert.Equal(
            [CardOutputEncoding.HexUpper, CardOutputEncoding.HexLower],
            Matches(hexOfDigits, CardAttributeKind.Text, "77705923").Select(m => m.Encoding));
        Assert.Empty(Matches(hexOfDigits, CardAttributeKind.Digits, "77705923"));
        Assert.Equal(
            [(CardOutputEncoding.Decimal, CardDecimalPadding.None), (CardOutputEncoding.Decimal, CardDecimalPadding.Fixed)],
            Matches(Card, CardAttributeKind.Digits, "77705923").Select(m => (m.Encoding, m.Padding)));
    }

    [Fact]
    public void AnUnsupportedAttribute_IsReproducedByNothing()
    {
        Assert.Empty(Matches(Card, CardAttributeKind.Unsupported, "04A1B2C3"));
    }

    [Fact]
    public void AValueOfAnotherCard_IsReproducedByNothing()
    {
        Assert.Empty(Matches(Card, CardAttributeKind.Text, "0BB2C3D4", "Karta 12"));
    }

    [Fact]
    public void ToString_NamesTheFormatOnly()
    {
        var match = Assert.Single(CardFormatMatcher.Reproducing(Card, ["04A1B2C3"], CardAttributeKind.Text, []));

        Assert.DoesNotContain("04A1", match.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("HexUpper", match.ToString(), StringComparison.Ordinal);
    }
}
