using AdMng.Core.Cards;

namespace AdMng.Core.Tests.Cards;

public class CardUidFormatterTests
{
    private static readonly CardUid Nuid = new(Convert.FromHexString("04A1B2C3"));
    private static readonly CardUid Seven = new(Convert.FromHexString("04526F1A2B3C80"));

    /// <summary>The table of D8: setting -> (format, the 4-byte NUID, the 7-byte UID).</summary>
    private static readonly Dictionary<string, (CardOutputFormat Format, string Nuid, string Seven)> Table = new()
    {
        ["Hex upper, as read"] = (CardOutputFormat.Default, "04A1B2C3", "04526F1A2B3C80"),
        ["Hex lower"] = (new() { Encoding = CardOutputEncoding.HexLower }, "04a1b2c3", "04526f1a2b3c80"),
        ["Hex upper, separator :"] = (new() { Separator = CardHexSeparator.Colon }, "04:A1:B2:C3", "04:52:6F:1A:2B:3C:80"),
        ["Hex upper, reversed"] = (new() { ByteOrder = CardByteOrder.Reversed }, "C3B2A104", "803C2B1A6F5204"),
        ["Decimal, as read"] = (new() { Encoding = CardOutputEncoding.Decimal }, "77705923", "1216537040731264"),
        ["Decimal, as read, full width"] = (
            new() { Encoding = CardOutputEncoding.Decimal, Padding = CardDecimalPadding.FullWidth }, "0077705923", "01216537040731264"),
        ["Decimal, reversed"] = (
            new() { Encoding = CardOutputEncoding.Decimal, ByteOrder = CardByteOrder.Reversed }, "3283263748", "36094952843727364"),
    };

    public static TheoryData<string> DesignTable => [.. Table.Keys];

    [Theory]
    [MemberData(nameof(DesignTable))]
    public void TheTableOfTheDesignNote_IsReproducedExactly(string setting)
    {
        var (format, nuid, seven) = Table[setting];

        Assert.True(CardUidFormatter.TryFormat(Nuid, format, out var four));
        Assert.True(CardUidFormatter.TryFormat(Seven, format, out var sevenBytes));

        Assert.Equal(nuid, four);
        Assert.Equal(seven, sevenBytes);
    }

    [Theory]
    [InlineData(CardHexSeparator.Space, "04 A1 B2 C3")]
    [InlineData(CardHexSeparator.Dash, "04-A1-B2-C3")]
    [InlineData(CardHexSeparator.None, "04A1B2C3")]
    public void HexSeparators_GoBetweenTheBytes(CardHexSeparator separator, string expected)
    {
        Assert.True(CardUidFormatter.TryFormat(Nuid, new CardOutputFormat { Separator = separator }, out var value));
        Assert.Equal(expected, value);
    }

    [Fact]
    public void AFixedWidth_PadsWithZeros_AndALongerValueIsRejected_NeverCut()
    {
        var twelve = new CardOutputFormat { Encoding = CardOutputEncoding.Decimal, Padding = CardDecimalPadding.Fixed, FixedWidth = 12 };
        var eight = twelve with { FixedWidth = 8 };
        var seven = twelve with { FixedWidth = 7 };

        Assert.True(CardUidFormatter.TryFormat(Nuid, twelve, out var padded));
        Assert.Equal("000077705923", padded);
        Assert.True(CardUidFormatter.TryFormat(Nuid, eight, out var exact));
        Assert.Equal("77705923", exact);
        Assert.False(CardUidFormatter.TryFormat(Nuid, seven, out var cut));
        Assert.Null(cut);
    }

    [Fact]
    public void FullWidth_IsTheDigitsOfTheLargestValueOfTheLength()
    {
        Assert.Equal(10, CardUidFormatter.FullDecimalWidth(4));
        Assert.Equal(17, CardUidFormatter.FullDecimalWidth(7));
        Assert.Equal(25, CardUidFormatter.FullDecimalWidth(10));
        Assert.Equal(13, CardUidFormatter.FullDecimalWidth(5));
        Assert.Equal(3, CardUidFormatter.FullDecimalWidth(1));
        var ten = new CardUid(new byte[10]);
        Assert.True(CardUidFormatter.TryFormat(ten, new CardOutputFormat { Encoding = CardOutputEncoding.Decimal, Padding = CardDecimalPadding.FullWidth }, out var zeros));
        Assert.Equal(new string('0', 25), zeros);
    }

    [Fact]
    public void AsSent_WritesTheTextUnchanged_WithOrWithoutAUid()
    {
        var asSent = new CardOutputFormat { Encoding = CardOutputEncoding.AsSent };

        Assert.True(CardUidFormatter.TryFormat(null, "12345:678 x", asSent, out var text));
        Assert.Equal("12345:678 x", text);
        Assert.True(CardUidFormatter.TryFormat(Nuid, "04 a1 b2 c3", asSent, out var sent));
        Assert.Equal("04 a1 b2 c3", sent);
        Assert.False(CardUidFormatter.TryFormat(null, "x", CardOutputFormat.Default, out var none));
        Assert.Null(none);
        Assert.True(CardUidFormatter.TryFormat(Nuid, "ignored", CardOutputFormat.Default, out var hex));
        Assert.Equal("04A1B2C3", hex);
        Assert.Throws<ArgumentException>(() => CardUidFormatter.TryFormat(Nuid, asSent, out _));
    }
}
