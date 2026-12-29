using System.Globalization;
using AdMng.Core.Extraction;

namespace AdMng.Core.Tests.Extraction;

public sealed class ExtractionTableBuilderTests
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    private static readonly ExtractionColumn[] Mail = [ExtractionColumn.Of("mail")];

    private static ExtractedObject Object(string login, params string[][] values) =>
        new($"CN={login},DC=contoso,DC=test", login, values);

    private static ExtractionTable Build(
        IEnumerable<ExtractedObject> objects,
        ExtractionColumn[] columns,
        ExtractionKeyColumn key = ExtractionKeyColumn.None,
        bool keepOrder = false) => ExtractionTableBuilder.Build([.. objects], columns, key, Polish, keepOrder);

    private static string[] FirstCells(ExtractionTable table) => [.. table.Rows.Select(r => r.Cells[0])];

    [Fact]
    public void Rows_are_sorted_with_the_regional_culture()
    {
        var table = Build([Object("a", ["Żaneta"]), Object("b", ["Zbigniew"]), Object("c", ["Łukasz"]), Object("d", ["adam"])], Mail);

        Assert.Equal(["adam", "Łukasz", "Zbigniew", "Żaneta"], FirstCells(table));
    }

    [Fact]
    public void A_selection_keeps_its_order()
    {
        var table = Build([Object("a", ["Żaneta"]), Object("b", ["Adam"])], Mail, keepOrder: true);

        Assert.Equal(["Żaneta", "Adam"], FirstCells(table));
    }

    [Fact]
    public void Empty_rows_are_skipped_and_counted_and_the_key_is_no_value()
    {
        var table = Build(
            [Object("a", ["a@contoso.test"]), Object("b", Array.Empty<string>()), Object("c", [" "])],
            Mail,
            ExtractionKeyColumn.SamAccountName);

        Assert.Equal(["a", "a@contoso.test"], Assert.Single(table.Rows).Cells);
        Assert.Equal(new ExtractionCounts(Objects: 3, Rows: 1, WithoutValue: 2, Repeated: 0), table.Counts);
    }

    [Fact]
    public void A_row_with_one_value_of_several_columns_stays()
    {
        var table = Build([Object("a", [], ["600 100 200"])], [ExtractionColumn.Of("mail"), ExtractionColumn.Of("mobile")]);

        Assert.Equal(["", "600 100 200"], Assert.Single(table.Rows).Cells);
    }

    [Fact]
    public void Repeated_rows_are_skipped_ignoring_case()
    {
        var table = Build([Object("a", ["IT"]), Object("b", ["it"]), Object("c", ["Łódź"]), Object("d", ["łódź"])], Mail);

        Assert.Equal(["IT", "Łódź"], FirstCells(table));
        Assert.Equal(2, table.Counts.Repeated);
    }

    [Fact]
    public void With_a_DN_key_nothing_is_repeated()
    {
        var table = Build([Object("a", ["IT"]), Object("b", ["IT"])], Mail, ExtractionKeyColumn.DistinguishedName);

        Assert.Equal(2, table.Rows.Count);
        Assert.Equal(0, table.Counts.Repeated);
        Assert.Equal(["distinguishedName", "mail"], table.LdapNames);
    }

    [Fact]
    public void Contacts_have_no_logon_key()
    {
        var table = Build([new ExtractedObject("CN=Ewa,DC=contoso,DC=test", null, [["ewa@contoso.test"]])], Mail, ExtractionKeyColumn.SamAccountName);

        Assert.Equal(["", "ewa@contoso.test"], Assert.Single(table.Rows).Cells);
        Assert.Equal(["sAMAccountName", "mail"], table.LdapNames);
    }

    [Fact]
    public void One_column_can_give_a_row_per_value_and_the_others_are_joined()
    {
        ExtractionColumn[] columns = [ExtractionColumn.Of("proxyAddresses", MultivalueMode.EachValue), ExtractionColumn.Of("description")];

        var table = Build([Object("a", ["smtp:b@contoso.test", "smtp:a@contoso.test"], ["x", "y"]), Object("b", [], ["z"])], columns, keepOrder: true);

        Assert.Equal(
            [["smtp:b@contoso.test", "x; y"], ["smtp:a@contoso.test", "x; y"], ["", "z"]],
            table.Rows.Select(r => r.Cells.ToArray()));
        Assert.Equal(new ExtractionCounts(2, 3, 0, 0), table.Counts);
    }

    [Fact]
    public void All_values_joined_in_one_cell()
    {
        var table = Build([Object("a", ["x", "y"])], Mail);

        Assert.Equal("x; y", Assert.Single(table.Rows).Cells[0]);
    }

    [Fact]
    public void Two_row_per_value_columns_would_be_a_cartesian_product()
    {
        ExtractionColumn[] columns = [ExtractionColumn.Of("mail", MultivalueMode.EachValue), ExtractionColumn.Of("mobile", MultivalueMode.EachValue)];

        Assert.Throws<ArgumentException>(() => Build([], columns));
    }

    [Fact]
    public void Objects_of_other_columns_are_refused()
    {
        Assert.Throws<ArgumentException>(() => Build([Object("a", ["x"], ["y"])], Mail));
        Assert.Throws<ArgumentException>(() => Build([], []));
    }

    [Fact]
    public void Rows_and_tables_print_counts_only()
    {
        var table = Build([Object("jan.kowalski", ["jan.kowalski@contoso.test"])], Mail);

        Assert.DoesNotContain("kowalski", table.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("kowalski", table.Rows[0].ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("kowalski", table.Counts.ToString(), StringComparison.OrdinalIgnoreCase);
    }
}
