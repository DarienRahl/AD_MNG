using System.Globalization;
using AdMng.Core.Csv;
using AdMng.Core.Extraction;

namespace AdMng.Core.Tests.Extraction;

public sealed class ExtractionTextTests
{
    private static readonly string NewLine = Environment.NewLine;

    private readonly CsvCodec _csv = new();

    private static ExtractionTable Table(IEnumerable<string[]> rows, ExtractionKeyColumn key = ExtractionKeyColumn.None, params string[] attributes)
    {
        var columns = (attributes.Length == 0 ? ["mail"] : attributes).Select(a => ExtractionColumn.Of(a)).ToArray();
        var objects = rows.Select((cells, i) => new ExtractedObject(
            string.Create(CultureInfo.InvariantCulture, $"CN=Osoba{i},DC=contoso,DC=test"),
            string.Create(CultureInfo.InvariantCulture, $"osoba{i}"),
            [.. cells.Select(c => (IReadOnlyList<string>)[c])])).ToList();
        return ExtractionTableBuilder.Build(objects, columns, key, CultureInfo.InvariantCulture, keepOrder: true);
    }

    private static ExtractionTable List(params string[] values) => Table(values.Select(v => new[] { v }));

    private static ExtractionTable Numbered(int count) =>
        List([.. Enumerable.Range(1, count).Select(i => string.Create(CultureInfo.InvariantCulture, $"a{i}@contoso.test"))]);

    private static ExtractionFormat Format(ExtractionFormatKind kind, int batch = 0, string separator = "", bool headers = true, char delimiter = ';') =>
        new() { Kind = kind, BatchSize = batch, Separator = separator, Headers = headers, CsvDelimiter = delimiter };

    private string Copy(ExtractionTable table, ExtractionFormat format, int index = 0, IReadOnlyList<string>? headers = null) =>
        ExtractionText.Part(table, format, index, headers, _csv);

    private string File(ExtractionTable table, ExtractionFormat format, IReadOnlyList<string>? headers = null)
    {
        using var writer = new StringWriter();
        ExtractionText.Write(writer, table, format, headers, _csv, TestContext.Current.CancellationToken);
        return writer.ToString();
    }

    [Theory]
    [InlineData(ExtractionFormatKind.SemicolonList, "a@contoso.test; b@contoso.test")]
    [InlineData(ExtractionFormatKind.CommaList, "a@contoso.test, b@contoso.test")]
    [InlineData(ExtractionFormatKind.CustomList, "a@contoso.test | b@contoso.test")]
    public void Lists_are_joined_without_a_trailing_separator(ExtractionFormatKind kind, string expected)
    {
        var table = List("a@contoso.test", "b@contoso.test");

        Assert.Equal(expected, Copy(table, Format(kind, separator: " | ")));
        Assert.Equal(expected + NewLine, File(table, Format(kind, separator: " | ")));
    }

    [Fact]
    public void One_value_per_line()
    {
        var table = List("Łukasz", "Żaneta");

        Assert.Equal($"Łukasz{NewLine}Żaneta", Copy(table, Format(ExtractionFormatKind.Lines)));
    }

    [Fact]
    public void A_list_needs_one_column_and_no_key_and_an_own_separator_a_text()
    {
        var two = Table([["a", "b"]], ExtractionKeyColumn.None, "mail", "mobile");
        var keyed = Table([["a"]], ExtractionKeyColumn.SamAccountName);
        var list = List("a");

        foreach (var table in new[] { two, keyed })
        {
            Assert.False(ExtractionText.Supports(table, Format(ExtractionFormatKind.SemicolonList)));
            Assert.Throws<ArgumentException>(() => ExtractionText.PartCount(table, Format(ExtractionFormatKind.Lines)));
            Assert.True(ExtractionText.Supports(table, Format(ExtractionFormatKind.Table)));
            Assert.True(ExtractionText.Supports(table, Format(ExtractionFormatKind.Csv)));
        }

        Assert.False(ExtractionText.Supports(list, Format(ExtractionFormatKind.CustomList)));
        Assert.False(ExtractionText.Supports(list, Format(ExtractionFormatKind.Lines, batch: -1)));
        Assert.True(ExtractionText.Supports(list, Format(ExtractionFormatKind.CustomList, separator: "\t")));
    }

    [Fact]
    public void Batches_give_parts_and_a_file_with_an_empty_line_between_them()
    {
        var table = Numbered(5);
        var format = Format(ExtractionFormatKind.SemicolonList, batch: 2);

        Assert.Equal(3, ExtractionText.PartCount(table, format));
        Assert.Equal("a1@contoso.test; a2@contoso.test", Copy(table, format, 0));
        Assert.Equal("a5@contoso.test", Copy(table, format, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => Copy(table, format, 3));
        Assert.Equal(
            $"a1@contoso.test; a2@contoso.test{NewLine}{NewLine}a3@contoso.test; a4@contoso.test{NewLine}{NewLine}a5@contoso.test{NewLine}",
            File(table, format));
        Assert.Equal(
            $"a1@contoso.test{NewLine}a2@contoso.test{NewLine}{NewLine}a3@contoso.test{NewLine}",
            File(Numbered(3), Format(ExtractionFormatKind.Lines, batch: 2)));
        Assert.Equal(2, ExtractionText.PartCount(Numbered(4), format));
    }

    [Fact]
    public void Each_table_or_CSV_part_has_the_header_and_their_files_ignore_batches()
    {
        var table = Numbered(3);

        Assert.Equal($"Poczta{NewLine}a3@contoso.test", Copy(table, Format(ExtractionFormatKind.Table, batch: 2), 1, ["Poczta"]));
        Assert.Equal("mail\r\na3@contoso.test", Copy(table, Format(ExtractionFormatKind.Csv, batch: 2), 1));
        Assert.Equal(
            $"Poczta{NewLine}a1@contoso.test{NewLine}a2@contoso.test{NewLine}a3@contoso.test{NewLine}",
            File(table, Format(ExtractionFormatKind.Table, batch: 2), ["Poczta"]));
        Assert.Equal("mail\r\na1@contoso.test\r\na2@contoso.test\r\na3@contoso.test\r\n", File(table, Format(ExtractionFormatKind.Csv, batch: 2)));
    }

    [Fact]
    public void A_table_with_and_without_headers()
    {
        var table = Table([["Jan", "600 100 200"]], ExtractionKeyColumn.SamAccountName, "givenName", "mobile");

        Assert.Equal($"Login\tImię\tKomórka{NewLine}osoba0\tJan\t600 100 200", Copy(table, Format(ExtractionFormatKind.Table), headers: ["Login", "Imię", "Komórka"]));
        Assert.Equal("osoba0\tJan\t600 100 200", Copy(table, Format(ExtractionFormatKind.Table, headers: false)));
        Assert.Throws<ArgumentException>(() => Copy(table, Format(ExtractionFormatKind.Table), headers: ["Imię"]));
        Assert.Throws<ArgumentException>(() => File(table, Format(ExtractionFormatKind.Table)));
    }

    [Theory]
    [InlineData(';')]
    [InlineData(',')]
    public void CSV_uses_LDAP_names_and_reads_back(char delimiter)
    {
        var table = Table([["Zażółć; \"gęślą\", jaźń", "=1+1"]], ExtractionKeyColumn.DistinguishedName, "description", "title");

        var read = _csv.Read(new StringReader(File(table, Format(ExtractionFormatKind.Csv, delimiter: delimiter))), delimiter);

        Assert.Equal(["distinguishedName", "description", "title"], read.Headers);
        Assert.Equal(["CN=Osoba0,DC=contoso,DC=test", "Zażółć; \"gęślą\", jaźń", "'=1+1"], read.Rows[0]);
    }

    [Fact]
    public void Formulas_are_protected_and_phone_numbers_stay()
    {
        var table = List("=HYPERLINK(\"x\")", "@SUM(A1)", "+48 22 123 45 67", "-1+cmd");

        Assert.Equal(
            "'=HYPERLINK(\"x\"); '@SUM(A1); +48 22 123 45 67; '-1+cmd",
            Copy(table, Format(ExtractionFormatKind.SemicolonList)));

        // CSV is written like the list export: the apostrophe of a phone number is removed by the program's import.
        var csv = _csv.Read(new StringReader(File(table, Format(ExtractionFormatKind.Csv))), ';');
        Assert.Equal("'+48 22 123 45 67", csv.Rows[2][0]);
        Assert.Equal("+48 22 123 45 67", CsvCodec.RemoveFormulaProtection(csv.Rows[2][0]));
        Assert.Equal("'=HYPERLINK(\"x\")", csv.Rows[0][0]);
    }

    [Fact]
    public void Tabs_and_line_breaks_in_values_become_spaces()
    {
        var table = Table([["linia 1\r\nlinia 2", "a\tb"]], ExtractionKeyColumn.None, "info", "title");

        Assert.Equal("linia 1  linia 2\ta b", Copy(table, Format(ExtractionFormatKind.Table, headers: false)));
        Assert.Equal("info;title\r\nlinia 1  linia 2;a b\r\n", File(table, Format(ExtractionFormatKind.Csv)));
    }

    [Theory]
    [InlineData(ExtractionFormatKind.SemicolonList, "", 1)]
    [InlineData(ExtractionFormatKind.CommaList, "", 2)]
    [InlineData(ExtractionFormatKind.CustomList, " | ", 1)]
    [InlineData(ExtractionFormatKind.CustomList, " ", 3)]
    [InlineData(ExtractionFormatKind.Lines, "", 0)]
    [InlineData(ExtractionFormatKind.Table, "", 0)]
    [InlineData(ExtractionFormatKind.Csv, "", 0)]
    public void Values_that_contain_the_separator_are_counted(ExtractionFormatKind kind, string separator, int expected)
    {
        var table = List("Kowalski, Jan", "a|bc", "x;y z", "Nowak, Anna");

        Assert.Equal(expected, ExtractionText.CountValuesContainingSeparator(table, Format(kind, separator: separator)));
    }

    [Fact]
    public void The_preview_is_the_start_of_the_text_that_would_be_copied()
    {
        var table = Numbered(100);

        var preview = ExtractionText.Preview(table, Format(ExtractionFormatKind.Lines), null, _csv).Split(NewLine);

        Assert.Equal(20, preview.Length);
        Assert.Equal("a1@contoso.test", preview[0]);
        Assert.Equal("a19@contoso.test", preview[18]);
        Assert.Equal("…", preview[19]);
    }

    [Fact]
    public void The_preview_of_a_batched_list_is_its_first_part()
    {
        var preview = ExtractionText.Preview(Numbered(5), Format(ExtractionFormatKind.SemicolonList, batch: 2), null, _csv);

        Assert.Equal("a1@contoso.test; a2@contoso.test", preview);
    }

    [Fact]
    public void Long_lines_of_the_preview_are_cut()
    {
        var preview = ExtractionText.Preview(Numbered(1000), Format(ExtractionFormatKind.SemicolonList), null, _csv);

        Assert.Equal(ExtractionText.PreviewLineLength, preview.Length);
        Assert.StartsWith("a1@contoso.test; a2@contoso.test; ", preview, StringComparison.Ordinal);
        Assert.EndsWith("…", preview, StringComparison.Ordinal);

        // A surrogate pair is not split in half.
        var emoji = List("ab😀cd");
        Assert.Equal("ab…", ExtractionText.Preview(emoji, Format(ExtractionFormatKind.Lines), null, _csv, maxLineLength: 4));
    }

    [Fact]
    public void The_preview_of_a_table_and_of_CSV()
    {
        var table = Numbered(30);

        var tab = ExtractionText.Preview(table, Format(ExtractionFormatKind.Table), ["Poczta"], _csv, maxLines: 3).Split(NewLine);
        var csv = ExtractionText.Preview(table, Format(ExtractionFormatKind.Csv), null, _csv, maxLines: 3).Split(NewLine);
        var all = ExtractionText.Preview(Numbered(2), Format(ExtractionFormatKind.Csv), null, _csv, maxLines: 3).Split(NewLine);

        Assert.Equal(["Poczta", "a1@contoso.test", "…"], tab);
        Assert.Equal(["mail", "a1@contoso.test", "…"], csv);
        Assert.Equal(["mail", "a1@contoso.test", "a2@contoso.test"], all);
    }

    [Fact]
    public void An_empty_table_has_no_part_and_an_empty_preview()
    {
        var table = List();

        Assert.Equal(0, ExtractionText.PartCount(table, Format(ExtractionFormatKind.SemicolonList)));
        Assert.Equal(string.Empty, ExtractionText.Preview(table, Format(ExtractionFormatKind.Table), ["Poczta"], _csv));
        Assert.Equal(string.Empty, File(table, Format(ExtractionFormatKind.SemicolonList)));
        Assert.Equal("mail\r\n", File(table, Format(ExtractionFormatKind.Csv)));
    }

    [Theory]
    [InlineData(ExtractionFormatKind.SemicolonList)]
    [InlineData(ExtractionFormatKind.Table)]
    [InlineData(ExtractionFormatKind.Csv)]
    public void Writing_a_file_stops(ExtractionFormatKind kind)
    {
        using var writer = new StringWriter();

        Assert.ThrowsAny<OperationCanceledException>(() => ExtractionText.Write(
            writer, Numbered(3), Format(kind), ["Poczta"], _csv, new CancellationToken(canceled: true)));
    }
}
