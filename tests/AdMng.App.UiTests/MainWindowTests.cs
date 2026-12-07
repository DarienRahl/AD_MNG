using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using AdMng.App.Behaviors;
using AdMng.App.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Shell;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.App.UiTests;

[Collection(UiTestCollection.Name)]
public sealed class MainWindowTests
{
    [Fact]
    public Task MainWindow_Disconnected_RendersTheEmptyShell() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        var window = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(window);
        await window.Shell.InitializeAsync();
        await UiTestSupport.WaitForIdleAsync();

        Assert.False(window.Shell.IsConnected);
        Assert.Empty(window.Shell.Documents);
        Assert.Contains(window.Shell.Tree.ViewsNode, window.Shell.Tree.Roots);

        // Nothing selected: only the "no selection" hint, not an empty summary (null DataContext → fallback value).
        Assert.Null(window.Shell.SelectedObject);
        Assert.Equal(Visibility.Collapsed, window.DetailsContent.Visibility);

        // The version in the bottom-right corner and the application icon in the title bar.
        Assert.Equal($"v{AppVersion.Version}", window.VersionText.Text);
        Assert.True(window.VersionButton.IsVisible);
        Assert.NotNull(window.Icon);
        context.AssertHealthy();
    });

    [Fact]
    public Task MainWindow_Connected_ShowsTheSampleCompany_WithoutBindingErrors() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        await context.ConnectAsync();
        var window = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(window);
        await window.Shell.InitializeAsync();
        await UiTestSupport.WaitForIdleAsync();

        var shell = window.Shell;
        Assert.True(shell.IsConnected);
        Assert.NotNull(shell.Tree.DomainNode);
        Assert.True(shell.Tree.DomainNode!.ChildrenLoaded);
        var document = Assert.IsType<ObjectListViewModel>(Assert.Single(shell.Documents));
        Assert.NotEmpty(document.Items);
        Assert.NotNull(window.SelectedListView);
        Assert.Equal(Visibility.Collapsed, window.DetailsContent.Visibility);

        // Open the IT OU (users with Polish names), select everything, then a single user (details pane).
        await shell.NavigateAsync(ListLocation.ForContainer(context.Company.ItOu));
        await UiTestSupport.WaitForIdleAsync();
        var list = window.SelectedListView!;
        Assert.Equal(2, document.Items.Count);
        list.ListControl.SelectAll();
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(2, document.Selection.Count);
        Assert.Equal(2, shell.SelectedObject?.Count);

        // After SelectAll the first row already is the SelectedItem: clear the selection so that selecting it is a change.
        list.ListControl.UnselectAll();
        list.ListControl.SelectedItem = document.Items[0];
        await Task.Delay(400);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Single(document.Selection);
        Assert.Equal(document.Items[0].Name, shell.SelectedObject?.Name);
        Assert.Equal(Visibility.Visible, window.DetailsContent.Visibility);

        // A second tab, the command palette, the filter chips toggle and the details pane toggle.
        await shell.NewTabCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(2, shell.Documents.Count);
        shell.CommandPalette.OpenCommand.Execute(null);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(Visibility.Visible, window.PaletteLayer.Visibility);
        shell.CommandPalette.FilterText = "odśw";
        await UiTestSupport.WaitForIdleAsync();
        shell.CommandPalette.CloseCommand.Execute(null);
        Assert.True(window.FilterToggle.IsChecked);
        await shell.ToggleFilterChipsCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync();
        Assert.False(window.FilterToggle.IsChecked);
        Assert.False(window.FiltersMenuItem.IsChecked);
        Assert.False(ViewState.GetShowFilterChips(window));
        await shell.ToggleDetailsPaneCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(Visibility.Collapsed, window.DetailsPane.Visibility);

        context.AssertHealthy();
    });

    [Fact]
    public Task MainWindow_DetailsPane_ShowsLabelsAsCaptionsAboveFullWidthValues() => WpfTestHost.RunAsync(async () =>
    {
        // Polish labels such as "Nazwa logowania (starsza niż Windows 2000)" are long and the pane is narrow: a label
        // column would leave the values ~110 px. The label is a caption above its value, the value gets the full width.
        await using var context = await UiTestContext.CreateAsync("pl");
        await context.ConnectAsync();
        var window = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(window);
        await window.Shell.InitializeAsync();
        await window.Shell.NavigateAsync(ListLocation.ForContainer(context.Company.ItOu));
        await UiTestSupport.WaitForIdleAsync();
        var document = window.Shell.SelectedDocument!;
        window.SelectedListView!.ListControl.SelectedItem = document.Items[0];
        await UiWait.UntilAsync(() => window.DetailsContent.Visibility == Visibility.Visible, "details pane shown");
        await UiTestSupport.WaitForIdleAsync();

        var labels = UiWait.Descendants<TextBlock>(window.DetailsContent)
            .Where(t => t.DataContext is SummaryField field && t.Text == field.Label)
            .ToList();
        Assert.NotEmpty(labels);
        Assert.Contains(labels, t => t.Text.Length > 20);
        Assert.All(labels, t => Assert.Null(LayoutInformation.GetLayoutClip(t)));

        var content = window.DetailsContent;
        var values = UiWait.Descendants<TextBox>(content).Where(t => t.DataContext is SummaryField).ToList();
        Assert.Equal(labels.Count, values.Count);
        foreach (var label in labels)
        {
            var value = values.Single(t => ReferenceEquals(t.DataContext, label.DataContext));
            var labelBounds = BoundsIn(label, content);
            var valueBounds = BoundsIn(value, content);
            Assert.True(labelBounds.Bottom <= valueBounds.Top + 0.5, $"'{label.Text}' is above its value");
            Assert.Equal(labelBounds.Left, valueBounds.Left, 0.5);

            // The value and its copy button fill the entry's width (no label column next to the value).
            var row = (FrameworkElement)VisualTreeHelper.GetParent(value);
            var entry = (FrameworkElement)VisualTreeHelper.GetParent(label);
            Assert.Same(entry, VisualTreeHelper.GetParent(row));
            Assert.Equal(entry.ActualWidth, row.ActualWidth, 0.5);
            Assert.Equal(BoundsIn(row, content).Left, valueBounds.Left, 0.5);
        }

        // Location and DN: the same caption-above-value entries, values at the same left edge.
        Assert.Equal(BoundsIn(labels[0], content).Left, BoundsIn(window.DetailsDnText, content).Left, 0.5);
        context.AssertHealthy();
    });

    [Fact]
    public Task MainWindow_GlobalSearch_ShowsSuggestions_AndOpensAllResults() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        await context.ConnectAsync();
        var window = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(window);
        await window.Shell.InitializeAsync();
        await UiTestSupport.WaitForIdleAsync();

        var shell = window.Shell;
        shell.SearchText = "Kowal";
        await Task.Delay(700);
        await UiTestSupport.WaitForIdleAsync();
        Assert.NotEmpty(shell.SearchSuggestions);

        await shell.ShowAllSearchResultsCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(ListLocationKind.Search, shell.SelectedDocument?.Location?.Kind);
        Assert.NotEmpty(shell.SelectedDocument!.Items);
        context.AssertHealthy();
    });

    [Fact]
    public Task MainWindow_InlineRename_OpensTheEditorOverTheNameCell() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        await context.ConnectAsync();
        var window = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(window);
        await window.Shell.InitializeAsync();
        await window.Shell.NavigateAsync(ListLocation.ForContainer(context.Company.AccountingOu));
        await UiTestSupport.WaitForIdleAsync();

        var document = window.Shell.SelectedDocument!;
        var list = window.SelectedListView!;
        list.ListControl.SelectedItem = document.Items[0];
        await UiTestSupport.WaitForIdleAsync();
        window.Shell.BeginRenameCommand.Execute(null);
        await UiTestSupport.WaitForIdleAsync();

        Assert.True(list.IsRenaming);
        Assert.Equal(Visibility.Visible, list.RenameEditor.Visibility);
        Assert.Equal(document.Items[0].Name, list.RenameEditor.Text);
        context.AssertHealthy();
    });

    [Fact]
    public Task MainWindow_MenusAndToolbar_ResolveEveryCommandId_AndShortcuts() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        await context.ConnectAsync();
        var window = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(window);
        await window.Shell.InitializeAsync();
        await UiTestSupport.WaitForIdleAsync();

        var elements = LogicalDescendants(window).OfType<FrameworkElement>()
            .Concat(LogicalDescendants(window.SelectedListView!.ListControl.ContextMenu).OfType<FrameworkElement>())
            .Where(e => CommandMenu.GetId(e) is not null)
            .ToList();
        Assert.True(elements.Count > 40);
        Assert.All(elements, e => Assert.True(CommandMenu.Apply(e, window.Shell), $"Unknown command id {CommandMenu.GetId(e)}"));

        // Every descriptor shortcut became a key binding (object commands on the document area).
        var gestures = window.InputBindings.OfType<KeyBinding>()
            .Concat(window.DocumentHost.InputBindings.OfType<KeyBinding>())
            .Select(b => (b.Key, b.Modifiers))
            .ToHashSet();
        foreach (var descriptor in window.Shell.CommandDescriptors.Where(d => d.Shortcut.Length > 0))
        {
            var gesture = ShortcutText.TryParse(descriptor.Shortcut);
            Assert.NotNull(gesture);
            Assert.Contains((gesture!.Key, gesture.Modifiers), gestures);
        }

        context.AssertHealthy();
    });

    [Fact]
    public Task MainWindow_TreeContextMenu_HasActionsForContainersAndViews() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        await context.ConnectAsync();
        var window = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(window);
        await window.Shell.InitializeAsync();
        await UiTestSupport.WaitForIdleAsync();

        var views = context.Services.GetRequiredService<Presentation.Views.ViewLibrary>();
        var dialogs = context.Services.GetRequiredService<Presentation.Services.IDialogService>();
        var domain = window.Shell.Tree.DomainNode!;
        var containerMenu = TreeMenu.Create(domain, window.Shell, views, dialogs);
        var newMenu = Assert.Single(containerMenu.OfType<MenuItem>(), item => item.Items.Count == 6);

        // "New" creates in the right-clicked container, not in the current tab's (the five kinds and "Wiele kont…").
        Assert.All(newMenu.Items.OfType<MenuItem>(), item =>
        {
            Assert.Equal(domain.Dn, item.CommandParameter);
            Assert.True(item.Command.CanExecute(item.CommandParameter));
        });
        Assert.NotEmpty(TreeMenu.Create(window.Shell.Tree.ViewsNode, window.Shell, views, dialogs));

        // The built-in quick filter folder offers nothing (views are opened by clicking them).
        var quickFilters = window.Shell.Tree.ViewsNode.Children.OfType<FolderNodeViewModel>().First();
        Assert.Empty(TreeMenu.Create(quickFilters, window.Shell, views, dialogs));
        context.AssertHealthy();
    });

    [Fact]
    public Task MainWindow_NewCommands_SayWhyTheyAreDisabled_WhereCreatingIsNotPermitted() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        context.Directory.Session.SetPermissions(context.Company.ItOu, new EffectivePermissions
        {
            IsKnown = true,
            CreatableChildClasses = new HashSet<string>(["user"], StringComparer.OrdinalIgnoreCase),
        });
        await context.ConnectAsync();
        var window = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(window);
        await window.Shell.InitializeAsync();
        await window.Shell.NavigateAsync(ListLocation.ForContainer(context.Company.ItOu));
        await UiWait.UntilAsync(() => !window.Shell.NewGroupCommand.CanExecute(null), "New Group disabled in OU=IT");
        await UiTestSupport.WaitForIdleAsync();

        var localizer = context.Services.GetRequiredService<ILocalizer>();
        var buttons = LogicalDescendants(window).OfType<Button>()
            .Where(b => CommandMenu.GetId(b) is "new.user" or "new.group")
            .ToDictionary(b => CommandMenu.GetId(b)!);
        Assert.True(buttons["new.user"].IsEnabled);
        Assert.Equal(ShortcutText.WithShortcut(localizer[L.Commands.NewUser], "Ctrl+Shift+U"), buttons["new.user"].ToolTip);
        Assert.False(buttons["new.group"].IsEnabled);
        Assert.Equal(localizer.Format(L.Permissions.CannotCreate, localizer[DisplayNames.ObjectKindKey(ObjectKind.Group)]), buttons["new.group"].ToolTip);

        // The tree's context menu reads the permissions of the clicked container.
        var it = await window.Shell.Tree.ExpandToAsync(context.Company.ItOu, select: false);
        var views = context.Services.GetRequiredService<Presentation.Views.ViewLibrary>();
        var dialogs = context.Services.GetRequiredService<IDialogService>();
        var newMenu = Assert.Single(TreeMenu.Create(it!, window.Shell, views, dialogs).OfType<MenuItem>(), item => item.Items.Count == 6);
        var items = newMenu.Items.OfType<MenuItem>().ToList();
        await UiWait.UntilAsync(() => !items[1].Command.CanExecute(items[1].CommandParameter), "New Group disabled in the tree menu");
        Assert.True(items[0].Command.CanExecute(items[0].CommandParameter));
        context.AssertHealthy();
    });

    [Fact]
    public Task MainWindow_FollowsThemeAndLanguageSwitchesAtRuntime() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        await context.ConnectAsync();
        var window = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(window);
        await window.Shell.InitializeAsync();
        await UiTestSupport.WaitForIdleAsync();

        var appearance = context.Services.GetRequiredService<AppearanceService>();
        var theme = context.Services.GetRequiredService<ThemeService>();
        var localizer = context.Services.GetRequiredService<ILocalizer>();
        try
        {
            await appearance.SetThemeCommand.ExecuteAsync(ThemePreference.Dark);
            await UiTestSupport.WaitForIdleAsync();
            Assert.Equal(ThemePreference.Dark, theme.Current);
            Assert.Equal("Theme", window.ThemeMenu.Header);

            await appearance.SetLanguageCommand.ExecuteAsync("pl");
            await UiTestSupport.WaitForIdleAsync();
            Assert.Equal("pl-PL", localizer.Culture.Name);
            // The domain first (several connection windows may be open), then the account and the application.
            Assert.StartsWith(@"contoso.test – CONTOSO\Administrator – ", window.Title, StringComparison.Ordinal);
            Assert.EndsWith(" – Sternik AD", window.Title, StringComparison.Ordinal);

            // The title names the product in both languages (RN-D5), so a text of the window proves the switch: the View
            // menu's Theme item is a live Tr binding ("Theme" above, before the switch).
            Assert.Equal("Motyw", window.ThemeMenu.Header);
            Assert.Equal(localizer[L.Settings.Theme], window.ThemeMenu.Header);
        }
        finally
        {
            // The theme is process wide: leave it as the other tests expect it.
            await appearance.SetThemeCommand.ExecuteAsync(ThemePreference.System);
            await UiTestSupport.WaitForIdleAsync();
        }

        Assert.Equal(ThemePreference.System, theme.Current);
        context.AssertHealthy();
    });

    [Fact]
    public Task MainWindow_ClosingWhileAnOperationRuns_AsksAfterTheClosingEvent_StopsIt_ThenCloses() => WpfTestHost.RunAsync(async () =>
    {
        // Close() inside the Closing event throws in WPF: the question and the second Close() must come after it.
        var dialogs = new ScriptedDialogService();
        dialogs.CloseAnswers.Enqueue(CloseAnswer.StopAndClose);
        await using var context = await UiTestContext.CreateAsync(
            configure: services => services.Replace(ServiceDescriptor.Singleton<IDialogService>(dialogs)));
        var window = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(window);
        await window.Shell.InitializeAsync();
        var (activity, execution) = window.Shell.Activities.Start("Zmiana nazw", 1, async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException("unreachable");
        });
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(window.Shell.Activities.HasRunning);

        window.Close();
        Assert.True(window.IsVisible);
        await UiTestSupport.WaitForIdleAsync();

        // One question, about the operation of the connection; Stop and close stops it and the window closes once it ended.
        Assert.False(Assert.Single(dialogs.CloseQuestions).CanContinue);
        Assert.True(activity.IsCancelling);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => execution);
        await activity.Completion;
        await UiWait.UntilAsync(() => !window.IsVisible, "the window closed after the operation ended");
        Assert.Empty(dialogs.Confirmations);
        context.AssertHealthy();
    });

    [Fact]
    public Task MainWindow_ClosingWhileAnOperationRuns_StaysOpenWhenDeclined() => WpfTestHost.RunAsync(async () =>
    {
        var dialogs = new ScriptedDialogService();
        await using var context = await UiTestContext.CreateAsync(
            configure: services => services.Replace(ServiceDescriptor.Singleton<IDialogService>(dialogs)));
        var window = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(window);
        await window.Shell.InitializeAsync();
        var (activity, execution) = window.Shell.Activities.Start("Zmiana nazw", 1, async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException("unreachable");
        });
        await UiTestSupport.WaitForIdleAsync();

        // Don't close (also when nothing is queued), twice: the window stays and the operation runs on.
        window.Close();
        await UiTestSupport.WaitForIdleAsync();
        window.Close();
        await UiTestSupport.WaitForIdleAsync();

        Assert.Equal(2, dialogs.CloseQuestions.Count);
        Assert.True(window.IsVisible);
        Assert.False(activity.IsCancelling);
        activity.CancelCommand.Execute(null);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => execution);
        await activity.Completion;
        await UiTestSupport.WaitForIdleAsync();
        context.AssertHealthy();
    });

    /// <summary>
    /// "Group Policy" over the object list says what it is - the picture of a group policy object and the name of the
    /// command (the button used to have no content at all: an empty frame with a tool tip) - and a list that has no
    /// shell behind it (the results of the Find window) has no such button instead of one that does nothing.
    /// </summary>
    [Fact]
    public Task TheGroupPolicyButtonOfTheList_SaysItsName_AndAListWithoutTheShellHasNone() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        await context.ConnectAsync();
        var window = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(window);
        await window.Shell.InitializeAsync();
        await window.Shell.NavigateAsync(ListLocation.ForContainer(context.Company.ItOu));
        await UiTestSupport.WaitForIdleAsync();
        var view = Assert.IsType<ObjectListView>(window.SelectedListView);

        // The main window: the command of the shell, with its picture and its name, between the title and the filter.
        var button = view.GroupPolicyButton;
        Assert.Same(window.Shell.OpenContainerPoliciesCommand, button.Command);
        Assert.True(button.IsVisible);
        Assert.Contains(UiWait.Descendants<TextBlock>(button), text => text.IsVisible && text.Text == "Group Policy");
        var picture = Assert.Single(UiWait.Descendants<ObjectIconView>(button));
        Assert.Equal(ObjectIcon.GroupPolicy, picture.Icon);
        Assert.True(picture.IsVisible);
        Assert.True(button.ActualWidth > 60, $"the button is {button.ActualWidth} wide: it shows no name");
        Assert.True(BoundsIn(button, view).Right <= BoundsIn(view.QuickFilterBox, view).Left, "the button overlaps the quick filter");

        // The Find window: its results are the same view, but nothing gives the button a command - it is not there.
        var find = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateFind(context.Company.EmployeesOu);
        var findWindow = (FindWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(find);
        UiTestSupport.ShowOffScreen(findWindow);
        await UiWait.InitializedAsync(findWindow.Initialization);
        findWindow.NameBox.Text = "Kowalski";
        ControlHost.Press(findWindow.FindNowButton);
        await UiWait.UntilAsync(
            () => find.HasSearched && !find.Results.IsLoading && find.Results.Items.Count > 0,
            "search results");
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(findWindow.ResultsView.IsVisible);
        var none = findWindow.ResultsView.GroupPolicyButton;
        Assert.Null(none.Command);
        Assert.Equal(Visibility.Collapsed, none.Visibility);
        Assert.False(none.IsVisible);

        context.AssertHealthy();
    });

    /// <summary>
    /// The Find window's results are an object list outside the main window: their quick filter row follows the setting of
    /// every connection window too (settings renewal N6), also while the window is open.
    /// </summary>
    [Fact]
    public Task TheFindWindowsResults_FollowTheQuickFilterRowSetting() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        await context.ConnectAsync();
        var settings = context.Services.GetRequiredService<ISettingsStore>();
        await settings.UpdateAsync(s => s.ShowFilterChips = false);
        var find = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateFind(context.Company.EmployeesOu);
        var findWindow = (FindWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(find);
        UiTestSupport.ShowOffScreen(findWindow);
        await UiWait.InitializedAsync(findWindow.Initialization);
        findWindow.NameBox.Text = "Kowalski";
        ControlHost.Press(findWindow.FindNowButton);
        await UiWait.UntilAsync(
            () => find.HasSearched && !find.Results.IsLoading && find.Results.Items.Count > 0,
            "search results");
        await UiTestSupport.WaitForIdleAsync();
        Assert.False(ViewState.GetShowFilterChips(findWindow));
        Assert.Equal(Visibility.Collapsed, findWindow.ResultsView.QuickFilterChipsRow.Visibility);

        await settings.UpdateAsync(s => s.ShowFilterChips = true);
        await UiWait.UntilAsync(() => findWindow.ResultsView.QuickFilterChipsRow.Visibility == Visibility.Visible, "the row to show");

        Assert.True(ViewState.GetShowFilterChips(findWindow));
        context.AssertHealthy();
    });

    private static Rect BoundsIn(FrameworkElement element, Visual ancestor) =>
        element.TransformToAncestor(ancestor).TransformBounds(new Rect(element.RenderSize));

    private static IEnumerable<object> LogicalDescendants(object? root)
    {
        if (root is not DependencyObject element)
        {
            yield break;
        }

        foreach (var child in LogicalTreeHelper.GetChildren(element))
        {
            yield return child;
            foreach (var descendant in LogicalDescendants(child))
            {
                yield return descendant;
            }
        }
    }
}
