using AdMng.Presentation.Tests.TestDoubles;
using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Extraction;
using AdMng.Core.PasteList;
using AdMng.Core.Schema;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PasteList;
using AdMng.Presentation.Services;
using AdMng.Testing;
using AdMng.Testing.BulkCreate;

namespace AdMng.Presentation.Tests.PasteList;

public sealed class PasteListViewModelTests
{
    private static CancellationToken Token => PasteListTestBed.Token;

    private static IEnumerable<string> Texts(PasteListViewModel window) => window.Rows.Select(r => r.EntryText);

    private static IEnumerable<PasteListRowState> States(PasteListViewModel window) => window.Rows.Select(r => r.State);

    [Fact]
    public async Task TypedText_GivesRowsNotChecked()
    {
        using var bed = await PasteListTestBed.CreateAsync();

        using var window = await bed.TypeAsync("jan.kowalski; nikt\nJan.Kowalski");

        Assert.Equal(["jan.kowalski", "nikt"], Texts(window));
        Assert.All(window.Rows, r => Assert.Equal(PasteListRowState.NotChecked, r.State));
        Assert.Equal("2 times", window.Rows[0].RepeatText);
        Assert.Contains("Repeated entries joined: 1.", window.Notes);
        Assert.False(window.IsTable);
        Assert.Equal("Entries: 2.", window.Totals);
        Assert.Equal("Entries: 2.", window.Status.Current.Message);
        Assert.True(window.FindCommand.CanExecute(null));
        Assert.False(window.AddToBasketCommand.CanExecute(null));
        Assert.Empty(bed.Session.Operations);
    }

    [Fact]
    public async Task NoEntriesOrNoTypes_NothingToFind()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        using var window = bed.CreatePaste();
        Assert.False(window.FindCommand.CanExecute(null));

        await PasteListTestBed.ChangeTextAsync(window, "jan.kowalski");
        window.IncludeUsers = window.IncludeComputers = window.IncludeGroups = window.IncludeContacts = false;

        Assert.False(window.FindCommand.CanExecute(null));
    }

    [Fact]
    public async Task Paste_ReadsATableWithItsColumns_AndTheChoicesReadItAgain()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        using var window = bed.CreatePaste();
        bed.Harness.Clipboard.Formatted = new ClipboardContent(
            null, null, null, "Imię i nazwisko\tNazwa logowania\tE-mail\nJan Kowalski\tjan.kowalski\tjan.kowalski@contoso.test\nŁukasz Wiśniewski\tlukasz.wisniewski\tlukasz.wisniewski@contoso.test");

        await window.PasteCommand.ExecuteAsync(null);

        Assert.True(window.IsTable);
        Assert.True(window.UseHeader);
        Assert.Equal(1, window.SelectedColumn);
        Assert.Equal(["Every cell", "Imię i nazwisko", "Nazwa logowania", "E-mail"], window.ColumnChoices.Select(c => c.Text));
        Assert.Equal(["jan.kowalski", "lukasz.wisniewski"], Texts(window));
        Assert.StartsWith("Imię i nazwisko\t", window.Text, StringComparison.Ordinal);

        window.SelectedColumn = 2;
        await window.PendingRead;
        Assert.Equal(["jan.kowalski@contoso.test", "lukasz.wisniewski@contoso.test"], Texts(window));

        window.UseHeader = false;
        await window.PendingRead;
        Assert.Equal(["E-mail", "jan.kowalski@contoso.test", "lukasz.wisniewski@contoso.test"], Texts(window));
        Assert.Equal(["Every cell", "Column A", "Column B", "Column C"], window.ColumnChoices.Select(c => c.Text));

        window.SelectedColumn = PasteListViewModel.EveryCell;
        await window.PendingRead;
        Assert.Equal(9, window.Rows.Count);
    }

    [Fact]
    public async Task APasswordColumn_IsNeverRead()
    {
        using var bed = await PasteListTestBed.CreateAsync();

        using var window = await bed.TypeAsync("login\thasło\njan.kowalski\tSekret-1!\nnikt\tSekret-2!");

        Assert.Equal(["Every cell", "login"], window.ColumnChoices.Select(c => c.Text));
        window.SelectedColumn = PasteListViewModel.EveryCell;
        await window.PendingRead;
        Assert.DoesNotContain(window.Rows, r => r.EntryText.StartsWith("Sekret", StringComparison.Ordinal));
        Assert.Contains("Columns that look like passwords, never read: 1.", window.Notes);

        await PasteListTestBed.FindAsync(window);

        Assert.All(bed.Session.Operations.Where(o => o.Search is not null), o => Assert.DoesNotContain("Sekret", o.Search!.Filter, StringComparison.Ordinal));
    }

    [Fact]
    public async Task APasswordColumn_UnderAHeaderThatIsNotDetected_NeverReachesASearch()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        using var window = await bed.TypeAsync(
            "Lp\tUżytkownik\tHasło startowe\tUwagi dodatkowe\n1\tjan.kowalski\tZima@2026\tx\n2\tnikt\tLato@2026\ty");

        Assert.False(window.UseHeader);
        Assert.Equal(0, window.SelectedColumn);
        Assert.Equal(["Every cell", "Column A", "Column B", "Column D"], window.ColumnChoices.Select(c => c.Text));
        window.SelectedColumn = PasteListViewModel.EveryCell;
        await window.PendingRead;

        foreach (var header in new[] { false, true, false })
        {
            window.UseHeader = header;
            await window.PendingRead;
            Assert.Contains("Columns that look like passwords, never read: 1.", window.Notes);
            await PasteListTestBed.FindAsync(window);
        }

        var filters = bed.Session.Operations.Where(o => o.Search is not null).Select(o => o.Search!.Filter).ToList();
        Assert.Contains(filters, f => f.Contains("jan.kowalski", StringComparison.Ordinal));
        Assert.DoesNotContain(filters, f => f.Contains("zima", StringComparison.OrdinalIgnoreCase)
            || f.Contains("lato", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task WhatAWorkbookLeavesOut_IsSaid_InBothLanguages()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        using var window = bed.CreatePaste();
        var path = Path.Combine(Path.GetTempPath(), $"admng-paste-{Guid.NewGuid():N}.xlsx");
        await File.WriteAllBytesAsync(
            path,
            ExcelSamples.MinimalXlsx([["Login"], ["jan.kowalski"], ["ukryty.wiersz"], ["#N/A"]], hiddenRows: [3], otherSheet: true),
            Token);
        try
        {
            bed.Harness.Files.NextOpenPath = path;

            await window.LoadFileCommand.ExecuteAsync(null);

            Assert.Equal(["jan.kowalski"], Texts(window));
            Assert.Contains("Cells with an Excel error value (e.g. #N/A), read as empty: 1.", window.Notes);
            Assert.Contains("Hidden rows of the sheet, not read: 1.", window.Notes);
            Assert.Contains("Other sheets that hold something, not read: 1.", window.Notes);

            bed.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));

            Assert.Contains("Komórki z wartością błędu Excela (np. #N/D!), odczytane jako puste: 1.", window.Notes);
            Assert.Contains("Ukryte wiersze arkusza, nieodczytane: 1.", window.Notes);
            Assert.Contains("Inne niepuste arkusze, nieodczytane: 1.", window.Notes);
        }
        finally
        {
            await TempFile.DeleteAsync(path);
        }
    }

    [Fact]
    public async Task WhileAFileIsRead_FindWaitsForIt()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        using var window = await bed.TypeAsync("nikt");
        var path = Path.Combine(Path.GetTempPath(), $"admng-paste-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(path, "jan.kowalski", Token);
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.BeforeFileRead = () =>
        {
            reached.TrySetResult();
            return release.Task;
        };
        var asked = 0;
        window.FindCommand.CanExecuteChanged += (_, _) => asked++;
        try
        {
            bed.Harness.Files.NextOpenPath = path;

            var load = window.LoadFileCommand.ExecuteAsync(null);
            await reached.Task.WaitAsync(Token);

            Assert.False(window.FindCommand.CanExecute(null));
            Assert.True(asked > 0);
            release.SetResult();
            await load;
            Assert.Equal(["jan.kowalski"], Texts(window));
            Assert.True(window.FindCommand.CanExecute(null));
        }
        finally
        {
            await TempFile.DeleteAsync(path);
        }
    }

    [Fact]
    public async Task ATextTypedWhileAFileIsRead_CanBeFoundAtOnce()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        using var window = bed.CreatePaste();
        var path = Path.Combine(Path.GetTempPath(), $"admng-paste-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(path, "nikt", Token);
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.BeforeFileRead = () =>
        {
            reached.TrySetResult();
            return release.Task;
        };
        try
        {
            bed.Harness.Files.NextOpenPath = path;
            var load = window.LoadFileCommand.ExecuteAsync(null);
            await reached.Task.WaitAsync(Token);

            await PasteListTestBed.ChangeTextAsync(window, "jan.kowalski");

            // The file will not replace this list any more: nothing to wait for.
            await PasteListTestBed.FindAsync(window);
            Assert.Equal(PasteListRowState.Found, window.Rows[0].State);
            release.SetResult();
            await load;
            Assert.Equal(["jan.kowalski"], Texts(window));
            Assert.Null(window.FileName);
        }
        finally
        {
            release.TrySetResult();
            await TempFile.DeleteAsync(path);
        }
    }

    [Fact]
    public async Task Paste_OfAnEmptyClipboard_SaysSoAndKeepsTheList()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        using var window = await bed.TypeAsync("nikt");

        await window.PasteCommand.ExecuteAsync(null);

        Assert.Equal(["nikt"], Texts(window));
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.Equal("The clipboard holds no text.", window.Status.Current.Message);
    }

    [Fact]
    public async Task LoadFile_ReadsACsvFile_AndTypingReplacesIt()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        using var window = bed.CreatePaste();
        var path = Path.Combine(Path.GetTempPath(), $"admng-paste-{Guid.NewGuid():N}.csv");
        await File.WriteAllTextAsync(path, "login;dział\njan.kowalski;IT\nnikt;IT\n", Token);
        try
        {
            bed.Harness.Files.NextOpenPath = path;

            await window.LoadFileCommand.ExecuteAsync(null);

            Assert.True(window.IsTable);
            Assert.Equal(["jan.kowalski", "nikt"], Texts(window));
            Assert.Equal(Path.GetFileName(path), window.FileName);
            Assert.StartsWith("Loaded from the file ", window.FileNote, StringComparison.Ordinal);
            Assert.Equal(string.Empty, window.Text);
            Assert.False(window.Status.IsWorking);

            await PasteListTestBed.ChangeTextAsync(window, "lukasz.wisniewski");
            Assert.Null(window.FileName);
            Assert.Equal(["lukasz.wisniewski"], Texts(window));
        }
        finally
        {
            await TempFile.DeleteAsync(path);
        }
    }

    [Theory]
    [InlineData(".xlsx", 4, "It is not a readable Excel workbook.")]
    [InlineData(".txt", 51L * 1024 * 1024, "It is larger than 50 MB.")]
    public async Task LoadFile_SaysWhyAFileWasNotRead(string extension, long length, string reason)
    {
        using var bed = await PasteListTestBed.CreateAsync();
        using var window = await bed.TypeAsync("nikt");
        var path = Path.Combine(Path.GetTempPath(), $"admng-paste-{Guid.NewGuid():N}{extension}");
        await using (var file = File.Create(path))
        {
            file.SetLength(length);
        }

        try
        {
            bed.Harness.Files.NextOpenPath = path;

            await window.LoadFileCommand.ExecuteAsync(null);

            Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
            Assert.Equal($"Could not read the list file: {reason}", window.Status.Current.Message);
            Assert.Equal(["nikt"], Texts(window));
        }
        finally
        {
            await TempFile.DeleteAsync(path);
        }
    }

    [Fact]
    public async Task Find_ShowsFoundAmbiguousNotFoundNotValidAndOtherDomain()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        var namesake = bed.AddNamesake();
        using var window = await bed.TypeAsync(
            "lukasz.wisniewski@contoso.test\nJan Kowalski\nnikt.takiego\nFABRIKAM\\jan\nCONTOSO\\zaneta.szymanska");

        await PasteListTestBed.FindAsync(window);

        Assert.Equal(
            [PasteListRowState.Found, PasteListRowState.Ambiguous, PasteListRowState.NotFound, PasteListRowState.OtherDomain, PasteListRowState.Found],
            States(window));
        Assert.Equal(bed.Lukasz, window.Rows[0].Match!.Item.DistinguishedName);
        Assert.Equal("Łukasz Wiśniewski", window.Rows[0].Match!.Name);
        Assert.Equal("contoso.test/Firma/Pracownicy/IT", window.Rows[0].Match!.Location);
        Assert.Equal("User", window.Rows[0].Match!.TypeText);
        Assert.StartsWith("Matched by: ", window.Rows[0].Match!.MatchedByText, StringComparison.Ordinal);
        var ambiguous = window.Rows[1];
        Assert.Equal([bed.Jan, namesake], ambiguous.Candidates.Select(c => c.Item.DistinguishedName).Order(StringComparer.Ordinal));
        Assert.All(ambiguous.Candidates, c => Assert.False(c.IsChecked));
        // The accessible names of the check boxes tell the namesakes apart.
        Assert.Equal(
            ["Jan Kowalski, User, jan.kowalski, contoso.test/Firma/Pracownicy/IT", "Jan Kowalski, User, jan.kowalski2, contoso.test/Firma/Poczta"],
            ambiguous.Candidates.Select(c => c.AccessibleName).Order(StringComparer.Ordinal));
        Assert.Equal(2, ambiguous.TotalCount);
        Assert.Equal(string.Empty, ambiguous.CandidatesNote);
        Assert.Equal("Several matches", ambiguous.StatusText);
        Assert.Equal("Entries: 5. Found: 2. Ambiguous: 1. Not found: 1. Of another domain: 1.", window.Totals);
        Assert.Equal(window.Totals, window.Status.Current.Message);
        Assert.False(window.IsFinding);
        Assert.True(window.CopyNotFoundCommand.CanExecute(null));
    }

    [Fact]
    public async Task Find_UsesTheChosenContent_AndDisabledAccountsAreMarked()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        using var window = await bed.TypeAsync("zbigniew.kazmierczak\njan.kowalski@contoso.test");
        window.Content = ListContent.LogonName;

        await PasteListTestBed.FindAsync(window);

        Assert.Equal([PasteListRowState.Found, PasteListRowState.NotFound], States(window));
        Assert.True(window.Rows[0].Match!.IsDisabled);
        Assert.Contains(", zbigniew.kazmierczak, Disabled, ", window.Rows[0].Match!.AccessibleName, StringComparison.Ordinal);

        // A change of an option drops the results.
        window.Content = ListContent.Automatic;
        Assert.All(window.Rows, r => Assert.Equal(PasteListRowState.NotChecked, r.State));
        Assert.All(window.Rows, r => Assert.Empty(r.Candidates));
        Assert.Equal("Entries: 2.", window.Totals);

        await PasteListTestBed.FindAsync(window);
        window.IncludeUsers = false;
        Assert.All(window.Rows, r => Assert.Equal(PasteListRowState.NotChecked, r.State));
        await PasteListTestBed.FindAsync(window);
        Assert.All(window.Rows, r => Assert.Equal(PasteListRowState.NotFound, r.State));
        Assert.Equal(ExtractionObjectTypes.Computers | ExtractionObjectTypes.Groups | ExtractionObjectTypes.Contacts, window.Types);
    }

    [Fact]
    public async Task AddToBasket_TakesFoundAndChecked_AndSaysWhatIsUndecided()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        bed.AddNamesake();
        using var window = await bed.TypeAsync("lukasz.wisniewski\nJan Kowalski\nnikt");
        await PasteListTestBed.FindAsync(window);
        Assert.Equal(0, window.BasketCount);

        window.AddToBasketCommand.Execute(null);

        Assert.Equal([bed.Lukasz], bed.Basket.Items.Select(i => i.DistinguishedName));
        Assert.Equal(1, window.BasketCount);
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.Equal("Added to the basket: 1. Ambiguous entries without a choice: 1.", window.Status.Current.Message);

        window.Rows[1].Candidates.Single(c => c.Item.DistinguishedName == bed.Jan).IsChecked = true;
        window.AddToBasketCommand.Execute(null);

        Assert.Equal([bed.Lukasz, bed.Jan], bed.Basket.Items.Select(i => i.DistinguishedName));
        Assert.Equal(PageStatusKind.Done, window.Status.Current.Kind);
        Assert.Equal("Added to the basket: 1. Already in the basket: 1.", window.Status.Current.Message);
    }

    [Fact]
    public async Task AddToBasket_NeedsAFoundOrCheckedObject()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        bed.AddNamesake();
        using var window = await bed.TypeAsync("Jan Kowalski\nnikt");
        await PasteListTestBed.FindAsync(window);
        Assert.False(window.AddToBasketCommand.CanExecute(null));
        var changed = 0;
        window.AddToBasketCommand.CanExecuteChanged += (_, _) => changed++;

        window.Rows[0].Candidates[0].IsChecked = true;

        Assert.True(window.AddToBasketCommand.CanExecute(null));
        Assert.Equal(1, changed);
    }

    [Fact]
    public async Task TheSameObjectTwice_IsSaidAndAddedOnce()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        using var window = await bed.TypeAsync("jan.kowalski\njan.kowalski@contoso.test\nJan Kowalski\nlukasz.wisniewski");

        await PasteListTestBed.FindAsync(window);
        window.AddToBasketCommand.Execute(null);

        Assert.Null(window.Rows[0].SameAsRow);
        Assert.Equal("Same object as row 1", window.Rows[1].SameObjectText);
        Assert.Equal("Same object as row 1", window.Rows[2].SameObjectText);
        Assert.Equal("Same object as row 1", window.Rows[2].Match!.SameObjectText);
        Assert.Equal(string.Empty, window.Rows[3].SameObjectText);
        Assert.Equal([bed.Jan, bed.Lukasz], bed.Basket.Items.Select(i => i.DistinguishedName));
    }

    [Fact]
    public async Task Stop_KeepsTheFinishedRows()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        var entries = Enumerable.Range(0, 60).Select(i => i == 0 ? "jan.kowalski" : $"nikt{i}").ToArray();
        using var window = await bed.TypeAsync(string.Join('\n', entries));
        bed.Session.ClearOperations();
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // The first batch takes one search (every attribute of the fake schema that is searched here is indexed or one per
        // attribute); hold the first search of the second batch, when the first batch is done.
        var searchesOfABatch = await CountSearchesOfABatchAsync(entries);
        bed.HoldSearch(searchesOfABatch + 1, reached, release);
        var find = window.FindCommand.ExecuteAsync(null);
        await reached.Task.WaitAsync(Token);
        Assert.True(window.IsFinding);
        Assert.False(window.CanEdit);
        Assert.False(window.PasteCommand.CanExecute(null));
        Assert.False(window.AddToBasketCommand.CanExecute(null));
        Assert.Equal(PageStatusKind.Working, window.Status.Current.Kind);

        window.Status.CancelCommand.Execute(null);
        release.SetResult();
        await find;

        Assert.Equal(PasteListRowState.Found, window.Rows[0].State);
        Assert.All(window.Rows.Skip(1).Take(49), r => Assert.Equal(PasteListRowState.NotFound, r.State));
        Assert.All(window.Rows.Skip(50), r => Assert.Equal(PasteListRowState.NotChecked, r.State));
        Assert.False(window.IsFinding);
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.StartsWith("Stopped. Entries not checked: 10.", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal("Entries: 60. Found: 1. Not found: 49. Not checked: 10.", window.Totals);
        Assert.True(window.AddToBasketCommand.CanExecute(null));
    }

    private static async Task<int> CountSearchesOfABatchAsync(string[] entries)
    {
        using var other = await PasteListTestBed.CreateAsync();
        using var window = await other.TypeAsync(string.Join('\n', entries.Take(50)));
        other.Session.ClearOperations();
        await PasteListTestBed.FindAsync(window);
        return other.Session.Operations.Count(o => o.Kind == Testing.FakeOperationKind.Search);
    }

    [Fact]
    public async Task AFailedSearch_IsSaid_WithRetry()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        using var window = await bed.TypeAsync("jan.kowalski");
        bed.FailSearches();

        await window.FindCommand.ExecuteAsync(null);

        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.StartsWith("Could not look up the entries: ", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal(PasteListRowState.NotChecked, window.Rows[0].State);
        Assert.False(window.IsFinding);
        var retry = window.Status.Current.Action!;

        bed.Session.BeforeOperation = null;
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)retry.Command).ExecuteAsync(null);

        Assert.Equal(PasteListRowState.Found, window.Rows[0].State);
    }

    [Fact]
    public async Task CopyNotFound_CopiesOnePerLine_WithoutFormulas()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        using var window = await bed.TypeAsync("jan.kowalski\n=1+1\nnikt takiego\n@evil");
        await PasteListTestBed.FindAsync(window);

        window.CopyNotFoundCommand.Execute(null);

        Assert.Equal($"'=1+1{Environment.NewLine}nikt takiego{Environment.NewLine}'@evil", bed.Harness.Clipboard.Text);
        Assert.Contains("entries not found", Assert.Single(bed.Harness.Notifications.Items).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AConfidentialAttribute_IsSaid()
    {
        var fake = FakeSchema.Create();
        var schema = new SchemaCatalog(
            [.. fake.Attributes.Select(a => a.LdapName == Attr.EmployeeId ? a with { IsConfidential = true } : a)], fake.Classes);
        var builder = new FakeDirectoryBuilder(schema: schema);
        builder.AddSampleCompany();
        using var bed = await PasteListTestBed.CreateAsync();
        await bed.Harness.ReconnectAsync(builder.Build());

        using var window = await bed.TypeAsync("1001");
        await PasteListTestBed.FindAsync(window);

        var note = Assert.Single(window.Notes, n => n.StartsWith("These attributes are confidential", StringComparison.Ordinal));
        Assert.Contains("Employee", note, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TheEndOfTheSession_DropsTheResults_AndDisablesTheWindow()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        using var window = await bed.TypeAsync("jan.kowalski");
        await PasteListTestBed.FindAsync(window);

        await bed.Harness.Sessions.DisconnectAsync();

        Assert.True(window.IsSessionEnded);
        Assert.Equal(PasteListRowState.NotChecked, window.Rows[0].State);
        Assert.Empty(window.Rows[0].Candidates);
        Assert.False(window.CanEdit);
        Assert.False(window.FindCommand.CanExecute(null));
        Assert.False(window.PasteCommand.CanExecute(null));
        Assert.False(window.LoadFileCommand.CanExecute(null));
        Assert.False(window.AddToBasketCommand.CanExecute(null));
        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.Equal(window.SessionEndedMessage, window.Status.Current.Message);
    }

    [Fact]
    public async Task ADifferentLanguage_ChangesTheTexts()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        using var window = await bed.TypeAsync("login\tdział\njan.kowalski\tIT\njan.kowalski\tIT");
        await PasteListTestBed.FindAsync(window);
        Assert.Equal("Found", window.Rows[0].StatusText);
        var match = window.Rows[0].Match!;
        var changed = new List<string?>();
        match.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        bed.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));

        Assert.Equal("Wklej listę", window.WindowTitle);
        Assert.Equal("Znaleziony", window.Rows[0].StatusText);
        Assert.Contains(nameof(PasteListCandidateViewModel.AccessibleName), changed);
        Assert.StartsWith("Jan Kowalski, Użytkownik, jan.kowalski, ", match.AccessibleName, StringComparison.Ordinal);
        Assert.Equal("2 razy", window.Rows[0].RepeatText);
        Assert.Equal("Wpisy: 1. Znalezione: 1.", window.Totals);
        Assert.Equal("Wszystkie komórki", window.ColumnChoices[0].Text);
        Assert.Equal("Automatycznie (według postaci wpisu)", window.Contents[0].Text);
        Assert.Equal(0, window.SelectedColumn);
        Assert.Equal(ListContent.Automatic, window.Content);
    }

    [Fact]
    public async Task Closing_ForgetsTheList()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        var window = await bed.TypeAsync("jan.kowalski");
        await PasteListTestBed.FindAsync(window);
        var raised = 0;
        window.PropertyChanged += (_, e) => raised += e.PropertyName == nameof(PasteListViewModel.BasketCount) ? 1 : 0;

        window.Dispose();
        await bed.AddToBasketAsync(bed.Jan);

        Assert.Empty(window.Rows);
        Assert.Equal(string.Empty, window.Text);
        Assert.Equal(0, raised);
    }

    [Fact]
    public async Task ToString_ShowsNoValue()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        using var window = await bed.TypeAsync("Jan Kowalski");
        await PasteListTestBed.FindAsync(window);

        var texts = new[]
        {
            window.ToString(),
            window.Rows[0].ToString(),
            window.Rows[0].Match!.ToString(),
        };

        Assert.All(texts, t => Assert.DoesNotContain("Kowalski", t, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(L.PasteList.StateFound, PasteListRowViewModel.StateKey(window.Rows[0].State));
    }
}
