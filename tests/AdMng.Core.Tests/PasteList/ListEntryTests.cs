using AdMng.Core.PasteList;

namespace AdMng.Core.Tests.PasteList;

public sealed class ListEntryTests
{
    [Theory]
    [InlineData("jan.kowalski", "jan.kowalski", ListShape.Text)]
    [InlineData("  Jan Kowalski  ", "Jan Kowalski", ListShape.Text)]
    [InlineData("Nowak, Anna", "Nowak, Anna", ListShape.Text)]
    [InlineData("\"Nowak, Anna\"", "Nowak, Anna", ListShape.Text)]
    [InlineData("„Łukasz Wiśniewski”", "Łukasz Wiśniewski", ListShape.Text)]
    [InlineData("'jan.kowalski'", "jan.kowalski", ListShape.Text)]
    [InlineData("O'Brien", "O'Brien", ListShape.Text)]
    [InlineData("jan.kowalski,", "jan.kowalski", ListShape.Text)]
    [InlineData("Jan.Kowalski@Contoso.test", "jan.kowalski@contoso.test", ListShape.Address)]
    [InlineData("mailto:jan.kowalski@contoso.test", "jan.kowalski@contoso.test", ListShape.Address)]
    [InlineData("SMTP:jan.kowalski@contoso.test", "jan.kowalski@contoso.test", ListShape.Address)]
    [InlineData("<jan.kowalski@contoso.test>", "jan.kowalski@contoso.test", ListShape.Address)]
    [InlineData("Jan Kowalski <jan.kowalski@contoso.test>", "jan.kowalski@contoso.test", ListShape.Address)]
    [InlineData("\"Kowalski, Jan\" <mailto:jan.kowalski@contoso.test>", "jan.kowalski@contoso.test", ListShape.Address)]
    [InlineData("Jan Kowalski (jan.kowalski@contoso.test)", "jan.kowalski@contoso.test", ListShape.Address)]
    [InlineData("Jan Kowalski (IT)", "Jan Kowalski (IT)", ListShape.Text)]
    [InlineData("CONTOSO\\jan.kowalski", "CONTOSO\\jan.kowalski", ListShape.DomainLogon)]
    [InlineData("a\\b\\c", "a\\b\\c", ListShape.Text)]
    [InlineData("jan.kowalski@", "jan.kowalski@", ListShape.Text)]
    [InlineData("a@b.test,c@d.test", "a@b.test,c@d.test", ListShape.Text)]
    [InlineData("x=y", "x=y", ListShape.Text)]
    [InlineData("CN=Nowak\\, Anna,OU=IT", "CN=Nowak\\, Anna,OU=IT", ListShape.Text)]
    [InlineData("CN=Jan Kowalski,OU=IT,DC=contoso,DC=test", "CN=Jan Kowalski,OU=IT,DC=contoso,DC=test", ListShape.DistinguishedName)]
    [InlineData("\"CN=Nowak\\, Anna,DC=contoso,DC=test\"", "CN=Nowak\\, Anna,DC=contoso,DC=test", ListShape.DistinguishedName)]
    public void The_value_and_shape_of_an_entry(string text, string value, ListShape shape)
    {
        var entry = ListEntry.Parse(text);

        Assert.NotNull(entry);
        Assert.Equal(value, entry.Value);
        Assert.Equal(shape, entry.Shape);
        Assert.Equal(1, entry.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\"\"")]
    [InlineData(";")]
    public void Nothing_left_is_no_entry(string text) => Assert.Null(ListEntry.Parse(text));

    [Fact]
    public void The_text_is_kept_as_typed()
    {
        var entry = ListEntry.Parse(" Jan Kowalski <jan.kowalski@contoso.test> ");

        Assert.Equal("Jan Kowalski <jan.kowalski@contoso.test>", entry!.Text);
    }

    [Fact]
    public void A_list_in_one_bracket_line_is_not_cut_to_its_last_member()
    {
        var entry = ListEntry.Parse("Jan <jan.kowalski@contoso.test>, Anna <anna.nowak@contoso.test>");

        Assert.Equal(ListShape.Text, entry!.Shape);
    }

    [Fact]
    public void A_value_longer_than_the_limit_is_too_long()
    {
        Assert.False(ListEntry.Parse(new string('a', ListEntry.MaxLength))!.IsTooLong);
        Assert.True(ListEntry.Parse(new string('a', ListEntry.MaxLength + 1))!.IsTooLong);
    }

    [Fact]
    public void ToString_names_no_value()
    {
        var text = ListEntry.Parse("Jan Kowalski <jan.kowalski@contoso.test>")!.ToString();

        Assert.DoesNotContain("Kowalski", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("contoso", text, StringComparison.OrdinalIgnoreCase);
    }
}
