using System.Collections.ObjectModel;
using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Csv;
using AdMng.Core.Model;
using AdMng.Core.PasteList;
using AdMng.Core.Reports;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Reports;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Reports;

public sealed class MembershipReportViewModelTests
{
    // A user who was deleted after the list he was chosen in was read: only the read finds that out.
    private const string Gone = "CN=Usunięty Użytkownik,OU=Firma,DC=contoso,DC=test";

    private static async Task<MembershipReportViewModel> ReadAsync(ReportsTestBed bed, params string[] accounts)
    {
        var window = bed.CreateMembership(accounts);
        Assert.True(window.ReadCommand.CanExecute(null));
        await window.ReadCommand.ExecuteAsync(null);
        return window;
    }

    private static MembershipMatrixRowViewModel Group(MembershipReportViewModel window, string name) =>
        window.MatrixRows.Single(r => r.Name == name);

    [Fact]
    public async Task ASelection_BecomesTheAccounts_AndTheReadShowsMatrixAndList()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = bed.CreateMembership(bed.Company.JanKowalski, bed.Company.MalgorzataWojcik, Gone, bed.Company.Computer1);
        Assert.Equal(3, window.Accounts.Count);
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.Contains("Added: 3. Left out, not users: 1.", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal("Jan Kowalski", window.Accounts[0].Name);
        Assert.All(window.Accounts, a => Assert.Equal(MembershipAccountState.Pending, a.State));
        Assert.Equal("Accounts listed: 3 (at most 200).", window.AccountsText);
        Assert.False(window.HasResult);
        Assert.False(window.ExportMatrixCsvCommand.CanExecute(null));

        await window.ReadCommand.ExecuteAsync(null);

        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.Contains("Left out, not users of this domain: 1.", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.True(window.HasResult);
        Assert.False(window.IsOutdated);
        Assert.Equal(["jan.kowalski", "malgorzata.wojcik"], window.MatrixColumns);
        Assert.Equal([MembershipAccountState.Read, MembershipAccountState.Read, MembershipAccountState.LeftOut], window.Accounts.Select(a => a.State));
        Assert.Equal("jan.kowalski", window.Accounts[0].DisplayName);
        Assert.Contains("Left out", window.Accounts[2].StateText, StringComparison.Ordinal);
        Assert.Equal(["DL_Wszyscy", "Domain Users", "GG_IT", "GG_Ksiegowosc"], window.MatrixRows.Select(r => r.Name));

        Assert.Equal(["nested", "nested"], Group(window, "DL_Wszyscy").Cells);
        Assert.Equal(["primary group", "primary group"], Group(window, "Domain Users").Cells);
        Assert.Equal(["direct", string.Empty], Group(window, "GG_IT").Cells);
        Assert.Equal([MembershipHow.Direct, null], Group(window, "GG_IT").Values);

        var nested = window.ListRows.Single(r => r.Account == "jan.kowalski" && r.GroupName == "DL_Wszyscy");
        Assert.Equal("jan.kowalski, DL_Wszyscy", nested.AccessibleName);
        Assert.Equal((MembershipHow.Nested, "nested", "Jan Kowalski → GG_IT → DL_Wszyscy"), (nested.How, nested.HowText, nested.PathText));
        var primary = window.ListRows.Single(r => r.Account == "jan.kowalski" && r.GroupName == "Domain Users");
        Assert.Equal("Jan Kowalski → Domain Users (primary group)", primary.PathText);
        Assert.Equal(6, window.ListRows.Count);
        Assert.Contains("Users: 2; groups shown: 4 of 4.", window.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APastedList_AddsTheUsers_AndListsWhatWasNotAdded()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var ou = bed.Builder.AddOu("Poczta", bed.Company.CompanyOu);
        bed.Builder.AddUser("Jan", "Kowalski", ou, new Dictionary<string, object?> { [Attr.SamAccountName] = "jan.kowalski2" });
        var window = bed.CreateMembership();
        Assert.False(window.AddFromListCommand.CanExecute(null));
        Assert.Contains("Add users", window.EmptyMessage, StringComparison.Ordinal);
        window.PastedText = "lukasz.wisniewski\nJan Kowalski\nnikt.taki\nWAW-PC001";
        Assert.True(window.AddFromListCommand.CanExecute(null));

        await window.AddFromListCommand.ExecuteAsync(null);

        Assert.Equal(["lukasz.wisniewski"], window.Accounts.Select(a => a.DisplayName));
        Assert.Equal(
            [("Jan Kowalski", (ListLookupStatus?)ListLookupStatus.Ambiguous, 2), ("nikt.taki", ListLookupStatus.NotFound, 0), ("WAW-PC001", ListLookupStatus.NotFound, 0)],
            window.Unresolved.Select(u => (u.Entry, u.Status, u.Matches)));
        Assert.All(window.Unresolved, u => Assert.NotEmpty(u.ReasonText));
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.Contains("Added from the list: 1.", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.Contains("Not added from the list: 3.", window.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APastedTable_NeverSearchesAPasswordColumn()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = bed.CreateMembership();
        window.PastedText = "Login\tHasło\njan.kowalski\tZima2026!\ngrazyna.dabrowska\tLato2026!";

        await window.AddFromListCommand.ExecuteAsync(null);

        Assert.Equal(["jan.kowalski", "grazyna.dabrowska"], window.Accounts.Select(a => a.DisplayName));
        // The login column is read; nothing of the password column reaches a search.
        Assert.All(
            bed.Session.Operations.Where(o => o.Search is not null),
            o => Assert.DoesNotContain("2026!", o.Search!.Filter, StringComparison.Ordinal));
        Assert.Equal(PageStatusKind.Done, window.Status.Current.Kind);
    }

    [Fact]
    public async Task APastedPasswordList_IsNotSearched_AndTheWindowSaysSo()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = bed.CreateMembership();
        window.PastedText = "Hasło\nZima2026!\nLato2026!";
        var searches = bed.Searches;

        await window.AddFromListCommand.ExecuteAsync(null);

        Assert.Empty(window.Accounts);
        Assert.Equal(searches, bed.Searches);
        Assert.Contains(window.Notes, n => n.Contains("password", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("nothing to look up", window.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APastedList_WithNothingToFind_SaysSo()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = bed.CreateMembership();
        window.PastedText = "; ;";

        await window.AddFromListCommand.ExecuteAsync(null);

        Assert.Empty(window.Accounts);
        Assert.Contains("nothing to look up", window.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheBasket_GivesItsUsers_AndCountsTheRest()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = bed.CreateMembership();
        Assert.False(window.AddFromBasketCommand.CanExecute(null));
        await bed.AddToBasketAsync(bed.Company.JanKowalski, bed.Company.GroupIt, bed.Company.Computer1, bed.Company.PawelLewandowski);
        Assert.True(window.AddFromBasketCommand.CanExecute(null));

        await window.AddFromBasketCommand.ExecuteAsync(null);

        Assert.Equal(["jan.kowalski", "pawel.lewandowski"], window.Accounts.Select(a => a.DisplayName));
        Assert.Contains("Added from the basket: 2.", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.Contains("Left out, not users: 2.", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
    }

    [Fact]
    public async Task OneAccountOnce_AndAtMostTwoHundred()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = bed.CreateMembership(bed.Company.JanKowalski, bed.Company.JanKowalski.ToUpperInvariant());
        Assert.Single(window.Accounts);
        var names = Enumerable.Range(1, 210).Select(i => $"CN=Użytkownik {i},OU=Firma,DC=contoso,DC=test").ToList();

        window.AddAccounts(bed.Selected([.. names]));

        Assert.Equal(MembershipReportReader.MaxAccounts, window.Accounts.Count);
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.Contains("at most 200 accounts; not added: 11.", window.Status.Current.Message, StringComparison.Ordinal);
        window.AddAccounts(bed.Selected(bed.Company.JanKowalski));
        Assert.Contains("Already listed: 1.", window.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ObjectsThatAreNoUsers_TakeNoPlaceInTheReport()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var computers = Enumerable.Range(1, MembershipReportReader.MaxAccounts)
            .Select(i => ($"CN=PC{i:000},OU=Komputery,OU=Firma,DC=contoso,DC=test", ObjectKind.Computer));
        var window = new MembershipReportViewModel(
            bed.Services, new CsvCodec(), bed.Basket,
            MembershipReportStart.ForSelection([.. computers, .. bed.Selected(bed.Company.GroupIt, bed.Company.JanKowalski)]));

        Assert.Equal(["Jan Kowalski"], window.Accounts.Select(a => a.Name));
        Assert.Contains("Added: 1. Left out, not users: 201.", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("not added", window.Status.Current.Message, StringComparison.Ordinal);

        window.AddAccounts(bed.Selected(bed.Company.Computer1, bed.Company.MalgorzataWojcik));

        Assert.Equal(2, window.Accounts.Count);
        Assert.Contains("Added: 1. Left out, not users: 1.", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
    }

    [Fact]
    public async Task AReportWithoutGroups_DoesNotBlameTheFilters()
    {
        using var bed = await ReportsTestBed.CreateAsync();

        var window = await ReadAsync(bed, Gone);

        Assert.True(window.HasResult);
        Assert.Empty(window.MatrixRows);
        Assert.Equal("No groups were found.", window.EmptyMessage);
    }

    [Fact]
    public async Task TheViewsSelectionLists_StayThroughReadsFiltersAndRemoval()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = bed.CreateMembership(bed.Company.JanKowalski, bed.Company.MalgorzataWojcik, bed.Company.PawelLewandowski);
        // As the windows wire them: once, in the constructor, and afterwards only NotifySelectionChanged.
        var accounts = new ObservableCollection<object>();
        var matrix = new ObservableCollection<object>();
        var list = new ObservableCollection<object>();
        window.SelectedAccounts = accounts;
        window.SelectedMatrixRows = matrix;
        window.SelectedListRows = list;

        async Task<IReadOnlyList<string>> GroupsHandedOnAsync()
        {
            window.NotifySelectionChanged();
            await window.EditGroupsInBatchCommand.ExecuteAsync(null);
            return bed.Harness.Dialogs.BatchEditorRequests[^1].TargetDns;
        }

        async Task<IReadOnlyList<string>> AccountsHandedOnAsync()
        {
            window.NotifySelectionChanged();
            await window.EditAccountsInBatchCommand.ExecuteAsync(null);
            return bed.Harness.Dialogs.BatchEditorRequests[^1].TargetDns;
        }

        await window.ReadCommand.ExecuteAsync(null);
        matrix.Add(Group(window, "GG_IT"));
        Assert.Equal([bed.Company.GroupIt], await GroupsHandedOnAsync());

        // A filter builds new rows: a row of before is ignored, the next choice counts.
        window.SecurityGroupsOnly = true;
        Assert.Equal(window.MatrixRows.Select(r => r.DistinguishedName), await GroupsHandedOnAsync());
        matrix.Clear();
        matrix.Add(Group(window, "GG_IT"));
        Assert.Equal([bed.Company.GroupIt], await GroupsHandedOnAsync());

        accounts.Add(window.Accounts[0]);
        window.NotifySelectionChanged();
        window.RemoveCommand.Execute(null);
        Assert.Equal(2, window.Accounts.Count);
        // The removed account is still in the view's list: it is not chosen any more.
        Assert.False(window.RemoveCommand.CanExecute(null));
        await window.ReadCommand.ExecuteAsync(null);
        accounts.Clear();
        accounts.Add(window.Accounts[0]);
        accounts.Add(window.Accounts[1]);
        Assert.Equal([bed.Company.MalgorzataWojcik, bed.Company.PawelLewandowski], await AccountsHandedOnAsync());
        accounts.RemoveAt(0);
        Assert.Equal([bed.Company.PawelLewandowski], await AccountsHandedOnAsync());

        window.ClearCommand.Execute(null);

        Assert.Same(accounts, window.SelectedAccounts);
        Assert.Same(matrix, window.SelectedMatrixRows);
        Assert.Same(list, window.SelectedListRows);
    }

    [Fact]
    public async Task ChangingTheAccounts_OutdatesTheResult_UntilTheNextRead()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = await ReadAsync(bed, bed.Company.JanKowalski);
        var rows = window.MatrixRows.Count;
        Assert.True(window.ExportMatrixCsvCommand.CanExecute(null));
        Assert.True(window.EditGroupsInBatchCommand.CanExecute(null));

        window.AddAccounts(bed.Selected(bed.Company.PawelLewandowski));

        Assert.True(window.IsOutdated);
        Assert.Equal(rows, window.MatrixRows.Count);
        Assert.False(window.ExportMatrixCsvCommand.CanExecute(null));
        Assert.False(window.ExportListCsvCommand.CanExecute(null));
        Assert.False(window.EditAccountsInBatchCommand.CanExecute(null));
        Assert.False(window.EditGroupsInBatchCommand.CanExecute(null));
        Assert.False(window.AddAccountsToBasketCommand.CanExecute(null));
        Assert.False(window.AddGroupsToBasketCommand.CanExecute(null));
        window.Status.CloseCommand.Execute(null);
        Assert.Contains("Read again", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.False(window.Status.Current.CanClose);

        await window.ReadCommand.ExecuteAsync(null);
        Assert.False(window.IsOutdated);
        Assert.True(window.ExportMatrixCsvCommand.CanExecute(null));

        window.SelectedAccounts = new[] { window.Accounts[1] };
        window.RemoveCommand.Execute(null);
        Assert.True(window.IsOutdated);
        window.ClearCommand.Execute(null);
        Assert.Empty(window.Accounts);
        Assert.False(window.ReadCommand.CanExecute(null));
        Assert.True(window.HasResult);
    }

    [Fact]
    public async Task Filters_WorkWithoutANewRead()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = await ReadAsync(bed, bed.Company.JanKowalski, bed.Company.MalgorzataWojcik);
        var searches = bed.Searches;

        window.GroupFilter = MembershipGroupFilter.CommonToAll;
        Assert.Equal(["DL_Wszyscy", "Domain Users"], window.MatrixRows.Select(r => r.Name));
        Assert.Equal(4, window.ListRows.Count);

        window.GroupFilter = MembershipGroupFilter.Differences;
        Assert.Equal(["GG_IT", "GG_Ksiegowosc"], window.MatrixRows.Select(r => r.Name));
        Assert.Equal(2, window.ListRows.Count);

        window.GroupFilter = MembershipGroupFilter.All;
        window.SecurityGroupsOnly = true;
        Assert.Equal(["Domain Users", "GG_IT", "GG_Ksiegowosc"], window.MatrixRows.Select(r => r.Name));
        Assert.Contains("groups shown: 3 of 4.", window.Summary, StringComparison.Ordinal);

        window.GroupFilter = MembershipGroupFilter.CommonToAll;
        window.SecurityGroupsOnly = false;
        window.AddAccounts(bed.Selected(bed.Company.PawelLewandowski));
        Assert.NotEmpty(window.MatrixRows);
        Assert.Equal(searches, bed.Searches);
    }

    [Fact]
    public async Task ExportCsv_WritesTheMatrixAndTheList_AsShown()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        bed.Builder.AddGroup("=SUMA(1)", bed.Company.GroupsOu, members: [bed.Company.JanKowalski]);
        var window = await ReadAsync(bed, bed.Company.JanKowalski, bed.Company.MalgorzataWojcik);
        window.SecurityGroupsOnly = true;

        var matrix = bed.SaveTo("matrix.csv");
        await window.ExportMatrixCsvCommand.ExecuteAsync(null);
        var lines = ReportsTestBed.Lines(matrix);
        Assert.Equal("Group,Type,Distinguished name (DN),jan.kowalski,malgorzata.wojcik", lines[0]);
        Assert.Equal(window.MatrixRows.Count + 1, lines.Count);
        Assert.Contains(lines, l => l.StartsWith("'=SUMA(1),", StringComparison.Ordinal) && l.EndsWith(",direct,", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.StartsWith("DL_Wszyscy,", StringComparison.Ordinal));
        Assert.Equal(0xEF, File.ReadAllBytes(matrix)[0]);
        Assert.StartsWith("Membership matrix_", bed.Harness.Files.LastDefaultFileName!, StringComparison.Ordinal);

        var list = bed.SaveTo("list.csv");
        await window.ExportListCsvCommand.ExecuteAsync(null);
        var entries = ReportsTestBed.Lines(list);
        Assert.Equal("Account,Group,Type,How,Path,Group DN", entries[0]);
        Assert.Equal(window.ListRows.Count + 1, entries.Count);
        // Only a cell that begins like a formula is neutralized: the path starts with the account's name.
        Assert.Contains(
            entries,
            l => l.StartsWith("jan.kowalski,'=SUMA(1),", StringComparison.Ordinal)
                && l.Contains(",direct,Jan Kowalski → =SUMA(1),", StringComparison.Ordinal));
    }

    [Fact]
    public async Task HandOffs_PassTheAccountsAndTheGroups()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = await ReadAsync(bed, bed.Company.JanKowalski, Gone, bed.Company.MalgorzataWojcik);

        await window.EditAccountsInBatchCommand.ExecuteAsync(null);
        Assert.Equal(
            [bed.Company.JanKowalski, bed.Company.MalgorzataWojcik], bed.Harness.Dialogs.BatchEditorRequests[^1].TargetDns);
        window.SelectedAccounts = new[] { window.Accounts[2] };
        await window.EditAccountsInBatchCommand.ExecuteAsync(null);
        Assert.Equal([bed.Company.MalgorzataWojcik], bed.Harness.Dialogs.BatchEditorRequests[^1].TargetDns);
        window.SelectedAccounts = new[] { window.Accounts[1] };
        Assert.False(window.EditAccountsInBatchCommand.CanExecute(null));

        window.SelectedMatrixRows = new object[] { Group(window, "GG_IT"), Group(window, "GG_Ksiegowosc") };
        await window.EditGroupsInBatchCommand.ExecuteAsync(null);
        Assert.Equal(
            [bed.Company.GroupIt, bed.Company.GroupAccounting], bed.Harness.Dialogs.BatchEditorRequests[^1].TargetDns);

        // The list is shown: its choice counts, not the matrix's; without one, every group shown.
        window.IsListShown = true;
        await window.EditGroupsInBatchCommand.ExecuteAsync(null);
        Assert.Equal(window.MatrixRows.Select(r => r.DistinguishedName), bed.Harness.Dialogs.BatchEditorRequests[^1].TargetDns);
        window.SelectedListRows = window.ListRows.Where(r => r.GroupName is "GG_IT" or "Domain Users").Cast<object>().ToList();
        await window.EditGroupsInBatchCommand.ExecuteAsync(null);
        Assert.Equal(2, bed.Harness.Dialogs.BatchEditorRequests[^1].TargetDns.Count);
        Assert.Contains(bed.Company.GroupIt, bed.Harness.Dialogs.BatchEditorRequests[^1].TargetDns);
        window.IsListShown = false;

        await window.AddGroupsToBasketCommand.ExecuteAsync(null);
        Assert.Equal([bed.Company.GroupIt, bed.Company.GroupAccounting], bed.Basket.Items.Select(i => i.DistinguishedName));
        window.SelectedAccounts = null;
        window.SelectedAccount = null;
        await window.AddAccountsToBasketCommand.ExecuteAsync(null);
        Assert.Equal(4, bed.Basket.Count);

        // The context menus pass the chosen row: without one there is nothing to open.
        Assert.False(window.PropertiesCommand.CanExecute(null));
        Assert.True(window.PropertiesCommand.CanExecute(window.Accounts[0]));
        await window.PropertiesCommand.ExecuteAsync(window.Accounts[0]);
        await window.PropertiesCommand.ExecuteAsync(Group(window, "GG_IT"));
        await window.PropertiesCommand.ExecuteAsync(window.ListRows.First(r => r.GroupName == "DL_Wszyscy"));
        Assert.Equal([bed.Company.JanKowalski, bed.Company.GroupIt, bed.Company.GroupAll], bed.Harness.Dialogs.PropertiesShown);
    }

    [Fact]
    public async Task TheEmptyList_OffersRead_WhileUsersAreListedAndNothingWasRead()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = bed.CreateMembership();
        var changes = new List<string?>();
        window.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        Assert.Empty(window.EmptyActionText);

        window.AddAccounts(bed.Selected(bed.Company.JanKowalski));

        Assert.Equal("Read", window.EmptyActionText);
        Assert.Contains(nameof(window.EmptyActionText), changes);
        await window.ReadCommand.ExecuteAsync(null);
        Assert.Empty(window.EmptyActionText);
        Assert.Empty(window.EmptyMessage);

        // Another list of users: what was read stays, so there is nothing to offer in the list.
        window.AddAccounts(bed.Selected(bed.Company.PawelLewandowski));
        Assert.Empty(window.EmptyActionText);
        window.ClearCommand.Execute(null);
        Assert.Empty(window.EmptyActionText);
    }

    [Fact]
    public async Task TheRows_HavePictures()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = bed.CreateMembership(bed.Company.JanKowalski, bed.Company.ZbigniewKazmierczak);
        // Whether an account is disabled is known once it was read.
        Assert.All(window.Accounts, a => Assert.Equal(ObjectIcon.User, a.Icon));

        await window.ReadCommand.ExecuteAsync(null);

        Assert.Equal([ObjectIcon.User, ObjectIcon.UserDisabled], window.Accounts.Select(a => a.Icon));
        Assert.Equal(ObjectIcon.GroupDistribution, Group(window, "DL_Wszyscy").Icon);
        Assert.Equal(ObjectIcon.Group, Group(window, "GG_IT").Icon);
        Assert.Equal(ObjectIcon.GroupDistribution, window.ListRows.First(r => r.GroupName == "DL_Wszyscy").Icon);
    }

    [Fact]
    public async Task ASelectionForAnOpenWindow_IsAddedToIt()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = await ReadAsync(bed, bed.Company.JanKowalski);

        window.AddAccounts(MembershipReportStart.ForSelection(bed.Selected(bed.Company.PawelLewandowski, bed.Company.Computer1)));

        Assert.Equal(["jan.kowalski", "Paweł Lewandowski"], window.Accounts.Select(a => a.State == MembershipAccountState.Read ? a.DisplayName : a.Name));
        Assert.True(window.IsOutdated);
        Assert.Contains("Added: 1. Left out, not users: 1.", window.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stop_ShowsNoReport()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bed.Hold(FakeOperationKind.Search, 2, reached, release);
        var window = bed.CreateMembership(bed.Company.JanKowalski);

        var reading = window.ReadCommand.ExecuteAsync(null);
        await reached.Task.WaitAsync(ReportsTestBed.Token);
        Assert.False(window.CanEdit);
        Assert.False(window.ClearCommand.CanExecute(null));
        window.Status.CancelCommand.Execute(null);
        release.SetResult();
        await reading;

        Assert.False(window.HasResult);
        Assert.Empty(window.MatrixRows);
        Assert.Empty(window.ListRows);
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.Contains("No report", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.True(window.CanEdit);
    }

    [Fact]
    public async Task ReadFailure_SaysWhy_WithRetry()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = bed.CreateMembership(bed.Company.JanKowalski);
        bed.FailSearches();

        await window.ReadCommand.ExecuteAsync(null);

        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.NotNull(window.Status.Current.Action);
        Assert.False(window.HasResult);
    }

    [Fact]
    public async Task TheEndOfTheSession_DropsTheAccountsTheTextAndTheResult()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = await ReadAsync(bed, bed.Company.JanKowalski);
        window.PastedText = "lukasz.wisniewski";

        await bed.Harness.Sessions.DisconnectAsync();

        Assert.Empty(window.Accounts);
        Assert.Empty(window.MatrixRows);
        Assert.Empty(window.ListRows);
        Assert.Empty(window.MatrixColumns);
        Assert.Empty(window.PastedText);
        Assert.False(window.HasResult);
        Assert.False(window.AddFromListCommand.CanExecute(null));
        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        window.AddAccounts(bed.Selected(bed.Company.JanKowalski));
        Assert.Empty(window.Accounts);
    }

    [Fact]
    public async Task ANewLanguage_RefreshesTheTexts()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = await ReadAsync(bed, bed.Company.JanKowalski);
        window.GroupFilter = MembershipGroupFilter.CommonToAll;

        bed.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));

        Assert.Equal(MembershipGroupFilter.CommonToAll, window.GroupFilter);
        Assert.Equal("Członkostwo wielu użytkowników", window.WindowTitle);
        Assert.Equal("Odczytane", window.Accounts[0].StateText);
        Assert.Equal("przez zagnieżdżenie", Group(window, "DL_Wszyscy").Cells[0]);
        Assert.Contains("(grupa podstawowa)", window.ListRows.Single(r => r.GroupName == "Domain Users").PathText, StringComparison.Ordinal);
        Assert.Contains("Użytkownicy: 1", window.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhatIsLogged_AndToString_HoldNoNames()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = bed.CreateMembership();
        window.PastedText = "jan.kowalski\nnikt.taki";
        await window.AddFromListCommand.ExecuteAsync(null);
        await window.ReadCommand.ExecuteAsync(null);
        await window.AddGroupsToBasketCommand.ExecuteAsync(null);

        foreach (var value in new[] { "jan", "Kowalski", "GG_IT", "nikt.taki", "DC=" })
        {
            Assert.DoesNotContain(value, bed.Log.AllText, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(value, window.ToString(), StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain("Kowalski", window.Accounts[0].ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("nikt", window.Unresolved[0].ToString(), StringComparison.Ordinal);
    }
}
