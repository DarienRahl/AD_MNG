using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Dhcp;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Directory.IntegrationTests.Infrastructure;
using AdMng.Testing;

namespace AdMng.Directory.IntegrationTests.Integration;

/// <summary>
/// Track N, stage N4 (docs/dev/n4-dhcp-read.md): the authorised DHCP servers of the lab forest. The test writes both
/// kinds of <c>dHCPClass</c> object below <c>CN=NetServices</c> (<c>DhcpRoot</c> and a server object), reads them with the
/// reader and removes what it wrote. LDAP only: the lab has no DHCP server.
/// </summary>
public sealed class DhcpServersLabTests(LabFixture lab)
{
    private static readonly string Suffix = Guid.NewGuid().ToString("N")[..8];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheAuthorisationObjects_AreReadWithTheirComputers()
    {
        LabSettings.RequireLab();
        var session = lab.Admin;
        var netServices = DistinguishedName.Parse(session.Info.ConfigurationNamingContext).Child("CN", "Services").Child("CN", "NetServices");
        var controller = await DomainControllerHostAsync(session);
        var missing = $"admngit-dhcp-{Suffix}.{LabSettings.DomainDns}";
        var elsewhere = $"admngit-dhcp-{Suffix}.inna-domena.test";
        var values = new[]
        {
            FakeDirectoryBuilder.DhcpServersValue("192.0.2.211", controller),
            FakeDirectoryBuilder.DhcpServersValue("192.0.2.212", missing),
            FakeDirectoryBuilder.DhcpServersValue("192.0.2.213", elsewhere),
        };
        var root = netServices.Child("CN", "DhcpRoot").ToString();
        var server = netServices.Child("CN", missing).ToString();
        var createdRoot = false;
        var rootWritten = false;
        IDirectorySession? catalog = null;
        try
        {
            if (await session.GetAsync(root, [Attr.Name], Ct) is null)
            {
                await AddAsync(session, root, "DhcpRoot", values);
                createdRoot = true;
            }
            else
            {
                await session.ModifyAsync(root, [AttributeModification.Add("dhcpServers", [.. values])], ModifyOptions.Idempotent, Ct);
            }

            rootWritten = true;
            await AddAsync(session, server, missing, [values[1]]);

            var list = await DhcpServerDirectoryReader.ReadAsync(
                session,
                async ct => catalog = await new LdapDirectoryConnector().ConnectGlobalCatalogAsync(session, ct),
                100,
                Ct);

            Assert.False(list.IsContainerMissing);
            Assert.False(list.IsComputerLookupFailed);
            Assert.False(list.IsCatalogUnavailable);
            var dc = list.Servers.Single(s => string.Equals(s.Name, controller, StringComparison.OrdinalIgnoreCase));
            Assert.Equal(DhcpComputerState.DomainController, dc.ComputerState);
            Assert.Contains("192.0.2.211", dc.Addresses);
            Assert.NotNull(dc.ComputerDn);
            var noComputer = list.Servers.Single(s => s.Name == missing);
            Assert.Equal(DhcpComputerState.Missing, noComputer.ComputerState);
            Assert.Equal(["192.0.2.212"], noComputer.Addresses);
            Assert.Contains(root, noComputer.ListedIn, StringComparer.OrdinalIgnoreCase);
            Assert.Contains(server, noComputer.ListedIn, StringComparer.OrdinalIgnoreCase);

            // A global catalog that is ready says that another domain has no such computer either; without one, not checked.
            var other = list.Servers.Single(s => s.Name == elsewhere);
            Assert.Equal(
                session.Info.IsGlobalCatalogReady == true ? DhcpComputerState.Missing : DhcpComputerState.NotChecked,
                other.ComputerState);
        }
        finally
        {
            if (catalog is not null)
            {
                await catalog.DisposeAsync();
            }

            await DeleteAsync(session, server);
            if (createdRoot)
            {
                await DeleteAsync(session, root);
            }
            else if (rootWritten)
            {
                await session.ModifyAsync(root, [AttributeModification.Delete("dhcpServers", [.. values])], ModifyOptions.Idempotent, CancellationToken.None);
            }
        }
    }

    /// <summary>The DNS host name of a domain controller of the lab.</summary>
    private static async Task<string> DomainControllerHostAsync(IDirectorySession session)
    {
        await foreach (var computer in session.SearchAsync(new DirectorySearch
        {
            BaseDn = session.Info.DefaultNamingContext,
            Filter = LdapFilter.And(
                LdapFilter.Equal(Attr.ObjectCategory, ObjectClasses.Computer),
                LdapFilter.BitAnd(Attr.UserAccountControl, (int)UserAccountControl.ServerTrustAccount)),
            Attributes = [Attr.DnsHostName],
        }, Ct))
        {
            if (computer.GetString(Attr.DnsHostName) is { } host)
            {
                return host.ToLower(CultureInfo.InvariantCulture);
            }
        }

        throw new InvalidOperationException("The lab has no domain controller with a DNS host name.");
    }

    private static Task AddAsync(IDirectorySession session, string dn, string name, IReadOnlyList<string> values) => session.AddAsync(
        dn,
        new Dictionary<string, IReadOnlyList<object>>
        {
            [Attr.ObjectClass] = ["top", "dHCPClass"],
            ["dhcpFlags"] = ["0"],
            ["dhcpIdentification"] = [name],
            ["dhcpType"] = ["1"],
            ["dhcpUniqueKey"] = ["0"],
            ["dhcpServers"] = [.. values],
        },
        Ct);

    private static async Task DeleteAsync(IDirectorySession session, string dn)
    {
        try
        {
            await session.DeleteAsync(dn, subtree: false, CancellationToken.None);
        }
        catch (DirectoryException ex) when (ex.Kind == DirectoryErrorKind.NoSuchObject)
        {
            // Never written.
        }
    }
}
