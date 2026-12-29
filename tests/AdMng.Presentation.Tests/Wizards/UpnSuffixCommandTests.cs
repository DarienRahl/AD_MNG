using System.Collections.ObjectModel;
using System.Globalization;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.TestDoubles;
using AdMng.Presentation.Views;

namespace AdMng.Presentation.Tests.Wizards;

/// <summary>
/// The entry points of the UPN suffix change (docs/dev/p3-wizards.md 9): <c>object.changeUpnSuffix</c> (a selection with
/// users, a container or the container shown) and <c>object.changeMemberUpnSuffix</c> (the members of the one group
/// selected), category Object, no shortcut, and the source the window is opened with from where it was asked for.
/// </summary>
public sealed class UpnSuffixCommandTests
{
    private const string Masowe = "OU=Masowe,DC=contoso,DC=test";

    [Fact]
    public async Task TheCommands_AreObjectCommands_WithNoShortcut()
    {
        var harness = await B2Harness.CreateAsync();
        var shell = harness.CreateShell();

        var accounts = shell.CommandPalette.Find("object.changeUpnSuffix")!;
        var members = shell.CommandPalette.Find("object.changeMemberUpnSuffix")!;

        Assert.All([accounts, members], d =>
        {
            Assert.Equal(L.CommandCategories.Object, d.CategoryKey);
            Assert.Equal(string.Empty, d.Shortcut);
        });
        Assert.Same(shell.ChangeUpnSuffixCommand, accounts.Command);
        Assert.Same(shell.ChangeMemberUpnSuffixCommand, members.Command);
        Assert.Equal("Change UPN suffix...", harness.Localizer[accounts.TitleKey]);
        Assert.Equal("Change UPN suffix of group members...", harness.Localizer[members.TitleKey]);
        Assert.Equal("Change UPN suffix of members...", harness.Localizer[members.MenuTitleKey!]);
    }

    [Theory]
    [InlineData("pl-PL", "sufiks upn", "object.changeUpnSuffix")]
    [InlineData("en-US", "upn suffix", "object.changeUpnSuffix")]
    public async Task ThePalette_FindsTheCommand(string culture, string query, string id)
    {
        var (_, shell) = await ConnectedAsync(CultureInfo.GetCultureInfo(culture));

        shell.CommandPalette.FilterText = query;
        shell.CommandPalette.Refresh();

        Assert.Contains(shell.CommandPalette.Results, r => r.Descriptor.Id == id);
    }

    [Fact]
    public async Task WithNothingSelected_TheContainerShown_IsTheSource_AndATreeNodeSaysItsOwn()
    {
        var (harness, shell) = await ConnectedAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.ItOu));
        Assert.True(shell.ChangeUpnSuffixCommand.CanExecute(null));

        await shell.ChangeUpnSuffixCommand.ExecuteAsync(null);
        await shell.ChangeUpnSuffixCommand.ExecuteAsync(harness.Company.SalesOu);

        var sources = harness.Dialogs.UpnStarts.Select(s => Assert.IsType<ExtractionSource.Query>(s.Source)).ToList();
        Assert.Equal(harness.Company.ItOu, sources[0].BaseDn, ignoreCase: true);
        Assert.Equal(harness.Company.SalesOu, sources[1].BaseDn);
        Assert.All(sources, s => Assert.Equal(SearchScope.Subtree, s.Scope));
    }

    [Fact]
    public async Task ASelectionWithUsers_IsTheList_InItsOrder_AndOneContainerStandsForItself()
    {
        var (harness, shell) = await ConnectedAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.EmployeesOu));
        var document = shell.SelectedDocument!;
        document.SelectedItem = document.Items.Single(r => r.Dn == harness.Company.SalesOu);

        await shell.ChangeUpnSuffixCommand.ExecuteAsync(null);

        var container = Assert.IsType<ExtractionSource.Query>(Assert.Single(harness.Dialogs.UpnStarts).Source);
        Assert.Equal(harness.Company.SalesOu, container.BaseDn);

        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.ItOu));
        document = shell.SelectedDocument!;
        var first = document.Items[0];
        var second = document.Items[1];
        document.SelectedItems = new ObservableCollection<object> { second, first };

        await shell.ChangeUpnSuffixCommand.ExecuteAsync(null);

        var selection = Assert.IsType<ExtractionSource.Objects>(harness.Dialogs.UpnStarts[^1].Source);
        Assert.Equal([first.Dn, second.Dn], selection.DistinguishedNames);
    }

    [Fact]
    public async Task OnlyAccountsWithALogonNameSuffix_AreASource()
    {
        var (harness, shell) = await ConnectedAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.ComputersOu));
        var document = shell.SelectedDocument!;

        document.SelectedItem = document.Items.Single(r => r.Dn == harness.Company.Computer1);
        Assert.False(shell.ChangeUpnSuffixCommand.CanExecute(null));
        Assert.False(shell.ChangeMemberUpnSuffixCommand.CanExecute(null));

        // A container of the tree is its own source all the same.
        Assert.True(shell.ChangeUpnSuffixCommand.CanExecute(harness.Company.ItOu));

        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.GroupsOu));
        document = shell.SelectedDocument!;
        document.SelectedItem = document.Items.Single(r => r.Dn == harness.Company.GroupIt);
        Assert.False(shell.ChangeUpnSuffixCommand.CanExecute(null));
        Assert.True(shell.ChangeMemberUpnSuffixCommand.CanExecute(null));

        await shell.ChangeMemberUpnSuffixCommand.ExecuteAsync(null);

        var members = Assert.IsType<ExtractionSource.GroupMembers>(Assert.Single(harness.Dialogs.UpnStarts).Source);
        Assert.Equal(harness.Company.GroupIt, members.GroupDn);
        Assert.True(members.Nested);

        // Not for two groups.
        document.SelectedItems = new ObservableCollection<object>
        {
            document.Items.Single(r => r.Dn == harness.Company.GroupIt),
            document.Items.Single(r => r.Dn == harness.Company.GroupSales),
        };
        Assert.False(shell.ChangeMemberUpnSuffixCommand.CanExecute(null));
    }

    [Fact]
    public async Task AViewThatShowsNoContainer_IsNoSourceWithoutASelection_ButItsRowsAre()
    {
        var (harness, shell) = await ConnectedAsync();
        var domain = harness.Session.Info.DefaultNamingContext;
        var builtIn = BuiltInViews.All[0];
        await shell.NavigateAsync(builtIn.ToLocation(harness.Localizer, domain, harness.Time.GetUtcNow(), QuickFilterDays.From(harness.Settings.Current)));

        Assert.False(shell.ChangeUpnSuffixCommand.CanExecute(null));
        await shell.ChangeUpnSuffixCommand.ExecuteAsync(null);
        Assert.Empty(harness.Dialogs.UpnStarts);
    }

    [Fact]
    public async Task WithoutAConnection_NeitherCommandCanRun()
    {
        var (harness, shell) = await ConnectedAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.GroupsOu));
        var document = shell.SelectedDocument!;
        document.SelectedItem = document.Items.Single(r => r.Dn == harness.Company.GroupIt);
        Assert.True(shell.ChangeMemberUpnSuffixCommand.CanExecute(null));

        await shell.DisconnectCommand.ExecuteAsync(null);

        Assert.False(shell.ChangeUpnSuffixCommand.CanExecute(null));
        Assert.False(shell.ChangeUpnSuffixCommand.CanExecute(harness.Company.ItOu));
        Assert.False(shell.ChangeMemberUpnSuffixCommand.CanExecute(null));
    }

    /// <summary>In a very large container the rows that are still loading are no objects yet: they are left out, and said.</summary>
    [Fact]
    public async Task RowsStillLoading_AreLeftOut_WithAWarning_AndAloneAreNoSource()
    {
        var harness = await TestHarness.ConnectedAsync(bulkUsers: 120);
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        var document = shell.SelectedDocument!;
        document.VirtualThreshold = 50;
        document.VirtualPageSize = 10;
        await shell.NavigateAsync(ListLocation.ForContainer(Masowe));
        Assert.True(document.IsVirtual);
        var rows = document.VirtualRows!;
        harness.Directory.HoldVirtualList = _ => new TaskCompletionSource().Task;
        var loaded = rows[0];
        var placeholder = rows[95];
        Assert.False(loaded.IsPlaceholder);
        Assert.True(placeholder.IsPlaceholder);

        document.SelectedItem = placeholder;
        Assert.False(shell.ChangeUpnSuffixCommand.CanExecute(null));

        document.SelectedItems = new List<ObjectRowViewModel> { loaded, placeholder };
        Assert.True(shell.ChangeUpnSuffixCommand.CanExecute(null));
        await shell.ChangeUpnSuffixCommand.ExecuteAsync(null);

        var start = Assert.Single(harness.Dialogs.UpnStarts);
        Assert.Equal([loaded.Dn], Assert.IsType<ExtractionSource.Objects>(start.Source).DistinguishedNames);
        Assert.Contains(harness.Notifications.Items, n => n.Message.StartsWith("Rows still loading were not included: 1.", StringComparison.Ordinal));
    }

    private static async Task<(B2Harness Harness, ShellViewModel Shell)> ConnectedAsync(CultureInfo? culture = null)
    {
        var harness = await B2Harness.CreateAsync(culture);
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        return (harness, shell);
    }
}
