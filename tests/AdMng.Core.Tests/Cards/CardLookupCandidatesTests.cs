using AdMng.Core.Cards;
using AdMng.Core.Schema;

namespace AdMng.Core.Tests.Cards;

/// <summary>The forms a card number is searched in (design note docs/dev/phase3-card-lookup.md L5, T3).</summary>
public class CardLookupCandidatesTests
{
    private static readonly CardOutputFormat Settings = CardOutputFormat.Default;

    private static CardLookupCandidates For(string line, CardOutputFormat? settings = null) =>
        CardLookupCandidates.For(CardLookupQuery.Parse(line, CardInputFormat.Default), settings ?? Settings);

    private static AttributeDefinition Definition(AttributeSyntax syntax, long? lower = null, long? upper = null) =>
        new() { LdapName = "admngTestCsn", Syntax = syntax, RangeLower = lower, RangeUpper = upper };

    [Fact]
    public void AHexNumber_IsSearchedInEveryHexForm_BothCases_BothOrders_AndAsDecimal()
    {
        var candidates = For("04A1B2C3");

        Assert.Equal(
            [
                // hex, as read: upper and lower case × no separator, ":", " ", "-", "."
                "04A1B2C3", "04:A1:B2:C3", "04 A1 B2 C3", "04-A1-B2-C3", "04.A1.B2.C3",
                "04a1b2c3", "04:a1:b2:c3", "04 a1 b2 c3", "04-a1-b2-c3", "04.a1.b2.c3",
                // hex, reversed
                "C3B2A104", "C3:B2:A1:04", "C3 B2 A1 04", "C3-B2-A1-04", "C3.B2.A1.04",
                "c3b2a104", "c3:b2:a1:04", "c3 b2 a1 04", "c3-b2-a1-04", "c3.b2.a1.04",
                // hex without leading zeros (the reversed form has none: no duplicate)
                "4A1B2C3", "4a1b2c3",
                // decimal: no padding, full width (10 digits for 4 bytes), as read and reversed
                "77705923", "0077705923", "3283263748",
            ],
            candidates.Forms);
        Assert.Equal(candidates.Forms, candidates.FormsOf(candidates.Numbers[0]));
    }

    [Fact]
    public void TheSettingsFixedWidth_AddsTwoForms_WhenTheStoredFormatPadsToIt()
    {
        var fixedWidth = Settings with { Encoding = CardOutputEncoding.Decimal, Padding = CardDecimalPadding.Fixed, FixedWidth = 12 };

        var candidates = For("04A1B2C3", fixedWidth);

        Assert.Contains("000077705923", candidates.Forms);
        Assert.Contains("003283263748", candidates.Forms);
        Assert.Equal(For("04A1B2C3").Forms.Count + 2, candidates.Forms.Count);
    }

    [Theory]
    [InlineData(CardDecimalPadding.None, 12)]
    [InlineData(CardDecimalPadding.FullWidth, 12)]
    [InlineData(CardDecimalPadding.Fixed, 10)]
    [InlineData(CardDecimalPadding.Fixed, 8)]
    [InlineData(CardDecimalPadding.Fixed, 6)]
    public void NoFixedWidthForm_WhenTheSettingsDoNotPad_ItIsAnotherFormAlready_OrTheNumberIsLonger(CardDecimalPadding padding, int width)
    {
        // 10 is the full width of 4 bytes; 8 is the unpadded 77705923 itself; 6 is shorter than both numbers (never cut).
        var settings = Settings with { Encoding = CardOutputEncoding.Decimal, Padding = padding, FixedWidth = width };

        Assert.Equal(For("04A1B2C3").Forms, For("04A1B2C3", settings).Forms);
    }

    [Fact]
    public void AFixedWidthOfAHexFormat_IsIgnored()
    {
        var settings = Settings with { Encoding = CardOutputEncoding.HexUpper, Padding = CardDecimalPadding.Fixed, FixedWidth = 12 };

        Assert.Equal(For("04A1B2C3").Forms, For("04A1B2C3", settings).Forms);
    }

    [Fact]
    public void ADroppedLeadingZero_IsSearchedWithAndWithout()
    {
        var candidates = For("A1B2C3");

        Assert.Contains("00A1B2C3", candidates.Forms);
        Assert.Contains("A1B2C3", candidates.Forms);
        Assert.Contains("a1b2c3", candidates.Forms);
        Assert.Contains("C3B2A100", candidates.Forms);
    }

    [Fact]
    public void ADigitsOnlyLine_IsSearchedAsBothNumbers_WithoutDuplicates()
    {
        var candidates = For("77705923");

        Assert.Equal(2, candidates.Numbers.Count);
        Assert.Contains("77705923", candidates.Forms);   // the hex reading as written, and the decimal of 04A1B2C3
        Assert.Contains("04A1B2C3", candidates.Forms);   // the decimal reading's hex
        Assert.Contains("3283263748", candidates.Forms); // the decimal reading reversed
        Assert.Contains("2003851555", candidates.Forms); // 77 70 59 23 as a decimal number
        Assert.Equal(candidates.Forms.Count, candidates.Forms.Distinct(StringComparer.Ordinal).Count());
        Assert.True(candidates.Forms.Count <= 2 * CardLookupCandidates.MaxFormsPerNumber);
    }

    [Theory]
    [InlineData("04A1B2C3")]
    [InlineData("04526F1A2B3C80")]
    [InlineData("04526F1A2B3C80112233")]
    [InlineData("1208925819614629174706175")]
    public void ANumber_HasAtMost32Forms(string line)
    {
        var settings = Settings with { Encoding = CardOutputEncoding.Decimal, Padding = CardDecimalPadding.Fixed, FixedWidth = 30 };
        var candidates = For(line, settings);

        foreach (var number in candidates.Numbers)
        {
            Assert.InRange(candidates.FormsOf(number).Count, 1, CardLookupCandidates.MaxFormsPerNumber);
        }
    }

    [Theory]
    [InlineData(AttributeSyntax.UnicodeString)]
    [InlineData(AttributeSyntax.CaseIgnoreString)]
    [InlineData(AttributeSyntax.CaseExactString)]
    [InlineData(AttributeSyntax.PrintableString)]
    [InlineData(AttributeSyntax.IA5String)]
    public void ATextAttribute_TakesEveryForm_BothCasesAlways(AttributeSyntax syntax)
    {
        var candidates = For("04A1B2C3");

        var values = candidates.ValuesFor(Definition(syntax));

        Assert.Equal(candidates.Forms, values);
        Assert.Contains("04a1b2c3", values);
        Assert.Contains("04A1B2C3", values);
    }

    [Fact]
    public void ADigitsAttribute_TakesTheDigitOnlyForms()
    {
        var candidates = For("77705923");

        var values = candidates.ValuesFor(Definition(AttributeSyntax.NumericString));

        // The hex reading 77 70 59 23 (as written, reversed, both as decimal numbers), then the decimal reading 04 A1 B2 C3.
        Assert.Equal(["77705923", "23597077", "2003851555", "593064055", "0593064055", "0077705923", "3283263748"], values);
        Assert.All(values, v => Assert.True(v.All(char.IsAsciiDigit), v));
    }

    [Fact]
    public void TheLengthRangeOfTheAttribute_DropsTheFormsItCannotHold()
    {
        var candidates = For("04A1B2C3");

        var values = candidates.ValuesFor(Definition(AttributeSyntax.UnicodeString, lower: 8, upper: 8));

        Assert.Equal(["04A1B2C3", "04a1b2c3", "C3B2A104", "c3b2a104", "77705923"], values);
    }

    [Theory]
    [InlineData(AttributeSyntax.Integer)]
    [InlineData(AttributeSyntax.LargeInteger)]
    [InlineData(AttributeSyntax.OctetString)]
    [InlineData(AttributeSyntax.DistinguishedName)]
    public void AnUnsupportedAttribute_TakesNoForm(AttributeSyntax syntax)
    {
        Assert.Empty(For("04A1B2C3").ValuesFor(Definition(syntax)));
    }

    [Fact]
    public void NoValueSent_IsInvalidForItsSyntax()
    {
        foreach (var line in new[] { "04A1B2C3", "77705923", "04526F1A2B3C80", "0A" })
        {
            var candidates = For(line);
            foreach (var syntax in Enum.GetValues<AttributeSyntax>())
            {
                var definition = Definition(syntax, lower: 1, upper: 16);
                Assert.All(candidates.ValuesFor(definition), v => Assert.True(ValueRules.Validate(definition, v).IsValid, $"{syntax}: {v}"));
            }
        }
    }

    [Fact]
    public void NumberOf_NamesTheNumberAFormWasMadeFrom_IgnoringCase()
    {
        var candidates = For("77705923");

        Assert.Equal(CardInputEncoding.Hex, candidates.NumberOf("77:70:59:23")!.Encoding);
        Assert.Equal(CardInputEncoding.Decimal, candidates.NumberOf("04A1B2C3")!.Encoding);
        Assert.Equal(CardInputEncoding.Decimal, candidates.NumberOf("c3b2a104")!.Encoding);
        Assert.Null(candidates.NumberOf("0BB2C3D4"));
    }

    [Fact]
    public void ToString_NamesCountsOnly()
    {
        var text = For("04A1B2C3").ToString();

        Assert.DoesNotContain("04A1", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Forms = 25", text, StringComparison.Ordinal);
    }
}
