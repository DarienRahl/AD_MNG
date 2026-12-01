using AdMng.Core.Cards;

namespace AdMng.Core.Tests.Cards;

public class CardLineChecksTests
{
    private static readonly CardInputFormat Hex = CardInputFormat.Default;

    private static List<CardParseResult> Lines(params string[] lines) => [.. lines.Select(l => CardUidParser.Parse(l, Hex))];

    private static IReadOnlyList<CardLineFinding> Check(List<CardParseResult> lines, bool hexConfirmed = false) =>
        CardLineChecks.Check(lines, CardInputEncoding.Hex, hexConfirmed);

    [Fact]
    public void TwoDigitsOnlyLinesInARow_AskWhetherTheReaderSendsDecimal()
    {
        var one = Lines("77705923");
        var two = Lines("77705923", "12345678");
        var broken = Lines("12345678", "04A1B2C3", "77705923");

        Assert.Empty(Check(one));
        Assert.Equal(CardLineIssue.DigitsOnlyQuestion, Assert.Single(Check(two)).Issue);
        Assert.Empty(Check(broken));
    }

    [Fact]
    public void RejectedLinesBetween_DoNotBreakTheRow_ButAConfirmedHexOrDecimalInputSilencesTheQuestion()
    {
        var lines = Lines("77705923", "zzz", "12345678");

        Assert.Equal(CardLineIssue.DigitsOnlyQuestion, Assert.Single(Check(lines)).Issue);
        Assert.Empty(Check(lines, hexConfirmed: true));
        var decimalLines = new List<CardParseResult>
        {
            CardUidParser.Parse("77705923", Hex with { Encoding = CardInputEncoding.Decimal }),
            CardUidParser.Parse("12345678", Hex with { Encoding = CardInputEncoding.Decimal }),
        };
        Assert.Empty(CardLineChecks.Check(decimalLines, CardInputEncoding.Decimal, hexConfirmed: false));
    }

    [Fact]
    public void MixedLengths_GiveOneAttentionNote_WhenTheMixFirstAppears()
    {
        Assert.Empty(Check(Lines("04A1B2C3", "0BB2C3D4")));
        Assert.Equal(CardLineIssue.MixedLengths, Assert.Single(Check(Lines("04A1B2C3", "04526F1A2B3C80"))).Issue);
        Assert.Empty(Check(Lines("04A1B2C3", "04526F1A2B3C80", "0BB2C3D4")));
        Assert.Empty(Check(Lines("04526F1A2B3C80", "04A1B2C3D4", "04526F1A2B3C81")));
    }

    [Fact]
    public void TheSameRejectedPrefixOnTwoLines_IsNamed()
    {
        var once = Lines("x04A1B2C3");
        var twice = Lines("x04A1B2C3", "04A1B2C3", "x0BB2C3D4");
        var different = Lines("x04A1B2C3", "y0BB2C3D4");

        // A line rejected for another reason (here 3 bytes) between the two does not hide the repeat.
        var interleaved = Lines("x04A1B2C3", "A1B2C3", "x0BB2C3D4");

        Assert.Empty(Check(once));
        var finding = Assert.Single(Check(twice));
        Assert.Equal(CardLineIssue.RepeatedPrefix, finding.Issue);
        Assert.Equal("x", finding.Affix);
        Assert.Empty(Check(different));
        Assert.Equal(new CardLineFinding(CardLineIssue.RepeatedPrefix) { Affix = "x" }, Assert.Single(Check(interleaved)));
    }

    [Fact]
    public void AFinding_PrintsItsIssueOnly()
    {
        // In decimal input an affix can hold hex letters of the card (e.g. "A1B2C3x" gives the prefix "A").
        var finding = new CardLineFinding(CardLineIssue.RepeatedPrefix) { Affix = "A1" };

        Assert.DoesNotContain("A1", finding.ToString(), StringComparison.Ordinal);
        Assert.Contains(nameof(CardLineIssue.RepeatedPrefix), finding.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheSameRejectedSuffixOnTwoLines_IsNamed()
    {
        var finding = Assert.Single(Check(Lines("04A1B2C3#\u0003", "0BB2C3D4#\u0003")));

        Assert.Equal(CardLineIssue.RepeatedSuffix, finding.Issue);
        Assert.Equal("#\u0003", finding.Affix);
    }

    [Theory]
    [InlineData("04A1B2C30BB2C3D4")]
    [InlineData("04526F1A2B3C8004526F1A2B3C81")]
    public void AJoinedLine_AsksForALineEnd(string line)
    {
        Assert.Equal(CardLineIssue.JoinedCards, Assert.Single(Check(Lines(line))).Issue);
    }

    [Theory]
    [InlineData("x04A1B2C3", CardInputEncoding.Hex, "x", "")]
    [InlineData("ID:04A1B2C3\r", CardInputEncoding.Hex, "I", "\r")]
    [InlineData("04A1B2C3", CardInputEncoding.Hex, "", "")]
    [InlineData("UID=77705923;", CardInputEncoding.Decimal, "UID=", ";")]
    [InlineData("xyz", CardInputEncoding.Hex, "xyz", "")]
    public void ForeignAffixes_AreTheRunsThatAreNoDigits(string text, CardInputEncoding encoding, string prefix, string suffix)
    {
        Assert.Equal((prefix, suffix), CardLineChecks.ForeignAffixes(text, encoding));
    }

    [Fact]
    public void NoLines_NoFindings()
    {
        Assert.Empty(Check([]));
    }
}
