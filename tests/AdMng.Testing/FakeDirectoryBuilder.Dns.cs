using AdMng.Core.ActiveDirectory;
using AdMng.Core.Ldap;
using AdMng.Core.Security;

namespace AdMng.Testing;

/// <summary>
/// DNS partitions, zones and records for Track N (<see cref="AddSampleDnsReview"/> adds the access lists and the weak
/// settings of the security review): <see cref="AddSampleDns"/> builds a forest with <c>DomainDnsZones</c>,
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

    /// <summary>
    /// The access entries of a new zone, as Windows and Samba provision it (docs/dev/n1b-dns-security.md): Domain Admins,
    /// DnsAdmins, the domain controllers and SYSTEM have full control, Authenticated Users may create records, Everyone
    /// reads.
    /// </summary>
    public IReadOnlyList<FakeAce> DnsZoneFactoryAces(string dnsAdminsSid) =>
    [
        new(FakeAce.AccessAllowed, 0, DirectoryAccessMask.FullControl, $"{DomainSid}-{WellKnownRids.DomainAdmins}"),
        new(FakeAce.AccessAllowed, SecurityDescriptorAce.ContainerInheritFlag | SecurityDescriptorAce.InheritedFlag, DirectoryAccessMask.FullControl, dnsAdminsSid),
        new(FakeAce.AccessAllowed, SecurityDescriptorAce.ContainerInheritFlag, DirectoryAccessMask.FullControl, "S-1-5-9"),
        new(FakeAce.AccessAllowed, 0, DirectoryAccessMask.FullControl, "S-1-5-18"),
        new(FakeAce.AccessAllowed, 0, DirectoryAccessMask.CreateChild, "S-1-5-11"),
        new(FakeAce.AccessAllowed, 0, DirectoryAccessMask.MappedRead, "S-1-1-0"),
    ];

    /// <summary>The access entries of a record that nobody has changed: the administrators of the zone and everyone's read.</summary>
    public IReadOnlyList<FakeAce> DnsRecordFactoryAces(string dnsAdminsSid) =>
    [
        new(FakeAce.AccessAllowed, 0, DirectoryAccessMask.FullControl, $"{DomainSid}-{WellKnownRids.DomainAdmins}"),
        new(FakeAce.AccessAllowed, 0, DirectoryAccessMask.FullControl, "S-1-5-18"),
        new(FakeAce.AccessAllowed, 0, DirectoryAccessMask.MappedRead, "S-1-1-0"),
        new(FakeAce.AccessAllowed, SecurityDescriptorAce.ContainerInheritFlag | SecurityDescriptorAce.InheritedFlag, DirectoryAccessMask.FullControl, dnsAdminsSid),
    ];

    /// <summary>Writes the access list of a zone: the factory entries and <paramref name="extra"/>.</summary>
    public void SetDnsZoneAcl(string zoneDn, string dnsAdminsSid, string ownerSid, params IEnumerable<FakeAce> extra) =>
        SetDescriptor(zoneDn, FakeSecurityDescriptor.Build(ownerSid, null, [.. DnsZoneFactoryAces(dnsAdminsSid), .. extra]));

    /// <summary>Writes the access list of a record: the factory entries and <paramref name="extra"/>.</summary>
    public void SetDnsNodeAcl(string nodeDn, string dnsAdminsSid, string ownerSid, params IEnumerable<FakeAce> extra) =>
        SetDescriptor(nodeDn, FakeSecurityDescriptor.Build(ownerSid, null, [.. DnsRecordFactoryAces(dnsAdminsSid), .. extra]));

    private void SetDescriptor(string dn, byte[] descriptor) =>
        Session.SeedAttributes(dn, new Dictionary<string, object?> { [Attr.NtSecurityDescriptor] = descriptor });

    /// <summary>
    /// <see cref="AddSampleDns"/> with access lists, the groups the review needs and weak settings: a zone the whole company
    /// may write (the old <c>CN=System</c> zone), a delegated zone with a user as owner and a writable apex
    /// (<c>aplikacje.test</c>), a <c>*</c> record that answers and is owned by a workstation, a record every account may
    /// change, a reverse zone with nonsecure updates and stale records with aging off, members of <c>DnsAdmins</c> (one of
    /// them through a nested group) and of <c>DnsUpdateProxy</c>.
    /// </summary>
    public SampleDnsReview AddSampleDnsReview()
    {
        var dns = AddSampleDns();
        var now = DnsSampleNow;
        var foreignSecurity = $"CN=ForeignSecurityPrincipals,{DomainDn}";
        SeedIfMissing(foreignSecurity, "container");
        var authenticatedUsers = Session.Seed($"CN=S-1-5-11,{foreignSecurity}", new Dictionary<string, object?>
        {
            [Attr.ObjectClass] = new[] { "top", "foreignSecurityPrincipal" },
            [Attr.ObjectSid] = "S-1-5-11",
        });
        AddGroup("Użytkownicy", BuiltinDn, GroupScope.BuiltinLocal, members: [authenticatedUsers, DomainUsersDn], attributes: new Dictionary<string, object?>
        {
            [Attr.ObjectSid] = "S-1-5-32-545",
        });
        AddGroup("Domain Controllers", UsersDn, attributes: new Dictionary<string, object?>
        {
            [Attr.ObjectSid] = $"{DomainSid}-{WellKnownRids.DomainControllers}",
            [Attr.AdminCount] = 1,
        });

        var dnsAdminsSid = NextSid();
        var proxySid = NextSid();
        var operatorsSid = NextSid();
        var zonesSid = NextSid();
        var employees = AddOu("Pracownicy");
        var groups = AddOu("Grupy");
        var servers = AddOu("Serwery");
        var henryk = AddUser("Henryk", "Żuławski", employees);
        var ewaSid = NextSid();
        var ewa = AddUser("Ewa", "Błaszczyk", employees, new Dictionary<string, object?> { [Attr.ObjectSid] = ewaSid });
        var dnsOperators = AddGroup("GG_DNS_Operatorzy", groups, members: [henryk], attributes: new Dictionary<string, object?>
        {
            [Attr.ObjectSid] = operatorsSid,
        });
        var zoneEditors = AddGroup("GG_DNS_Strefy", groups, members: [ewa], attributes: new Dictionary<string, object?>
        {
            [Attr.ObjectSid] = zonesSid,
        });
        var dnsAdmins = AddGroup("DnsAdmins", UsersDn, GroupScope.DomainLocal, members: [AdministratorDn, dnsOperators], attributes: new Dictionary<string, object?>
        {
            [Attr.ObjectSid] = dnsAdminsSid,
        });
        var dhcpSid = NextSid();
        var dhcp = AddComputer("SRV-DHCP01", servers, new Dictionary<string, object?>
        {
            [Attr.ObjectSid] = dhcpSid,
            [Attr.OperatingSystem] = "Windows Server 2025 Standard",
            [Attr.LastLogonTimestamp] = now.AddDays(-1),
        });
        var updateProxy = AddGroup("DnsUpdateProxy", UsersDn, members: [dhcp], attributes: new Dictionary<string, object?>
        {
            [Attr.ObjectSid] = proxySid,
        });
        Session.SeedAttributes(DomainControllerDn, new Dictionary<string, object?> { [Attr.LastLogonTimestamp] = now.AddDays(-1) });
        var pc001 = AddComputer("WAW-PC001", attributes: new Dictionary<string, object?> { [Attr.LastLogonTimestamp] = now.AddDays(-3) });
        var pc002 = AddComputer("WAW-PC002", attributes: new Dictionary<string, object?> { [Attr.LastLogonTimestamp] = now.AddDays(-200) });

        // Factory access lists on every zone and record.
        var admins = dns.ZoneOwnerSid;
        foreach (var zone in new[] { dns.ForwardZone, dns.ReverseZone, dns.ForwarderZone, dns.RootHintsZone, dns.MsdcsZone, dns.CustomZone, dns.LegacyZone })
        {
            SetDnsZoneAcl(zone, dnsAdminsSid, admins);
            foreach (var node in Session.DistinguishedNames.Where(d => d.EndsWith("," + zone, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                SetDnsNodeAcl(node, dnsAdminsSid, "S-1-5-18");
            }
        }

        // The weak settings.
        SetDnsZoneAcl(dns.LegacyZone, dnsAdminsSid, admins, new FakeAce(
            FakeAce.AccessAllowed, SecurityDescriptorAce.ContainerInheritFlag, DirectoryAccessMask.WriteProperty, "S-1-5-11"));
        SetDnsZoneAcl(dns.CustomZone, dnsAdminsSid, ewaSid, new FakeAce(
            FakeAce.AccessAllowed, SecurityDescriptorAce.ContainerInheritFlag, DirectoryAccessMask.MappedWrite, zonesSid));
        var customApex = AddDnsNode(dns.CustomZone, "@", [FakeDnsData.Ns("dc01.contoso.test")]);
        SetDnsNodeAcl(customApex, dnsAdminsSid, "S-1-5-18", new FakeAce(FakeAce.AccessAllowed, 0, DirectoryAccessMask.MappedWrite, zonesSid));

        var wildcard = AddDnsNode(dns.ForwardZone, "*", [FakeDnsData.A("192.0.2.66")]);
        SetDnsNodeAcl(wildcard, dnsAdminsSid, dns.ComputerSid);
        SetDnsNodeAcl($"DC=waw-pc002,{dns.ForwardZone}", dnsAdminsSid, "S-1-5-18", new FakeAce(FakeAce.AccessAllowed, 0, DirectoryAccessMask.MappedWrite, "S-1-5-11"));

        var stalePtr = AddDnsNode(dns.ReverseZone, "30", [FakeDnsData.Ptr("zniknal.contoso.test", FakeDnsData.Hours(now.AddDays(-100)))]);
        var inactivePtr = AddDnsNode(dns.ReverseZone, "31", [FakeDnsData.Ptr("waw-pc002.contoso.test", FakeDnsData.Hours(now.AddDays(-100)))]);
        var outsidePtr = AddDnsNode(dns.ReverseZone, "32", [FakeDnsData.Ptr("laptop.partner.test", FakeDnsData.Hours(now.AddDays(-100)))]);
        foreach (var node in new[] { stalePtr, inactivePtr, outsidePtr })
        {
            SetDnsNodeAcl(node, dnsAdminsSid, "S-1-5-18");
        }

        return new SampleDnsReview(
            dns, dnsAdminsSid, dnsAdmins, updateProxy, dnsOperators, zoneEditors, zonesSid, henryk, ewa, ewaSid, dhcp, pc001, pc002,
            wildcard, customApex);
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

/// <summary>The DNs and SIDs of <see cref="FakeDirectoryBuilder.AddSampleDnsReview"/>.</summary>
public sealed record SampleDnsReview(
    SampleDns Dns,
    string DnsAdminsSid,
    string DnsAdmins,
    string DnsUpdateProxy,
    string DnsOperators,
    string ZoneEditors,
    string ZoneEditorsSid,
    string HenrykZulawski,
    string EwaBlaszczyk,
    string EwaSid,
    string DhcpServer,
    string Pc001,
    string Pc002,
    string WildcardNode,
    string CustomApexNode);
