using AdMng.Core.Cards;

namespace AdMng.Core.Tests.Cards;

public class CardUidParserTests
{
    private static readonly CardInputFormat Hex = CardInputFormat.Default;
    private static readonly CardInputFormat Decimal = new() { Encoding = CardInputEncoding.Decimal };

    private static string HexOf(CardParseResult result) => Assert.IsType<CardUid>(result.Uid).ToHex();

    [Theory]
    [InlineData("04A1B2C3", "04A1B2C3")]
    [InlineData("04a1b2c3", "04A1B2C3")]
    [InlineData("04:A1:B2:C3", "04A1B2C3")]
    [InlineData("04 a1 B2 c3", "04A1B2C3")]
    [InlineData("04-A1-B2-C3", "04A1B2C3")]
    [InlineData("4A1B2C3", "04A1B2C3")]
    [InlineData("04526F1A2B3C80", "04526F1A2B3C80")]
    [InlineData("04:52:6f:1a:2b:3c:80", "04526F1A2B3C80")]
    [InlineData("0102030405060708090A", "0102030405060708090A")]
    public void Hex_RemovesSeparators_IgnoresCase_AndPadsAnOddCount(string line, string expected)
    {
        var result = CardUidParser.Parse(line, Hex);

        Assert.True(result.IsAccepted);
        Assert.Equal(CardParseError.None, result.Error);
        Assert.Equal(expected, HexOf(result));
        Assert.False(result.DigitsOnly);
        Assert.False(result.UnusualLength);
    }

    [Fact]
    public void PrefixAndSuffix_AreRemoved_AndALineWithoutThemIsRejected()
    {
        var format = Hex with { Prefix = "x", Suffix = "#" };

        var accepted = CardUidParser.Parse("x04A1B2C3#", format);
        var noPrefix = CardUidParser.Parse("04A1B2C3#", format);
        var noSuffix = CardUidParser.Parse("x04A1B2C3", format);
        var wrongCase = CardUidParser.Parse("X04A1B2C3#", format);

        Assert.Equal("04A1B2C3", HexOf(accepted));
        Assert.Equal("04A1B2C3", accepted.Text);
        Assert.Equal(CardParseError.MissingPrefix, noPrefix.Error);
        Assert.Null(noPrefix.Uid);
        Assert.Equal(CardParseError.MissingSuffix, noSuffix.Error);
        Assert.Equal(CardParseError.MissingPrefix, wrongCase.Error);
        Assert.True(CardUidParser.TryStripAffixes("x04A1B2C3#", format, out var text, out var error));
        Assert.Equal("04A1B2C3", text);
        Assert.Equal(CardParseError.None, error);
        Assert.False(CardUidParser.TryStripAffixes("x04", format, out _, out var missing));
        Assert.Equal(CardParseError.MissingSuffix, missing);
    }

    [Theory]
    [InlineData("A1B2C3", 3)]
    [InlineData("04A1B2C3D4", 5)]
    [InlineData("04A1B2C3D4E5", 6)]
    [InlineData("04A1B2C3D4E5F6A7", 8)]
    [InlineData("04A1B2C3D4E5F6A7B8", 9)]
    [InlineData("04526F1A2B3C8004526F1A2B3C80", 14)]
    public void LengthsOtherThanFourSevenOrTen_AreRejected_WithTheirByteCount(string line, int bytes)
    {
        var result = CardUidParser.Parse(line, Hex);

        Assert.False(result.IsAccepted);
        Assert.Equal(CardParseError.UnsupportedLength, result.Error);
        Assert.Equal(bytes, result.ByteCount);
        Assert.Equal(bytes is 8 or 14, result.LooksJoined);
    }

    [Fact]
    public void AcceptOtherLengths_AcceptsThemAsUnusual_UpToTenBytes()
    {
        var format = Hex with { AcceptOtherLengths = true };

        var five = CardUidParser.Parse("04A1B2C3D4", format);
        var eight = CardUidParser.Parse("04A1B2C3D4E5F6A7", format);
        var fourteen = CardUidParser.Parse("04526F1A2B3C8004526F1A2B3C80", format);
        var four = CardUidParser.Parse("04A1B2C3", format);

        Assert.True(five.IsAccepted);
        Assert.True(five.UnusualLength);
        Assert.Equal("04A1B2C3D4", HexOf(five));
        Assert.True(eight.IsAccepted);
        Assert.True(eight.UnusualLength);
        Assert.True(eight.LooksJoined);
        Assert.False(fourteen.IsAccepted);
        Assert.Equal(CardParseError.UnsupportedLength, fourteen.Error);
        Assert.False(four.UnusualLength);
    }

    [Fact]
    public void Hex_RejectsForeignCharacters_AndTooManyDigits()
    {
        var foreign = CardUidParser.Parse("x04A1B2C3", Hex);
        var tooMany = CardUidParser.Parse(new string('A', 30), Hex);

        Assert.Equal(CardParseError.InvalidCharacter, foreign.Error);
        Assert.Equal("x04A1B2C3", foreign.Text);
        Assert.Equal(CardParseError.TooManyDigits, tooMany.Error);
    }

    [Theory]
    [InlineData("4294967295", "FFFFFFFF")]
    [InlineData("4294967296", "00000100000000")]
    [InlineData("72057594037927935", "FFFFFFFFFFFFFF")]
    [InlineData("72057594037927936", "00000100000000000000")]
    [InlineData("1208925819614629174706175", "FFFFFFFFFFFFFFFFFFFF")]
    [InlineData("77705923", "04A1B2C3")]
    [InlineData("0077705923", "04A1B2C3")]
    [InlineData("0", "00000000")]
    [InlineData("1216537040731264", "04526F1A2B3C80")]
    public void Decimal_GivesTheSmallestOfFourSevenOrTenBytes(string line, string expected)
    {
        var result = CardUidParser.Parse(line, Decimal);

        Assert.True(result.IsAccepted);
        Assert.Equal(expected, HexOf(result));
        Assert.False(result.DigitsOnly);
    }

    [Fact]
    public void Decimal_RejectsTwoToTheEightieth_TooManyDigits_HexDigitsAndOtherCharacters()
    {
        Assert.Equal(CardParseError.ValueTooLarge, CardUidParser.Parse("1208925819614629174706176", Decimal).Error);
        Assert.Equal(CardParseError.TooManyDigits, CardUidParser.Parse(new string('1', 26), Decimal).Error);
        Assert.Equal(CardParseError.HexInDecimal, CardUidParser.Parse("04A1B2C3", Decimal).Error);
        Assert.Equal(CardParseError.HexInDecimal, CardUidParser.Parse("c3b2a104", Decimal).Error);
        Assert.Equal(CardParseError.HexInDecimal, CardUidParser.Parse("04 A1 B2 C3", Decimal).Error);
        Assert.Equal(CardParseError.HexInDecimal, CardUidParser.Parse("04:a1:b2:c3", Decimal).Error);
        Assert.Equal(CardParseError.HexInDecimal, CardUidParser.Parse("04-A1-B2-C3", Decimal).Error);
        Assert.Equal(CardParseError.InvalidCharacter, CardUidParser.Parse("x77705923", Decimal).Error);
        Assert.Equal(CardParseError.InvalidCharacter, CardUidParser.Parse("7770 5923", Decimal).Error);
    }

    [Fact]
    public void ReversedInput_ReversesTheBytes()
    {
        var typed = Decimal with { ByteOrder = CardByteOrder.Reversed };

        var result = CardUidParser.Parse("3283263748", typed);

        Assert.Equal("04A1B2C3", HexOf(result));
    }

    [Fact]
    public void ADecimalReaderInHexMode_IsAcceptedAsDigitsOnlyAtEightDigits_AndRejectedAtNineOrTen()
    {
        var eight = CardUidParser.Parse("77705923", Hex);
        var nine = CardUidParser.Parse("123456789", Hex);
        var ten = CardUidParser.Parse("3283263748", Hex);
        var fourteen = CardUidParser.Parse("12165370407312", Hex);

        Assert.True(eight.IsAccepted);
        Assert.True(eight.DigitsOnly);
        Assert.Equal("77705923", HexOf(eight));
        Assert.Equal(CardParseError.LooksDecimal, nine.Error);
        Assert.Equal(9, nine.DigitCount);
        Assert.Equal(CardParseError.LooksDecimal, ten.Error);
        Assert.Equal(10, ten.DigitCount);
        Assert.True(fourteen.IsAccepted);
        Assert.True(fourteen.DigitsOnly);
    }

    [Fact]
    public void WithOtherLengthsAccepted_TenDigitsInHexAreAnOrdinaryFiveByteValue()
    {
        var result = CardUidParser.Parse("3283263748", Hex with { AcceptOtherLengths = true });

        Assert.True(result.IsAccepted);
        Assert.True(result.UnusualLength);
        Assert.True(result.DigitsOnly);
        Assert.Equal("3283263748", HexOf(result));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" : - ")]
    public void AnEmptyLine_IsRejected(string line)
    {
        Assert.Equal(CardParseError.Empty, CardUidParser.Parse(line, Hex).Error);
        Assert.Equal(CardParseError.Empty, CardUidParser.Parse(string.Empty, Decimal).Error);
        Assert.Equal(CardParseError.Empty, CardUidParser.Parse("x", Hex with { Prefix = "x" }).Error);
    }

    [Fact]
    public void TheResult_NeverPrintsTheValue()
    {
        var result = CardUidParser.Parse("04A1B2C3", Hex);

        Assert.DoesNotContain("04A1B2C3", result.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("A1", result.Uid!.ToString(), StringComparison.OrdinalIgnoreCase);
    }
}
