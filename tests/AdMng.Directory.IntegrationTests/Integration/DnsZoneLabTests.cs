using System.Globalization;
using System.Net;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.DnsZones;
using AdMng.Core.Ldap;
using AdMng.Core.Security;
using AdMng.Directory.IntegrationTests.Infrastructure;
using AdMng.Testing;

namespace AdMng.Directory.IntegrationTests.Integration;

/// <summary>
/// Track N, stage N1 (docs/dev/n-dns-dhcp.md): the zone readers against the DNS partitions of the lab DC, which
/// <c>tools/testlab/add-dns-zones.sh</c> creates. Skipped without them, unless <c>ADMNG_TEST_DNS_ZONES=required</c>. The
/// tests make their own zones (<c>admngit-…</c>) with <c>samba-tool dns</c> and LDAP and remove them again.
/// </summary>
[Collection(SambaToolCollection.Name)]
public sealed partial class DnsZoneLabTests(LabFixture lab)
{
    private static readonly string Suffix = Guid.NewGuid().ToString("N")[..8];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string DomainDnsZonesContainer =>
        DistinguishedName.Parse($"DC=DomainDnsZones,{LabSettings.DomainDn}").Child("CN", "MicrosoftDNS").ToString();

    private static bool Required => string.Equals(
        Environment.GetEnvironmentVariable("ADMNG_TEST_DNS_ZONES"), "required", StringComparison.OrdinalIgnoreCase);

    /// <summary>Skips without the DNS partitions (fails with <c>ADMNG_TEST_DNS_ZONES=required</c>).</summary>
    private async Task<IDirectorySession> Session()
    {
        LabSettings.RequireLab();
        bool present;
        try
        {
            present = await lab.Admin.GetAsync(DomainDnsZonesContainer, ["name"], Ct) is not null;
        }
        catch (DirectoryException ex) when (ex.Kind is DirectoryErrorKind.NoSuchObject or DirectoryErrorKind.Referral)
        {
            present = false;
        }

        if (!present)
        {
            Assert.False(Required, "The lab has no DNS partitions: run sudo tools/testlab/add-dns-zones.sh.");
            Assert.Skip("The lab has no DNS partitions (sudo tools/testlab/add-dns-zones.sh).");
        }

        return lab.Admin;
    }

    private static Task<DnsZoneCatalog> Catalog(IDirectorySession session) => DnsZoneCatalogReader.ReadAsync(session, 100, Ct);

    private static async Task<List<DnsNode>> Nodes(IDirectorySession session, DnsZone zone, string? name = null, DnsNodeCounters? counters = null)
    {
        var nodes = new List<DnsNode>();
        await foreach (var node in DnsNodeReader.ReadAsync(session, zone, name, 5, counters, Ct))
        {
            nodes.Add(node);
        }

        return nodes;
    }

    [Fact]
    public async Task TheProvisionedZones_AreListedAndTheirRecordsDecode()
    {
        var session = await Session();

        var catalog = await Catalog(session);

        var domain = catalog.Partitions.Single(p => p.Kind == DnsPartitionKind.Domain);
        var forest = catalog.Partitions.Single(p => p.Kind == DnsPartitionKind.Forest);
        Assert.Equal((DnsPartitionStatus.Read, DnsPartitionStatus.Read), (domain.Status, forest.Status));
        Assert.Equal($"DomainDnsZones.{LabSettings.DomainDns}", domain.Name, ignoreCase: true);
        Assert.NotEmpty(forest.ReplicaServers);
        var zone = catalog.Zones.Single(z => z.Name.Equals(LabSettings.DomainDns, StringComparison.OrdinalIgnoreCase));
        Assert.Equal((DnsZoneKind.Forward, DnsZoneType.Primary, DnsPartitionKind.Domain), (zone.Kind, zone.Properties.ZoneType!.Value, zone.Partition.Kind));
        Assert.Equal(DnsDynamicUpdate.SecureOnly, zone.Properties.DynamicUpdate);
        Assert.Equal(TimeSpan.FromHours(168), zone.Properties.NoRefreshInterval);
        Assert.NotNull(zone.OwnerSid);
        var msdcs = catalog.Zones.Single(z => z.Name.Equals($"_msdcs.{LabSettings.DomainDns}", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(DnsPartitionKind.Forest, msdcs.Partition.Kind);
        Assert.Contains(catalog.Zones, z => z.Kind == DnsZoneKind.RootHints);

        foreach (var each in catalog.Zones)
        {
            var nodes = await Nodes(session, each);

            Assert.NotEmpty(nodes);
            Assert.All(nodes.SelectMany(n => n.Records), record => Assert.False(record.IsMalformed, $"{record.Type} in a zone of {each.Kind}"));
        }

        var apex = (await Nodes(session, zone)).Single(n => n.Name == "@");
        Assert.True(Assert.IsType<DnsSoaData>(apex.Records.Single(r => r.Type == DnsRecordType.SOA).Data).Serial > 0);
        Assert.Contains(apex.Records, r => r.Type == DnsRecordType.NS);
        Assert.Contains(apex.Records, r => r.Type == DnsRecordType.A);
        var ldap = (await Nodes(session, msdcs, "_ldap._tcp.dc")).Single(n => n.Name == "_ldap._tcp.dc");
        Assert.Equal((ushort)389, Assert.IsType<DnsSrvData>(ldap.Records.First(r => r.Type == DnsRecordType.SRV).Data).Port);
        var again = await DnsZoneCatalogReader.ReadZoneAsync(session, zone.Dn, Ct);
        Assert.Equal((zone.Name, zone.Partition.Kind, zone.OwnerSid), (again!.Name, again.Partition.Kind, again.OwnerSid));
    }

    [Fact]
    public async Task TheOwnerIsReadWithoutTheAccessList()
    {
        var session = await Session();
        var descriptors = new List<SecurityDescriptorSummary>();

        await foreach (var obj in session.SearchAsync(new DirectorySearch
        {
            BaseDn = DomainDnsZonesContainer,
            Scope = SearchScope.OneLevel,
            Filter = "(objectClass=dnsZone)",
            Attributes = [Attr.NtSecurityDescriptor],
            ReadSecurityDescriptor = true,
            SecurityDescriptorParts = SecurityDescriptorRights.Owner,
        }, Ct))
        {
            Assert.True(SecurityDescriptorSummary.TryParse(obj.GetBytes(Attr.NtSecurityDescriptor)!, out var summary));
            descriptors.Add(summary!);
        }

        Assert.NotEmpty(descriptors);
        Assert.All(descriptors, d =>
        {
            Assert.NotNull(d.Owner);
            Assert.Empty(d.Aces);
        });
    }

    [Fact]
    public async Task ZonesMadeWithSambaTool_AreReadBack()
    {
        var session = await Session();
        SambaTools.RequireSambaTool();
        var forward = $"admngit-{Suffix}.test";
        var octet = Random.Shared.Next(1, 250).ToString(CultureInfo.InvariantCulture);
        var reverse = $"{octet}.18.198.in-addr.arpa";
        try
        {
            await SambaTools.DnsAsync("zonecreate", [forward], Ct);
            await SambaTools.DnsAsync("zonecreate", [reverse], Ct);
            var address = $"198.18.{octet}.10";
            await SambaTools.DnsAsync("add", [forward, "www", "A", address], Ct);
            await SambaTools.DnsAsync("add", [forward, "www", "AAAA", "2001:db8::10"], Ct);
            await SambaTools.DnsAsync("add", [forward, "alias", "CNAME", $"www.{forward}"], Ct);
            await SambaTools.DnsAsync("add", [forward, "opis", "TXT", "\"v=spf1 -all\" \"Zażółć gęślą jaźń\""], Ct);
            await SambaTools.DnsAsync("add", [forward, "@", "MX", $"www.{forward} 10"], Ct);
            await SambaTools.DnsAsync("add", [forward, "_ldap._tcp", "SRV", $"www.{forward} 389 0 100"], Ct);
            await SambaTools.DnsAsync("add", [reverse, "10", "PTR", $"www.{forward}"], Ct);

            var catalog = await Catalog(session);
            var zone = catalog.Zones.Single(z => z.Name == forward);
            var back = catalog.Zones.Single(z => z.Name == reverse);
            Assert.Equal((DnsZoneKind.Forward, DnsZoneKind.Reverse), (zone.Kind, back.Kind));
            var nodes = await Nodes(session, zone);

            var texts = nodes
                .Where(n => n.Name != "@")
                .SelectMany(n => n.Records.Select(r => $"{n.Name} {r.TypeName} {r.Data.Text}"))
                .Order(StringComparer.Ordinal);
            Assert.Equal(
                [
                    $"_ldap._tcp SRV 0 100 389 www.{forward}.",
                    $"alias CNAME www.{forward}.",
                    "opis TXT \"v=spf1 -all\" \"Zażółć gęślą jaźń\"",
                    $"www A {address}",
                    "www AAAA 2001:db8::10",
                ],
                texts);
            var mx = nodes.Single(n => n.Name == "@").Records.Single(r => r.Type == DnsRecordType.MX);
            Assert.Equal($"10 www.{forward}.", mx.Data.Text);

            var hits = new List<DnsSearchHit>();
            await foreach (var hit in DnsZoneSearch.SearchAsync(
                session, [zone, back], new DnsSearchQuery { Address = IPAddress.Parse(address) }, 100, null, Ct))
            {
                hits.Add(hit);
            }

            Assert.Equal(
                [$"10.{reverse} PTR", $"www.{forward} A"],
                hits.Select(h => $"{h.Node.FullName} {h.Record!.TypeName}").Order(StringComparer.Ordinal));
            Assert.Equal("alias", Assert.Single(await Nodes(session, zone, "alias." + forward)).Name);
        }
        finally
        {
            await Remove(forward);
            await Remove(reverse);
        }
    }

    [Fact]
    public async Task ATombstoneAndAForwarderZone_WrittenOverLdap_AreRead()
    {
        var session = await Session();
        var zoneDn = DistinguishedName.Parse(DomainDnsZonesContainer).Child("DC", $"admngit-ts-{Suffix}.test").ToString();
        var forwarderDn = DistinguishedName.Parse(DomainDnsZonesContainer).Child("DC", $"admngit-fw-{Suffix}.test").ToString();
        var nodeDn = DistinguishedName.Parse(zoneDn).Child("DC", "skasowany").ToString();
        var emptyDn = DistinguishedName.Parse(zoneDn).Child("DC", "pusty").ToString();
        var deletedAt = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        try
        {
            await session.AddAsync(zoneDn, Values(("objectClass", ["top", "dnsZone"]),
                ("dNSProperty", [FakeDnsData.Property(0x01, 1u), FakeDnsData.Property(0x02, [1])])), Ct);
            await session.AddAsync(nodeDn, Values(("objectClass", ["top", "dnsNode"]),
                ("dnsRecord", [FakeDnsData.Tombstone(deletedAt)]), ("dNSTombstoned", ["TRUE"])), Ct);
            await session.AddAsync(emptyDn, Values(("objectClass", ["top", "dnsNode"])), Ct);
            await session.AddAsync(forwarderDn, Values(("objectClass", ["top", "dnsZone"]),
                ("dNSProperty",
                [
                    FakeDnsData.Property(0x01, 4u),
                    FakeDnsData.Property(0x81, FakeDnsData.Ip4Array("198.51.100.53")),
                    FakeDnsData.Property(0x91, FakeDnsData.AddressArray("198.51.100.53", "2001:db8::53")),
                ])), Ct);

            var catalog = await Catalog(session);

            var forwarder = catalog.Zones.Single(z => DistinguishedName.AreEqual(z.Dn, forwarderDn));
            Assert.Equal(DnsZoneKind.ConditionalForwarder, forwarder.Kind);
            Assert.Equal(["198.51.100.53", "2001:db8::53"], forwarder.Properties.MasterServers.Select(a => a.ToString()));
            var zone = catalog.Zones.Single(z => DistinguishedName.AreEqual(z.Dn, zoneDn));
            Assert.Equal(DnsDynamicUpdate.NonsecureAndSecure, zone.Properties.DynamicUpdate);
            var counters = new DnsNodeCounters();
            var node = Assert.Single(await Nodes(session, zone, counters: counters));
            Assert.True(node.IsTombstoned);
            Assert.Equal(deletedAt, Assert.IsType<DnsTombstoneData>(Assert.Single(node.Records).Data).DeletedAt);
            Assert.Equal(1, counters.Empty);
        }
        finally
        {
            await Delete(session, zoneDn);
            await Delete(session, forwarderDn);
        }
    }

    private static Dictionary<string, IReadOnlyList<object>> Values(params (string Name, object[] Values)[] attributes) =>
        attributes.ToDictionary(a => a.Name, a => (IReadOnlyList<object>)a.Values);

    private static async Task Remove(string zone)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            await SambaTools.DnsAsync("zonedelete", [zone], timeout.Token);
        }
        catch (Exception ex) when (ex is OperationCanceledException or Xunit.Sdk.XunitException)
        {
            TestContext.Current.SendDiagnosticMessage($"Removing the zone {zone} failed: {ex.Message}");
        }
    }

    private static async Task Delete(IDirectorySession session, string dn)
    {
        try
        {
            await session.DeleteAsync(dn, subtree: true, CancellationToken.None);
        }
        catch (DirectoryException ex) when (ex.Kind == DirectoryErrorKind.NoSuchObject)
        {
        }
    }
}
