using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AdMng.App.Behaviors;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Comparison;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.App.UiTests;

/// <summary>
/// "Compare…" of two objects and "Compare OUs…" in the real application host (design note docs/dev/p4-compare.md): the entries
/// of the list, the Action menu, the Find window and the tree; the two-object window of a pair (no connection row, headers
/// named after the objects, the membership wizard); the OU window with its checklist, rows, details, double click, copy and
/// CSV export. Nothing here writes to the directory, and no binding error is raised.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class CompareSelectionAndOusUiTests
{
    [Fact]
    public Task TwoSelectedObjects_OfTheList_ShowThePair_AndOfferTheMembershipWizard() => WpfTestHost.RunAsync(async () =>
    {
        var clipboard = new RecordingClipboard();
        await using var context = await UiTestContext.CreateAsync(
            configure: s => s.Replace(ServiceDescriptor.Singleton<IClipboardService>(clipboard)));
        context.Directory.AddMembers(context.Company.GroupSales, context.Company.LukaszWisniewski);
        await context.ConnectAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        var shell = main.Shell;
        await shell.InitializeAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(context.Company.ItOu));
        await UiWait.UntilAsync(() => shell.SelectedDocument?.IsFullyLoaded == true, "the IT list");
        var list = main.SelectedListView!.ListControl;
        foreach (var row in shell.SelectedDocument!.Items
                     .Where(r => r.Dn == context.Company.JanKowalski || r.Dn == context.Company.LukaszWisniewski))
        {
            list.SelectedItems.Add(row);
        }

        await UiTestSupport.WaitForIdleAsync();
        Assert.True(shell.CompareTwoCommand.CanExecute(null));

        // The Action menu and the list's context menu: before "Compare with an object in another connection…".
        var action = Assert.Single(AllMenuItems(main.MainMenu), i => CommandMenu.GetId(i) == "object.compareTwo");
        Assert.Same(shell.CompareTwoCommand, action.Command);
        var menu = list.ContextMenu!;
        menu.PlacementTarget = list;
        menu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync();
        var ids = menu.Items.OfType<MenuItem>().Select(CommandMenu.GetId).ToList();
        Assert.Equal(ids.IndexOf("object.compareWithConnection") - 1, ids.IndexOf("object.compareTwo"));
        var item = Assert.Single(menu.Items.OfType<MenuItem>(), i => CommandMenu.GetId(i) == "object.compareTwo");
        Assert.Equal("Compare…", item.Header);
        Assert.True(item.IsEnabled);
        menu.IsOpen = false;

        item.Command.Execute(item.CommandParameter);
        await UiWait.UntilAsync(() => Application.Current.Windows.OfType<CompareObjectsWindow>().Any(w => w.IsVisible), "the comparison window");
        var window = Application.Current.Windows.OfType<CompareObjectsWindow>().Single();
        var comparison = window.ViewModel;
        await UiWait.UntilAsync(() => comparison.HasResult && !comparison.IsRunning && !comparison.IsNestedLoading, "the comparison");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);

        Assert.Same(main, window.Owner);
        Assert.Equal("Comparison: Jan Kowalski and Łukasz Wiśniewski – contoso.test", window.Title);

        // A pair: no connection, matching rule or "Compare", Refresh stays; the value columns are named after the objects.
        Assert.Equal(Visibility.Collapsed, window.TargetBox.Visibility);
        Assert.Equal(Visibility.Collapsed, window.RuleBox.Visibility);
        Assert.Equal(Visibility.Collapsed, window.CompareButton.Visibility);
        Assert.Equal(Visibility.Collapsed, window.NoTargetsBar.Visibility);
        Assert.True(window.RefreshButton.IsVisible);
        Assert.Equal(Visibility.Collapsed, window.MembersTab.Visibility);
        var attributeColumns = ((GridView)window.AttributesList.View).Columns;
        Assert.Equal("Jan Kowalski", attributeColumns[2].Header);
        Assert.Equal("Łukasz Wiśniewski", attributeColumns[3].Header);

        // The membership tab: Łukasz has a group Jan lacks, not the other way round.
        window.Tabs.SelectedItem = window.MembershipTab;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(window.MembershipCopyPanel.IsVisible);
        Assert.False(window.AddGroupsToBButton.IsEnabled);
        Assert.True(window.AddGroupsToAButton.IsEnabled);

        // Copy: tab separated, the names of the objects in the header line.
        Assert.True(window.CopyButton.IsEnabled);
        window.CopyButton.Command.Execute(null);
        Assert.Contains("Jan Kowalski\tŁukasz Wiśniewski", clipboard.Text, StringComparison.Ordinal);

        // "Add B's groups to A…" opens the existing wizard with B as the source and A as the target.
        var opened = false;
        var drive = UiWait.DriveModalAsync<CopyMembershipsWindow>(async wizard =>
        {
            opened = true;
            await UiWait.InitializedAsync(wizard.Initialization);
            Assert.Equal("Łukasz Wiśniewski", wizard.ViewModel.SourceName);
            wizard.Close();
        });
        await comparison.CopyMembershipsToACommand.ExecuteAsync(null);
        await drive;
        Assert.True(opened, "the wizard did not open");
        await UiWait.UntilAsync(() => comparison.HasResult && !comparison.IsRunning && !comparison.IsNestedLoading, "the comparison read again");
        context.AssertHealthy();
    });

    [Fact]
    public Task TheFindWindow_ComparesTwoSelectedResults_AndSaysWhyNotForOne() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        var anna = context.Directory.AddUser("Anna", "Kowalska", context.Company.ItOu);
        await context.ConnectAsync();
        var viewModel = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateFind(null);
        var window = (FindWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(viewModel);
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        viewModel.NameText = "Kowalsk";
        await viewModel.FindNowCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => !viewModel.Results.IsLoading && viewModel.Results.Items.Count == 2, "Anna and Jan");
        await UiTestSupport.WaitForIdleAsync();

        var list = window.ResultsView.ListControl;
        var item = Assert.Single(list.ContextMenu!.Items.OfType<MenuItem>(), i => ReferenceEquals(i.Command, viewModel.CompareCommand));
        Assert.Equal("Compare…", item.Header);
        list.SelectedItem = viewModel.Results.Items.Single(r => r.Dn == anna);
        await UiTestSupport.WaitForIdleAsync();
        Assert.False(viewModel.CompareCommand.CanExecute(null));
        list.ContextMenu.PlacementTarget = list;
        list.ContextMenu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync();
        Assert.False(item.IsEnabled);
        Assert.Equal(viewModel.CompareDisabledReason, item.ToolTip);
        list.ContextMenu.IsOpen = false;

        list.SelectedItems.Add(viewModel.Results.Items.Single(r => r.Dn == context.Company.JanKowalski));
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(viewModel.CompareCommand.CanExecute(null));
        var names = viewModel.Results.Items.Select(r => r.Name).ToList();
        await viewModel.CompareCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => Application.Current.Windows.OfType<CompareObjectsWindow>().Any(w => w.IsVisible), "the comparison window");
        var pair = Application.Current.Windows.OfType<CompareObjectsWindow>().Single();
        await UiWait.UntilAsync(() => pair.ViewModel.HasResult && !pair.ViewModel.IsNestedLoading, "the comparison");
        // A is the first in the order of the list.
        Assert.Equal($"Comparison: {names[0]} and {names[1]} – contoso.test", pair.Title);
        context.AssertHealthy();
    });

    [Fact]
    public Task TheTreeMenuOfAnOu_ComparesTwoOus_WithDetailsDoubleClickCopyAndCsv() => WpfTestHost.RunAsync(async () =>
    {
        var clipboard = new RecordingClipboard();
        var files = new PreparedSaveDialog();
        await using var context = await UiTestContext.CreateAsync(configure: s =>
        {
            s.Replace(ServiceDescriptor.Singleton<IClipboardService>(clipboard));
            s.AddSingleton<IFileDialogService>(files);
        });
        var builder = context.Directory;
        var a = builder.AddOu("Wzorzec", context.Company.CompanyOu);
        var b = builder.AddOu("Kopia", context.Company.CompanyOu);
        builder.AddUser("Anna", "Nowak", a, new Dictionary<string, object?> { [Attr.Description] = "Kadry" });
        builder.AddUser("Anna", "Nowak", b, new Dictionary<string, object?> { [Attr.Description] = "Płace" });
        builder.AddUser("Ewa", "Zielińska", a);
        builder.AddUser("Piotr", "Mazur", b);
        await context.ConnectAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        var shell = main.Shell;
        await shell.InitializeAsync();
        await UiTestSupport.WaitForIdleAsync();

        // The menu of an OU offers it; the menu of the domain does not (its OUs would be inside it).
        var views = context.Services.GetRequiredService<ViewLibrary>();
        var dialogs = context.Services.GetRequiredService<IDialogService>();
        var node = await shell.Tree.ExpandToAsync(a);
        Assert.NotNull(node);
        var entry = Assert.Single(
            TreeMenu.Create(node, shell, views, dialogs).OfType<MenuItem>(), i => ReferenceEquals(i.Command, shell.CompareOusCommand));
        Assert.Equal("Compare OUs…", entry.Header);
        Assert.Equal(a, entry.CommandParameter);
        Assert.DoesNotContain(
            TreeMenu.Create(shell.Tree.DomainNode!, shell, views, dialogs).OfType<MenuItem>(),
            i => ReferenceEquals(i.Command, shell.CompareOusCommand));

        entry.Command.Execute(entry.CommandParameter);
        await UiWait.UntilAsync(() => Application.Current.Windows.OfType<CompareOusWindow>().Any(w => w.IsVisible), "the OU comparison window");
        var window = Application.Current.Windows.OfType<CompareOusWindow>().Single();
        var viewModel = window.ViewModel;
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Same(main, window.Owner);
        Assert.Equal("Comparison of OUs – contoso.test", window.Title);
        Assert.Equal(a, viewModel.BaseDnA);
        Assert.Contains("Wzorzec", window.BaseAText.Text, StringComparison.Ordinal);
        Assert.Equal("Not chosen", window.BaseBText.Text);
        Assert.False(window.CompareButton.IsEnabled);
        Assert.False(window.ExportButton.IsEnabled);

        // The checklist, shown when the operator opens it.
        window.AttributesExpander.IsExpanded = true;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(OuComparisonAttributes.All.Count, UiWait.Descendants<CheckBox>(window.AttributeGroupsList).Count());

        viewModel.BaseDnB = b;
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(window.CompareButton.IsEnabled);
        await viewModel.CompareCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => viewModel.HasResult && !viewModel.IsBusy, "the comparison");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        Assert.Equal("Comparison of OUs: Wzorzec and Kopia – contoso.test", window.Title);
        Assert.Equal(3, window.RowsList.Items.Count);
        Assert.Equal("Only in A: 1; only in B: 1; different: 1; same: 0.", window.PageStatus.Message);
        Assert.Equal("Only in A (1)", window.OnlyABox.Content);
        Assert.Equal(PageStatusKind.Done, window.PageStatus.Kind);

        // The differences of the selected object, under headers named after the OUs.
        var anna = viewModel.Rows.Single(r => r.Name == "Anna Nowak");
        viewModel.SelectedRow = anna;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal("Differences: Anna Nowak", window.DetailHeaderText.Text);
        Assert.Single(window.DetailList.Items);
        var detailColumns = ((GridView)window.DetailList.View).Columns;
        Assert.Equal("Wzorzec", detailColumns[1].Header);
        Assert.Equal("Kopia", detailColumns[2].Header);

        // Copy and CSV take the rows shown.
        window.CopyButton.Command.Execute(null);
        Assert.Contains("Ewa Zielińska", clipboard.Text, StringComparison.Ordinal);
        var path = Path.Combine(Path.GetTempPath(), $"admng-compare-ous-{Guid.NewGuid():N}.csv");
        files.NextSavePath = path;
        try
        {
            await viewModel.ExportCsvCommand.ExecuteAsync(null);
            var csv = await File.ReadAllTextAsync(path);
            Assert.Contains("Kadry", csv, StringComparison.Ordinal);
            Assert.Contains("Płace", csv, StringComparison.Ordinal);
            Assert.Contains("Piotr Mazur", csv, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }

        // Double click compares the two objects.
        window.RowsList.ScrollIntoView(anna);
        await UiTestSupport.WaitForIdleAsync();
        var container = Assert.IsType<ListViewItem>(window.RowsList.ItemContainerGenerator.ContainerFromItem(anna));
        container.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Control.MouseDoubleClickEvent });
        await UiWait.UntilAsync(() => Application.Current.Windows.OfType<CompareObjectsWindow>().Any(w => w.IsVisible), "the comparison window");
        var pair = Application.Current.Windows.OfType<CompareObjectsWindow>().Single();
        await UiWait.UntilAsync(() => pair.ViewModel.HasResult && !pair.ViewModel.IsNestedLoading, "the comparison of the two Annas");
        Assert.Equal("Comparison: Anna Nowak and Anna Nowak – contoso.test", pair.Title);
        Assert.Equal("Anna Nowak (contoso.test/Firma/Wzorzec)", ((GridView)pair.AttributesList.View).Columns[2].Header);
        pair.Close();

        // A state is hidden by its box; a new language rebuilds the checklist and the rows without a binding error.
        window.OnlyABox.IsChecked = false;
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(2, window.RowsList.Items.Count);
        var localizer = context.Services.GetRequiredService<ILocalizer>();
        localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal("Tylko w A (1)", window.OnlyABox.Content);
        Assert.Equal(OuComparisonAttributes.All.Count, UiWait.Descendants<CheckBox>(window.AttributeGroupsList).Count());
        localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        context.AssertHealthy();
    });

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

    private sealed class RecordingClipboard : IClipboardService
    {
        public string? Text { get; private set; }

        public bool SetText(string text)
        {
            Text = text;
            return true;
        }

        public bool SetSecret(string secret)
        {
            Text = secret;
            return true;
        }
    }
}
