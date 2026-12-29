using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Ldap;

namespace AdMng.Testing;

/// <summary>
/// The authorised DHCP servers of Track N: <see cref="AddSampleDhcp"/> writes <c>CN=NetServices</c> with <c>DhcpRoot</c>
/// and server objects (values in the MS-DHCPE form) and the computer objects of some of the servers.
/// </summary>
public sealed partial class FakeDirectoryBuilder
{
    public string NetServicesDn => $"CN=NetServices,CN=Services,{Session.Info.ConfigurationNamingContext}";

    /// <summary>A <c>dhcpServers</c> value in the form MS-DHCPE documents.</summary>
    public static string DhcpServersValue(string address, string? serverName, string? objectName = null) =>
        string.Create(CultureInfo.InvariantCulture, $"i{address}$rcn={objectName ?? serverName}$f0x00000000$s{serverName}$");

    /// <summary><c>CN=NetServices</c> with its parents (a fake forest has none until asked).</summary>
    public string AddNetServices()
    {
        var configuration = Session.Info.ConfigurationNamingContext;
        SeedIfMissing(configuration, "container");
        SeedIfMissing(DistinguishedName.Parse(configuration).Child("CN", "Services").ToString(), "container");
        SeedIfMissing(NetServicesDn, "container");
        return NetServicesDn;
    }

    /// <summary>A <c>dHCPClass</c> object of <c>CN=NetServices</c> (<c>DhcpRoot</c> or a server) with its values.</summary>
    public string AddDhcpObject(string name, params string[] servers)
    {
        var dn = Dn("CN", name, AddNetServices());
        return Session.Seed(dn, new Dictionary<string, object?>
        {
            [Attr.ObjectClass] = new[] { "top", "dHCPClass" },
            ["dhcpFlags"] = "0",
            ["dhcpIdentification"] = name,
            ["dhcpType"] = 1,
            ["dhcpUniqueKey"] = "0",
            ["dhcpServers"] = servers.Length > 0 ? servers : null,
        });
    }

    /// <summary>
    /// Authorised: <c>dhcp01</c> (computer, two addresses, a server object), the domain controller <c>dc01</c> (a server
    /// object), <c>dhcp02</c> (a disabled computer), <c>dhcp-magazyn</c> (no computer), a server of the domain
    /// <c>oddzial</c> (not in this domain) and an address without a name. Addresses are documentation ranges.
    /// </summary>
    public SampleDhcp AddSampleDhcp()
    {
        var dhcp01 = AddComputer("DHCP01", ComputersDn, new Dictionary<string, object?> { [Attr.OperatingSystem] = "Windows Server 2025 Standard" });
        var dhcp02 = AddComputer("DHCP02", ComputersDn, new Dictionary<string, object?>
        {
            [Attr.UserAccountControl] = (int)(UserAccountControl.WorkstationTrustAccount | UserAccountControl.AccountDisable),
        });
        var root = AddDhcpObject(
            "DhcpRoot",
            DhcpServersValue("192.0.2.10", $"dhcp01.{DomainDnsName}"),
            DhcpServersValue("192.0.2.11", $"dc01.{DomainDnsName}"),
            DhcpServersValue("192.0.2.12", $"dhcp02.{DomainDnsName}"),
            DhcpServersValue("198.51.100.20", $"dhcp-magazyn.{DomainDnsName}"),
            DhcpServersValue("198.51.100.30", $"dhcp01.oddzial.{DomainDnsName}"),
            DhcpServersValue("192.0.2.99", serverName: null));
        var server = AddDhcpObject(
            $"dhcp01.{DomainDnsName}",
            DhcpServersValue("192.0.2.10", $"dhcp01.{DomainDnsName}"),
            DhcpServersValue("192.0.2.13", $"DHCP01.{DomainDnsName}."));
        var controller = AddDhcpObject($"dc01.{DomainDnsName}", DhcpServersValue("192.0.2.11", $"dc01.{DomainDnsName}"));
        return new SampleDhcp(root, server, controller, dhcp01, dhcp02);
    }
}

/// <summary>What <see cref="FakeDirectoryBuilder.AddSampleDhcp"/> wrote.</summary>
public sealed record SampleDhcp(string RootDn, string ServerDn, string ControllerDn, string Dhcp01Dn, string Dhcp02Dn);
