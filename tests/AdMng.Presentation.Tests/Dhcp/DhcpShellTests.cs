using AdMng.Core.Dhcp;
using AdMng.Presentation.Dhcp;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.Connections;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.Presentation.Tests.Dhcp;

/// <summary>
/// The DHCP entry points of the main window (docs/dev/n4-dhcp-read.md 6): <c>tools.dhcp</c>, one tab for the server list, one
/// per server, one per scope and one search tab per server; and what the tabs say without a session.
/// </summary>
public sealed class DhcpShellTests
{
    private static ConnectionScopeHost CreateHost(FakeDhcpClient client)
    {
        var builder = new FakeDirectoryBuilder();
        builder.AddSampleCompany();
        builder.AddSampleDhcp();
        client.Servers[DhcpHarness.Server] = FakeDhcpServer.Sample();
        return new ConnectionScopeHost(
            services => services.AddSingleton<IDhcpClient>(client), [builder.Build(), new FakeDirectoryBuilder("fabrikam.test").Build()]);
    }

    [Fact]
    public async Task ToolsDhcp_NeedsAConnection_ThenOpensTheServerListOnce()
    {
        var client = new FakeDhcpClient();
        await using var host = CreateHost(client);
        await using var window = host.CreateConnection();
        var shell = window.Get<ShellViewModel>();

        Assert.True(shell.IsDhcpAvailable);
        Assert.False(shell.ShowDhcpServersCommand.CanExecute(null));
        var descriptor = shell.CommandPalette.Find("tools.dhcp")!;
        Assert.Same(shell.ShowDhcpServersCommand, descriptor.Command);
        Assert.Equal(string.Empty, descriptor.Shortcut);

        await window.ConnectAsync();
        await shell.InitializeAsync();
        await B2Harness.WaitUntilAsync(() => shell.ShowDhcpServersCommand.CanExecute(null));
        shell.ShowDhcpServersCommand.Execute(null);
        var servers = Assert.IsType<DhcpServersDocumentViewModel>(shell.SelectedTab);
        await B2Harness.WaitUntilAsync(() => !servers.IsLoading && servers.Rows.Count == 6);

        shell.ShowDhcpServersCommand.Execute(null);
        Assert.Same(servers, shell.SelectedTab);
        Assert.Single(shell.DhcpDocuments);
        Assert.Contains(servers.Status, shell.StatusParts);
        Assert.Same(servers.Status, shell.FrontStatus);
        Assert.Empty(client.Connections);
    }

    [Fact]
    public async Task AServer_ItsScopeAndASearch_OpenTabs_OnePerServerOneScopeAndOneSearch()
    {
        var client = new FakeDhcpClient();
        await using var host = CreateHost(client);
        await using var window = host.CreateConnection();
        await window.ConnectAsync();
        var shell = window.Get<ShellViewModel>();
        await shell.InitializeAsync();
        var servers = shell.OpenDhcpServers()!;
        await B2Harness.WaitUntilAsync(() => !servers.IsLoading && servers.Rows.Count == 6);

        servers.SelectedRow = servers.Rows.Single(r => r.Name == DhcpHarness.Server);
        servers.OpenServerCommand.Execute(null);
        var server = Assert.IsType<DhcpServerDocumentViewModel>(shell.SelectedTab);
        await B2Harness.WaitUntilAsync(() => !server.IsLoading && server.Rows.Count == 4);

        shell.SelectedTab = servers;
        servers.OpenServerCommand.Execute(null);
        Assert.Same(server, shell.SelectedTab);
        Assert.Single(client.Connections);

        server.SelectedScope = server.Rows.Single(r => r.ScopeId == "192.0.2.0");
        server.ShowLeasesCommand.Execute(null);
        var leases = Assert.IsType<DhcpLeasesDocumentViewModel>(shell.SelectedTab);
        await B2Harness.WaitUntilAsync(() => !leases.IsLoading && leases.Rows.Count == 4);

        shell.SelectedTab = server;
        server.ShowLeasesCommand.Execute(null);
        Assert.Same(leases, shell.SelectedTab);

        shell.SelectedTab = server;
        server.LeaseSearchText = "telefon";
        server.SearchLeasesCommand.Execute(null);
        var search = Assert.IsType<DhcpLeasesDocumentViewModel>(shell.SelectedTab);
        Assert.NotSame(leases, search);
        await B2Harness.WaitUntilAsync(() => !search.IsLoading && search.Rows.Count == 1);

        shell.SelectedTab = server;
        server.LeaseSearchText = "skaner";
        server.SearchLeasesCommand.Execute(null);
        Assert.Same(search, shell.SelectedTab);
        await B2Harness.WaitUntilAsync(() => !search.IsLoading && search.Rows.Count == 1 && search.Rows[0].HostName == "skaner-1");
        Assert.Equal(4, shell.DhcpDocuments.Count());
    }

    [Fact]
    public async Task AskingForAServerInAnotherForest_ReadsItsTabThere()
    {
        var client = new FakeDhcpClient();
        await using var host = CreateHost(client);
        await using var window = host.CreateConnection();
        await window.ConnectAsync();
        var shell = window.Get<ShellViewModel>();
        await shell.InitializeAsync();
        var server = shell.OpenDhcpServer(new DhcpServerRequest(DhcpHarness.Server))!;
        await B2Harness.WaitUntilAsync(() => !server.IsLoading && server.Rows.Count == 4);

        await window.Sessions.DisconnectAsync();
        await window.ConnectAsync("fabrikam.test");
        await B2Harness.WaitUntilAsync(() => server.IsOtherForest);
        Assert.Single(client.Connections);

        Assert.Same(server, shell.OpenDhcpServer(new DhcpServerRequest(DhcpHarness.Server)));
        await B2Harness.WaitUntilAsync(() => !server.IsLoading && server.Rows.Count == 4);
        Assert.False(server.IsOtherForest);
        Assert.Equal(2, client.Connections.Count);
    }

    [Fact]
    public async Task WithoutASession_TheTabsSayNotConnected_AndClosingTheWindowStopsTheRequests()
    {
        var client = new FakeDhcpClient();
        await using var host = CreateHost(client);
        var window = host.CreateConnection();
        var services = window.Get<DhcpServices>();
        var shell = window.Get<ShellViewModel>();

        var servers = shell.OpenDhcpServers()!;
        var server = shell.OpenDhcpServer(new DhcpServerRequest(DhcpHarness.Server))!;
        var leases = shell.OpenDhcpLeases(DhcpLeasesRequest.ForScope(DhcpHarness.Server, "192.0.2.0", null))!;

        Assert.All(new DhcpDocumentBase[] { servers, server, leases }, document => Assert.True(document.HasError));
        Assert.Empty(client.Connections);

        await window.DisposeAsync();
        Assert.False(services.RequestDocument(new DhcpServerRequest(DhcpHarness.Server)));
    }
}
