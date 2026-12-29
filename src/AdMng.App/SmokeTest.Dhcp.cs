using AdMng.App.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.Dhcp;
using AdMng.Presentation.Dhcp;
using AdMng.Remote;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App;

/// <summary>Track N, stage N4 first part (docs/dev/n4-dhcp-read.md 6): the DHCP documents in the smoke test.</summary>
internal static partial class SmokeTest
{
    /// <summary>
    /// The list of the authorised servers, a server, the leases of a scope and a lease search as tabs of the (disconnected)
    /// main window: nothing is read, no server is contacted, each view says "not connected" and <i>Narzędzia → Serwery
    /// DHCP…</i> is disabled. The documents over the fake directory and client are covered by the UI tests.
    /// </summary>
    private static async Task RenderDhcpAsync(MainWindow main, IServiceProvider services)
    {
        var shell = main.Shell;
        if (!shell.IsDhcpAvailable || shell.ShowDhcpServersCommand.CanExecute(null))
        {
            throw new InvalidOperationException("Tools → DHCP servers needs the DHCP services and a connection.");
        }

        if (services.GetRequiredService<IDhcpClient>() is not CimDhcpClient)
        {
            throw new InvalidOperationException("The DHCP client of the application is not the CIM client.");
        }

        var servers = shell.OpenDhcpServers() ?? throw new InvalidOperationException("The DHCP server list did not open.");
        await UiTestSupport.WaitForIdleAsync().ConfigureAwait(true);
        var server = shell.OpenDhcpServer(new DhcpServerRequest("dhcp01.contoso.test"))
            ?? throw new InvalidOperationException("A DHCP server document did not open.");
        await UiTestSupport.WaitForIdleAsync().ConfigureAwait(true);
        foreach (var request in new[]
        {
            DhcpLeasesRequest.ForScope("dhcp01.contoso.test", "192.0.2.0", "Office"),
            DhcpLeasesRequest.ForSearch("dhcp01.contoso.test", "laptop"),
        })
        {
            var leases = shell.OpenDhcpLeases(request) ?? throw new InvalidOperationException("A DHCP leases document did not open.");
            await UiTestSupport.WaitForIdleAsync().ConfigureAwait(true);
            if (!leases.HasError || leases.Rows.Count > 0)
            {
                throw new InvalidOperationException("A DHCP leases document of a disconnected window should wait for a connection.");
            }
        }

        if (!servers.HasError || servers.Rows.Count > 0 || servers.CheckServersCommand.CanExecute(null))
        {
            throw new InvalidOperationException("The DHCP server list of a disconnected window should wait for a connection.");
        }

        if (!server.HasError || server.Rows.Count > 0 || server.ShowLeasesCommand.CanExecute(null) || server.SearchLeasesCommand.CanExecute(null))
        {
            throw new InvalidOperationException("A DHCP server document of a disconnected window should wait for a connection.");
        }
    }
}
