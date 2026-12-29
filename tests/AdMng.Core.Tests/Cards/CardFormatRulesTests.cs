using AdMng.Core.Cards;
using AdMng.Core.Schema;

namespace AdMng.Core.Tests.Cards;

/// <summary>Which output formats a card attribute takes (design note docs/dev/phase3-card-lookup.md T4; text kinds, unit 1).</summary>
public class CardFormatRulesTests
{
    private static readonly CardUid Card = new(Convert.FromHexString("04A1B2C3"));

    private static AttributeDefinition Definition(AttributeSyntax syntax, long? upper = null) =>
        new() { LdapName = "admngTestCsn", Syntax = syntax, RangeLower = 1, RangeUpper = upper };

    public static TheoryData<CardOutputFormat> EveryOutput =>
    [
        .. Enum.GetValues<CardOutputEncoding>().SelectMany(encoding => Enum.GetValues<CardByteOrder>().Select(order =>
            new CardOutputFormat { Encoding = encoding, ByteOrder = order, Separator = CardHexSeparator.Colon })),
    ];

    [Theory]
    [MemberData(nameof(EveryOutput))]
    public void AText_Attribute_TakesEveryFormat(CardOutputFormat output)
    {
        Assert.True(CardFormatRules.Allows(CardAttributeKind.Text, output));
        Assert.Same(output, CardFormatRules.Fit(CardAttributeKind.Text, output));
    }

    [Theory]
    [MemberData(nameof(EveryOutput))]
    public void ADigits_Attribute_TakesDecimalOnly_AndFitsAnyOtherFormatToDecimalInTheSameByteOrder(CardOutputFormat output)
    {
        var isDecimal = output.Encoding == CardOutputEncoding.Decimal;

        Assert.Equal(isDecimal, CardFormatRules.Allows(CardAttributeKind.Digits, output));
        var fit = CardFormatRules.Fit(CardAttributeKind.Digits, output);
        Assert.NotNull(fit);
        Assert.Equal(CardOutputEncoding.Decimal, fit.Encoding);
        Assert.Equal(output.ByteOrder, fit.ByteOrder);
        Assert.Equal(output.Padding, fit.Padding);
        if (isDecimal)
        {
            Assert.Same(output, fit);
        }
    }

    [Theory]
    [MemberData(nameof(EveryOutput))]
    public void AnUnsupported_Attribute_TakesNoFormat(CardOutputFormat output)
    {
        Assert.False(CardFormatRules.Allows(CardAttributeKind.Unsupported, output));
        Assert.Null(CardFormatRules.Fit(CardAttributeKind.Unsupported, output));
    }

    [Theory]
    [InlineData(AttributeSyntax.PrintableString)]
    [InlineData(AttributeSyntax.IA5String)]
    [InlineData(AttributeSyntax.UnicodeString)]
    [InlineData(AttributeSyntax.CaseExactString)]
    public void AHexCardWithSeparators_FitsATextAttribute(AttributeSyntax syntax)
    {
        var output = new CardOutputFormat { Encoding = CardOutputEncoding.HexLower, Separator = CardHexSeparator.Colon };

        var fit = CardFormatRules.Fits(Definition(syntax, upper: 64), Card, output);

        Assert.True(fit.IsFit);
        Assert.Equal(CardFormatProblem.None, fit.Problem);
    }

    [Fact]
    public void AValueLongerThanTheAttributeTakes_DoesNotFit_AndSaysWhy()
    {
        var output = new CardOutputFormat { Separator = CardHexSeparator.Colon };

        var fit = CardFormatRules.Fits(Definition(AttributeSyntax.UnicodeString, upper: 8), Card, output);

        Assert.False(fit.IsFit);
        Assert.Equal(CardFormatProblem.InvalidValue, fit.Problem);
        Assert.Equal((ValueRuleError.TooLong, 11, 8L), (fit.Rule.Error, fit.Rule.Length, fit.Rule.Limit));
    }

    [Fact]
    public void HexIntoADigitsAttribute_IsNotAllowed_DecimalFits()
    {
        var digits = Definition(AttributeSyntax.NumericString, upper: 16);

        Assert.Equal(CardFormatProblem.KindNotAllowed, CardFormatRules.Fits(digits, Card, CardOutputFormat.Default).Problem);
        Assert.True(CardFormatRules.Fits(digits, Card, new CardOutputFormat { Encoding = CardOutputEncoding.Decimal, ByteOrder = CardByteOrder.Reversed }).IsFit);
    }

    [Fact]
    public void ANumberLongerThanTheFixedWidth_IsNotFormatted()
    {
        var output = new CardOutputFormat { Encoding = CardOutputEncoding.Decimal, Padding = CardDecimalPadding.Fixed, FixedWidth = 6 };

        Assert.Equal(CardFormatProblem.NotFormatted, CardFormatRules.Fits(Definition(AttributeSyntax.UnicodeString), Card, output).Problem);
    }

    [Fact]
    public void AnUnsupportedAttribute_TakesNoCard()
    {
        Assert.Equal(CardFormatProblem.KindNotAllowed, CardFormatRules.Fits(Definition(AttributeSyntax.Integer), Card, CardOutputFormat.Default).Problem);
    }

    [Fact]
    public void AsSent_IsCheckedOnTheSentText()
    {
        var asSent = new CardOutputFormat { Encoding = CardOutputEncoding.AsSent };
        var printable = Definition(AttributeSyntax.PrintableString, upper: 64);

        Assert.True(CardFormatRules.Fits(printable, null, "ID 04A1B2C3", asSent).IsFit);
        var underscore = CardFormatRules.Fits(printable, null, "ID_04A1B2C3", asSent);
        Assert.Equal((CardFormatProblem.InvalidValue, ValueRuleError.InvalidCharacter, 2), (underscore.Problem, underscore.Rule.Error, underscore.Rule.CharacterIndex));
        Assert.Equal(CardFormatProblem.KindNotAllowed, CardFormatRules.Fits(Definition(AttributeSyntax.NumericString), null, "77705923", asSent).Problem);
        Assert.Equal(CardFormatProblem.NotFormatted, CardFormatRules.Fits(printable, null, "04A1B2C3", CardOutputFormat.Default).Problem);
    }
}
