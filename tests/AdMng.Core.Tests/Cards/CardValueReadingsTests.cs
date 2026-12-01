using AdMng.Core.Cards;

namespace AdMng.Core.Tests.Cards;

public class CardValueReadingsTests
{
    private static List<(string Hex, CardReadingKind Kind)> Readings(string value) =>
        [.. CardValueReadings.Of(value).Select(r => (r.Uid.ToHex(), r.Kind))];

    [Fact]
    public void AHexValue_HasAHexReadingInBothByteOrders()
    {
        Assert.Equal(
            [("04A1B2C3", CardReadingKind.Hex), ("C3B2A104", CardReadingKind.HexReversed)],
            Readings("04A1B2C3"));
    }

    [Theory]
    [InlineData("04a1b2c3")]
    [InlineData("04-A1-B2-C3")]
    [InlineData("04:a1:b2:c3")]
    [InlineData("04 A1 B2 C3")]
    [InlineData("04.A1.B2.C3")]
    [InlineData("4A1B2C3")]
    public void Separators_Case_AndADroppedLeadingZero_GiveTheSameHexReading(string stored)
    {
        Assert.Equal(("04A1B2C3", CardReadingKind.Hex), Readings(stored)[0]);
    }

    [Theory]
    [InlineData("A1B2C3", "00A1B2C3")]
    [InlineData("B2C3", "0000B2C3")]
    [InlineData("01A1B2C3D4", "000001A1B2C3D4")]
    [InlineData("01A1B2C3D4E5", "0001A1B2C3D4E5")]
    [InlineData("01A1B2C3D4E5F6A7", "000001A1B2C3D4E5F6A7")]
    [InlineData("01A1B2C3D4E5F6A7B8", "0001A1B2C3D4E5F6A7B8")]
    public void FewerBytesThanAUid_AreLeftPaddedToTheNextUidLength(string stored, string padded)
    {
        var hex = Assert.Single(CardValueReadings.Of(stored), r => r.Kind == CardReadingKind.Hex);

        Assert.Equal(padded, hex.Uid.ToHex());
    }

    [Fact]
    public void ADigitsOnlyValue_HasBothAHexAndADecimalReading()
    {
        // 3283263748 is the reversed decimal of 04 A1 B2 C3 – the number many access systems print on the card.
        var readings = Readings("3283263748");

        Assert.Equal(
            [
                ("00003283263748", CardReadingKind.Hex), ("48372683320000", CardReadingKind.HexReversed),
                ("C3B2A104", CardReadingKind.Decimal), ("04A1B2C3", CardReadingKind.DecimalReversed),
            ],
            readings);
    }

    [Fact]
    public void APaddedDecimal_ReadsAsTheSameCard()
    {
        Assert.Contains(("04A1B2C3", CardReadingKind.Decimal), Readings("0077705923"));
        Assert.Contains(("04526F1A2B3C80", CardReadingKind.Decimal), Readings("01216537040731264"));
    }

    [Fact]
    public void TheAmbiguityExample_HasTwoMeanings()
    {
        // 77 70 59 23 stored as hex equals the decimal reading of 04 A1 B2 C3 (D12).
        var readings = Readings("77705923");

        Assert.Contains(("77705923", CardReadingKind.Hex), readings);
        Assert.Contains(("04A1B2C3", CardReadingKind.Decimal), readings);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" - ")]
    [InlineData("x04A1B2C3")]
    [InlineData("Karta 12")]
    [InlineData("0102030405060708090A0B")]
    public void ValuesThatAreNoUid_HaveNoReadingOrNoHexReading(string stored)
    {
        Assert.DoesNotContain(CardValueReadings.Of(stored), r => r.Kind is CardReadingKind.Hex or CardReadingKind.HexReversed);
    }

    [Fact]
    public void ADecimalOfTwoToTheEightieth_HasNoDecimalReading()
    {
        Assert.DoesNotContain(CardValueReadings.Of("1208925819614629174706176"), r => r.Kind == CardReadingKind.Decimal);
        Assert.Contains(CardValueReadings.Of("1208925819614629174706175"), r => r.Kind == CardReadingKind.Decimal);
    }

    [Theory]
    [InlineData(CardReadingKind.Hex, "hex")]
    [InlineData(CardReadingKind.HexReversed, "hex-reversed")]
    [InlineData(CardReadingKind.Decimal, "decimal")]
    [InlineData(CardReadingKind.DecimalReversed, "decimal-reversed")]
    public void Tokens_AreStable(CardReadingKind kind, string token)
    {
        Assert.Equal(token, CardValueReadings.TokenOf(kind));
    }
}
