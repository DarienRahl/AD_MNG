using AdMng.Core.Cards;
using AdMng.Core.Schema;

namespace AdMng.Core.Tests.Cards;

/// <summary>The kind of a card attribute decides the picker, the readings, the candidates and the output rules (T1).</summary>
public class CardAttributeKindTests
{
    private static AttributeDefinition Definition(AttributeSyntax syntax) => new() { LdapName = "uLLegPracCSN", Syntax = syntax };

    [Theory]
    [InlineData(AttributeSyntax.UnicodeString)]
    [InlineData(AttributeSyntax.CaseIgnoreString)]
    [InlineData(AttributeSyntax.CaseExactString)]
    [InlineData(AttributeSyntax.PrintableString)]
    [InlineData(AttributeSyntax.IA5String)]
    public void TheStringSyntaxes_AreText(AttributeSyntax syntax)
    {
        Assert.Equal(CardAttributeKind.Text, CardAttributeKinds.Of(Definition(syntax)));
    }

    [Fact]
    public void NumericString_IsDigits()
    {
        Assert.Equal(CardAttributeKind.Digits, CardAttributeKinds.Of(Definition(AttributeSyntax.NumericString)));
    }

    [Theory]
    [InlineData(AttributeSyntax.Integer)]
    [InlineData(AttributeSyntax.Enumeration)]
    [InlineData(AttributeSyntax.LargeInteger)]
    [InlineData(AttributeSyntax.OctetString)]
    [InlineData(AttributeSyntax.ReplicaLink)]
    [InlineData(AttributeSyntax.DistinguishedName)]
    [InlineData(AttributeSyntax.Boolean)]
    [InlineData(AttributeSyntax.GeneralizedTime)]
    [InlineData(AttributeSyntax.Sid)]
    [InlineData(AttributeSyntax.Unknown)]
    public void EveryOtherSyntax_IsUnsupported_UntilUnit5BuildsTheNumberAndBinaryKinds(AttributeSyntax syntax)
    {
        Assert.Equal(CardAttributeKind.Unsupported, CardAttributeKinds.Of(Definition(syntax)));
    }

    [Fact]
    public void EverySyntax_HasAKind()
    {
        foreach (var syntax in Enum.GetValues<AttributeSyntax>())
        {
            Assert.True(Enum.IsDefined(CardAttributeKinds.Of(Definition(syntax))));
        }
    }
}
