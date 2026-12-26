using AdMng.Core.Csv;

namespace AdMng.Core.Tests.Csv;

public sealed class SpreadsheetTextTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("Łódź", "Łódź")]
    [InlineData("a\tb\r\nc", "a b  c")]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("-x", "'-x")]
    [InlineData("+48 22 123 45 67", "+48 22 123 45 67")]
    [InlineData("-1.5", "-1.5")]
    public void Cell_is_safe_in_a_spreadsheet(string? value, string expected) => Assert.Equal(expected, SpreadsheetText.Cell(value));
}
