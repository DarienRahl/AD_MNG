using System.Globalization;
using System.Windows.Automation;
using System.Windows.Controls;
using AdMng.App.Behaviors;
using AdMng.App.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Filters;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Filters;
using AdMng.Presentation.GroupSync;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Session;
using AdMng.Presentation.Views;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests;

/// <summary>
/// "Synchronise group members" (docs/dev/p3-group-sync.md) through the real window over the fake directory: the group and the
/// source, the comparison with its removal choice and acknowledgement, the change plan executed in the window, a query
/// source, a privileged group and the entry points. The binding-error listener of the host is part of every assertion; the
/// logic is covered by the view model tests.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class GroupSyncWindowTests
{
    [Fact]
    public Task AListIsCompared_TheRemovalIsChosenAndAcknowledged_AndThePlanIsExecuted() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        await context.ConnectAsync();
        var group = context.Company.GroupIt;
        var window = await OpenAsync(context, group);
        var viewModel = window.ViewModel;
        var line = window.PageStatus;

        Assert.Same(line, Assert.Single(UiWait.Descendants<StatusLine>(window)));
        Assert.Equal("Synchronise group members – contoso.test", window.Title);
        Assert.Equal("GG_IT", window.GroupNameText.Text);
        Assert.Equal("contoso.test/Firma/Grupy", window.GroupLocationText.Text);
        Assert.False(window.PrivilegeNote.IsVisible);
        Assert.True(window.SetupPanel.IsVisible);
        Assert.False(window.ComparisonPanel.IsVisible);
        Assert.False(window.PreviewPanel.IsVisible);

        // The list is the body of "Paste a list" with the list's own view model; the window has the one choice of the types.
        Assert.True(window.ListHost.IsVisible);
        Assert.False(window.QueryPanel.IsVisible);
        Assert.Same(viewModel.List, window.ListBody.DataContext);
        Assert.False(window.ListBody.TypesPanel.IsVisible);
        Assert.True(window.TypesPanel.IsVisible);
        Assert.True(window.TypesPanel.IsEnabled);
        Assert.True(window.UsersBox.IsChecked);
        Assert.False(window.ComputersBox.IsChecked);
        Assert.False(window.GroupsBox.IsChecked);
        Assert.False(window.ContactsBox.IsChecked);
        Assert.Equal(GroupSyncSourceKind.List, window.SourceBox.SelectedValue);
        Assert.True(window.SourceBox.IsEnabled);
        Assert.Equal("Entries of the list", AutomationProperties.GetName(window.ListBody.RowsList));

        Assert.True(window.FindButton.IsVisible);
        Assert.True(window.FindButton.IsDefault);
        Assert.False(window.CompareButton.IsDefault);
        Assert.False(window.FindButton.IsEnabled);
        Assert.False(window.CompareButton.IsEnabled);
        Assert.False(window.BackButton.IsVisible);
        Assert.False(window.NextButton.IsVisible);
        Assert.False(window.ExecuteButton.IsVisible);
        Assert.True(window.CloseButton.IsCancel);
        Assert.Equal("Cancel", window.CloseButton.Content);

        window.ListBody.ListText.Text = "jan.kowalski\nmalgorzata.wojcik\nnie.ma.takiego";
        await viewModel.List.PendingRead;
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(window.FindButton.IsEnabled);
        ControlHost.Press(window.FindButton);
        await UiWait.UntilAsync(() => !viewModel.List.IsFinding && viewModel.CompareCommand.CanExecute(null), "the list was looked up");
        await UiTestSupport.WaitForIdleAsync();

        // Looked up: Compare is what comes next.
        Assert.False(window.FindButton.IsDefault);
        Assert.True(window.CompareButton.IsDefault);
        Assert.True(window.CompareButton.IsEnabled);
        ControlHost.Press(window.CompareButton);
        await UiWait.UntilAsync(() => viewModel.IsComparisonStep && window.ComparisonList.Items.Count == 4, "compared");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        Assert.True(window.ComparisonPanel.IsVisible);
        Assert.False(window.SetupPanel.IsVisible);
        Assert.Equal("GG_IT", window.ComparisonGroupText.Text);
        Assert.Same(viewModel.Status.Current, line.Status);
        Assert.Equal(viewModel.Summary, line.Status!.Message);
        Assert.True(window.GapsNote.IsVisible);
        Assert.Equal(["Not found: 1."], window.GapList.Items.Cast<string>());
        Assert.False(window.ComparisonEmptyState.IsVisible);

        // Add, not in the source, staying, unresolved: the state is a picture and a word.
        Assert.Equal(
            [StatusPillKind.Ok, StatusPillKind.Attention, StatusPillKind.Info, StatusPillKind.Error],
            Enumerable.Range(0, 4).Select(i => Pill(window, i).Kind));
        Assert.Equal(["To add", "Not in the source", "Stays", "Unresolved"], Enumerable.Range(0, 4).Select(i => Pill(window, i).Text));

        // The filter by result.
        Assert.Equal(viewModel.ResultFilters.Count, window.ResultFilterBox.Items.Count);
        Assert.Same(viewModel.ResultFilters[0], window.ResultFilterBox.SelectedItem);
        window.ResultFilterBox.SelectedItem = viewModel.ResultFilters.Single(f => f.Value == GroupSyncRowResult.LeftAlone);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Empty(window.ComparisonList.Items);
        Assert.True(window.ComparisonEmptyState.IsVisible);
        window.ResultFilterBox.SelectedItem = viewModel.ResultFilters[0];
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(4, window.ComparisonList.Items.Count);

        // A language change rebuilds the filter's items: the chosen one stays chosen.
        var localizer = context.Services.GetRequiredService<ILocalizer>();
        localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));
        await UiTestSupport.WaitForIdleAsync();
        Assert.Same(viewModel.ResultFilters[0], window.ResultFilterBox.SelectedItem);
        localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));
        await UiTestSupport.WaitForIdleAsync();
        Assert.Same(viewModel.ResultFilters[0], window.ResultFilterBox.SelectedItem);

        // Removing is off; with an unresolved entry it also takes the acknowledgement.
        Assert.False(window.RemoveMissingBox.IsChecked);
        Assert.True(window.RemoveMissingBox.IsEnabled);
        Assert.Equal("Remove the members that are not in the source (1)", window.RemoveMissingBox.Content);
        Assert.False(window.AcknowledgeBox.IsVisible);
        Assert.True(window.NextButton.IsEnabled);
        Assert.True(window.NextButton.IsDefault);
        window.RemoveMissingBox.IsChecked = true;
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(window.RemovalNoteHost.IsVisible);
        Assert.True(window.AcknowledgeBox.IsVisible);
        Assert.False(window.AcknowledgeBox.IsChecked);
        Assert.False(window.NextButton.IsEnabled);
        window.AcknowledgeBox.IsChecked = true;
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(window.NextButton.IsEnabled);

        ControlHost.Press(window.NextButton);
        await UiWait.UntilAsync(() => viewModel.IsPreviewStep && window.PreviewBody.RowsList.Items.Count > 0, "the plan is shown");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var preview = Assert.IsType<ChangePlanPreviewViewModel>(viewModel.Preview);

        // The window's one line is the preview's; no button is the default button: Enter executes nothing.
        Assert.True(window.PreviewPanel.IsVisible);
        Assert.False(window.ComparisonPanel.IsVisible);
        Assert.Same(preview.Status.Current, line.Status);
        Assert.Equal(preview.ChangeTitle, window.ChangeTitleText.Text);
        Assert.Equal("Synchronise the members of GG_IT", window.ChangeTitleText.Text);
        Assert.Equal(preview.Rows.Count, window.PreviewBody.RowsList.Items.Count);
        Assert.True(window.ExecuteButton.IsVisible);
        Assert.False(window.ExecuteButton.IsDefault);
        Assert.False(window.NextButton.IsDefault);
        Assert.False(window.CompareButton.IsDefault);
        Assert.Same(preview.ExecuteCommand, window.ExecuteButton.Command);
        Assert.Same(preview.Status.CancelCommand, window.ExecuteButton.CancelCommand);
        Assert.True(window.BackButton.IsVisible);
        Assert.False(window.UndoButton.IsVisible);
        Assert.Equal("Close", window.CloseButton.Content);
        Assert.Empty(context.Directory.Session.Writes);

        ControlHost.Press(window.ExecuteButton);
        await UiWait.UntilAsync(() => preview.IsResultsStep, "the members were changed");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(
            new[] { context.Company.JanKowalski, context.Company.MalgorzataWojcik }.Order(StringComparer.Ordinal),
            context.Directory.Session.GetValues(group, Attr.Member).Order(StringComparer.Ordinal));
        Assert.Same(window.PreviewBody.ResultsTab, window.PreviewBody.PreviewTabs.SelectedItem);
        Assert.False(window.ExecuteButton.IsVisible);
        Assert.True(window.UndoButton.IsVisible);

        // The comparison is old after an execution: Back leads to the setup.
        ControlHost.Press(window.BackButton);
        await UiWait.UntilAsync(() => viewModel.IsSetupStep && window.SetupPanel.IsVisible, "the setup again");
        Assert.False(viewModel.HasComparison);

        var closed = false;
        window.Closed += (_, _) => closed = true;
        ControlHost.Press(window.CloseButton);
        await UiWait.UntilAsync(() => closed, "the window closed");
        context.AssertHealthy();
    });

    [Fact]
    public Task AQuerySource_ShowsItsChoices_AndIsCompared() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        await context.ConnectAsync();
        var domain = context.Services.GetRequiredService<ISessionManager>().Current!.Info.DefaultNamingContext;
        await context.Services.GetRequiredService<ViewLibrary>().SaveViewAsync(
            new SavedView { Id = "sales", Name = "Sprzedaż", BaseDn = SavedView.ToPortableDn(context.Company.SalesOu, domain) });
        await context.Services.GetRequiredService<FilterLibrary>().SaveAsync(new SavedFilter
        {
            Id = "warszawa",
            Name = "Warszawa",
            Definition = FilterDefinition.Of(new FilterCondition(Attr.City, FilterOperator.Equals, "Warszawa")),
        });
        var window = await OpenAsync(context, context.Company.GroupIt);
        var viewModel = window.ViewModel;

        window.SourceBox.SelectedValue = GroupSyncSourceKind.Container;
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(viewModel.IsContainerSource);
        Assert.False(window.ListHost.IsVisible);
        Assert.False(window.FindButton.IsVisible);
        Assert.True(window.QueryPanel.IsVisible);
        Assert.True(window.ContainerPanel.IsVisible);
        Assert.False(window.SavedViewPanel.IsVisible);
        Assert.Equal("(not chosen)", window.ContainerText.Text);
        Assert.Equal(2, window.ScopeBox.Items.Count);
        Assert.Equal(SearchScope.Subtree, window.ScopeBox.SelectedValue);
        Assert.True(window.SavedFilterPanel.IsVisible);
        var filter = Assert.Single(UiWait.Descendants<CheckBox>(window.SavedFilterList));
        Assert.Equal("Warszawa", filter.Content);
        Assert.False(filter.IsChecked);
        Assert.False(window.EnabledOnlyBox.IsChecked);
        Assert.False(window.CompareButton.IsEnabled);
        Assert.True(window.CompareButton.IsDefault);
        Assert.False(window.FilterErrorNote.IsVisible);

        window.FilterBox.Text = "(cn=*";
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(window.FilterErrorNote.IsVisible);
        window.FilterBox.Text = string.Empty;
        await UiTestSupport.WaitForIdleAsync();
        Assert.False(window.FilterErrorNote.IsVisible);

        // The container picker is modal; its answer is what the view model holds.
        viewModel.ContainerDn = context.Company.SalesOu;
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal("contoso.test/Firma/Pracownicy/Sprzedaż", window.ContainerText.Text);
        Assert.True(window.CompareButton.IsEnabled);

        // The saved filter narrows the container to the one of its users who works in Warsaw.
        filter.IsChecked = true;
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(viewModel.SavedFilterChoices.Single().IsSelected);
        ControlHost.Press(window.CompareButton);
        await UiWait.UntilAsync(() => viewModel.IsComparisonStep && window.ComparisonList.Items.Count > 0, "compared");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(1, viewModel.AddCount);
        Assert.Equal(2, viewModel.RemoveCount);
        Assert.False(window.GapsNote.IsVisible);
        Assert.False(window.RemovalNoteHost.IsVisible);
        Assert.False(window.ComparisonPrivilegeNote.IsVisible);

        // Back keeps the choices; the other query source shows the saved views.
        ControlHost.Press(window.BackButton);
        await UiWait.UntilAsync(() => viewModel.IsSetupStep && window.SetupPanel.IsVisible, "the setup again");
        window.SourceBox.SelectedValue = GroupSyncSourceKind.SavedView;
        await UiTestSupport.WaitForIdleAsync();
        Assert.False(window.ContainerPanel.IsVisible);
        Assert.True(window.SavedViewPanel.IsVisible);
        Assert.Single(window.SavedViewBox.Items.Cast<object>());
        Assert.False(window.CompareButton.IsEnabled);

        // Choosing a saved view and comparing it: it has no filter, so all three of its users are to be added.
        window.SavedViewBox.SelectedValue = "sales";
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal("sales", viewModel.SelectedViewId);
        Assert.True(window.CompareButton.IsEnabled);
        ControlHost.Press(window.CompareButton);
        await UiWait.UntilAsync(() => viewModel.IsComparisonStep && window.ComparisonList.Items.Count > 0, "the saved view was compared");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(3, viewModel.AddCount);
        Assert.Equal(2, viewModel.RemoveCount);
        context.AssertHealthy();

        window.Close();
        await UiTestSupport.WaitForIdleAsync();
        context.AssertHealthy();
    });

    [Fact]
    public Task APrivilegedGroup_IsWarnedOf_InBothLanguages() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync("pl");
        await context.ConnectAsync();
        var window = await OpenAsync(context, context.Directory.DomainAdminsDn);

        Assert.Equal("Synchronizacja członków grupy – contoso.test", window.Title);
        Assert.Equal("Domain Admins", window.GroupNameText.Text);
        Assert.True(window.PrivilegeNote.IsVisible);
        Assert.Contains("uprzywilejowana", window.ViewModel.PrivilegeWarning, StringComparison.Ordinal);
        Assert.Contains(UiWait.Descendants<TextBlock>(window.PrivilegeNote), t => t.Text == window.ViewModel.PrivilegeWarning);
        context.AssertHealthy();

        window.Close();
        await UiTestSupport.WaitForIdleAsync();
        context.AssertHealthy();
    });

    [Fact]
    public Task TheCommands_AreInTheMenus_AndOpenTheWindowForTheGroupOrWithoutOne() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        await context.ConnectAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        var shell = main.Shell;
        await shell.InitializeAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(context.Company.GroupsOu));
        await UiTestSupport.WaitForIdleAsync();
        var document = shell.SelectedDocument!;
        document.SelectedItem = document.Items.Single(r => r.Dn == context.Company.GroupIt);

        // The context menu of the group, the Action menu, the Tools menu and the palette.
        var list = main.SelectedListView!.ListControl;
        var menu = list.ContextMenu!;
        menu.PlacementTarget = list;
        menu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync();
        var item = Assert.Single(menu.Items.OfType<MenuItem>(), i => CommandMenu.GetId(i) == "object.syncMembers");
        Assert.Same(shell.SynchronizeMembersCommand, item.Command);
        Assert.Equal("Synchronise members…", item.Header);
        Assert.True(item.IsEnabled);
        menu.IsOpen = false;
        var ids = AllMenuItems(main.MainMenu).Select(CommandMenu.GetId).ToList();
        Assert.Contains("object.syncMembers", ids);
        Assert.Contains("tools.groupSync", ids);
        Assert.Equal(ids.IndexOf("tools.basket") + 1, ids.IndexOf("tools.groupSync"));
        Assert.NotNull(shell.CommandPalette.Find("object.syncMembers"));
        Assert.NotNull(shell.CommandPalette.Find("tools.groupSync"));

        // DriveModalAsync gives up quietly when no window opens: each callback says that it ran.
        var opened = 0;
        var forGroup = UiWait.DriveModalAsync<GroupSyncWindow>(async window =>
        {
            opened++;
            await UiWait.InitializedAsync(window.Initialization);
            Assert.Same(main, window.Owner);
            Assert.Equal("Synchronise group members – contoso.test", window.Title);
            Assert.Equal("GG_IT", window.ViewModel.GroupText);
        });
        await shell.SynchronizeMembersCommand.ExecuteAsync(null);
        await forGroup;
        Assert.Equal(1, opened);

        var withoutGroup = UiWait.DriveModalAsync<GroupSyncWindow>(async window =>
        {
            opened++;
            await UiWait.InitializedAsync(window.Initialization);
            await UiTestSupport.WaitForIdleAsync();
            Assert.False(window.ViewModel.HasGroup);
            Assert.Equal("(not chosen)", window.GroupNameText.Text);
            Assert.False(window.GroupLocationText.IsVisible);
            Assert.True(window.PickGroupButton.IsEnabled);
        });
        await shell.ShowGroupSyncCommand.ExecuteAsync(null);
        await withoutGroup;
        Assert.Equal(2, opened);
        context.AssertHealthy();
    });

    // ---- Helpers ------------------------------------------------------------------------------------------------

    private static async Task<GroupSyncWindow> OpenAsync(UiTestContext context, string? groupDn)
    {
        var viewModel = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateGroupSync(groupDn);
        var window = (GroupSyncWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(viewModel);
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        return window;
    }

    private static StatusPill Pill(GroupSyncWindow window, int index)
    {
        window.ComparisonList.UpdateLayout();
        var row = Assert.IsType<ListViewItem>(window.ComparisonList.ItemContainerGenerator.ContainerFromIndex(index));
        return Assert.Single(UiWait.Descendants<StatusPill>(row));
    }

    private static IEnumerable<MenuItem> AllMenuItems(ItemsControl root)
    {
        foreach (var item in root.Items.OfType<MenuItem>())
        {
            yield return item;
            foreach (var child in AllMenuItems(item))
            {
                yield return child;
            }
        }
    }
}
