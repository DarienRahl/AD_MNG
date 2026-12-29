using System.Collections.ObjectModel;
using System.Globalization;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Reports;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Reports;

public sealed class LargeGroupsViewModelTests
{
    private static async Task<LargeGroupsViewModel> ReadAsync(ReportsTestBed bed)
    {
        var window = bed.CreateLargeGroups();
        Assert.True(window.ReadCommand.CanExecute(null));
        await window.ReadCommand.ExecuteAsync(null);
        return window;
    }

    private static LargeGroupRowViewModel Row(LargeGroupsViewModel window, string name) => window.Rows.Single(r => r.Name == name);

    [Fact]
    public async Task Read_ShowsEveryGroup_TheLargestFirst_WithThePrimaryGroupMembers()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = bed.CreateLargeGroups();
        Assert.False(window.HasResult);
        Assert.NotEmpty(window.EmptyMessage);

        await window.ReadCommand.ExecuteAsync(null);

        Assert.Equal(PageStatusKind.Done, window.Status.Current.Kind);
        Assert.True(window.HasResult);
        Assert.False(window.IsBusy);
        Assert.False(window.IsIncomplete);
        Assert.Empty(window.EmptyMessage);
        var totals = window.Rows.Select(r => r.Total).ToList();
        Assert.Equal(totals.OrderByDescending(t => t), totals);
        var users = Row(window, "Domain Users");
        Assert.Equal((0, 11, 11), (users.MemberValues, users.PrimaryMembers, users.Total));
        Assert.Equal("Domain Users", window.Rows[0].Name);
        var all = Row(window, "DL_Wszyscy");
        Assert.False(all.IsSecurity);
        Assert.Equal(3, all.Total);
        Assert.Contains("Distribution", all.TypeText, StringComparison.Ordinal);
        Assert.Null(all.Nested);
        Assert.Contains($"Groups: {window.Rows.Count}", window.Summary, StringComparison.Ordinal);
        Assert.Contains("contoso.test", window.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Read_AppendsTheRowsAsTheyArrive_AndSortsThemOnceAtTheEnd()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        for (var i = 1; i <= 450; i++)
        {
            bed.Builder.AddGroup($"G{i:000}", bed.Company.GroupsOu, members: i % 3 == 0 ? [bed.Company.JanKowalski] : null);
        }

        var window = bed.CreateLargeGroups();
        var states = new List<List<string>>();
        window.Rows.CollectionChanged += (_, _) => states.Add([.. window.Rows.Select(r => r.DistinguishedName)]);

        await window.ReadCommand.ExecuteAsync(null);

        // Batches and then one sorted replacement: no batch reorders the rows that are shown.
        Assert.True(states.Count >= 4);
        for (var i = 1; i < states.Count - 1; i++)
        {
            Assert.Equal(states[i - 1], states[i].Take(states[i - 1].Count));
        }

        Assert.Equal(window.Rows.Count, states[^2].Count);
        Assert.NotEqual(states[^2], states[^1]);
        var totals = window.Rows.Select(r => r.Total).ToList();
        Assert.Equal(totals.OrderByDescending(t => t), totals);
    }

    [Fact]
    public async Task TheViewsSelectionList_StaysThroughReads()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = bed.CreateLargeGroups();
        // As the window wires it: once, in the constructor, and afterwards only NotifySelectionChanged.
        var chosen = new ObservableCollection<object>();
        window.SelectedItems = chosen;

        async Task<IReadOnlyList<string>> HandedOnAsync()
        {
            window.NotifySelectionChanged();
            await window.EditInBatchCommand.ExecuteAsync(null);
            return bed.Harness.Dialogs.BatchEditorRequests[^1].TargetDns;
        }

        await window.ReadCommand.ExecuteAsync(null);
        chosen.Add(Row(window, "GG_IT"));
        chosen.Add(Row(window, "GG_Sprzedaz"));
        Assert.Equal([bed.Company.GroupIt, bed.Company.GroupSales], await HandedOnAsync());

        // The next read has new rows: the old ones are ignored until the view has cleared them.
        await window.ReadCommand.ExecuteAsync(null);
        Assert.Same(chosen, window.SelectedItems);
        Assert.Equal(window.Rows.Select(r => r.DistinguishedName), await HandedOnAsync());
        chosen.Clear();
        chosen.Add(Row(window, "GG_IT"));
        chosen.Add(Row(window, "GG_Sprzedaz"));
        Assert.Equal([bed.Company.GroupIt, bed.Company.GroupSales], await HandedOnAsync());
    }

    [Fact]
    public async Task ABaseWithoutGroups_DoesNotBlameTheFilters()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = bed.CreateLargeGroups();
        window.BaseDn = bed.Company.ItOu;

        await window.ReadCommand.ExecuteAsync(null);

        Assert.True(window.HasResult);
        Assert.Empty(window.Rows);
        Assert.Equal("No groups were found.", window.EmptyMessage);
    }

    [Fact]
    public async Task Filters_WorkWithoutANewRead()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        bed.Builder.AddGroup("Zarząd", bed.Company.GroupsOu, members: [bed.Company.JanKowalski]);
        var window = await ReadAsync(bed);
        var everything = window.Rows.Count;
        var searches = bed.Searches;

        window.MinimumMembers = 3;
        Assert.All(window.Rows, r => Assert.True(r.Total >= 3));
        Assert.DoesNotContain(window.Rows, r => r.Name == "GG_IT");

        window.MinimumMembers = 0;
        window.Kind = LargeGroupKind.Distribution;
        Assert.Equal(["DL_Wszyscy"], window.Rows.Select(r => r.Name));
        window.Kind = LargeGroupKind.Security;
        Assert.DoesNotContain(window.Rows, r => r.Name == "DL_Wszyscy");
        window.Kind = LargeGroupKind.All;

        // Without diacritics and in any case.
        window.FilterText = "ZARZAD";
        Assert.Equal(["Zarząd"], window.Rows.Select(r => r.Name));
        window.FilterText = "nothing like that";
        Assert.Empty(window.Rows);
        Assert.NotEmpty(window.EmptyMessage);
        window.FilterText = string.Empty;

        Assert.Equal(everything, window.Rows.Count);
        Assert.Equal(searches, bed.Searches);
        window.MinimumMembers = -5;
        Assert.Equal(0, window.MinimumMembers);
    }

    [Fact]
    public async Task CountNested_CountsOnlyTheChosenRows()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = await ReadAsync(bed);
        Assert.False(window.CountNestedCommand.CanExecute(null));

        window.SelectedItems = new[] { Row(window, "DL_Wszyscy") };
        Assert.True(window.CountNestedCommand.CanExecute(null));
        await window.CountNestedCommand.ExecuteAsync(null);

        var all = Row(window, "DL_Wszyscy");
        Assert.NotNull(all.Nested);
        Assert.Equal((8, 0, 3, 0, 0), (all.Nested.Users, all.Nested.Computers, all.Nested.Groups, all.Nested.Contacts, all.Nested.Other));
        Assert.Equal(11, all.Nested.Total);
        Assert.True(all.HasNested);
        Assert.All(window.Rows.Where(r => r.Name != "DL_Wszyscy"), r => Assert.Null(r.Nested));
        Assert.Equal(PageStatusKind.Done, window.Status.Current.Kind);
        Assert.Contains("domains", window.NestedNote, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CountNested_Stopped_KeepsTheNumbersCounted()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = await ReadAsync(bed);
        window.SelectedItems = new[] { Row(window, "GG_IT"), Row(window, "GG_Sprzedaz") };
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // The first group takes two searches (its nested groups, then its members): hold the third.
        bed.Hold(FakeOperationKind.Search, 3, reached, release);

        var counting = window.CountNestedCommand.ExecuteAsync(null);
        await reached.Task.WaitAsync(ReportsTestBed.Token);
        Assert.True(window.IsBusy);
        Assert.False(window.ReadCommand.CanExecute(null));
        window.Status.CancelCommand.Execute(null);
        release.SetResult();
        await counting;

        Assert.NotNull(Row(window, "GG_IT").Nested);
        Assert.Null(Row(window, "GG_Sprzedaz").Nested);
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.Contains("1 of 2", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.False(window.IsBusy);
    }

    [Fact]
    public async Task Stop_WhileTheGroupsArrive_KeepsTheRows_AndTurnsTheExportOff()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var complete = (await ReadAsync(bed)).Rows.Count;
        // A group with more than one member value needs ranged retrieval: hold the second one.
        bed.Session.MaxValueRange = 1;
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bed.Hold(FakeOperationKind.GetAllValues, 2, reached, release);
        var window = bed.CreateLargeGroups();

        var reading = window.ReadCommand.ExecuteAsync(null);
        await reached.Task.WaitAsync(ReportsTestBed.Token);
        window.Status.CancelCommand.Execute(null);
        release.SetResult();
        await reading;

        Assert.True(window.IsIncomplete);
        Assert.True(window.HasResult);
        Assert.InRange(window.Rows.Count, 1, complete - 1);
        Assert.All(window.Rows, r => Assert.Equal(r.MemberValues + r.PrimaryMembers, r.Total));
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.Contains("incomplete", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.Contains("(incomplete)", window.Summary, StringComparison.Ordinal);
        Assert.False(window.ExportCsvCommand.CanExecute(null));
        Assert.True(window.EditInBatchCommand.CanExecute(null));
    }

    [Fact]
    public async Task Stop_BeforeTheGroups_ShowsNothing()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bed.Hold(FakeOperationKind.Search, 1, reached, release);
        var window = bed.CreateLargeGroups();

        var reading = window.ReadCommand.ExecuteAsync(null);
        await reached.Task.WaitAsync(ReportsTestBed.Token);
        window.Status.CancelCommand.Execute(null);
        release.SetResult();
        await reading;

        Assert.Empty(window.Rows);
        Assert.False(window.HasResult);
        Assert.False(window.IsIncomplete);
        Assert.Contains("No group was read", window.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PlaceholderRows_AreShown_OnlyWhileNoGroupHasArrived()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bed.Hold(FakeOperationKind.Search, 1, reached, release);
        var window = bed.CreateLargeGroups();
        var states = new List<bool>();
        window.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(window.ShowsSkeleton))
            {
                states.Add(window.ShowsSkeleton);
            }
        };
        Assert.False(window.ShowsSkeleton);

        var reading = window.ReadCommand.ExecuteAsync(null);
        await reached.Task.WaitAsync(ReportsTestBed.Token);
        Assert.True(window.ShowsSkeleton);
        Assert.True(states[^1]);
        release.SetResult();
        await reading;

        Assert.False(window.ShowsSkeleton);
        Assert.False(states[^1]);

        // Rows are shown: the count of nested members brings no placeholder rows.
        states.Clear();
        window.SelectedItems = new[] { Row(window, "DL_Wszyscy") };
        await window.CountNestedCommand.ExecuteAsync(null);
        Assert.DoesNotContain(true, states);
    }

    [Fact]
    public async Task ReadFailure_SaysWhy_WithRetry()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        bed.FailSearches();

        var window = await ReadAsync(bed);

        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.NotNull(window.Status.Current.Action);
        Assert.False(window.HasResult);
        Assert.False(window.IsBusy);
    }

    [Fact]
    public async Task TheBase_CanBeAContainer_AndTheWholeDomainAgain()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = bed.CreateLargeGroups();
        Assert.Equal("contoso.test", window.BaseText);
        Assert.False(window.UseDomainCommand.CanExecute(null));
        bed.Harness.Dialogs.PickedContainers.Enqueue(bed.Company.GroupsOu);

        await window.PickContainerCommand.ExecuteAsync(null);
        await window.ReadCommand.ExecuteAsync(null);

        Assert.Equal("contoso.test/Firma/Grupy", window.BaseText);
        Assert.Equal(["DL_Wszyscy", "GG_IT", "GG_Ksiegowosc", "GG_Sprzedaz"], window.Rows.Select(r => r.Name).Order(StringComparer.Ordinal));
        Assert.Contains("contoso.test/Firma/Grupy", window.Summary, StringComparison.Ordinal);

        window.UseDomainCommand.Execute(null);
        Assert.Null(window.BaseDn);
    }

    [Fact]
    public async Task ABaseOutsideTheDomain_IsAnError()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = bed.CreateLargeGroups();
        window.BaseDn = "OU=Inne,DC=fabrikam,DC=test";

        await window.ReadCommand.ExecuteAsync(null);

        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.Contains("domain of this connection", window.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExportCsv_WritesTheShownRows_WithHeaders_AndNeutralizesFormulas()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        bed.Builder.AddGroup("=1+2", bed.Company.GroupsOu, members: [bed.Company.JanKowalski]);
        var window = await ReadAsync(bed);
        window.SelectedItems = new[] { Row(window, "=1+2") };
        await window.CountNestedCommand.ExecuteAsync(null);
        window.MinimumMembers = 1;
        var path = bed.SaveTo("groups.csv");

        await window.ExportCsvCommand.ExecuteAsync(null);

        var lines = ReportsTestBed.Lines(path);
        Assert.StartsWith("Name,Logon name,Type,Direct members,Members (member attribute),Primary group members,Nested: users", lines[0], StringComparison.Ordinal);
        Assert.EndsWith("Distinguished name (DN)", lines[0], StringComparison.Ordinal);
        Assert.Equal(window.Rows.Count + 1, lines.Count);
        var formula = Assert.Single(lines, l => l.StartsWith("'=1+2,'=1+2,", StringComparison.Ordinal));
        Assert.Contains(",1,1,0,1,0,0,0,0,1,", formula, StringComparison.Ordinal);
        Assert.Equal(0xEF, File.ReadAllBytes(path)[0]);
        Assert.StartsWith("Large groups_", bed.Harness.Files.LastDefaultFileName!, StringComparison.Ordinal);
        Assert.Contains(bed.Harness.Notifications.Items, n => n.Message.Contains("groups.csv", StringComparison.Ordinal));
    }

    [Fact]
    public async Task HandOffs_PassTheChosenGroups_ElseAllShown()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = await ReadAsync(bed);
        window.Kind = LargeGroupKind.Security;

        await window.EditInBatchCommand.ExecuteAsync(null);
        Assert.Equal(
            window.Rows.Select(r => r.DistinguishedName), bed.Harness.Dialogs.BatchEditorRequests[^1].TargetDns);

        var it = Row(window, "GG_IT");
        window.SelectedItems = new[] { it };
        await window.EditInBatchCommand.ExecuteAsync(null);
        Assert.Equal([bed.Company.GroupIt], bed.Harness.Dialogs.BatchEditorRequests[^1].TargetDns);

        await window.AddToBasketCommand.ExecuteAsync(null);
        Assert.Equal([bed.Company.GroupIt], bed.Basket.Items.Select(i => i.DistinguishedName));
        Assert.Equal(PageStatusKind.Done, window.Status.Current.Kind);

        await window.PropertiesCommand.ExecuteAsync(it);
        Assert.Equal([bed.Company.GroupIt], bed.Harness.Dialogs.PropertiesShown);

        Assert.True(window.CanLocate);
        window.ShowInTreeCommand.Execute(it);
        Assert.Equal([bed.Company.GroupIt], bed.Located);
        Assert.False(bed.CreateLargeGroups(locator: false).ShowInTreeCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheEndOfTheSession_DropsTheResult()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = await ReadAsync(bed);

        await bed.Harness.Sessions.DisconnectAsync();

        Assert.Empty(window.Rows);
        Assert.False(window.HasResult);
        Assert.Empty(window.Summary);
        Assert.False(window.ReadCommand.CanExecute(null));
        Assert.False(window.EditInBatchCommand.CanExecute(null));
        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.False(window.Status.Current.CanClose);
    }

    [Fact]
    public async Task ANewLanguage_RefreshesTheTexts_AndKeepsTheFilter()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = await ReadAsync(bed);
        window.Kind = LargeGroupKind.Distribution;

        bed.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));

        Assert.Equal(LargeGroupKind.Distribution, window.Kind);
        Assert.Equal("Duże grupy – contoso.test", window.WindowTitle);
        Assert.Contains(window.KindChoices, c => c.Text == "Grupy dystrybucyjne");
        Assert.Contains("Grupy: ", window.Summary, StringComparison.Ordinal);
        Assert.Contains("dystrybucyj", window.Rows[0].TypeText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task WhatIsLogged_AndToString_HoldNoNames()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = await ReadAsync(bed);
        window.SelectedItems = new[] { Row(window, "GG_IT") };
        await window.CountNestedCommand.ExecuteAsync(null);

        Assert.DoesNotContain("GG_", bed.Log.AllText, StringComparison.Ordinal);
        Assert.DoesNotContain("DC=", bed.Log.AllText, StringComparison.Ordinal);
        Assert.DoesNotContain("GG_", window.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("GG_", Row(window, "GG_IT").ToString(), StringComparison.Ordinal);
    }
}
