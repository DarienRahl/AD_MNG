using AdMng.Core.ActiveDirectory;
using AdMng.Core.Ldap;

namespace AdMng.Testing;

/// <summary>
/// DNS partitions, zones and records for Track N: <see cref="AddSampleDns"/> builds a forest with <c>DomainDnsZones</c>,
/// <c>ForestDnsZones</c>, a custom partition, the old <c>CN=System</c> container, a partition of another domain the DC does
/// not hold, a forward zone with aging, a reverse zone, <c>_msdcs</c>, root hints and a conditional forwarder, with stale
/// and tombstoned records.
/// </summary>
public sealed partial class FakeDirectoryBuilder
{
    /// <summary>The "now" the sample records are relative to.</summary>
    public static readonly DateTimeOffset DnsSampleNow = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    public string DomainDnsZonesDn => $"DC=DomainDnsZones,{DomainDn}";

    public string ForestDnsZonesDn => $"DC=ForestDnsZones,{DomainDn}";

    /// <summary>A crossRef of <c>CN=Partitions</c> (systemFlags 5: an application partition), created with its parents.</summary>
    public string AddDnsCrossRef(string rdn, string namingContext, int systemFlags = 5, params IReadOnlyList<string> replicas)
    {
        var configuration = Session.Info.ConfigurationNamingContext;
        SeedIfMissing(configuration, "container");
        var partitions = DistinguishedName.Parse(configuration).Child("CN", "Partitions").ToString();
        SeedIfMissing(partitions, "crossRefContainer");
        var dn = DistinguishedName.Parse(partitions).Child("CN", rdn).ToString();
        if (!Session.Exists(dn))
        {
            Session.Seed(dn, new Dictionary<string, object?>
            {
                [Attr.ObjectClass] = new[] { "top", "crossRef" },
                [Attr.SystemFlags] = systemFlags,
                ["nCName"] = namingContext,
                ["msDS-NC-Replica-Locations"] = replicas.Count > 0
                    ? replicas.Select(server => NtdsSettingsDn(server)).ToArray()
                    : null,
            });
        }

        return dn;
    }

    /// <summary>A partition head with its <c>CN=MicrosoftDNS</c> container (unless <paramref name="container"/> is false).</summary>
    public string AddDnsPartition(string namingContext, bool container = true)
    {
        SeedIfMissing(namingContext, "domainDNS");
        var microsoftDns = DistinguishedName.Parse(namingContext).Child("CN", "MicrosoftDNS").ToString();
        if (container)
        {
            SeedIfMissing(microsoftDns, "container");
        }

        return microsoftDns;
    }

    /// <summary>A <c>dnsZone</c> with the given <c>dNSProperty</c> values.</summary>
    public string AddDnsZone(string containerDn, string name, IReadOnlyList<byte[]>? properties = null, string? ownerSid = null)
    {
        var dn = Dn("DC", name, containerDn);
        return Session.Seed(dn, new Dictionary<string, object?>
        {
            [Attr.ObjectClass] = new[] { "top", "dnsZone" },
            ["dNSProperty"] = properties is { Count: > 0 } ? properties.ToArray() : null,
            [Attr.NtSecurityDescriptor] = ownerSid is null ? null : FakeSecurityDescriptor.Build(ownerSid, null),
        });
    }

    /// <summary>A <c>dnsNode</c> with the given <c>dnsRecord</c> values.</summary>
    public string AddDnsNode(string zoneDn, string name, IReadOnlyList<byte[]> records, bool tombstoned = false, string? ownerSid = null)
    {
        var dn = Dn("DC", name, zoneDn);
        return Session.Seed(dn, new Dictionary<string, object?>
        {
            [Attr.ObjectClass] = new[] { "top", "dnsNode" },
            ["dnsRecord"] = records.Count > 0 ? records.ToArray() : null,
            ["dNSTombstoned"] = tombstoned ? "TRUE" : null,
            [Attr.NtSecurityDescriptor] = ownerSid is null ? null : FakeSecurityDescriptor.Build(ownerSid, null),
        });
    }

    /// <summary>The sample forest described on the class (the addresses are documentation ranges).</summary>
    public SampleDns AddSampleDns()
    {
        var now = DnsSampleNow;
        AddDnsCrossRef(DomainDnsName.Split('.')[0].ToUpperInvariant(), DomainDn, systemFlags: 3);
        AddDnsCrossRef("Enterprise Configuration", Session.Info.ConfigurationNamingContext, systemFlags: 1);
        AddDnsCrossRef("Enterprise Schema", Session.Info.SchemaNamingContext, systemFlags: 1);
        AddDnsCrossRef("ODDZIAL", $"DC=oddzial,{DomainDn}", systemFlags: 3);
        AddDnsCrossRef("5f7ad2c0-1111-4f53-a111-000000000001", DomainDnsZonesDn, replicas: ["DC01"]);
        AddDnsCrossRef("5f7ad2c0-1111-4f53-a111-000000000002", ForestDnsZonesDn, replicas: ["DC01", "DC02"]);
        AddDnsCrossRef("5f7ad2c0-1111-4f53-a111-000000000003", $"DC=DomainDnsZones,DC=oddzial,{DomainDn}", replicas: ["DC03", "DC02"]);
        AddDnsCrossRef("5f7ad2c0-1111-4f53-a111-000000000004", $"DC=Aplikacje,{DomainDn}", replicas: ["DC01"]);
        AddDnsCrossRef("5f7ad2c0-1111-4f53-a111-000000000005", $"DC=Dane,{DomainDn}", replicas: ["DC01"]);

        var domainContainer = AddDnsPartition(DomainDnsZonesDn);
        var forestContainer = AddDnsPartition(ForestDnsZonesDn);
        var customContainer = AddDnsPartition($"DC=Aplikacje,{DomainDn}");
        AddDnsPartition($"DC=Dane,{DomainDn}", container: false);
        var systemDn = $"CN=System,{DomainDn}";
        SeedIfMissing(systemDn, "container");
        var systemContainer = $"CN=MicrosoftDNS,{systemDn}";
        SeedIfMissing(systemContainer, "container");

        var admins = $"{DomainSid}-{WellKnownRids.DomainAdmins}";
        var pcSid = NextSid();
        var secureAging = new[]
        {
            FakeDnsData.Property(0x01, 1u),
            FakeDnsData.Property(0x02, [2]),
            FakeDnsData.Property(0x10, 168u),
            FakeDnsData.Property(0x20, 168u),
            FakeDnsData.Property(0x40, 1u),
            FakeDnsData.Property(0x12, FakeDnsData.Hours(now.AddDays(-30))),
            FakeDnsData.Property(0x11, FakeDnsData.Ip4Array("192.0.2.10")),
        };

        var forward = AddDnsZone(domainContainer, "contoso.test", secureAging, admins);
        AddDnsNode(forward, "@",
        [
            FakeDnsData.Soa("dc01.contoso.test", "hostmaster.contoso.test", 42),
            FakeDnsData.Ns("dc01.contoso.test"),
            FakeDnsData.A("192.0.2.10"),
            FakeDnsData.Mx(10, "poczta.contoso.test"),
        ]);
        AddDnsNode(forward, "dc01", [FakeDnsData.A("192.0.2.10")]);
        AddDnsNode(forward, "waw-pc001", [FakeDnsData.A("192.0.2.21", 1200, FakeDnsData.Hours(now.AddDays(-40)))], ownerSid: pcSid);
        AddDnsNode(forward, "waw-pc002", [FakeDnsData.A("192.0.2.22", 1200, FakeDnsData.Hours(now.AddDays(-1)))]);
        AddDnsNode(forward, "drukarka-łódź", [FakeDnsData.Cname("waw-pc001.contoso.test")]);
        AddDnsNode(forward, "poczta", [FakeDnsData.A("192.0.2.25"), FakeDnsData.Aaaa("2001:db8::25")]);
        AddDnsNode(forward, "_ldap._tcp", [FakeDnsData.Srv(0, 100, 389, "dc01.contoso.test")]);
        AddDnsNode(forward, "_msdcs", [FakeDnsData.Ns("dc01.contoso.test")]);
        AddDnsNode(forward, "notatki", [FakeDnsData.Txt("Zażółć gęślą jaźń", "v=spf1 -all")]);
        AddDnsNode(forward, "stary-serwer", [FakeDnsData.Tombstone(now.AddDays(-2))], tombstoned: true);
        AddDnsNode(forward, "pusty", []);

        var reverse = AddDnsZone(domainContainer, "2.0.192.in-addr.arpa", [FakeDnsData.Property(0x01, 1u), FakeDnsData.Property(0x02, [1])]);
        AddDnsNode(reverse, "@", [FakeDnsData.Soa("dc01.contoso.test", "hostmaster.contoso.test"), FakeDnsData.Ns("dc01.contoso.test")]);
        AddDnsNode(reverse, "10", [FakeDnsData.Ptr("dc01.contoso.test")]);
        AddDnsNode(reverse, "21", [FakeDnsData.Ptr("waw-pc001.contoso.test", FakeDnsData.Hours(now.AddDays(-40)))]);
        AddDnsNode(reverse, "25", [FakeDnsData.Ptr("poczta.contoso.test")]);

        var forwarder = AddDnsZone(domainContainer, "partner.test",
        [
            FakeDnsData.Property(0x01, 4u),
            FakeDnsData.Property(0x81, FakeDnsData.Ip4Array("198.51.100.53")),
            FakeDnsData.Property(0x91, FakeDnsData.AddressArray("198.51.100.53", "2001:db8::53")),
        ]);

        var rootHints = AddDnsZone(domainContainer, "RootDNSServers", [FakeDnsData.Property(0x01, 0u)]);
        AddDnsNode(rootHints, "@", [FakeDnsData.Ns("a.root-servers.net")]);
        AddDnsNode(rootHints, "a.root-servers.net", [FakeDnsData.A("203.0.113.4")]);

        var msdcs = AddDnsZone(forestContainer, "_msdcs.contoso.test", [FakeDnsData.Property(0x01, 1u), FakeDnsData.Property(0x02, [2])]);
        AddDnsNode(msdcs, "@", [FakeDnsData.Soa("dc01.contoso.test", "hostmaster.contoso.test")]);
        AddDnsNode(msdcs, "_ldap._tcp.dc", [FakeDnsData.Srv(0, 100, 389, "dc01.contoso.test")]);
        AddDnsNode(msdcs, "gc", [FakeDnsData.A("192.0.2.10")]);

        var custom = AddDnsZone(customContainer, "aplikacje.test", [FakeDnsData.Property(0x01, 1u)]);
        AddDnsNode(custom, "crm", [FakeDnsData.A("192.0.2.40")]);

        var legacy = AddDnsZone(systemContainer, "stara-firma.test", [FakeDnsData.Property(0x01, 1u)]);
        AddDnsNode(legacy, "www", [FakeDnsData.A("192.0.2.50")]);

        return new SampleDns(forward, reverse, forwarder, rootHints, msdcs, custom, legacy, admins, pcSid);
    }

    private string NtdsSettingsDn(string server) =>
        DistinguishedName.Parse(Session.Info.ConfigurationNamingContext)
            .Child("CN", "Sites").Child("CN", "Default-First-Site-Name").Child("CN", "Servers").Child("CN", server)
            .Child("CN", "NTDS Settings").ToString();

    private void SeedIfMissing(string dn, string objectClass)
    {
        if (!Session.Exists(dn))
        {
            Session.Seed(dn, new Dictionary<string, object?> { [Attr.ObjectClass] = new[] { "top", objectClass } });
        }
    }
}

/// <summary>The DNs of <see cref="FakeDirectoryBuilder.AddSampleDns"/>.</summary>
public sealed record SampleDns(
    string ForwardZone,
    string ReverseZone,
    string ForwarderZone,
    string RootHintsZone,
    string MsdcsZone,
    string CustomZone,
    string LegacyZone,
    string ZoneOwnerSid,
    string ComputerSid);
