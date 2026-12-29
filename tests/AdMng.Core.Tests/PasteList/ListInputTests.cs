using AdMng.Core.Batch.Creation;
using AdMng.Core.PasteList;
using AdMng.Testing.BulkCreate;

namespace AdMng.Core.Tests.PasteList;

public sealed class ListInputTests
{
    private static string[] Values(ListEntries entries) => [.. entries.Entries.Select(e => e.Value)];

    private static ListEntries Read(string text, int? column = null) => ListInput.FromClipboard(text).Read(column);

    [Fact]
    public void Lines_and_semicolons_split_a_list_and_commas_do_not()
    {
        var input = ListInput.FromClipboard("jan.kowalski; anna.nowak\r\n\r\nNowak, Anna;  łucja.żak ;\r\n");

        Assert.False(input.IsTable);
        Assert.Equal(["jan.kowalski", "anna.nowak", "Nowak, Anna", "łucja.żak"], Values(input.Read()));
    }

    [Fact]
    public void An_escaped_semicolon_does_not_split()
    {
        var entries = Read("CN=a\\;b,DC=contoso,DC=test;jan.kowalski\r\nCN=c\\\\;anna.nowak");

        Assert.Equal(["CN=a\\;b,DC=contoso,DC=test", "jan.kowalski", "CN=c\\\\", "anna.nowak"], Values(entries));
    }

    [Fact]
    public void Tabs_of_one_line_give_a_list_of_every_cell()
    {
        var input = ListInput.FromClipboard("jan.kowalski\tanna.nowak\tpawel.lewandowski");

        Assert.False(input.IsTable);
        Assert.Equal(3, input.Read().Entries.Count);
    }

    [Fact]
    public void Names_with_addresses_of_a_mail_field_give_the_addresses()
    {
        var entries = Read("Jan Kowalski <jan.kowalski@contoso.test>; Łucja Żak <lucja.zak@contoso.test>");

        Assert.Equal(["jan.kowalski@contoso.test", "lucja.zak@contoso.test"], Values(entries));
    }

    [Fact]
    public void Repeats_are_one_entry_with_a_count()
    {
        var entries = Read("jan.kowalski\nJAN.KOWALSKI\njan.kowalski@contoso.test\nJan Kowalski <jan.kowalski@contoso.test>\n"
            + "CN=Jan Kowalski,DC=contoso,DC=test\ncn=jan kowalski, dc=contoso, dc=test");

        Assert.Equal([2, 2, 2], entries.Entries.Select(e => e.Count));
        Assert.Equal("jan.kowalski", entries.Entries[0].Value);
    }

    [Theory]
    [InlineData("Login")]
    [InlineData("E-mail")]
    [InlineData("UPN")]
    [InlineData("Nr pracownika")]
    [InlineData("Imię i nazwisko")]
    [InlineData("distinguishedName")]
    public void A_header_word_that_starts_a_list_is_left_out(string header)
    {
        var entries = Read($"{header}\njan.kowalski\nanna.nowak");

        Assert.True(entries.HeaderWordDropped);
        Assert.Equal(["jan.kowalski", "anna.nowak"], Values(entries));
    }

    [Fact]
    public void A_single_header_word_and_a_word_in_the_middle_are_entries()
    {
        Assert.False(Read("login").HeaderWordDropped);
        Assert.Equal(["jan.kowalski", "login"], Values(Read("jan.kowalski\nlogin")));
    }

    [Fact]
    public void A_list_that_starts_with_a_password_header_is_not_read()
    {
        var entries = Read("Hasło początkowe\nWiosna2026!\nLato2026!");

        Assert.Empty(entries.Entries);
        Assert.Equal(1, entries.PasswordColumns);
    }

    [Fact]
    public void A_table_offers_the_identifier_column()
    {
        var input = ListInput.FromClipboard("Imię i nazwisko\tDział\tLogin\r\nJan Kowalski\tIT\tjan.kowalski\r\nAnna Nowak\tHR\tanna.nowak");

        Assert.True(input.IsTable);
        Assert.True(input.HasHeader);
        Assert.Equal(2, input.DefaultColumn);
        Assert.Equal(["jan.kowalski", "anna.nowak"], Values(input.Read(input.DefaultColumn)));
    }

    [Fact]
    public void Without_an_identifier_header_the_column_with_the_most_addresses_then_a_name_column()
    {
        var addresses = ListInput.FromClipboard("Osoba\tPoczta prywatna\r\nJan Kowalski\tjan.kowalski@contoso.test\r\nAnna Nowak\tanna.nowak@contoso.test");
        var names = ListInput.FromClipboard("Dział\tPracownik\r\nIT\tJan Kowalski\r\nHR\tAnna Nowak");
        var plain = ListInput.FromClipboard("IT\tJan Kowalski\r\nHR\tAnna Nowak");

        Assert.Equal(1, addresses.DefaultColumn);
        Assert.Equal(1, names.DefaultColumn);
        Assert.Equal(0, plain.DefaultColumn);
        Assert.False(plain.HasHeader);
    }

    [Fact]
    public void Every_cell_of_a_table_leaves_the_header_out()
    {
        var input = ListInput.FromClipboard("Login\tUPN\r\njan.kowalski\tjan.kowalski@contoso.test\r\nanna.nowak\t\r\njan.kowalski\t");

        var entries = input.Read(column: null);

        Assert.Equal(["jan.kowalski", "jan.kowalski@contoso.test", "anna.nowak"], Values(entries));
        Assert.Equal(2, entries.Entries[0].Count);
    }

    [Fact]
    public void The_header_switch_makes_the_first_line_data_and_back()
    {
        var input = ListInput.FromClipboard("Login\tDział\r\njan.kowalski\tIT");

        Assert.True(input.HasHeader);
        var off = input.With(HeaderMode.NoHeader);
        Assert.False(off.HasHeader);
        Assert.Equal(["Login", "jan.kowalski"], Values(off.Read(0)));
        Assert.Equal(["jan.kowalski"], Values(off.With(HeaderMode.FirstRowIsHeader).Read(0)));
    }

    [Fact]
    public void A_password_column_is_never_read()
    {
        var input = ListInput.FromClipboard("Hasło\tLogin\r\nWiosna2026!\tjan.kowalski\r\nLato2026!\tanna.nowak");

        Assert.True(input.IsPasswordColumn(0));
        Assert.Equal(1, input.DefaultColumn);
        Assert.Equal(["jan.kowalski", "anna.nowak"], Values(input.Read(column: null)));
        Assert.Equal(1, input.Read(column: null).PasswordColumns);
        Assert.Empty(input.Read(0).Entries);
        Assert.Equal(1, input.Read(0).PasswordColumns);

        var off = input.With(HeaderMode.NoHeader);
        Assert.True(off.IsPasswordColumn(0));
        Assert.DoesNotContain("Wiosna2026!", Values(off.Read(column: null)));
    }

    /// <summary>A header row that header detection rejects: one known header among four.</summary>
    private const string UndetectedHeader =
        "Lp\tUżytkownik\tHasło startowe\tUwagi dodatkowe\r\n1\tjkowalski\tZima@2026\tx\r\n2\tanowak\tLato@2026\ty";

    public static TheoryData<bool, string> UndetectedHeaders => new()
    {
        { false, UndetectedHeader },
        { true, UndetectedHeader.Replace('\t', ';') },
        { false, "Konta do założenia\t\r\n\t\r\n" + UndetectedHeader },
    };

    [Theory]
    [MemberData(nameof(UndetectedHeaders))]
    public void A_password_column_needs_no_detected_header(bool csv, string text)
    {
        var input = csv ? ListInput.FromCsv(text) : ListInput.FromClipboard(text);

        Assert.True(input.IsTable);
        Assert.False(input.HasHeader);
        foreach (var choice in new[] { input, input.With(HeaderMode.FirstRowIsHeader), input.With(HeaderMode.FirstRowIsHeader).With(HeaderMode.NoHeader) })
        {
            Assert.True(choice.IsPasswordColumn(2));
            Assert.Equal(0, choice.DefaultColumn);
            Assert.Empty(choice.Read(2).Entries);
            Assert.Equal(1, choice.Read(2).PasswordColumns);
            var every = choice.Read(column: null);
            Assert.Equal(1, every.PasswordColumns);
            Assert.Contains("jkowalski", Values(every));
            Assert.DoesNotContain(Values(every), v => v.Contains("zima", StringComparison.OrdinalIgnoreCase)
                || v.Contains("lato", StringComparison.OrdinalIgnoreCase) || v.StartsWith("Hasło", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Without_any_header_passwords_with_an_at_sign_are_not_the_default_column()
    {
        var input = ListInput.FromClipboard("jkowalski\tZima@2026\r\nanowak\tLato@2026.1");

        Assert.False(input.HasHeader);
        Assert.Equal(0, input.DefaultColumn);
    }

    [Theory]
    [InlineData("Name\tType")]
    [InlineData("Login\tDział")]
    public void Password_words_under_an_identifier_or_name_header_are_values(string header)
    {
        var input = ListInput.FromClipboard(header
            + "\r\nAllowed RODC Password Replication Group\tGroup\r\npassword.admin@contoso.test\tUser\r\njhaslam\tUser");

        Assert.False(input.IsPasswordColumn(0));
        Assert.True(input.HasHeader);
        Assert.Equal(3, input.Read(0).Entries.Count);
        Assert.False(input.With(HeaderMode.NoHeader).IsPasswordColumn(0));
    }

    [Fact]
    public void An_address_or_a_dn_with_password_words_is_no_header()
    {
        var input = ListInput.FromClipboard(
            "password.admin@contoso.test\tIT\r\nCN=Password Admins,DC=contoso,DC=test\tHR", header: HeaderMode.NoHeader);

        Assert.False(input.IsPasswordColumn(0));
        Assert.Equal(2, input.Read(0).Entries.Count);
    }

    [Fact]
    public void A_one_cell_title_does_not_name_a_column()
    {
        var input = ListInput.FromClipboard("Login\t\r\nHasło startowe\tOsoba\r\nZima2026!\tjkowalski");

        Assert.True(input.IsPasswordColumn(0));
        Assert.DoesNotContain("Zima2026!", Values(input.Read(column: null)));
    }

    [Theory]
    [InlineData("Hasło startowe")]
    [InlineData("User password")]
    [InlineData("Hasło do poczty")]
    [InlineData("Hasło do Windows")]
    [InlineData("Initial password:")]
    [InlineData("PIN")]
    public void A_list_under_any_password_header_is_not_read(string header)
    {
        var entries = Read($"{header}\nZima2026!\nLato2026!");

        Assert.Empty(entries.Entries);
        Assert.Equal(1, entries.PasswordColumns);
    }

    [Fact]
    public void A_list_under_a_header_word_may_hold_names_with_password_words()
    {
        var entries = Read("Name\nAllowed RODC Password Replication Group\nDenied RODC Password Replication Group");

        Assert.Equal(2, entries.Entries.Count);
        Assert.Equal(0, entries.PasswordColumns);
    }

    [Fact]
    public void Error_values_of_a_list_are_counted()
    {
        var entries = Read("#N/D!\njan.kowalski\n#N/A\nanna.nowak\n#N/A");

        Assert.Equal(["jan.kowalski", "anna.nowak"], Values(entries));
        Assert.Equal(3, entries.ErrorCells);
    }

    [Fact]
    public void Error_values_of_a_table_are_counted_for_the_cells_read()
    {
        var input = ListInput.FromClipboard("Login\tDział\tHasło\r\njan.kowalski\t#N/A\t#N/A\r\n#N/A\r\nanna.nowak\tHR\tx");

        foreach (var choice in new[] { input, input.With(HeaderMode.NoHeader), input.With(HeaderMode.NoHeader).With(HeaderMode.Auto) })
        {
            // The line that held only an error is no row, but it is counted whatever column is read.
            Assert.Equal(1, choice.Read(0).ErrorCells);
            Assert.Equal(2, choice.Read(1).ErrorCells);
            Assert.Equal(2, choice.Read(column: null).ErrorCells);
        }
    }

    [Fact]
    public void Hidden_rows_other_sheets_and_error_cells_of_a_workbook_are_counted()
    {
        var bytes = ExcelSamples.MinimalXlsx(
            [["Login"], ["jan.kowalski"], ["ukryty.wiersz"], ["#N/A"], ["anna.nowak"]], hiddenRows: [3], otherSheet: true);

        var entries = ListInput.FromXlsx(bytes).Read();

        Assert.Equal(["jan.kowalski", "anna.nowak"], Values(entries));
        Assert.Equal((1, 1, 1), (entries.HiddenRows, entries.OtherSheets, entries.ErrorCells));
    }

    [Fact]
    public void A_column_outside_the_table_is_refused()
    {
        var input = ListInput.FromClipboard("a\tb\r\nc\td");

        Assert.Throws<ArgumentOutOfRangeException>(() => input.Read(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => input.Read(-1));
    }

    [Fact]
    public void A_csv_file_gives_the_columns_of_its_delimiter()
    {
        var input = ListInput.FromCsv("\uFEFFlogin;dział\r\njan.kowalski;IT\r\nanna.nowak;HR\r\n");

        Assert.True(input.IsTable);
        Assert.Equal(["jan.kowalski", "anna.nowak"], Values(input.Read(0)));
    }

    [Fact]
    public void A_csv_file_of_unquoted_dns_is_read_line_by_line()
    {
        var input = ListInput.FromCsv("CN=Jan Kowalski,OU=IT,DC=contoso,DC=test\r\nCN=Anna Nowak,OU=HR,DC=contoso,DC=test\r\n");

        Assert.False(input.IsTable);
        Assert.Equal(["CN=Jan Kowalski,OU=IT,DC=contoso,DC=test", "CN=Anna Nowak,OU=HR,DC=contoso,DC=test"], Values(input.Read()));
    }

    [Fact]
    public void A_csv_of_dns_under_a_header_or_in_quotes_keeps_the_dns_whole()
    {
        var header = ListInput.FromCsv("distinguishedName\r\nCN=Jan Kowalski,OU=IT,DC=contoso,DC=test\r\n");
        var quoted = ListInput.FromCsv("\"CN=Jan Kowalski,OU=IT,DC=contoso,DC=test\",jan\r\n\"CN=Anna Nowak,OU=HR,DC=contoso,DC=test\",anna\r\n");

        Assert.Equal(["CN=Jan Kowalski,OU=IT,DC=contoso,DC=test"], Values(header.Read()));
        Assert.True(header.Read().HeaderWordDropped);
        Assert.True(quoted.IsTable);
        Assert.Equal(2, quoted.Read(0).Entries.Count);
    }

    [Fact]
    public void An_xlsx_file_gives_its_column()
    {
        var bytes = ExcelSamples.MinimalXlsx([["Imię", "E-mail"], ["Łucja", "lucja.zak@contoso.test"], ["Grzegorz", "grzegorz.bak@contoso.test"]]);

        var input = ListInput.FromXlsx(bytes);

        Assert.Equal(1, input.DefaultColumn);
        Assert.Equal(["lucja.zak@contoso.test", "grzegorz.bak@contoso.test"], Values(input.Read(input.DefaultColumn)));
    }

    [Fact]
    public void A_pasted_line_beyond_the_cell_limit_is_not_cut()
    {
        var names = Enumerable.Range(0, 4_000).Select(i => $"uzytkownik{i:D4}.testowy").ToList();
        var line = string.Join("; ", names);
        Assert.True(line.Length > TableTextReader.MaxCellLength);

        var entries = Read(line);

        Assert.Equal(names, Values(entries));
        Assert.Equal(0, entries.CutCells);
    }

    [Fact]
    public void The_end_of_a_cut_cell_is_not_searched()
    {
        var cell = string.Join(';', Enumerable.Range(0, 4_000).Select(i => $"uzytkownik{i:D4}.testowy"));
        var input = new ListInput(TableTextReader.ReadDelimited($"\"{cell}\"\n", ',', HeaderMode.NoHeader));

        var entries = input.Read();

        Assert.Equal(1, entries.CutCells);
        Assert.All(entries.Entries, e => Assert.EndsWith(".testowy", e.Value, StringComparison.Ordinal));
    }

    [Fact]
    public void Entries_beyond_the_limit_are_counted()
    {
        var text = string.Join(';', Enumerable.Range(0, ListInput.MaxEntries + 25).Select(i => $"u{i}"));

        var entries = Read(text);

        Assert.Equal(ListInput.MaxEntries, entries.Entries.Count);
        Assert.Equal(25, entries.DroppedEntries);
    }

    [Fact]
    public void Lines_beyond_the_readers_limit_are_counted()
    {
        var text = string.Join('\n', Enumerable.Range(0, TableTextReader.MaxRows + 7).Select(i => $"u{i}"));

        var entries = Read(text);

        Assert.Equal(7, entries.DroppedRows);
    }

    [Fact]
    public void ToString_names_no_value()
    {
        var input = ListInput.FromClipboard("Login\tE-mail\r\njan.kowalski\tjan.kowalski@contoso.test");
        var texts = new[] { input.ToString(), input.Read().ToString() };

        Assert.All(texts, t => Assert.DoesNotContain("kowalski", t, StringComparison.OrdinalIgnoreCase));
    }
}
