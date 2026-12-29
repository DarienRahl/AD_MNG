using System.Globalization;
using System.Text;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Csv;
using AdMng.Core.Extraction;
using AdMng.Core.Ldap;
using AdMng.Presentation.Extraction;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Tests.AccountReview;
using AdMng.Presentation.Views;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Extraction;

public sealed class ExtractValuesViewModelTests
{
    private const string SalesMail =
        "bartlomiej.kozlowski@contoso.test; pawel.lewandowski@contoso.test; zaneta.szymanska@contoso.test";

    [Fact]
    public async Task ReadsAContainerAndShowsTheListPreview()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = await bench.ReadSalesMailAsync();

        Assert.True(window.HasResult);
        Assert.Equal(SalesMail, window.Preview);
        Assert.Equal("Objects: 3. Rows: 3. Without a value (skipped): 0. Repeated (skipped): 0.", window.CountsText);
        Assert.Equal(PageStatusKind.Done, window.Status.Current.Kind);
        Assert.True(window.CopyCommand.CanExecute(null));
        Assert.Null(window.FormatProblem);
        Assert.DoesNotContain("@", window.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task FormatChangesRebuildThePreviewWithoutReadingAgain()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = await bench.ReadSalesMailAsync();

        // An account created after the read does not appear: nothing is read again.
        bench.Harness.Builder.AddUser("Ewa", "Nowak", bench.Harness.Company.SalesOu, new Dictionary<string, object?> { [Attr.Mail] = "ewa.nowak@contoso.test" });
        window.FormatKind = ExtractionFormatKind.Lines;
        await window.Refreshing;

        Assert.Equal(
            string.Join(Environment.NewLine, "bartlomiej.kozlowski@contoso.test", "pawel.lewandowski@contoso.test", "zaneta.szymanska@contoso.test"),
            window.Preview);

        window.FormatKind = ExtractionFormatKind.Table;
        await window.Refreshing;
        Assert.StartsWith("E-Mail Address" + Environment.NewLine + "bartlomiej", window.Preview, StringComparison.Ordinal);
        Assert.False(window.IsOutdated);
    }

    [Fact]
    public async Task ListFormatsExplainWhatTheyCannotWrite()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = await bench.ReadSalesMailAsync();

        window.KeyColumn = ExtractionKeyColumn.DistinguishedName;
        await window.Refreshing;
        Assert.NotNull(window.FormatProblem);
        Assert.False(window.CopyCommand.CanExecute(null));
        Assert.False(window.SaveFileCommand.CanExecute(null));

        window.KeyColumn = ExtractionKeyColumn.None;
        window.FormatKind = ExtractionFormatKind.CustomList;
        await window.Refreshing;
        Assert.NotNull(window.FormatProblem);

        window.Separator = " | ";
        await window.Refreshing;
        Assert.Null(window.FormatProblem);
        Assert.Contains("@contoso.test | pawel", window.Preview, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ValuesWithTheSeparatorAreReported()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        bench.Harness.Session.SetValues(bench.Harness.Company.PawelLewandowski, Attr.Title, "Dyrektor; członek zarządu");
        using var window = bench.Open(ExtractValuesStart.ForContainer(bench.Harness.Company.SalesOu));
        window.AddColumnCommand.Execute(Attr.Title);

        await window.ReadCommand.ExecuteAsync(null);

        Assert.Equal("Values that contain the separator: 1. Check them before you paste.", window.SeparatorWarning);
    }

    [Fact]
    public async Task CopiesAllAndOnePartAtATime()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = await bench.ReadSalesMailAsync();
        window.BatchSize = 2;
        await window.Refreshing;

        Assert.Equal(2, window.PartCount);
        Assert.True(window.IsBatched);
        Assert.Equal("Copy part 1 of 2", window.CopyPartText);

        await window.CopyCommand.ExecuteAsync(null);
        Assert.Equal(SalesMail, bench.Harness.Clipboard.Text);

        await window.CopyPartCommand.ExecuteAsync(null);
        Assert.Equal("bartlomiej.kozlowski@contoso.test; pawel.lewandowski@contoso.test", bench.Harness.Clipboard.Text);
        Assert.Equal("Copy part 2 of 2", window.CopyPartText);

        await window.CopyPartCommand.ExecuteAsync(null);
        Assert.Equal("zaneta.szymanska@contoso.test", bench.Harness.Clipboard.Text);
        Assert.Equal(1, window.NextPart);

        var messages = bench.Harness.Notifications.Items.Select(i => i.Message).ToList();
        Assert.Equal(["Copied rows: 3.", "Copied part 1 of 2 (rows: 2).", "Copied part 2 of 2 (rows: 1)."], messages);
    }

    [Fact]
    public async Task ABusyClipboardRecordsNothingAndKeepsThePart()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = await bench.ReadSalesMailAsync();
        window.BatchSize = 1;
        await window.Refreshing;
        bench.Harness.Clipboard.IsBusy = true;

        await window.CopyPartCommand.ExecuteAsync(null);

        Assert.Equal(1, window.NextPart);
        Assert.Empty(bench.Harness.AuditLog.Entries);
    }

    [Fact]
    public async Task SavesAListAsTextWithByteOrderMark()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = await bench.ReadSalesMailAsync();
        var path = Path.Combine(Path.GetTempPath(), $"admng-extraction-{Guid.NewGuid():N}.txt");
        bench.Harness.Files.NextSavePath = path;
        try
        {
            await window.SaveFileCommand.ExecuteAsync(null);

            var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
            Assert.Equal(Encoding.UTF8.GetPreamble(), bytes[..3]);
            Assert.Equal(SalesMail + Environment.NewLine, Encoding.UTF8.GetString(bytes[3..]));
            Assert.Equal("Sprzedaż_20261013-1200.txt", bench.Harness.Files.LastDefaultFileName);
            Assert.Equal(PageStatusKind.Done, window.Status.Current.Kind);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task SavesACsvWithTheEncodingAndSeparatorOfTheSettings()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        await bench.Harness.Settings.UpdateAsync(s =>
        {
            s.CsvSeparator = CsvSeparatorChoice.Comma;
            s.CsvEncoding = CsvEncodingChoice.Utf8;
        }, TestContext.Current.CancellationToken);
        using var window = await bench.ReadSalesMailAsync();
        window.KeyColumn = ExtractionKeyColumn.SamAccountName;
        window.FormatKind = ExtractionFormatKind.Csv;
        await window.Refreshing;
        var path = Path.Combine(Path.GetTempPath(), $"admng-extraction-{Guid.NewGuid():N}.csv");
        bench.Harness.Files.NextSavePath = path;
        try
        {
            await window.SaveFileCommand.ExecuteAsync(null);

            var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
            var text = Encoding.UTF8.GetString(bytes);
            Assert.NotEqual(0xEF, bytes[0]);
            Assert.StartsWith("sAMAccountName,mail", text, StringComparison.Ordinal);
            Assert.Contains("pawel.lewandowski,pawel.lewandowski@contoso.test", text, StringComparison.Ordinal);
            Assert.EndsWith(".csv", bench.Harness.Files.LastDefaultFileName, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task ACancelledSaveDialogWritesAndRecordsNothing()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = await bench.ReadSalesMailAsync();
        bench.Harness.Files.NextSavePath = null;

        await window.SaveFileCommand.ExecuteAsync(null);

        Assert.Empty(bench.Harness.AuditLog.Entries);
    }

    [Fact]
    public async Task AFileThatCannotBeWrittenSaysSo()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = await bench.ReadSalesMailAsync();
        bench.Harness.Files.NextSavePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "nowhere.txt");

        await window.SaveFileCommand.ExecuteAsync(null);

        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.Empty(bench.Harness.AuditLog.Entries);
        Assert.True(window.SaveFileCommand.CanExecute(null));
    }

    [Fact]
    public async Task StoppingASaveDeletesThePartialFile()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        ExtractValuesViewModel? stopping = null;
        var saving = false;
        var codec = new StoppingCsvCodec(() =>
        {
            saving = stopping!.IsSaving;
            stopping.Status.CancelCommand.Execute(null);
        });
        using var window = bench.Open(ExtractValuesStart.ForContainer(bench.Harness.Company.SalesOu), codec);
        window.AddColumnCommand.Execute("mail");
        await window.ReadCommand.ExecuteAsync(null);
        window.FormatKind = ExtractionFormatKind.Csv;
        await window.Refreshing;
        var path = Path.Combine(Path.GetTempPath(), $"admng-extraction-{Guid.NewGuid():N}.csv");
        bench.Harness.Files.NextSavePath = path;
        stopping = window;
        codec.StopOnNextWrite = true;
        try
        {
            await window.SaveFileCommand.ExecuteAsync(null);

            Assert.True(saving);
            Assert.False(window.IsSaving);
            Assert.False(window.IsReading);
            Assert.False(File.Exists(path));
            Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
            Assert.Contains("was not written", window.Status.Current.Message, StringComparison.Ordinal);
            Assert.Empty(bench.Harness.AuditLog.Entries);
            Assert.True(window.ReadCommand.CanExecute(null));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task ColumnsChosenAfterTheReadDoNotRebuildTheOldTable()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = await bench.ReadSalesMailAsync();
        window.KeyColumn = ExtractionKeyColumn.SamAccountName;
        window.FormatKind = ExtractionFormatKind.Table;
        await window.Refreshing;
        var shown = window.Preview;

        // The key column goes when its attribute becomes a column; the old values stay shown.
        window.AddColumnCommand.Execute(Attr.SamAccountName);
        await window.Refreshing;

        Assert.Equal(ExtractionKeyColumn.None, window.KeyColumn);
        Assert.True(window.IsOutdated);
        Assert.Equal(shown, window.Preview);
    }

    [Fact]
    public async Task TheSessionLogGetsColumnsCountsAndFormatOnly()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = await bench.ReadSalesMailAsync();
        window.RecipeName = "Adresy sprzedaży";

        await window.CopyCommand.ExecuteAsync(null);

        var entry = Assert.Single(bench.Harness.AuditLog.Entries);
        Assert.Equal(ExtractValuesViewModel.SessionLogAction, entry.Action);

        // Not about one object: the domain, so that "Open" of the session log has something to open.
        Assert.Equal(bench.Harness.Session.Info.DefaultNamingContext, entry.DistinguishedName);
        Assert.Equal("mail", entry.Attribute);
        Assert.Null(entry.OldValue);
        Assert.Equal("Objects: 3, values: 3, format: List separated with “; ” (Outlook, Teams)", entry.NewValue);
        Assert.True(entry.Succeeded);
        Assert.DoesNotContain("@", entry.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("OU=", entry.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Adresy", entry.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangedChoicesBlockCopyingUntilReadAgain()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = await bench.ReadSalesMailAsync();

        window.Scope = Core.Directory.SearchScope.OneLevel;

        Assert.True(window.IsOutdated);
        Assert.False(window.CopyCommand.CanExecute(null));
        Assert.False(window.SaveFileCommand.CanExecute(null));
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.Equal(SalesMail, window.Preview);

        window.Scope = Core.Directory.SearchScope.Subtree;
        await window.Refreshing;

        Assert.False(window.IsOutdated);
        Assert.True(window.CopyCommand.CanExecute(null));
    }

    [Fact]
    public async Task ColumnsAndTypesAndConditionsMarkTheResultOutdated()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = await bench.ReadSalesMailAsync();

        window.EnabledOnly = false;
        Assert.True(window.IsOutdated);
        window.EnabledOnly = true;
        Assert.False(window.IsOutdated);

        window.IncludeContacts = true;
        Assert.True(window.IsOutdated);
        window.IncludeContacts = false;

        window.AddColumnCommand.Execute(Attr.Department);
        Assert.True(window.IsOutdated);
        window.RemoveColumnCommand.Execute(ExtractionWorkbench.Column(window, Attr.Department));
        Assert.False(window.IsOutdated);
    }

    [Fact]
    public async Task DisabledAccountsAndEnabledOnlyExcludeEachOther()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = bench.Open(ExtractValuesStart.ForContainer(bench.Harness.Company.AccountingOu));
        window.AddColumnCommand.Execute("mail");

        window.QuickFilters.Single(c => c.Kind == QuickFilterKind.Disabled).IsActive = true;
        Assert.False(window.EnabledOnly);
        await window.ReadCommand.ExecuteAsync(null);
        Assert.Equal("zbigniew.kazmierczak@contoso.test", window.Preview);

        window.EnabledOnly = true;
        Assert.DoesNotContain(window.QuickFilters, c => c.IsActive);
    }

    [Fact]
    public async Task GroupSourceIncludesNestedMembers()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = bench.Open(ExtractValuesStart.ForGroup(bench.Harness.Company.GroupAll));
        window.AddColumnCommand.Execute("mail");

        await window.ReadCommand.ExecuteAsync(null);

        // Eight members of the three groups, without the disabled account.
        Assert.StartsWith("Objects: 7. Rows: 7.", window.CountsText, StringComparison.Ordinal);
        Assert.Equal("Members from other domains of the forest are not listed.", window.SourceNote);
    }

    [Fact]
    public async Task SelectionSourceLeavesNothingPickedOutAndCountsWhatWasNotIncluded()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        var company = bench.Harness.Company;
        using var window = bench.Open(ExtractValuesStart.ForSelection(
            [company.ZanetaSzymanska, company.PawelLewandowski, company.ZbigniewKazmierczak]));
        window.AddColumnCommand.Execute("mail");

        // The operator picked the objects: the disabled account is read too.
        Assert.False(window.EnabledOnly);
        Assert.True(window.IncludeGroups);
        await window.ReadCommand.ExecuteAsync(null);
        Assert.Equal(
            "zaneta.szymanska@contoso.test; pawel.lewandowski@contoso.test; zbigniew.kazmierczak@contoso.test", window.Preview);
        Assert.DoesNotContain("Not included", window.CountsText, StringComparison.Ordinal);

        // The selection keeps its order; what a condition leaves out is counted, and the message says so.
        window.EnabledOnly = true;
        await window.ReadCommand.ExecuteAsync(null);
        Assert.Equal("zaneta.szymanska@contoso.test; pawel.lewandowski@contoso.test", window.Preview);
        Assert.EndsWith(
            "Not included (disabled or not matching the conditions, of another type, gone or outside the domain): 1.",
            window.CountsText,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASavedViewOfDisabledAccountsTurnsEnabledOnlyOff()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        var nc = bench.Harness.Session.Info.DefaultNamingContext;
        var accounting = SavedView.ToPortableDn(bench.Harness.Company.AccountingOu, nc);
        var disabled = new SavedView { Id = "off", Name = "Wyłączone", BaseDn = accounting, QuickFilters = [QuickFilterKind.Disabled] };
        var all = new SavedView { Id = "all", Name = "Wszyscy", BaseDn = accounting };
        await bench.Harness.Views.SaveViewAsync(disabled);
        await bench.Harness.Views.SaveViewAsync(all);
        using var window = bench.Open(ExtractValuesStart.ForSavedView("off"));
        window.AddColumnCommand.Execute("mail");

        Assert.False(window.EnabledOnly);
        await window.ReadCommand.ExecuteAsync(null);
        Assert.Equal("zbigniew.kazmierczak@contoso.test", window.Preview);

        // With another source the condition is back.
        window.SelectedViewId = "all";
        Assert.True(window.EnabledOnly);
        window.SelectedViewId = "off";
        window.SourceKind = ExtractionSourceKind.Container;
        Assert.True(window.EnabledOnly);

        // A choice the operator made in between stays.
        window.SourceKind = ExtractionSourceKind.SavedView;
        window.EnabledOnly = true;
        window.EnabledOnly = false;
        window.SourceKind = ExtractionSourceKind.Container;
        Assert.False(window.EnabledOnly);
    }

    [Fact]
    public async Task EnabledOnlyFollowsAViewChangedElsewhereAndARecipeOfADisabledView()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        var view = new SavedView { Id = "v", Name = "Widok" };
        await bench.Harness.Views.SaveViewAsync(view);
        using var window = bench.Open(ExtractValuesStart.ForSavedView("v"));
        Assert.True(window.EnabledOnly);

        await bench.Harness.Views.SaveViewAsync(view with { QuickFilters = [QuickFilterKind.Disabled] });
        Assert.False(window.EnabledOnly);

        // A recipe saved before the view listed disabled accounts would read nothing.
        await bench.Library.SaveAsync(new ExtractionRecipe
        {
            Id = "r",
            Name = "Widok",
            Source = new ExtractionRecipeSource { Kind = ExtractionSourceKind.SavedView, ViewId = "v" },
            EnabledOnly = true,
            Columns = [ExtractionColumn.Of("mail")],
        });
        window.ApplyRecipeCommand.Execute("r");
        Assert.False(window.EnabledOnly);

        // The recipe of a container keeps what it says.
        await bench.Library.SaveAsync(new ExtractionRecipe
        {
            Id = "c",
            Name = "Kontener",
            Source = new ExtractionRecipeSource { Dn = "OU=Firma,{domain}" },
            EnabledOnly = false,
            Columns = [ExtractionColumn.Of("mail")],
        });
        window.ApplyRecipeCommand.Execute("c");
        Assert.False(window.EnabledOnly);
    }

    [Fact]
    public async Task TheDisabledChipKeepsEnabledOnlyOffWithAnotherSource()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        await bench.Harness.Views.SaveViewAsync(new SavedView { Id = "off", Name = "Wyłączone", QuickFilters = [QuickFilterKind.Disabled] });
        using var window = bench.Open(ExtractValuesStart.ForSavedView("off"));
        window.QuickFilters.Single(c => c.Kind == QuickFilterKind.Disabled).IsActive = true;

        window.SourceKind = ExtractionSourceKind.Container;

        Assert.False(window.EnabledOnly);
        Assert.True(window.QuickFilters.Single(c => c.Kind == QuickFilterKind.Disabled).IsActive);
    }

    [Fact]
    public async Task AnEmptyReadSaysWhenOnlyEnabledAccountsWereRead()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        var nc = bench.Harness.Session.Info.DefaultNamingContext;
        await bench.Harness.Views.SaveViewAsync(new SavedView
        {
            Id = "off",
            Name = "Wyłączone (filtr)",
            BaseDn = SavedView.ToPortableDn(bench.Harness.Company.AccountingOu, nc),
            Filter = LdapFilter.BitAnd(Attr.UserAccountControl, (int)UserAccountControl.AccountDisable),
        });
        using var window = bench.Open(ExtractValuesStart.ForSavedView("off"));
        window.AddColumnCommand.Execute("mail");

        await window.ReadCommand.ExecuteAsync(null);
        Assert.Contains("Only enabled accounts were read", window.Preview, StringComparison.Ordinal);

        window.EnabledOnly = false;
        await window.ReadCommand.ExecuteAsync(null);
        Assert.Equal("zbigniew.kazmierczak@contoso.test", window.Preview);

        // Groups and contacts have no account state: the hint would be wrong for them.
        window.SourceKind = ExtractionSourceKind.Container;
        window.EnabledOnly = true;
        window.IncludeUsers = false;
        window.IncludeContacts = true;
        window.Scope = Core.Directory.SearchScope.OneLevel;
        window.ContainerDn = bench.Harness.Company.ItOu;
        await window.ReadCommand.ExecuteAsync(null);
        Assert.Equal("No object has a value to extract.", window.Preview);
    }

    [Fact]
    public async Task SecretAndBinaryAttributesAreNotOffered()
    {
        var bench = await ExtractionWorkbench.CreateAsync(cardsSchema: true);
        using var window = bench.Open();

        Assert.DoesNotContain(window.AvailableAttributes, a => a.Value is "unicodePwd" or FakeSchema.CsnSecret);
        Assert.Contains(window.AvailableAttributes, a => a.Value == "mail");

        window.AddColumnCommand.Execute("unicodePwd");
        window.AddColumnCommand.Execute(FakeSchema.CsnSecret);
        window.AddColumnCommand.Execute("nieistniejący");

        Assert.Empty(window.Columns);
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
    }

    [Fact]
    public async Task AttributesAreListedByLdapName_SoThatAWholeNameIsFoundFirst()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = bench.Open();

        var options = window.AvailableAttributes;

        Assert.Equal(options.Select(o => o.Value).Order(StringComparer.OrdinalIgnoreCase), options.Select(o => o.Value));
        Assert.All(options, o => Assert.StartsWith(o.Value, o.Text, StringComparison.Ordinal));
        Assert.Contains(options, o => o.Value == "mail" && o.Text.Contains("E-Mail", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ALanguageSwitch_SaysTheChosenValuesAgain_ForTheComboBoxesWithNewItems()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = await bench.ReadSalesMailAsync();
        window.FormatKind = ExtractionFormatKind.Table;
        window.KeyColumn = ExtractionKeyColumn.SamAccountName;
        await window.Refreshing;
        var raised = new List<string?>();
        window.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        bench.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));
        await window.Refreshing;

        Assert.Contains(nameof(ExtractValuesViewModel.SourceKind), raised);
        Assert.Contains(nameof(ExtractValuesViewModel.Scope), raised);
        Assert.Contains(nameof(ExtractValuesViewModel.FormatKind), raised);
        Assert.Contains(nameof(ExtractValuesViewModel.KeyColumn), raised);
        Assert.Contains(nameof(ExtractValuesViewModel.CsvDelimiter), raised);
        Assert.Equal(ExtractionFormatKind.Table, window.FormatKind);
        Assert.Equal(ExtractionKeyColumn.SamAccountName, window.KeyColumn);
        Assert.False(window.IsOutdated);
    }

    [Fact]
    public async Task SuggestedColumnsFollowTheTypesAndTheKeyIsNotRepeatedAsAColumn()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = bench.Open();

        Assert.Contains(window.SuggestedColumns, s => s.Value.Kind == ExtractionColumnKind.DomainLogon);
        var mail = window.SuggestedColumns.Single(s => s.Value.Attribute == "mail");
        window.AddSuggestedColumnCommand.Execute(mail);
        window.AddSuggestedColumnCommand.Execute(mail);
        Assert.Single(window.Columns);

        window.KeyColumn = ExtractionKeyColumn.SamAccountName;
        window.AddColumnCommand.Execute(Attr.SamAccountName);
        Assert.Equal(ExtractionKeyColumn.None, window.KeyColumn);
        Assert.DoesNotContain(window.KeyColumns, o => o.Value == ExtractionKeyColumn.SamAccountName);

        window.AddColumnCommand.Execute("distinguishedName");
        Assert.DoesNotContain(window.KeyColumns, o => o.Value == ExtractionKeyColumn.DistinguishedName);
        Assert.Equal(ExtractionColumnKind.DistinguishedName, window.Columns[^1].Kind);
    }

    [Fact]
    public async Task ColumnsMove()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = bench.Open();
        window.AddColumnCommand.Execute("mail");
        window.AddColumnCommand.Execute(Attr.Department);

        window.MoveColumnUpCommand.Execute(window.Columns[1]);
        Assert.Equal([Attr.Department, "mail"], window.Columns.Select(c => c.Attribute));
        window.MoveColumnUpCommand.Execute(window.Columns[0]);
        window.MoveColumnDownCommand.Execute(window.Columns[0]);
        Assert.Equal(["mail", Attr.Department], window.Columns.Select(c => c.Attribute));
    }

    [Fact]
    public async Task OneRowPerValueRebuildsWithoutReading()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        bench.Harness.Session.SetValues(
            bench.Harness.Company.PawelLewandowski, "proxyAddresses", "SMTP:pawel.lewandowski@contoso.test", "smtp:p.lewandowski@contoso.test");
        using var window = bench.Open(ExtractValuesStart.ForContainer(bench.Harness.Company.SalesOu));
        window.AddColumnCommand.Execute("proxyAddresses");
        await window.ReadCommand.ExecuteAsync(null);
        Assert.StartsWith("Objects: 3. Rows: 1. Without a value (skipped): 2.", window.CountsText, StringComparison.Ordinal);

        var column = Assert.Single(window.Columns);
        Assert.True(column.CanBeEachValue);
        column.OneRowPerValue = true;
        await window.Refreshing;

        Assert.StartsWith("Objects: 3. Rows: 2.", window.CountsText, StringComparison.Ordinal);
        Assert.False(window.IsOutdated);
    }

    [Fact]
    public async Task StopKeepsNothing()
    {
        var bench = await ExtractionWorkbench.CreateOnDomainControllerAsync();
        var held = await HoldTheSecondObjectAsync(bench);
        using var window = bench.Open(ExtractValuesStart.ForContainer(bench.Harness.Company.SalesOu));
        window.AddColumnCommand.Execute("mail");

        var read = window.ReadCommand.ExecuteAsync(null);
        await held.Held.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        window.Status.CancelCommand.Execute(null);
        await read;

        Assert.False(window.HasResult);
        Assert.Empty(window.Preview);
        Assert.False(window.CopyCommand.CanExecute(null));
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.True(window.ReadCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheSessionEndingDropsTheResultAndStopsReading()
    {
        var bench = await ExtractionWorkbench.CreateOnDomainControllerAsync();
        using var window = await bench.ReadSalesMailAsync();

        await bench.Harness.ReconnectAsync(NewSession(bench));

        Assert.True(window.IsSessionEnded);
        Assert.False(window.HasResult);
        Assert.Empty(window.Preview);
        Assert.False(window.ReadCommand.CanExecute(null));
        Assert.False(window.CopyCommand.CanExecute(null));
        Assert.False(window.PickContainerCommand.CanExecute(null));
        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
    }

    [Fact]
    public async Task ASessionEndingDuringAReadLeavesNoResult()
    {
        var bench = await ExtractionWorkbench.CreateOnDomainControllerAsync();
        var held = await HoldTheSecondObjectAsync(bench);
        using var window = bench.Open(ExtractValuesStart.ForContainer(bench.Harness.Company.SalesOu));
        window.AddColumnCommand.Execute("mail");
        var read = window.ReadCommand.ExecuteAsync(null);
        await held.Held.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await bench.Harness.ReconnectAsync(NewSession(bench));
        await read;

        Assert.False(window.HasResult);
        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
    }

    [Fact]
    public async Task ARefusedReadKeepsTheEarlierResult()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = await bench.ReadSalesMailAsync();
        window.IncludeUsers = false;

        await window.ReadCommand.ExecuteAsync(null);

        Assert.Equal("Choose at least one object type.", window.Status.Current.Message);
        Assert.True(window.HasResult);
    }

    [Fact]
    public async Task PickersSetTheSource()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = bench.Open();
        bench.Harness.Dialogs.PickedContainers.Enqueue(bench.Harness.Company.ItOu);
        bench.Harness.Dialogs.PickedObjects.Enqueue([bench.Harness.Company.GroupIt]);

        await window.PickContainerCommand.ExecuteAsync(null);
        await window.PickGroupCommand.ExecuteAsync(null);

        Assert.Equal(bench.Harness.Company.ItOu, window.ContainerDn);
        Assert.Equal("contoso.test/Firma/Pracownicy/IT", window.ContainerText);
        Assert.Equal("GG_IT", window.GroupText);
    }

    [Fact]
    public async Task MessagesAboutChoicesAndRecipesDoNotStopARead()
    {
        var bench = await ExtractionWorkbench.CreateOnDomainControllerAsync();
        var held = await HoldTheSecondObjectAsync(bench);
        using var window = bench.Open(ExtractValuesStart.ForContainer(bench.Harness.Company.SalesOu));
        window.AddColumnCommand.Execute("mail");
        var read = window.ReadCommand.ExecuteAsync(null);
        await held.Held.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        var working = window.Status.Current;

        window.AddColumnCommand.Execute("mail");
        window.AddColumnCommand.Execute("nieistniejący");
        window.RecipeName = "Adresy";
        await window.SaveRecipeCommand.ExecuteAsync(null);
        window.RecipeName = string.Empty;
        await window.SaveRecipeCommand.ExecuteAsync(null);
        await bench.Library.SaveAsync(new ExtractionRecipe
        {
            Id = "gone",
            Name = "Bez widoku",
            Source = new ExtractionRecipeSource { Kind = ExtractionSourceKind.SavedView, ViewId = "nie ma" },
            Columns = [ExtractionColumn.Of("mail")],
        });
        window.ApplyRecipeCommand.Execute("gone");

        Assert.False(read.IsCompleted);
        Assert.Same(working, window.Status.Current);
        Assert.Equal(PageStatusKind.Working, window.Status.Current.Kind);
        Assert.Equal(
            [
                (NotificationSeverity.Warning, "The column E-Mail Address is already on the list."),
                (NotificationSeverity.Warning, "The attribute nieistniejący cannot be extracted: it is confidential, binary or unknown in this domain."),
                (NotificationSeverity.Success, "Recipe saved: Adresy."),
                (NotificationSeverity.Warning, "Type a name for the recipe."),
                (NotificationSeverity.Warning, "The saved view no longer exists, so nothing is read. Choose another source."),
            ],
            bench.Harness.Notifications.Items);

        held.Release.TrySetResult();
        await read;

        // The read ended with its result; the recipe applied meanwhile makes it outdated, which the line now says.
        Assert.True(window.HasResult);
        Assert.True(window.IsOutdated);
        Assert.Equal("The choices changed. Read again to copy or save.", window.Status.Current.Message);
    }

    [Fact]
    public async Task SavingARecipeWhileAFileIsWrittenKeepsTheFile()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var codec = new BlockingCsvCodec();
        using var window = bench.Open(ExtractValuesStart.ForContainer(bench.Harness.Company.SalesOu), codec);
        window.AddColumnCommand.Execute("mail");
        await window.ReadCommand.ExecuteAsync(null);
        window.FormatKind = ExtractionFormatKind.Csv;
        await window.Refreshing;
        var path = Path.Combine(Path.GetTempPath(), $"admng-extraction-{Guid.NewGuid():N}.csv");
        bench.Harness.Files.NextSavePath = path;
        codec.BlockNextWrite = true;
        try
        {
            var save = window.SaveFileCommand.ExecuteAsync(null);
            Assert.True(codec.Writing.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
            window.RecipeName = "Adresy";
            await window.SaveRecipeCommand.ExecuteAsync(null);
            window.AddColumnCommand.Execute("mail");

            Assert.Equal(PageStatusKind.Working, window.Status.Current.Kind);
            codec.Release.Set();
            await save;

            Assert.True(File.Exists(path));
            Assert.Single(bench.Harness.AuditLog.Entries);
            Assert.Equal(PageStatusKind.Done, window.Status.Current.Kind);
            Assert.Equal(2, bench.Harness.Notifications.Items.Count);
        }
        finally
        {
            codec.Release.Set();
            File.Delete(path);
        }
    }

    /// <summary>The program's CSV writer, which waits after the first row of one file until it is released.</summary>
    private sealed class BlockingCsvCodec : ICsvCodec, IDisposable
    {
        private readonly CsvCodec _inner = new();

        public bool BlockNextWrite { get; set; }

        public ManualResetEventSlim Writing { get; } = new(false);

        public ManualResetEventSlim Release { get; } = new(false);

        public CsvTable Read(TextReader reader, char? delimiter = null) => _inner.Read(reader, delimiter);

        public void Write(TextWriter writer, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows, char delimiter = ';', bool protectFormulas = true)
        {
            if (!BlockNextWrite)
            {
                _inner.Write(writer, headers, rows, delimiter, protectFormulas);
                return;
            }

            BlockNextWrite = false;
            _inner.Write(writer, headers, rows.Select((row, i) =>
            {
                if (i == 1)
                {
                    Writing.Set();
                    Release.Wait(TimeSpan.FromSeconds(10));
                }

                return row;
            }), delimiter, protectFormulas);
        }

        public void Dispose()
        {
            Writing.Dispose();
            Release.Dispose();
        }
    }

    /// <summary>The program's CSV writer, which presses Stop after the first row of one file.</summary>
    private sealed class StoppingCsvCodec(Action stop) : ICsvCodec
    {
        private readonly CsvCodec _inner = new();

        public bool StopOnNextWrite { get; set; }

        public CsvTable Read(TextReader reader, char? delimiter = null) => _inner.Read(reader, delimiter);

        public void Write(TextWriter writer, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows, char delimiter = ';', bool protectFormulas = true)
        {
            if (!StopOnNextWrite)
            {
                _inner.Write(writer, headers, rows, delimiter, protectFormulas);
                return;
            }

            StopOnNextWrite = false;
            _inner.Write(writer, headers, rows.Select((row, i) =>
            {
                if (i == 0)
                {
                    stop();
                }

                return row;
            }), delimiter, protectFormulas);
        }
    }

    private static FakeDomainControllerSession NewSession(ExtractionWorkbench bench) => new(bench.Harness.Session, "dc02.contoso.test");

    /// <summary>Reconnects to a session whose user search waits after the first object until it is cancelled.</summary>
    private static async Task<HookedSession> HoldTheSecondObjectAsync(ExtractionWorkbench bench)
    {
        var held = new HookedSession(NewSession(bench)) { HoldAfter = 1 };
        await bench.Harness.ReconnectAsync(held);
        return held;
    }

    [Fact]
    public async Task SpeaksPolishAndFollowsTheLanguage()
    {
        var bench = await ExtractionWorkbench.CreateAsync(CultureInfo.GetCultureInfo("pl-PL"));
        using var window = await bench.ReadSalesMailAsync();

        Assert.Equal("Wyciągnij wartości", window.WindowTitle);
        Assert.StartsWith("Obiekty: 3. Wiersze: 3.", window.CountsText, StringComparison.Ordinal);

        bench.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));
        await window.Refreshing;

        Assert.Equal("Extract values", window.WindowTitle);
        Assert.StartsWith("Objects: 3. Rows: 3.", window.CountsText, StringComparison.Ordinal);
        Assert.Equal("E-Mail Address", Assert.Single(window.Columns).Header);
    }
}
