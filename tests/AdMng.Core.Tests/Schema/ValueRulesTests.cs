using System.Globalization;
using AdMng.Core.Formatting;
using AdMng.Core.Schema;

namespace AdMng.Core.Tests.Schema;

public class ValueRulesTests
{
    private static AttributeDefinition Def(AttributeSyntax syntax, long? lower = null, long? upper = null) =>
        new() { LdapName = "testAttribute", Syntax = syntax, RangeLower = lower, RangeUpper = upper };

    [Theory]
    [InlineData("04A1B2C3")]
    [InlineData("04:A1:B2:C3")]
    [InlineData("04 a1-b2.c3")]
    [InlineData("A'(+,-./:=?)")]
    public void PrintableString_AcceptsTheStrictSet(string value)
    {
        Assert.Equal(new ValueRuleResult(ValueRuleError.None, value.Length), ValueRules.Validate(Def(AttributeSyntax.PrintableString), value));
    }

    [Theory]
    [InlineData("04A1_B2C3", 4)]
    [InlineData("x*", 1)]
    [InlineData("Łódź", 0)]
    [InlineData("a@b", 1)]
    [InlineData("tab\there", 3)]
    public void PrintableString_RejectsASCIIOutsideTheStrictSet_AndNonASCII(string value, int index)
    {
        var result = ValueRules.Validate(Def(AttributeSyntax.PrintableString), value);

        Assert.Equal(ValueRuleError.InvalidCharacter, result.Error);
        Assert.Equal(index, result.CharacterIndex);
        Assert.False(result.IsValid);
    }

    [Fact]
    public void NumericString_TakesDigitsAndSpace()
    {
        Assert.True(ValueRules.Validate(Def(AttributeSyntax.NumericString), "3283 263748").IsValid);
        Assert.Equal(ValueRuleError.InvalidCharacter, ValueRules.Validate(Def(AttributeSyntax.NumericString), "04A1").Error);
    }

    [Fact]
    public void IA5String_TakesASCII()
    {
        Assert.True(ValueRules.Validate(Def(AttributeSyntax.IA5String), "a_b*c@d").IsValid);
        Assert.Equal(ValueRuleError.InvalidCharacter, ValueRules.Validate(Def(AttributeSyntax.IA5String), "ż").Error);
    }

    [Theory]
    [InlineData(AttributeSyntax.UnicodeString)]
    [InlineData(AttributeSyntax.CaseIgnoreString)]
    [InlineData(AttributeSyntax.CaseExactString)]
    public void DirectoryStrings_TakeAnythingButControlCharacters(AttributeSyntax syntax)
    {
        Assert.True(ValueRules.Validate(Def(syntax), "Zażółć gęślą jaźń 04:A1").IsValid);
        Assert.Equal(new ValueRuleResult(ValueRuleError.InvalidCharacter, 5, 0, 4), ValueRules.Validate(Def(syntax), "0102\n"));
    }

    [Fact]
    public void Length_IsCheckedAgainstTheRange()
    {
        // employeeID takes at most 16 characters: a 7-byte UID in decimal at full width has 17.
        var employeeId = Def(AttributeSyntax.UnicodeString, lower: 0, upper: 16);

        Assert.Equal(new ValueRuleResult(ValueRuleError.TooLong, 17, 16), ValueRules.Validate(employeeId, "01216537040731264"));
        Assert.True(ValueRules.Validate(employeeId, "1216537040731264").IsValid);
        Assert.Equal(new ValueRuleResult(ValueRuleError.TooShort, 3, 4), ValueRules.Validate(Def(AttributeSyntax.PrintableString, lower: 4), "04A"));
    }

    [Fact]
    public void AnEmptyValue_IsRejected()
    {
        Assert.Equal(ValueRuleError.Empty, ValueRules.Validate(Def(AttributeSyntax.UnicodeString), string.Empty).Error);
    }

    [Fact]
    public void TheAttributeEditor_UsesTheSameStrictSet()
    {
        var serial = Def(AttributeSyntax.PrintableString) with { LdapName = "serialNumber" };
        var formatter = new AttributeFormatter(new SchemaCatalog([serial], []));

        foreach (var c in Enumerable.Range(32, 95).Select(i => (char)i))
        {
            var accepted = formatter.TryParse("serialNumber", c.ToString(), CultureInfo.InvariantCulture, out _, out _);
            Assert.Equal(ValueRules.IsPrintableStringCharacter(c), accepted);
        }
    }
}
