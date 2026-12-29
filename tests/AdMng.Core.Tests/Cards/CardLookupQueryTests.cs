using AdMng.Core.Cards;

namespace AdMng.Core.Tests.Cards;

/// <summary>Reading a scanned or typed line for <em>Find card owner</em> (design note docs/dev/phase3-card-lookup.md L4).</summary>
public class CardLookupQueryTests
{
    private static readonly CardInputFormat Plain = CardInputFormat.Default;

    private static List<(string Hex, CardInputEncoding Encoding)> Numbers(CardLookupQuery query) =>
        [.. query.Numbers.Select(n => (n.Uid.ToHex(), n.Encoding))];

    [Fact]
    public void AHexLine_GivesItsHexReadingOnly()
    {
        var query = CardLookupQuery.Parse("04A1B2C3", Plain);

        Assert.True(query.IsValid);
        Assert.Equal(CardLookupError.None, query.Error);
        Assert.Equal("04A1B2C3", query.Text);
        Assert.Equal([("04A1B2C3", CardInputEncoding.Hex)], Numbers(query));
    }

    [Fact]
    public void ADigitsOnlyLine_GivesBothReadings_WhateverTheInputSetting()
    {
        // 77705923 is the hex 77 70 59 23 and the decimal number 0x04A1B2C3 (the note's example).
        var hex = CardLookupQuery.Parse("77705923", Plain);
        var decimalInput = CardLookupQuery.Parse("77705923", Plain with { Encoding = CardInputEncoding.Decimal });

        Assert.Equal([("77705923", CardInputEncoding.Hex), ("04A1B2C3", CardInputEncoding.Decimal)], Numbers(hex));
        Assert.Equal(Numbers(hex), Numbers(decimalInput));
    }

    [Fact]
    public void TheNumberPrintedOnTheCard_ReadsAsTheReversedDecimal()
    {
        var query = CardLookupQuery.Parse("3283263748", Plain);

        Assert.Equal(("C3B2A104", CardInputEncoding.Decimal), Numbers(query)[1]);
    }

    [Theory]
    [InlineData("ID:04A1B2C3\r", "04A1B2C3")]
    [InlineData("04A1B2C3", "04A1B2C3")]
    [InlineData("ID:04A1B2C3", "04A1B2C3")]
    [InlineData("04A1B2C3\r", "04A1B2C3")]
    public void TheReadersPrefixAndSuffix_AreRemovedWhenPresent_NotRequired(string line, string text)
    {
        var query = CardLookupQuery.Parse(line, Plain with { Prefix = "ID:", Suffix = "\r" });

        Assert.True(query.IsValid);
        Assert.Equal(text, query.Text);
        Assert.Equal([("04A1B2C3", CardInputEncoding.Hex)], Numbers(query));
    }

    [Theory]
    [InlineData("04 A1 B2 C3")]
    [InlineData("04:a1:b2:c3")]
    [InlineData("04-A1-B2-C3")]
    [InlineData("04.A1.B2.C3")]
    [InlineData("4a1b2c3")]
    [InlineData(" 04A1B2C3 ")]
    public void TheSeparatorsOfD12_AndCase_DoNotMatter(string line)
    {
        Assert.Equal([("04A1B2C3", CardInputEncoding.Hex)], Numbers(CardLookupQuery.Parse(line, Plain)));
    }

    [Theory]
    [InlineData("A1B2C3", "00A1B2C3")]
    [InlineData("0A", "0000000A")]
    [InlineData("01A1B2C3D4", "000001A1B2C3D4")]
    public void AnyLengthUpToTenBytes_IsLookedUp_PaddedAsAStoredValueIs(string line, string padded)
    {
        // A lookup writes nothing, so the 4/7/10-byte rule of the walk (D7) does not apply.
        var query = CardLookupQuery.Parse(line, Plain);

        Assert.Equal(padded, query.Numbers[0].Uid.ToHex());
    }

    [Theory]
    [InlineData("Karta 12")]
    [InlineData("04A1B2C3G")]
    [InlineData("04_A1_B2_C3")]
    [InlineData("+48 123")]
    public void ALineWithAnyOtherCharacter_IsNotACardNumber(string line)
    {
        var query = CardLookupQuery.Parse(line, Plain);

        Assert.False(query.IsValid);
        Assert.Equal(CardLookupError.NotANumber, query.Error);
        Assert.Empty(query.Numbers);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("ID:")]
    [InlineData(" : - ")]
    public void ALineWithoutDigits_IsEmpty(string line)
    {
        var query = CardLookupQuery.Parse(line, Plain with { Prefix = "ID:" });

        Assert.Equal(CardLookupError.Empty, query.Error);
        Assert.False(query.IsValid);
    }

    [Fact]
    public void MoreThanTenBytes_IsTooLong()
    {
        // 21 hex digits (11 bytes) with a letter, so no decimal reading either.
        var query = CardLookupQuery.Parse("04A1B2C3D4E5F6A7B8C9D", Plain);

        Assert.Equal(CardLookupError.TooLong, query.Error);
        Assert.Empty(query.Numbers);
    }

    [Fact]
    public void TwentyFiveDigits_BelowTwoToThe80_AreStillADecimalNumber()
    {
        var query = CardLookupQuery.Parse("1208925819614629174706175", Plain); // 2^80 − 1

        Assert.Equal([("FFFFFFFFFFFFFFFFFFFF", CardInputEncoding.Decimal)], Numbers(query));
    }

    [Fact]
    public void ToString_NamesCountsOnly()
    {
        var query = CardLookupQuery.Parse("77705923", Plain);

        Assert.DoesNotContain("7770", query.ToString(), StringComparison.Ordinal);
        Assert.Contains("Numbers = 2", query.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("7770", query.Numbers[0].ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("04A1", query.Numbers[1].ToString(), StringComparison.Ordinal);
    }
}
