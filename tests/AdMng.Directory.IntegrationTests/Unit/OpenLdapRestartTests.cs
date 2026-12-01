using System.DirectoryServices.Protocols;
using System.Net;
using System.Net.Sockets;
using AdMng.Core.Directory;
using Microsoft.Extensions.Logging.Abstractions;
using DirectoryException = AdMng.Core.Directory.DirectoryException;

namespace AdMng.Directory.IntegrationTests.Unit;

/// <summary>
/// libldap ends a request with "server down" (LDAP 81) when a signal interrupts its wait for the answer, unless
/// <c>LDAP_OPT_RESTART</c> is on - and it is off in a new handle. The lab runs failed now and then with "server unavailable"
/// on the first request of a connection, with the system error 4 (<c>EINTR</c>) and nothing on the server's side.
/// <c>LdapConnectionFactory</c> switches the option on for the process before it creates a connection. Only Linux and macOS
/// use libldap.
/// </summary>
/// <remarks>
/// The option is global and stays for the process, so no test of this project switches it on by itself
/// (<c>OpenLdapTls.EnableRestartOnSignals</c>): only the factory does. Without the factory's call this test fails, and in
/// a full run so do <c>Integration/SignalTests</c>.
/// </remarks>
public sealed class OpenLdapRestartTests
{
    [Fact]
    public async Task TheConnectionFactory_SwitchesTheOptionOnForTheProcess()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows does not use libldap.");
            return;
        }

        // Nobody listens on the port: the factory creates the connection, and with it switches the option on, before the
        // bind fails.
        var settings = ConnectionSettings.Create(
            new ConnectionOptions
            {
                Server = "127.0.0.1",
                Port = UnusedLocalPort(),
                Domain = "contoso.test",
                Authentication = AuthenticationMode.SimpleBind,
                Security = TransportSecurity.None,
                AllowInsecureSimpleBind = true,
                UserName = "jan@contoso.test",
                RequestTimeout = TimeSpan.FromSeconds(10),
                ConnectTimeout = TimeSpan.FromSeconds(2),
            },
            new NetworkCredential(string.Empty, "x"),
            isWindows: false);
        var factory = new LdapConnectionFactory(settings, "127.0.0.1", "contoso.test", NullLogger.Instance);

        await Assert.ThrowsAsync<DirectoryException>(() => factory.OpenAsync(probeReachability: false, TestContext.Current.CancellationToken));

        // libldap copies its global options into every new handle, so a handle made afterwards shows what the factory set.
        using var connection = new LdapConnection(new LdapDirectoryIdentifier("127.0.0.1", 1, false, false));
        Assert.True(OpenLdapTls.IsRestartEnabled(connection));
    }

    private static int UnusedLocalPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
