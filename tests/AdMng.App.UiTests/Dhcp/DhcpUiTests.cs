using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AdMng.App.Behaviors;
using AdMng.App.Dhcp;
using AdMng.App.Infrastructure;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.Computers.Remote;
using AdMng.Core.Dhcp;
using AdMng.Presentation.Dhcp;
using AdMng.Presentation.Feedback;
using AdMng.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.App.UiTests.Dhcp;

/// <summary>
/// DHCP (Track N, stage N4 first part) in the main window over the sample authorised servers of the in-memory directory and
/// the fake DHCP client: Narzędzia → Serwery DHCP opens one tab without contacting a server; Check servers; a server opened
/// by a double click with its scopes and options; the lease search and the leases of a scope; binding-error free.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class DhcpUiTests
{
    private const string Dhcp01 = "dhcp01.contoso.test";

    [Fact]
    public Task Dhcp_FromTheToolsMenu_ListsTheServers_ChecksThem_AndOpensTheScopesAndLeases() => WpfTestHost.RunAsync(async () =>
    {
        var client = SampleClient();
        await using var context = await UiTestContext.CreateAsync(
            language: "pl", configure: services => services.Replace(ServiceDescriptor.Singleton<IDhcpClient>(client)));
        context.Directory.AddSampleDhcp();
        await context.ConnectAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        var shell = main.Shell;
        await shell.InitializeAsync();

        // Narzędzia offers it right under the DNS security review, the palette has it.
        var tools = LogicalTreeHelper.GetChildren(main.MainMenu).OfType<MenuItem>()
            .Select(m => m.Items.OfType<MenuItem>().ToList())
            .Single(items => items.Any(i => CommandMenu.GetId(i) == "tools.dhcp"));
        var item = tools.Single(i => CommandMenu.GetId(i) == "tools.dhcp");
        Assert.Equal(tools.FindIndex(i => CommandMenu.GetId(i) == "tools.dnsReview") + 1, tools.IndexOf(item));
        Assert.Same(shell.ShowDhcpServersCommand, item.Command);
        Assert.True(item.Command.CanExecute(null));
        Assert.Equal("Serwery DHCP…", item.Header);
        Assert.Contains(shell.CommandPalette.Commands, c => c.Id == "tools.dhcp");

        item.Command.Execute(item.CommandParameter);
        var servers = Assert.IsType<DhcpServersDocumentViewModel>(shell.SelectedTab);
        await UiWait.UntilAsync(() => !servers.IsLoading && servers.Rows.Count == 6, "the server list");
        var view = await ViewAsync<DhcpServersView>(main, servers);
        Assert.Equal("Serwery DHCP", view.TitleText.Text);
        Assert.Equal(TextTrimming.CharacterEllipsis, view.TitleText.TextTrimming);
        Assert.Equal(6, view.ServersList.Items.Count);
        Assert.True(VirtualizingPanel.GetIsVirtualizing(view.ServersList));
        await StatusAsync(view.PageStatus, PageStatusKind.Idle, "Autoryzowane serwery: 6");
        Assert.False(view.RefreshButton.IsRunning);
        Assert.False(view.CheckServersButton.IsRunning);
        Assert.Same(servers.CheckServersCommand, view.CheckServersButton.Command);
        Assert.False(view.OpenServerButton.IsEnabled);
        Assert.True(view.ExportCsvButton.IsEnabled);
        Assert.Equal(Visibility.Visible, view.CheckHintNote.Visibility);
        Assert.Equal(Visibility.Visible, view.FindingsPanel.Visibility);
        Assert.Empty(view.NotesList.Items.Cast<object>());
        AssertHeadersAreNotTrimmed((GridView)view.ServersList.View);

        // Opening the list contacts no server.
        Assert.Empty(client.Connections);

        // An entry that has only an address cannot be opened and says why; a named one can.
        view.ServersList.SelectedItem = servers.Rows[^1];
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.False(view.OpenServerButton.IsEnabled);
        Assert.Equal(Visibility.Visible, view.OpenHintText.Visibility);
        var dhcp01 = servers.Rows.Single(r => r.Name == Dhcp01);
        view.ServersList.SelectedItem = dhcp01;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(view.OpenServerButton.IsEnabled);
        Assert.Equal(Visibility.Collapsed, view.OpenHintText.Visibility);
        var menu = view.ServersList.ContextMenu!;
        menu.PlacementTarget = view.ServersList;
        menu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Same(servers.OpenServerCommand, view.OpenServerMenuItem.Command);
        Assert.Same(servers.CheckServersCommand, view.CheckServersMenuItem.Command);
        menu.IsOpen = false;

        // The filter, the empty state and Ctrl+F.
        await shell.FindCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Same(view.SearchBox, FocusManager.GetFocusedElement(FocusManager.GetFocusScope(view.SearchBox)));
        servers.SearchText = "magazyn";
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Single(view.ServersList.Items.OfType<DhcpServerRowViewModel>());
        Assert.Equal(Visibility.Visible, view.FilterText.Visibility);
        servers.SearchText = "nie-ma-takiego";
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.True(view.EmptyList.HasMessage);
        Assert.True(view.EmptyList.HasAction);
        servers.ClearFiltersCommand.Execute(null);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(6, view.ServersList.Items.Count);
        Assert.False(view.EmptyList.HasMessage);

        // Check servers: what each said, on the list and in the findings.
        view.CheckServersButton.Command.Execute(null);
        await UiWait.UntilAsync(
            () => !servers.IsChecking && servers.Rows.Any(r => r.Check == DhcpServerCheck.Answers), "the check of the servers");
        await ShownAsync(main);
        await StatusAsync(view.PageStatus, PageStatusKind.Attention, "Sprawdzone serwery: 5, odpowiedziało: 2, bez odpowiedzi: 1, inne błędy: 2.");
        Assert.Equal(("Odpowiada", "4"), (dhcp01.StatusText, dhcp01.ScopeCountText));
        Assert.Equal("Odmowa dostępu.", servers.Rows.Single(r => r.Name == "dc01.contoso.test").StatusText);
        Assert.Equal(Visibility.Collapsed, view.CheckHintNote.Visibility);
        Assert.True(view.FindingsList.Items.Count >= 5);
        Assert.False(view.CheckServersButton.IsRunning);
        Assert.Equal(0, client.OpenSessions);

        // A double click on a server opens its tab with the scopes.
        DoubleClick(view.ServersList, dhcp01);
        var server = Assert.IsType<DhcpServerDocumentViewModel>(shell.SelectedTab);
        await UiWait.UntilAsync(() => !server.IsLoading && server.Rows.Count == 4, "the scopes");
        var serverView = await ViewAsync<DhcpServerView>(main, server);
        Assert.Equal("Serwer DHCP dhcp01.contoso.test", serverView.TitleText.Text);
        Assert.Equal(4, serverView.ScopesList.Items.Count);
        Assert.True(VirtualizingPanel.GetIsVirtualizing(serverView.ScopesList));
        Assert.Equal(3, serverView.ServerOptionsList.Items.Count);
        Assert.Empty(serverView.ScopeOptionsList.Items.Cast<object>());
        Assert.Equal("Wybierz zakres, aby zobaczyć jego opcje.", serverView.ScopeOptionsText.Text);
        Assert.Equal(Visibility.Visible, serverView.FindingsPanel.Visibility);
        Assert.Equal(3, serverView.FindingsList.Items.Count);
        Assert.False(serverView.ShowLeasesButton.IsEnabled);
        Assert.False(serverView.SearchLeasesButton.IsEnabled);
        AssertHeadersAreNotTrimmed((GridView)serverView.ScopesList.View);
        AssertHeadersAreNotTrimmed((GridView)serverView.ServerOptionsList.View);
        AssertHeadersAreNotTrimmed((GridView)serverView.ScopeOptionsList.View);

        // The options of the selected scope.
        var office = server.Rows.Single(r => r.ScopeId == "192.0.2.0");
        serverView.ScopesList.SelectedItem = office;
        await UiWait.UntilAsync(() => serverView.ScopeOptionsList.Items.Count == 4, "the options of the scope");
        Assert.Equal(Visibility.Collapsed, serverView.ScopeOptionsText.Visibility);
        Assert.Equal(Visibility.Collapsed, serverView.ScopeOptionsRing.Visibility);
        Assert.True(serverView.ShowLeasesButton.IsEnabled);
        var scopeMenu = serverView.ScopesList.ContextMenu!;
        scopeMenu.PlacementTarget = serverView.ScopesList;
        scopeMenu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Same(server.ShowLeasesCommand, serverView.ShowLeasesMenuItem.Command);
        Assert.True(serverView.ShowLeasesMenuItem.IsEnabled);
        scopeMenu.IsOpen = false;

        server.SearchText = "kraków";
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Single(serverView.ScopesList.Items.OfType<DhcpScopeRowViewModel>());
        server.ClearFiltersCommand.Execute(null);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(4, serverView.ScopesList.Items.Count);

        // The lease search over every scope opens a tab with the scope column.
        serverView.LeaseSearchBox.Text = "00-15-5d";
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(serverView.SearchLeasesButton.IsEnabled);
        serverView.SearchLeasesButton.Command.Execute(null);
        var search = Assert.IsType<DhcpLeasesDocumentViewModel>(shell.SelectedTab);
        await UiWait.UntilAsync(() => !search.IsLoading && search.Rows.Count == 2, "the lease search");
        var searchView = await ViewAsync<DhcpLeasesView>(main, search);
        Assert.Equal("Wyszukiwanie „00-15-5d” we wszystkich zakresach", searchView.HeadingText.Text);
        Assert.Equal(0, searchView.LeasesGrid.Columns.IndexOf(searchView.ScopeColumn));
        AssertHeadersAreNotTrimmed(searchView.LeasesGrid);

        // The leases of one scope (no scope column): all states, the filter, F5.
        shell.SelectedTab = server;
        await ShownAsync(main);
        DoubleClick(serverView.ScopesList, office);
        var leases = Assert.IsType<DhcpLeasesDocumentViewModel>(shell.SelectedTab);
        await UiWait.UntilAsync(() => !leases.IsLoading && leases.Rows.Count == 4, "the leases of the scope");
        var leasesView = await ViewAsync<DhcpLeasesView>(main, leases);
        Assert.Equal("Zakres 192.0.2.0 (Biuro Kraków)", leasesView.HeadingText.Text);
        Assert.DoesNotContain(leasesView.ScopeColumn, leasesView.LeasesGrid.Columns);
        Assert.True(VirtualizingPanel.GetIsVirtualizing(leasesView.LeasesList));
        AssertHeadersAreNotTrimmed(leasesView.LeasesGrid);
        leasesView.AllStatesBox.IsChecked = true;
        await UiWait.UntilAsync(() => !leases.IsLoading && leases.Rows.Count == 5, "every lease state");
        leases.SearchText = "drukarka";
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Single(leasesView.LeasesList.Items.OfType<DhcpLeaseRowViewModel>());
        leases.SearchText = "nie-ma-takiego";
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.True(leasesView.EmptyList.HasMessage);
        leases.ClearFiltersCommand.Execute(null);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(5, leasesView.LeasesList.Items.Count);
        await shell.RefreshCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => !leases.IsLoading && leases.Rows.Count == 5, "the second read");

        // The command selects the one server list again.
        item.Command.Execute(item.CommandParameter);
        Assert.Same(servers, shell.SelectedTab);
        Assert.Single(shell.Documents.OfType<DhcpServersDocumentViewModel>());
        Assert.Equal(1, client.OpenSessions); // the server tab keeps its session while it holds its data
        Assert.Empty(context.Directory.Session.Writes);
        context.AssertHealthy();
    });

    /// <summary>
    /// <c>dhcp01</c> answers with the sample data, <c>dc01</c> denies access, <c>dhcp02</c> is not there (does not answer),
    /// <c>dhcp-magazyn</c> has no scope, <c>dhcp01.oddzial</c> has no DHCP provider.
    /// </summary>
    private static FakeDhcpClient SampleClient()
    {
        var client = new FakeDhcpClient();
        client.Servers[Dhcp01] = FakeDhcpServer.Sample();
        client.Servers["dc01.contoso.test"] = new FakeDhcpServer { ConnectFailure = RemoteErrorKind.AccessDenied };
        client.Servers["dhcp-magazyn.contoso.test"] = new FakeDhcpServer();
        client.Servers["dhcp01.oddzial.contoso.test"] = new FakeDhcpServer { Failure = RemoteErrorKind.NotSupported };
        return client;
    }

    /// <summary>The view of a document, waited for (the layout pass builds it).</summary>
    private static async Task<T> ViewAsync<T>(MainWindow main, object document)
        where T : FrameworkElement
    {
        await UiWait.UntilAsync(
            () =>
            {
                main.UpdateLayout();
                return UiWait.Descendants<T>(main).Any(v => ReferenceEquals(v.DataContext, document) && v.IsVisible);
            },
            $"the view {typeof(T).Name}");
        return UiWait.Descendants<T>(main).Single(v => ReferenceEquals(v.DataContext, document));
    }

    private static Task StatusAsync(AdMng.App.Controls.StatusLine line, PageStatusKind kind, string text) => UiWait.UntilAsync(
        () => line.Kind == kind && line.Message.Contains(text, StringComparison.Ordinal), $"the status line says \"{text}\"");

    private static async Task ShownAsync(MainWindow main)
    {
        main.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
    }

    private static void DoubleClick(ListView list, object row)
    {
        list.ScrollIntoView(row);
        list.UpdateLayout();
        var container = Assert.IsType<ListViewItem>(list.ItemContainerGenerator.ContainerFromItem(row));
        container.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Control.MouseDoubleClickEvent });
    }

    private static void AssertHeadersAreNotTrimmed(GridView view)
    {
        foreach (var column in view.Columns)
        {
            var text = Assert.IsType<string>(column.Header);
            var header = new TextBlock { Text = text };
            header.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Assert.True(column.Width > header.DesiredSize.Width + 16, text);
        }
    }
}
