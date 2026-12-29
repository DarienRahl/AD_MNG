using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AdMng.App.Behaviors;
using AdMng.App.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.Reports;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Reports;
using AdMng.Presentation.Services;
using AdMng.Presentation.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.App.UiTests.Reports;

/// <summary>
/// The large groups and object counts windows (docs/dev/p4-reports.md) through the real windows over the fake directory: the
/// entry points, the read, the filters, the nested counts, the export and "Show in the tree". The binding-error listener of
/// the host is part of every test; the logic is covered by the view model tests.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class ReportWindowTests
{
    [Fact]
    public Task TheEntryPoints_OfBothWindows_AreInTheMenus_AndOpenOneWindowEach() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        await context.ConnectAsync();
        var windows = context.Services.GetRequiredService<IWindowService>();
        Assert.True(windows.IsRegistered(typeof(LargeGroupsViewModel)));
        Assert.True(windows.IsRegistered(typeof(ContainerCountsViewModel)));
        var main = await OpenMainAsync(context);
        var shell = main.Shell;

        // The Tools menu and the Action menu; the palette.
        var menu = AllMenuItems(main.MainMenu).Select(CommandMenu.GetId).ToList();
        Assert.Contains("tools.largeGroups", menu);
        Assert.Contains("tools.containerCounts", menu);
        Assert.Contains("object.containerCounts", menu);
        Assert.All(
            ["tools.largeGroups", "tools.containerCounts", "object.containerCounts"],
            id => Assert.NotNull(shell.CommandPalette.Find(id)));

        // Each command opens one window, owned by the main window.
        await shell.ShowLargeGroupsCommand.ExecuteAsync(null);
        await shell.ShowLargeGroupsCommand.ExecuteAsync(null);
        await shell.ShowContainerCountsCommand.ExecuteAsync(null);
        await shell.ShowContainerCountsCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync();
        var large = Assert.Single(Application.Current.Windows.OfType<LargeGroupsWindow>());
        var counts = Assert.Single(Application.Current.Windows.OfType<ContainerCountsWindow>());
        Assert.Same(large, windows.FindOpen(ToolWindows.LargeGroupsKey));
        Assert.Same(counts, windows.FindOpen(ToolWindows.ContainerCountsKey));
        Assert.Same(main, large.Owner);
        await UiWait.InitializedAsync(large.Initialization);
        await UiWait.InitializedAsync(counts.Initialization);
        Assert.Null(counts.ViewModel.BaseDn);

        // The tree menu of a container presets it in the open window.
        var views = context.Services.GetRequiredService<ViewLibrary>();
        var dialogs = context.Services.GetRequiredService<IDialogService>();
        var node = Assert.IsType<ContainerNodeViewModel>(await shell.Tree.ExpandToAsync(context.Company.ItOu));
        var item = TreeMenu.Create(node, shell, views, dialogs).OfType<MenuItem>()
            .Single(i => ReferenceEquals(i.Command, shell.ShowContainerCountsCommand));
        Assert.Equal(context.Company.ItOu, item.CommandParameter);
        item.Command.Execute(item.CommandParameter);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Same(counts, Assert.Single(Application.Current.Windows.OfType<ContainerCountsWindow>()));
        Assert.Equal(context.Company.ItOu, counts.ViewModel.BaseDn);
        Assert.Equal(counts.ViewModel.BaseText, counts.ScopeText.Text);

        // The context menu of the list: the one selected container.
        await shell.NavigateAsync(ListLocation.ForContainer(context.Company.EmployeesOu));
        await UiTestSupport.WaitForIdleAsync();
        var document = shell.SelectedDocument!;
        var list = main.SelectedListView!.ListControl;
        list.SelectedItem = document.Items.Single(r => r.Dn == context.Company.SalesOu);
        await UiTestSupport.WaitForIdleAsync();
        var contextMenu = list.ContextMenu!;
        contextMenu.PlacementTarget = list;
        contextMenu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync();
        var fromList = Assert.Single(contextMenu.Items.OfType<MenuItem>(), i => CommandMenu.GetId(i) == "object.containerCounts");
        Assert.Same(shell.ShowSelectedContainerCountsCommand, fromList.Command);
        Assert.Equal("Object counts…", fromList.Header);
        Assert.True(fromList.IsEnabled);
        contextMenu.IsOpen = false;
        await shell.ShowSelectedContainerCountsCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(context.Company.SalesOu, counts.ViewModel.BaseDn);

        context.AssertHealthy();
    });

    [Fact]
    public Task LargeGroups_ReadsTheGroups_FiltersThem_CountsNested_ExportsAndShowsInTheTree() => WpfTestHost.RunAsync(async () =>
    {
        var files = new PreparedSaveDialog { NextSavePath = Path.Combine(Path.GetTempPath(), $"admng-uitest-{Guid.NewGuid():N}.csv") };
        await using var context = await UiTestContext.CreateAsync(
            configure: services => services.Replace(ServiceDescriptor.Scoped<IFileDialogService>(_ => files)));
        await context.ConnectAsync();
        var main = await OpenMainAsync(context);
        await main.Shell.ShowLargeGroupsCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync();
        var window = Assert.Single(Application.Current.Windows.OfType<LargeGroupsWindow>());
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync();
        var viewModel = window.ViewModel;
        var line = window.PageStatus;
        try
        {
            Assert.Same(line, Assert.Single(UiWait.Descendants<StatusLine>(window)));
            Assert.Same(viewModel.Status.Current, line.Status);
            Assert.Same(viewModel.Status.CloseCommand, line.CloseCommand);
            Assert.Equal("Large groups – contoso.test", window.Title);

            // Nothing read: the sentence of an empty list with its next step, and nothing to work on.
            Assert.Equal(viewModel.EmptyMessage, window.ListEmptyState.Message);
            Assert.True(window.ListEmptyState.HasAction);
            Assert.Same(viewModel.ReadCommand, window.ReadButton.Command);
            Assert.Same(viewModel.Status.CancelCommand, window.ReadButton.CancelCommand);
            Assert.True(window.CloseButton.IsCancel);
            Assert.False(window.ExportButton.IsEnabled);
            Assert.False(window.CountNestedButton.IsEnabled);
            Assert.False(window.EditButton.IsEnabled);
            Assert.False(window.BasketButton.IsEnabled);
            Assert.False(window.PropertiesButton.IsEnabled);
            Assert.False(window.ListSkeleton.IsActive);

            ControlHost.Press(window.ReadButton);
            await UiWait.UntilAsync(() => viewModel.HasResult && !viewModel.IsBusy, "the groups were read");
            await UiTestSupport.WaitForIdleAsync();
            Assert.False(window.ListSkeleton.IsActive);
            Assert.Equal(viewModel.Rows.Count, window.GroupList.Items.Count);
            Assert.True(viewModel.Rows.Count > 2);
            Assert.False(window.ListEmptyState.HasMessage);
            Assert.False(window.ListEmptyState.HasAction);
            Assert.Equal(PageStatusKind.Done, line.Kind);
            Assert.True(window.ExportButton.IsEnabled);
            Assert.True(window.EditButton.IsEnabled);
            Assert.Equal(viewModel.NestedNote, window.NestedNote.Text);
            Assert.Contains(UiWait.Descendants<TextBlock>(window.GroupList), t => t.Text == "Domain Users");

            // The filters work without a read.
            var everything = viewModel.Rows.Count;
            window.MinimumBox.Text = "4";
            await UiTestSupport.WaitForIdleAsync();
            Assert.Equal(4, viewModel.MinimumMembers);
            Assert.All(viewModel.Rows, r => Assert.True(r.Total >= 4));
            window.MinimumBox.Text = string.Empty;
            await UiTestSupport.WaitForIdleAsync();
            Assert.Equal(0, viewModel.MinimumMembers);
            Assert.Equal(everything, window.GroupList.Items.Count);
            window.KindBox.SelectedValue = LargeGroupKind.Distribution;
            await UiTestSupport.WaitForIdleAsync();
            Assert.All(viewModel.Rows, r => Assert.False(r.IsSecurity));
            window.KindBox.SelectedValue = LargeGroupKind.All;
            window.FilterBox.Text = "gg_";
            await UiTestSupport.WaitForIdleAsync();
            Assert.All(viewModel.Rows, r => Assert.StartsWith("GG_", r.Name, StringComparison.Ordinal));
            window.FilterBox.Text = string.Empty;
            await UiTestSupport.WaitForIdleAsync();

            // A selected group: its members through nesting are counted on request. DL_Wszyscy has three groups as members,
            // so the nested total (11) and the nested users (8) are no numbers of its direct members.
            var all = viewModel.Rows.Single(r => r.Name == "DL_Wszyscy");
            window.GroupList.SelectedItem = all;
            await UiTestSupport.WaitForIdleAsync();
            Assert.Same(all, viewModel.SelectedItem);
            Assert.True(window.CountNestedButton.IsEnabled);
            Assert.True(window.PropertiesButton.IsEnabled);
            var enter = Assert.Single(window.GroupList.InputBindings.OfType<KeyBinding>());
            Assert.Equal(Key.Enter, enter.Key);
            Assert.Same(viewModel.PropertiesCommand, enter.Command);
            ControlHost.Press(window.CountNestedButton);
            await UiWait.UntilAsync(() => all.HasNested && !viewModel.IsBusy, "the nested count");
            await UiTestSupport.WaitForIdleAsync();
            Assert.Equal((3, 11, 8), (all.Total, all.NestedTotal, all.NestedUsers));
            window.GroupList.ScrollIntoView(all);
            await UiTestSupport.WaitForIdleAsync();
            var allRow = Assert.IsType<ListViewItem>(window.GroupList.ItemContainerGenerator.ContainerFromItem(all));
            Assert.Contains(UiWait.Descendants<TextBlock>(allRow), t => t.Text == "11");
            Assert.Contains(UiWait.Descendants<TextBlock>(allRow), t => t.Text == "8");

            // The context menu of the list has the row actions.
            var contextMenu = window.GroupList.ContextMenu!;
            contextMenu.PlacementTarget = window.GroupList;
            contextMenu.IsOpen = true;
            await UiTestSupport.WaitForIdleAsync();
            var entries = contextMenu.Items.OfType<MenuItem>().ToList();
            ICommand[] expected =
            [
                viewModel.PropertiesCommand, viewModel.ShowInTreeCommand, viewModel.CountNestedCommand, viewModel.EditInBatchCommand,
                viewModel.AddToBasketCommand,
            ];
            Assert.Equal(expected, entries.Select(i => i.Command));
            contextMenu.IsOpen = false;

            // A double click on a row opens the properties of its group.
            await DoubleClickForPropertiesAsync(allRow);

            ControlHost.Press(window.ExportButton);
            await UiWait.UntilAsync(() => !viewModel.ExportCsvCommand.IsRunning && File.Exists(files.NextSavePath), "the file was written");
            await UiTestSupport.WaitForIdleAsync();
            Assert.Contains("GG_IT", await File.ReadAllTextAsync(files.NextSavePath!), StringComparison.Ordinal);
            Assert.EndsWith(".csv", files.LastSuggestedName, StringComparison.Ordinal);

            // Another language: the combo box keeps its choice and the headers follow.
            window.KindBox.SelectedValue = LargeGroupKind.Security;
            var appearance = context.Services.GetRequiredService<AppearanceService>();
            try
            {
                await appearance.SetLanguageCommand.ExecuteAsync("pl");
                await UiTestSupport.WaitForIdleAsync(rounds: 4);
                Assert.Equal("Duże grupy – contoso.test", window.Title);
                Assert.Equal(LargeGroupKind.Security, window.KindBox.SelectedValue);
                Assert.Equal(LargeGroupKind.Security, viewModel.Kind);
            }
            finally
            {
                await appearance.SetLanguageCommand.ExecuteAsync("en");
                await UiTestSupport.WaitForIdleAsync(rounds: 2);
            }

            window.KindBox.SelectedValue = LargeGroupKind.All;
            await UiTestSupport.WaitForIdleAsync();

            // "Show in the tree": the main window opens the container of the group and selects it.
            var chosen = viewModel.Rows.Single(r => r.Name == "GG_IT");
            viewModel.ShowInTreeCommand.Execute(chosen);
            await UiWait.UntilAsync(
                () => main.Shell.SelectedDocument is { IsLoading: false, SelectedItem.Dn: var dn } && dn == context.Company.GroupIt,
                "the group is selected in the main window");
            context.AssertHealthy();
        }
        finally
        {
            File.Delete(files.NextSavePath!);
        }
    });

    [Fact]
    public Task ContainerCounts_CountsTheTree_IndentsIt_HidesEmpty_AndOpensTheValues() => WpfTestHost.RunAsync(async () =>
    {
        var files = new PreparedSaveDialog { NextSavePath = Path.Combine(Path.GetTempPath(), $"admng-uitest-{Guid.NewGuid():N}.csv") };
        await using var context = await UiTestContext.CreateAsync(
            configure: services => services.Replace(ServiceDescriptor.Scoped<IFileDialogService>(_ => files)));
        var empty = context.Directory.AddOu("Puste", context.Company.CompanyOu);
        await context.ConnectAsync();
        var main = await OpenMainAsync(context);
        await main.Shell.ShowContainerCountsCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync();
        var window = Assert.Single(Application.Current.Windows.OfType<ContainerCountsWindow>());
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync();
        var viewModel = window.ViewModel;
        var line = window.PageStatus;
        try
        {
            Assert.Same(line, Assert.Single(UiWait.Descendants<StatusLine>(window)));
            Assert.Same(viewModel.Status.Current, line.Status);
            Assert.Equal("Object counts per OU – contoso.test", window.Title);
            Assert.True(window.ListEmptyState.HasAction);
            Assert.False(window.ExportButton.IsEnabled);
            Assert.False(window.ShowInTreeButton.IsEnabled);
            Assert.False(window.ExtractButton.IsEnabled);
            Assert.Same(viewModel.Status.CancelCommand, window.ReadButton.CancelCommand);

            ControlHost.Press(window.ReadButton);
            await UiWait.UntilAsync(() => viewModel.HasResult && !viewModel.IsBusy, "the objects were counted");
            await UiTestSupport.WaitForIdleAsync();
            Assert.Equal(viewModel.Rows.Count, window.ContainerList.Items.Count);
            Assert.False(window.ListEmptyState.HasMessage);
            Assert.Equal(PageStatusKind.Done, line.Kind);

            // The name of a row is indented by its level in the tree.
            var it = viewModel.Rows.Single(r => r.DistinguishedName == context.Company.ItOu);
            window.ContainerList.ScrollIntoView(it);
            await UiTestSupport.WaitForIdleAsync();
            var container = Assert.IsType<ListViewItem>(window.ContainerList.ItemContainerGenerator.ContainerFromItem(it));
            Assert.Contains(UiWait.Descendants<Border>(container), b => b.Width == it.Indent && it.Indent > 0);

            var all = viewModel.Rows.Count;
            Assert.Contains(viewModel.Rows, r => r.DistinguishedName == empty);
            window.HideEmptyBox.IsChecked = true;
            await UiTestSupport.WaitForIdleAsync();
            Assert.True(viewModel.HideEmpty);
            Assert.True(window.ContainerList.Items.Count < all);
            Assert.DoesNotContain(viewModel.Rows, r => r.DistinguishedName == empty);

            window.ContainerList.SelectedItem = viewModel.Rows.Single(r => r.DistinguishedName == context.Company.ItOu);
            await UiTestSupport.WaitForIdleAsync();
            Assert.True(window.ShowInTreeButton.IsEnabled);
            Assert.True(window.ExtractButton.IsEnabled);
            var enter = Assert.Single(window.ContainerList.InputBindings.OfType<KeyBinding>());
            Assert.Equal(Key.Enter, enter.Key);
            Assert.Same(viewModel.ShowInTreeCommand, enter.Command);

            // The context menu of the list has the row actions.
            var contextMenu = window.ContainerList.ContextMenu!;
            contextMenu.PlacementTarget = window.ContainerList;
            contextMenu.IsOpen = true;
            await UiTestSupport.WaitForIdleAsync();
            var entries = contextMenu.Items.OfType<MenuItem>().ToList();
            ICommand[] expected = [viewModel.ShowInTreeCommand, viewModel.ExtractValuesCommand];
            Assert.Equal(expected, entries.Select(i => i.Command));
            Assert.All(entries, i => Assert.True(i.IsEnabled));
            contextMenu.IsOpen = false;

            // A double click on a row shows its container in the tree.
            var sales = viewModel.Rows.Single(r => r.DistinguishedName == context.Company.SalesOu);
            window.ContainerList.ScrollIntoView(sales);
            await UiTestSupport.WaitForIdleAsync();
            DoubleClick(Assert.IsType<ListViewItem>(window.ContainerList.ItemContainerGenerator.ContainerFromItem(sales)));
            await UiWait.UntilAsync(
                () => main.Shell.SelectedDocument is { IsLoading: false, SelectedItem.Dn: var dn } && dn == context.Company.SalesOu,
                "the double-clicked container is selected in the main window");

            ControlHost.Press(window.ExportButton);
            await UiWait.UntilAsync(() => !viewModel.ExportCsvCommand.IsRunning && File.Exists(files.NextSavePath), "the file was written");
            await UiTestSupport.WaitForIdleAsync();
            Assert.Contains("contoso.test/Firma/Pracownicy/IT", await File.ReadAllTextAsync(files.NextSavePath!), StringComparison.Ordinal);

            // The values of the selected container.
            ControlHost.Press(window.ExtractButton);
            await UiWait.UntilAsync(() => Application.Current.Windows.OfType<ExtractValuesWindow>().Any(), "the values window");
            var values = Assert.Single(Application.Current.Windows.OfType<ExtractValuesWindow>());
            await UiWait.InitializedAsync(values.Initialization);
            Assert.Equal(context.Company.ItOu, values.ViewModel.ContainerDn);
            values.Close();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);

            // "Show in the tree" opens the parent and selects the container.
            ControlHost.Press(window.ShowInTreeButton);
            await UiWait.UntilAsync(
                () => main.Shell.SelectedDocument is { IsLoading: false, SelectedItem.Dn: var dn } && dn == context.Company.ItOu,
                "the container is selected in the main window");
            context.AssertHealthy();
        }
        finally
        {
            File.Delete(files.NextSavePath!);
        }
    });

    // ---- Helpers ------------------------------------------------------------------------------------------------

    private static async Task<MainWindow> OpenMainAsync(UiTestContext context)
    {
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        await main.Shell.InitializeAsync();
        await UiTestSupport.WaitForIdleAsync();
        return main;
    }

    private static void DoubleClick(Control row) => row.RaiseEvent(
        new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Control.MouseDoubleClickEvent });

    private static async Task DoubleClickForPropertiesAsync(Control row)
    {
        DoubleClick(row);
        await UiWait.UntilAsync(() => Application.Current.Windows.OfType<PropertiesWindow>().Any(), "the property sheet");
        var sheet = Assert.Single(Application.Current.Windows.OfType<PropertiesWindow>());
        await UiWait.InitializedAsync(sheet.Initialization);
        sheet.Close();
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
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
