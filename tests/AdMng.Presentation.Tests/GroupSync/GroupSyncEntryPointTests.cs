using System.Collections.ObjectModel;
using System.Globalization;
using AdMng.Presentation.GroupSync;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.Dialogs;
using static AdMng.Presentation.Tests.GroupSync.GroupSyncTestBed;

namespace AdMng.Presentation.Tests.GroupSync;

/// <summary>
/// The entry points of "Synchronise group members" (docs/dev/p3-group-sync.md): <c>object.syncMembers</c> (one group) and
/// <c>tools.groupSync</c> (no group), with no shortcut, and what the window needs from its view model.
/// </summary>
public sealed class GroupSyncEntryPointTests
{
    private static async Task<(B2Harness Harness, ShellViewModel Shell)> ConnectedAsync(CultureInfo? culture = null)
    {
        var harness = await B2Harness.CreateAsync(culture);
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        return (harness, shell);
    }

    private static async Task SelectAsync(ShellViewModel shell, string containerDn, params string[] dns)
    {
        await shell.NavigateAsync(ListLocation.ForContainer(containerDn));
        var document = shell.SelectedDocument!;
        document.SelectedItems = new ObservableCollection<object>(dns.Select(d => (object)document.Items.Single(r => r.Dn == d)));
    }

    [Fact]
    public async Task TheCommands_HaveNoShortcut_NamesInBothLanguages_AndTheirPlaces()
    {
        var (harness, shell) = await ConnectedAsync();

        var members = shell.CommandPalette.Find("object.syncMembers")!;
        var tools = shell.CommandPalette.Find("tools.groupSync")!;

        Assert.Equal(L.CommandCategories.Object, members.CategoryKey);
        Assert.Equal(L.CommandCategories.Tools, tools.CategoryKey);
        Assert.All([members, tools], d => Assert.Equal(string.Empty, d.Shortcut));
        Assert.Same(shell.SynchronizeMembersCommand, members.Command);
        Assert.Same(shell.ShowGroupSyncCommand, tools.Command);
        Assert.Equal("Synchronise members…", harness.Localizer[members.TitleKey]);
        Assert.Equal("Synchronise group members…", harness.Localizer[tools.TitleKey]);
        var polish = new ResxLocalizer(CultureInfo.GetCultureInfo("pl-PL"));
        Assert.Equal("Synchronizuj członków…", polish[members.TitleKey]);
        Assert.Equal("Synchronizacja członków grupy…", polish[tools.TitleKey]);

        var ids = shell.CommandDescriptors.Select(d => d.Id).ToList();
        Assert.Equal(ids.IndexOf("object.copyMemberships") + 1, ids.IndexOf("object.syncMembers"));
        Assert.Equal(ids.IndexOf("tools.basket") + 1, ids.IndexOf("tools.groupSync"));
    }

    [Theory]
    [InlineData("pl-PL", "synchronizuj człon", "object.syncMembers")]
    [InlineData("en-US", "synchronise members", "object.syncMembers")]
    [InlineData("en-US", "synchronise group", "tools.groupSync")]
    public async Task ThePalette_FindsTheCommands(string culture, string query, string expected)
    {
        var (harness, shell) = await ConnectedAsync(CultureInfo.GetCultureInfo(culture));
        await SelectAsync(shell, harness.Company.GroupsOu, harness.Company.GroupIt);

        shell.CommandPalette.FilterText = query;
        shell.CommandPalette.Refresh();

        Assert.Contains(shell.CommandPalette.Results, r => r.Descriptor.Id == expected);
    }

    [Fact]
    public async Task TheCommandOfAGroup_IsEnabledForOneGroupOnly_AndOpensTheWindowForIt()
    {
        var (harness, shell) = await ConnectedAsync();
        await SelectAsync(shell, harness.Company.GroupsOu);
        Assert.False(shell.SynchronizeMembersCommand.CanExecute(null));

        await SelectAsync(shell, harness.Company.GroupsOu, harness.Company.GroupIt, harness.Company.GroupSales);
        Assert.False(shell.SynchronizeMembersCommand.CanExecute(null));

        await SelectAsync(shell, harness.Company.ItOu, harness.Company.JanKowalski);
        Assert.False(shell.SynchronizeMembersCommand.CanExecute(null));

        await SelectAsync(shell, harness.Company.GroupsOu, harness.Company.GroupIt);
        Assert.True(shell.SynchronizeMembersCommand.CanExecute(null));
        await shell.SynchronizeMembersCommand.ExecuteAsync(null);

        Assert.Equal([harness.Company.GroupIt], harness.Dialogs.GroupSyncRequests);
    }

    [Fact]
    public async Task TheCommandOfTheToolsMenu_OpensTheWindowWithoutAGroup_WhateverIsSelected()
    {
        var (harness, shell) = await ConnectedAsync();
        Assert.True(shell.ShowGroupSyncCommand.CanExecute(null));
        await SelectAsync(shell, harness.Company.GroupsOu, harness.Company.GroupIt);

        await shell.ShowGroupSyncCommand.ExecuteAsync(null);

        Assert.Equal([null], harness.Dialogs.GroupSyncRequests);

        await shell.DisconnectCommand.ExecuteAsync(null);
        Assert.False(shell.ShowGroupSyncCommand.CanExecute(null));
        Assert.False(shell.SynchronizeMembersCommand.CanExecute(null));
    }

    [Fact]
    public async Task AWindowOpenedForAGroup_ReadsItWhenItIsInitialized()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = new GroupSyncViewModel(
            bed.Harness.Services, bed.Harness.Engines, bed.Harness.Views, bed.Filters, bed.Basket) { StartGroupDn = bed.Company.GroupIt };
        Assert.False(window.HasGroup);

        await window.InitializeAsync();

        Assert.Equal("GG_IT", window.GroupText);
        Assert.True(window.HasGroup);
    }

    [Fact]
    public async Task AWindowWithoutAGroup_ReadsNothingWhenInitialized()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = bed.Create();

        await window.InitializeAsync();

        Assert.False(window.HasGroup);
        Assert.Empty(bed.Session.Operations);
    }

    [Fact]
    public async Task FindIsNext_UntilTheListWasLookedUp_ThenCompare()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        var changed = new List<string?>();
        window.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.True(window.IsFindNext);
        Assert.False(window.IsCompareNext);

        await ListAsync(window, "jan.kowalski");

        Assert.False(window.IsFindNext);
        Assert.True(window.IsCompareNext);
        Assert.Contains(nameof(GroupSyncViewModel.IsFindNext), changed);
        Assert.Contains(nameof(GroupSyncViewModel.IsCompareNext), changed);

        window.List.Text = "jan.kowalski\nmalgorzata.wojcik";
        await window.List.PendingRead;
        Assert.True(window.IsFindNext);

        window.SourceKind = GroupSyncSourceKind.Container;
        Assert.False(window.IsFindNext);
        Assert.True(window.IsCompareNext);
    }

    [Fact]
    public async Task AfterTheSetup_NeitherFindNorCompareIsNext()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.ComparedAsync("jan.kowalski\nmalgorzata.wojcik");

        Assert.False(window.IsFindNext);
        Assert.False(window.IsCompareNext);
    }

    [Fact]
    public async Task TheSelectedFilter_FollowsTheResultFilter_AndAllIsAnItem()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.ComparedAsync("jan.kowalski\nmalgorzata.wojcik");
        Assert.Null(window.SelectedResultFilter!.Value);

        window.SelectedResultFilter = window.ResultFilters.Single(f => f.Value == GroupSyncRowResult.Remove);
        Assert.Equal(GroupSyncRowResult.Remove, window.ResultFilter);
        Assert.Equal(["Łukasz Wiśniewski"], window.Rows.Select(r => r.Name));

        // A combo box whose items are replaced writes no selection for a moment.
        window.SelectedResultFilter = null;
        Assert.Equal(GroupSyncRowResult.Remove, window.ResultFilter);

        var changed = new List<string?>();
        window.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        window.SelectedResultFilter = window.ResultFilters[0];
        Assert.Null(window.ResultFilter);
        Assert.Contains(nameof(GroupSyncViewModel.SelectedResultFilter), changed);
        Assert.Equal(3, window.Rows.Count);

        // The items are new in another language, and the choice stays.
        window.ResultFilter = GroupSyncRowResult.Keep;
        bed.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));
        Assert.Equal(GroupSyncRowResult.Keep, window.SelectedResultFilter!.Value);
        Assert.StartsWith("Zostaje", window.SelectedResultFilter.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFilterWithoutRows_SaysSo()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.ComparedAsync("jan.kowalski\nmalgorzata.wojcik");
        Assert.Empty(window.RowsEmptyMessage);

        window.ResultFilter = GroupSyncRowResult.LeftAlone;

        Assert.Empty(window.Rows);
        Assert.Equal("No rows for this choice.", window.RowsEmptyMessage);

        window.ResultFilter = null;
        Assert.Empty(window.RowsEmptyMessage);

        window.BackCommand.Execute(null);
        window.SourceKind = GroupSyncSourceKind.Container;
        Assert.Empty(window.RowsEmptyMessage);
    }
}
