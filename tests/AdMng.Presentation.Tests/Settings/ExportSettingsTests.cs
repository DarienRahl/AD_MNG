using System.Globalization;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.TestDoubles;
using static AdMng.Presentation.Tests.TestDoubles.TestDirectory;

namespace AdMng.Presentation.Tests.Settings;

/// <summary>
/// N8–N10 of the settings renewal (docs/dev/v5-settings.md): the CSV separator and encoding of every export and the separator
/// of copied e-mail addresses follow the settings; reading a CSV file keeps detecting.
/// </summary>
public class ExportSettingsTests
{
    [Theory]
    [InlineData(CsvSeparatorChoice.Automatic, "pl-PL", ';')]
    [InlineData(CsvSeparatorChoice.Automatic, "en-US", ',')]
    [InlineData(CsvSeparatorChoice.Semicolon, "en-US", ';')]
    [InlineData(CsvSeparatorChoice.Comma, "pl-PL", ',')]
    [InlineData(CsvSeparatorChoice.Tab, "pl-PL", '\t')]
    public void CsvDelimiter_IsTheChosenCharacter_OrTheRegionalListSeparator(CsvSeparatorChoice choice, string region, char expected)
    {
        var regional = new SystemRegionalSettings(CultureInfo.GetCultureInfo(region), 1250);

        Assert.Equal(expected, CsvFiles.Delimiter(regional, new AppSettings { CsvSeparator = choice }));
        Assert.Equal(expected, CsvFiles.Format(regional, new AppSettings { CsvSeparator = choice }).Delimiter);
    }

    [Theory]
    [InlineData(CsvEncodingChoice.Utf8Bom, true)]
    [InlineData(CsvEncodingChoice.Utf8, false)]
    public async Task CsvWrite_UsesTheChosenEncoding(CsvEncodingChoice choice, bool bom)
    {
        var regional = new SystemRegionalSettings(CultureInfo.GetCultureInfo("pl-PL"), 1250);
        var format = CsvFiles.Format(regional, new AppSettings { CsvEncoding = choice });
        Assert.Equal(bom, format.ByteOrderMark);
        var path = Path.Combine(Path.GetTempPath(), $"admng-csv-{Guid.NewGuid():N}.csv");
        try
        {
            await CsvFiles.WriteAsync(path, format.Encoding, writer => writer.Write("Łukasz;Żółć"), TestContext.Current.CancellationToken);

            var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
            Assert.Equal(bom, bytes is [0xEF, 0xBB, 0xBF, ..]);
            Assert.Equal("Łukasz;Żółć", CsvFiles.Decode(bytes, 1250));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task CsvExport_UsesTheChosenSeparator()
    {
        var harness = await TestHarness.ConnectedAsync();
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(It));
        shell.SelectedDocument!.QuickFilterText = "łukasz";
        var path = Path.Combine(Path.GetTempPath(), $"admng-export-{Guid.NewGuid():N}.csv");
        try
        {
            foreach (var (choice, header) in new[]
            {
                (CsvSeparatorChoice.Automatic, "Name,Type,Description"),
                (CsvSeparatorChoice.Semicolon, "Name;Type;Description"),
                (CsvSeparatorChoice.Tab, "Name\tType\tDescription"),
            })
            {
                await harness.Settings.UpdateAsync(s => s.CsvSeparator = choice, TestContext.Current.CancellationToken);
                harness.Files.NextSavePath = path;
                await shell.ExportListCommand.ExecuteAsync(null);

                var lines = await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken);
                Assert.Equal(header, lines[0]);
            }

            // The list export is one of the two writers that opened their own file: it follows the encoding too.
            Assert.Equal([0xEF, 0xBB, 0xBF], (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken))[..3]);
            await harness.Settings.UpdateAsync(s => s.CsvEncoding = CsvEncodingChoice.Utf8, TestContext.Current.CancellationToken);
            harness.Files.NextSavePath = path;
            await shell.ExportListCommand.ExecuteAsync(null);
            Assert.Equal((byte)'N', (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken))[0]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(MailSeparatorChoice.Semicolon, "; ")]
    [InlineData(MailSeparatorChoice.Comma, ", ")]
    [InlineData(MailSeparatorChoice.NewLine, "\n")]
    public async Task CopyAsMail_UsesTheChosenSeparator(MailSeparatorChoice choice, string separator)
    {
        separator = separator == "\n" ? Environment.NewLine : separator;
        var harness = await B2Harness.CreateAsync();
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.SalesOu));
        var list = shell.SelectedDocument!;
        await list.CurrentLoad;
        var rows = list.Items.ToList();
        Assert.True(rows.Count > 1);
        list.SelectedItem = rows[0];
        list.SelectedItems = rows;

        // Saved while the window is open (D20): the separator is read at each copy.
        await harness.Settings.UpdateAsync(s => s.MailSeparator = choice, TestContext.Current.CancellationToken);
        await shell.CopyAsCommand.ExecuteAsync(CopyFormat.Mail);

        var expected = rows.Select(r => harness.Value(r.Dn, Core.ActiveDirectory.Attr.Mail)).Where(m => !string.IsNullOrEmpty(m));
        Assert.Equal(string.Join(separator, expected), harness.Clipboard.Text);
        Assert.Equal(separator, ObjectCopyFormats.Separator(CopyFormat.Mail, choice));
        Assert.Equal(Environment.NewLine, ObjectCopyFormats.Separator(CopyFormat.Name, choice));
    }

    [Fact]
    public async Task MembersTab_CopiesTheAddresses_WithTheChosenSeparator()
    {
        var harness = await B2Harness.CreateAsync();
        var sheet = harness.Factory.CreatePropertySheet(harness.Company.GroupAccounting);
        await sheet.InitializeAsync();
        var members = Assert.IsType<PropertySheets.MembersPageViewModel>(sheet.Pages[1]);
        await B2Harness.WaitUntilAsync(() => members.Items.Count == 3 && !members.IsLoading);

        members.CopyAllMailCommand.Execute(null);
        Assert.Equal(
            "grazyna.dabrowska@contoso.test; malgorzata.wojcik@contoso.test; zbigniew.kazmierczak@contoso.test",
            harness.Clipboard.Text);

        // Saved while the sheet is open (D20): the next copy takes it.
        await harness.Settings.UpdateAsync(s => s.MailSeparator = MailSeparatorChoice.Comma, TestContext.Current.CancellationToken);
        members.CopyAllMailCommand.Execute(null);

        Assert.Equal(
            "grazyna.dabrowska@contoso.test, malgorzata.wojcik@contoso.test, zbigniew.kazmierczak@contoso.test",
            harness.Clipboard.Text);
    }

    [Fact]
    public void NoExportAsksForTheRegionalListSeparator_OutsideTheHelper()
    {
        // N8: every export takes its separator from CsvFiles.Delimiter / DialogServices.CsvExport, which knows the setting.
        var callers = PresentationSources()
            .Where(file => Path.GetFileName(file) != "CsvFiles.cs" && File.ReadAllText(file).Contains("CsvFiles.ListSeparator(", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ToList();

        Assert.Empty(callers);
    }

    [Fact]
    public void NoCsvFileIsOpenedOutsideCsvFiles()
    {
        // N9: the encoding is chosen in one place - the exports that opened their own StreamWriter moved onto CsvFiles.WriteAsync.
        var writers = PresentationSources()
            .Where(file => Path.GetFileName(file) != "CsvFiles.cs" && File.ReadAllText(file).Contains("new StreamWriter(", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ToList();

        Assert.Empty(writers);
    }

    private static string[] PresentationSources()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "AdMng.slnx")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        var files = Directory.GetFiles(Path.Combine(root.FullName, "src", "AdMng.Presentation"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToArray();
        Assert.True(files.Length > 100, "the sources of AdMng.Presentation were not found");
        return files;
    }
}
