using System.IO;
using System.Windows;
using System.Windows.Automation;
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
using AdMng.Presentation.Reports;
using AdMng.Presentation.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.App.UiTests.Reports;

/// <summary>
/// The window of the membership of several users (docs/dev/p4-reports.md 3.3 and 5) through the real window over the fake
/// directory: the entry points, the users from a selection and a pasted list, the matrix and the list, the filters, the
/// hand-offs and the export. The binding-error listener of the host is part of every test; the logic is covered by the view
/// model tests.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class MembershipReportWindowTests
{
    [Fact]
    public Task TheEntryPoints_AreInTheMenus_TakeTheSelectedUsers_AndKeepOneWindow() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        await context.ConnectAsync();
        var windows = context.Services.GetRequiredService<IWindowService>();
        Assert.True(windows.IsRegistered(typeof(MembershipReportViewModel)));
        var main = await OpenMainAsync(context);
        var shell = main.Shell;

        var menu = AllMenuItems(main.MainMenu).Select(CommandMenu.GetId).ToList();
        Assert.Contains("tools.membershipReport", menu);
        Assert.Contains("object.membershipReport", menu);
        Assert.All(["tools.membershipReport", "object.membershipReport"], id => Assert.NotNull(shell.CommandPalette.Find(id)));

        // Two users selected in the list: its context menu opens the window with them.
        await shell.NavigateAsync(ListLocation.ForContainer(context.Company.ItOu));
        await UiTestSupport.WaitForIdleAsync();
        var list = main.SelectedListView!.ListControl;
        list.SelectedItems.Add(shell.SelectedDocument!.Items.Single(r => r.Dn == context.Company.JanKowalski));
        list.SelectedItems.Add(shell.SelectedDocument!.Items.Single(r => r.Dn == context.Company.LukaszWisniewski));
        await UiWait.UntilAsync(() => shell.ShowSelectedMembershipReportCommand.CanExecute(null), "the selection reaches the shell");
        var contextMenu = list.ContextMenu!;
        contextMenu.PlacementTarget = list;
        contextMenu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync();
        var item = Assert.Single(contextMenu.Items.OfType<MenuItem>(), i => CommandMenu.GetId(i) == "object.membershipReport");
        Assert.Same(shell.ShowSelectedMembershipReportCommand, item.Command);
        Assert.Equal("Membership report…", item.Header);
        Assert.True(item.IsEnabled);
        contextMenu.IsOpen = false;

        await shell.ShowSelectedMembershipReportCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync();
        var window = Assert.Single(Application.Current.Windows.OfType<MembershipReportWindow>());
        Assert.Same(window, windows.FindOpen(ToolWindows.MembershipReportKey));
        Assert.Same(main, window.Owner);
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(2, window.AccountList.Items.Count);

        // The Tools command brings the same window forward and adds nobody.
        await shell.ShowMembershipReportCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Same(window, Assert.Single(Application.Current.Windows.OfType<MembershipReportWindow>()));
        Assert.Equal(2, window.AccountList.Items.Count);

        // Another selection is added to it.
        await shell.NavigateAsync(ListLocation.ForContainer(context.Company.AccountingOu));
        await UiTestSupport.WaitForIdleAsync();
        list = main.SelectedListView!.ListControl;
        list.SelectedItem = shell.SelectedDocument!.Items.Single(r => r.Dn == context.Company.MalgorzataWojcik);
        await UiWait.UntilAsync(() => shell.ShowSelectedMembershipReportCommand.CanExecute(null), "the selection reaches the shell");
        await shell.ShowSelectedMembershipReportCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Same(window, Assert.Single(Application.Current.Windows.OfType<MembershipReportWindow>()));
        Assert.Equal(3, window.AccountList.Items.Count);
        context.AssertHealthy();
    });

    [Fact]
    public Task TheWindow_AddsFromAList_ShowsMatrixAndList_FiltersExportsAndPassesOn() => WpfTestHost.RunAsync(async () =>
    {
        var files = new PreparedSaveDialog { NextSavePath = Path.Combine(Path.GetTempPath(), $"admng-uitest-{Guid.NewGuid():N}.csv") };
        await using var context = await UiTestContext.CreateAsync(
            configure: services => services.Replace(ServiceDescriptor.Scoped<IFileDialogService>(_ => files)));
        await context.ConnectAsync();
        var main = await OpenMainAsync(context);
        await main.Shell.ShowMembershipReportCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync();
        var window = Assert.Single(Application.Current.Windows.OfType<MembershipReportWindow>());
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync();
        var viewModel = window.ViewModel;
        var line = window.PageStatus;
        try
        {
            Assert.Same(line, Assert.Single(UiWait.Descendants<StatusLine>(window)));
            Assert.Same(viewModel.Status.Current, line.Status);
            Assert.Same(viewModel.Status.CloseCommand, line.CloseCommand);
            Assert.Equal("Membership of several users – contoso.test", window.Title);
            Assert.True(window.CloseButton.IsCancel);

            // No user yet: the sentence of the empty list, and nothing to work on.
            Assert.Equal(viewModel.EmptyMessage, window.ListEmptyState.Message);
            Assert.False(window.ListEmptyState.HasAction);
            Assert.Same(viewModel.ReadCommand, window.ReadButton.Command);
            Assert.Same(viewModel.Status.CancelCommand, window.ReadButton.CancelCommand);
            Assert.False(window.ReadButton.IsEnabled);
            Assert.False(window.ExportMatrixButton.IsEnabled);
            Assert.False(window.ExportListButton.IsEnabled);
            Assert.False(window.EditUsersButton.IsEnabled);
            Assert.False(window.EditGroupsButton.IsEnabled);
            Assert.False(window.UsersBasketButton.IsEnabled);
            Assert.False(window.GroupsBasketButton.IsEnabled);
            Assert.False(window.RemoveButton.IsEnabled);
            Assert.False(window.ClearButton.IsEnabled);
            Assert.False(window.FromBasketButton.IsEnabled);
            Assert.False(window.FromListButton.IsEnabled);
            Assert.Equal(Visibility.Collapsed, window.UnresolvedPanel.Visibility);

            // A pasted list: the found users are added, the rest is listed.
            window.PasteBox.Text = "jan.kowalski\nmalgorzata.wojcik\nnikt.taki";
            await UiTestSupport.WaitForIdleAsync();
            Assert.True(window.FromListButton.IsEnabled);
            ControlHost.Press(window.FromListButton);
            await UiWait.UntilAsync(() => viewModel.Accounts.Count == 2 && !viewModel.IsBusy, "the users were found");
            await UiTestSupport.WaitForIdleAsync();
            Assert.Equal(2, window.AccountList.Items.Count);
            Assert.Equal(viewModel.AccountsText, window.AccountsText.Text);
            Assert.Equal(Visibility.Visible, window.UnresolvedPanel.Visibility);
            Assert.Single(window.UnresolvedList.Items);
            Assert.True(window.ListEmptyState.HasAction);
            Assert.True(window.ReadButton.IsEnabled);

            ControlHost.Press(window.ReadButton);
            await UiWait.UntilAsync(() => viewModel.HasResult && !viewModel.IsBusy, "the membership was read");
            await UiTestSupport.WaitForIdleAsync();

            // The matrix: the group and its type, then a column per user, the group frozen.
            Assert.Equal(
                ["Group", "Type", "jan.kowalski", "malgorzata.wojcik"], window.MatrixGrid.Columns.Select(c => (string)c.Header));
            Assert.Equal(1, window.MatrixGrid.FrozenColumnCount);
            Assert.Equal(viewModel.MatrixRows.Count, window.MatrixGrid.Items.Count);
            Assert.False(window.ListEmptyState.HasMessage);
            Assert.Equal(PageStatusKind.Done, line.Kind);
            Assert.Contains(UiWait.Descendants<TextBlock>(window.MatrixGrid), t => t.Text == "GG_IT");
            Assert.Contains(UiWait.Descendants<TextBlock>(window.MatrixGrid), t => t.Text == "direct");
            Assert.Contains(UiWait.Descendants<TextBlock>(window.MatrixGrid), t => t.Text == "malgorzata.wojcik");
            var groupIt = viewModel.MatrixRows.Single(r => r.Name == "GG_IT");
            var gridRow = Assert.IsType<DataGridRow>(window.MatrixGrid.ItemContainerGenerator.ContainerFromItem(groupIt));
            Assert.Equal("GG_IT", AutomationProperties.GetName(gridRow));
            Assert.True(window.ExportMatrixButton.IsEnabled);
            Assert.True(window.EditGroupsButton.IsEnabled);
            Assert.True(window.EditUsersButton.IsEnabled);

            // The filters work without a read.
            window.SecurityBox.IsChecked = true;
            await UiTestSupport.WaitForIdleAsync();
            Assert.True(viewModel.SecurityGroupsOnly);
            Assert.DoesNotContain(viewModel.MatrixRows, r => r.Name == "DL_Wszyscy");
            Assert.Equal(viewModel.MatrixRows.Count, window.MatrixGrid.Items.Count);
            Assert.Equal(4, window.MatrixGrid.Columns.Count);
            window.FilterBox.SelectedValue = MembershipGroupFilter.Differences;
            await UiTestSupport.WaitForIdleAsync();
            Assert.Equal(["GG_IT", "GG_Ksiegowosc"], viewModel.MatrixRows.Select(r => r.Name));
            window.FilterBox.SelectedValue = MembershipGroupFilter.All;
            window.SecurityBox.IsChecked = false;
            await UiTestSupport.WaitForIdleAsync();

            // Enter on a row of the matrix opens the properties of its group.
            window.MatrixGrid.SelectedItem = viewModel.MatrixRows.Single(r => r.Name == "GG_IT");
            await UiTestSupport.WaitForIdleAsync();
            window.MatrixGrid.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, Key.Enter)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent,
            });
            await ClosePropertiesAsync();

            // A double click on a cell opens the properties of the group of its row (the filters made new rows).
            var itRow = Assert.IsType<DataGridRow>(
                window.MatrixGrid.ItemContainerGenerator.ContainerFromItem(viewModel.MatrixRows.Single(r => r.Name == "GG_IT")));
            var cell = UiWait.Descendants<TextBlock>(itRow).First(t => t.Text == "GG_IT");
            window.MatrixGrid.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
            {
                RoutedEvent = Control.MouseDoubleClickEvent,
                Source = cell,
            });
            await ClosePropertiesAsync();

            // The context menu of the matrix; without a chosen row there is nothing to open.
            var matrixMenu = await OpenContextMenuAsync(window.MatrixGrid);
            var matrixEntries = matrixMenu.Items.OfType<MenuItem>().ToList();
            ICommand[] matrixCommands = [viewModel.PropertiesCommand, viewModel.EditGroupsInBatchCommand, viewModel.AddGroupsToBasketCommand];
            Assert.Equal(matrixCommands, matrixEntries.Select(i => i.Command));
            Assert.Same(window.MatrixGrid.SelectedItem, matrixEntries[0].CommandParameter);
            Assert.True(matrixEntries[0].IsEnabled);
            matrixMenu.IsOpen = false;
            window.MatrixGrid.UnselectAll();
            await UiTestSupport.WaitForIdleAsync();
            matrixMenu = await OpenContextMenuAsync(window.MatrixGrid);
            Assert.False(matrixMenu.Items.OfType<MenuItem>().First().IsEnabled);
            matrixMenu.IsOpen = false;

            // The context menu and the double click of the list of users.
            window.AccountList.SelectedItem = viewModel.Accounts[0];
            await UiTestSupport.WaitForIdleAsync();
            var accountMenu = await OpenContextMenuAsync(window.AccountList);
            var accountEntries = accountMenu.Items.OfType<MenuItem>().ToList();
            ICommand[] accountCommands = [viewModel.PropertiesCommand, viewModel.RemoveCommand];
            Assert.Equal(accountCommands, accountEntries.Select(i => i.Command));
            Assert.Same(viewModel.Accounts[0], accountEntries[0].CommandParameter);
            Assert.All(accountEntries, i => Assert.True(i.IsEnabled));
            accountMenu.IsOpen = false;
            DoubleClick(Assert.IsType<ListBoxItem>(window.AccountList.ItemContainerGenerator.ContainerFromItem(viewModel.Accounts[0])));
            await ClosePropertiesAsync();

            // The list with the paths: the other tab, told to the view model.
            window.Tabs.SelectedItem = window.ListTab;
            await UiTestSupport.WaitForIdleAsync();
            Assert.True(viewModel.IsListShown);
            Assert.Equal(viewModel.ListRows.Count, window.ResultList.Items.Count);
            Assert.Contains(
                UiWait.Descendants<TextBlock>(window.ResultList), t => t.Text == "Jan Kowalski → GG_IT → DL_Wszyscy");

            // A row's name for screen readers says the account and the group; a double click opens the group.
            var chosenRow = viewModel.ListRows.First(r => r.GroupName == "GG_IT");
            var listItem = Assert.IsType<ListViewItem>(window.ResultList.ItemContainerGenerator.ContainerFromItem(chosenRow));
            Assert.Equal("jan.kowalski, GG_IT", AutomationProperties.GetName(listItem));
            DoubleClick(listItem);
            await ClosePropertiesAsync();

            // A chosen group goes to the basket, from which its users can be added again.
            window.ResultList.SelectedItem = chosenRow;
            await UiTestSupport.WaitForIdleAsync();
            var contextMenu = await OpenContextMenuAsync(window.ResultList);
            var entries = contextMenu.Items.OfType<MenuItem>().ToList();
            ICommand[] expected = [viewModel.PropertiesCommand, viewModel.EditGroupsInBatchCommand, viewModel.AddGroupsToBasketCommand];
            Assert.Equal(expected, entries.Select(i => i.Command));
            Assert.Same(window.ResultList.SelectedItem, entries[0].CommandParameter);
            contextMenu.IsOpen = false;
            ControlHost.Press(window.GroupsBasketButton);
            await UiWait.UntilAsync(
                () => !viewModel.AddGroupsToBasketCommand.IsRunning && !viewModel.IsBusy && viewModel.AddFromBasketCommand.CanExecute(null),
                "the group is in the basket");
            await UiTestSupport.WaitForIdleAsync();
            Assert.True(window.FromBasketButton.IsEnabled);

            window.Tabs.SelectedItem = window.MatrixTab;
            await UiTestSupport.WaitForIdleAsync();
            Assert.False(viewModel.IsListShown);

            ControlHost.Press(window.ExportMatrixButton);
            await UiWait.UntilAsync(() => !viewModel.ExportMatrixCsvCommand.IsRunning && File.Exists(files.NextSavePath), "the file was written");
            await UiTestSupport.WaitForIdleAsync();
            Assert.Contains("malgorzata.wojcik", await File.ReadAllTextAsync(files.NextSavePath!), StringComparison.Ordinal);
            Assert.EndsWith(".csv", files.LastSuggestedName, StringComparison.Ordinal);

            // Another language: the headers, the cells and the choice of the filter follow.
            window.FilterBox.SelectedValue = MembershipGroupFilter.CommonToAll;
            var appearance = context.Services.GetRequiredService<AppearanceService>();
            try
            {
                await appearance.SetLanguageCommand.ExecuteAsync("pl");
                await UiTestSupport.WaitForIdleAsync(rounds: 4);
                Assert.Equal("Członkostwo wielu użytkowników – contoso.test", window.Title);
                Assert.Equal("Grupa", window.GroupColumn.Header);
                Assert.Equal(MembershipGroupFilter.CommonToAll, window.FilterBox.SelectedValue);
                Assert.Equal(MembershipGroupFilter.CommonToAll, viewModel.GroupFilter);
                Assert.Contains(UiWait.Descendants<TextBlock>(window.MatrixGrid), t => t.Text == "przez zagnieżdżenie");
            }
            finally
            {
                await appearance.SetLanguageCommand.ExecuteAsync("en");
                await UiTestSupport.WaitForIdleAsync(rounds: 2);
            }

            window.FilterBox.SelectedValue = MembershipGroupFilter.All;
            await UiTestSupport.WaitForIdleAsync();

            // Removing a user leaves the result on screen, outdated: nothing is exported or passed on.
            window.AccountList.SelectedItem = viewModel.Accounts[1];
            await UiTestSupport.WaitForIdleAsync();
            Assert.Same(viewModel.Accounts[1], viewModel.SelectedAccount);
            Assert.True(window.RemoveButton.IsEnabled);
            ControlHost.Press(window.RemoveButton);
            await UiTestSupport.WaitForIdleAsync();
            Assert.Single(viewModel.Accounts);
            Assert.True(viewModel.IsOutdated);
            Assert.False(window.ExportMatrixButton.IsEnabled);
            Assert.False(window.EditGroupsButton.IsEnabled);
            Assert.Equal(PageStatusKind.Attention, line.Kind);

            ControlHost.Press(window.ClearButton);
            await UiTestSupport.WaitForIdleAsync();
            Assert.Empty(viewModel.Accounts);
            Assert.False(window.ReadButton.IsEnabled);

            // Delete removes the chosen users too.
            ControlHost.Press(window.FromListButton);
            await UiWait.UntilAsync(() => viewModel.Accounts.Count == 2 && !viewModel.IsBusy, "the users were found again");
            await UiTestSupport.WaitForIdleAsync();
            window.AccountList.SelectedItem = viewModel.Accounts[0];
            await UiTestSupport.WaitForIdleAsync();
            window.AccountList.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, Key.Delete)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent,
            });
            await UiTestSupport.WaitForIdleAsync();
            Assert.Equal("malgorzata.wojcik", Assert.Single(viewModel.Accounts).DisplayName);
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

    private static async Task<ContextMenu> OpenContextMenuAsync(FrameworkElement target)
    {
        var menu = target.ContextMenu!;
        menu.PlacementTarget = target;
        menu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync();
        return menu;
    }

    private static void DoubleClick(Control row) => row.RaiseEvent(
        new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Control.MouseDoubleClickEvent });

    private static async Task ClosePropertiesAsync()
    {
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
