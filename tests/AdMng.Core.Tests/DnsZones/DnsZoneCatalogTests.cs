using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.DnsZones;
using AdMng.Core.Ldap;
using AdMng.Testing;

namespace AdMng.Core.Tests.DnsZones;

public class DnsZoneCatalogTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static (FakeDirectoryBuilder Builder, SampleDns Sample) Lab()
    {
        var builder = new FakeDirectoryBuilder();
        var sample = builder.AddSampleDns();
        return (builder, sample);
    }

    private static Task<DnsZoneCatalog> Read(FakeDirectorySession session) => DnsZoneCatalogReader.ReadAsync(session, 100, Ct);

    [Fact]
    public async Task ThePartitions_AreFoundWithTheirState()
    {
        var (builder, _) = Lab();

        var catalog = await Read(builder.Session);

        Assert.Equal(
            [
                ("DomainDnsZones.contoso.test", DnsPartitionKind.Domain, DnsPartitionStatus.Read),
                ("DomainDnsZones.oddzial.contoso.test", DnsPartitionKind.Domain, DnsPartitionStatus.NotHeld),
                ("ForestDnsZones.contoso.test", DnsPartitionKind.Forest, DnsPartitionStatus.Read),
                ("Aplikacje.contoso.test", DnsPartitionKind.Custom, DnsPartitionStatus.Read),
                ("contoso.test", DnsPartitionKind.System, DnsPartitionStatus.Read),
            ],
            catalog.Partitions.Select(p => (p.Name, p.Kind, p.Status)));
        var notHeld = catalog.Partitions.Single(p => p.Status == DnsPartitionStatus.NotHeld);
        Assert.Equal(["DC02", "DC03"], notHeld.ReplicaServers);
        Assert.Null(notHeld.ContainerDn);
        Assert.Equal(["DC01", "DC02"], catalog.Partitions.Single(p => p.Kind == DnsPartitionKind.Forest).ReplicaServers);
        Assert.Equal($"CN=MicrosoftDNS,CN=System,{builder.DomainDn}", catalog.Partitions[^1].ContainerDn);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(DirectoryErrorKind.AccessDenied)]
    public async Task ACustomPartitionThatCannotBeRead_IsNotCountedAsADnsOne(DirectoryErrorKind? error)
    {
        var (builder, _) = Lab();
        var namingContext = $"DC=Telefonia,{builder.DomainDn}";
        builder.AddDnsCrossRef("5f7ad2c0-1111-4f53-a111-000000000006", namingContext, replicas: ["DC02"]);
        if (error is { } kind)
        {
            builder.Session.FailNext(FakeOperationKind.Get, namingContext, kind);
        }

        var catalog = await Read(builder.Session);

        var unknown = catalog.Partitions.Single(p => p.Name == "Telefonia.contoso.test");
        Assert.NotEqual(DnsPartitionStatus.Read, unknown.Status);
        Assert.False(unknown.IsKnownDns);
        // The DomainDnsZones partition of the other domain is one by its name.
        Assert.True(catalog.Partitions.Single(p => p.Name == "DomainDnsZones.oddzial.contoso.test").IsKnownDns);
        Assert.Equal(1, catalog.DnsPartitionsNotRead);
    }

    [Fact]
    public async Task ACustomPartitionWhoseZonesCannotBeRead_IsStillADnsOne()
    {
        var (builder, _) = Lab();
        builder.Session.FailNext(FakeOperationKind.Search, $"CN=MicrosoftDNS,DC=Aplikacje,{builder.DomainDn}", DirectoryErrorKind.AccessDenied);

        var catalog = await Read(builder.Session);

        var custom = catalog.Partitions.Single(p => p.Kind == DnsPartitionKind.Custom);
        Assert.Equal((DnsPartitionStatus.AccessDenied, true), (custom.Status, custom.IsKnownDns));
        Assert.Equal(2, catalog.DnsPartitionsNotRead);
    }

    [Fact]
    public async Task TheZones_AreListedWithKindPropertiesAndOwner()
    {
        var (builder, sample) = Lab();

        var catalog = await Read(builder.Session);

        Assert.Equal(
            [
                ("2.0.192.in-addr.arpa", DnsZoneKind.Reverse),
                ("aplikacje.test", DnsZoneKind.Forward),
                ("contoso.test", DnsZoneKind.Forward),
                ("partner.test", DnsZoneKind.ConditionalForwarder),
                ("RootDNSServers", DnsZoneKind.RootHints),
                ("stara-firma.test", DnsZoneKind.Forward),
                ("_msdcs.contoso.test", DnsZoneKind.Forward),
            ],
            catalog.Zones.Select(z => (z.Name, z.Kind)));
        var forward = catalog.Zones.Single(z => z.Name == "contoso.test");
        Assert.True(DistinguishedName.AreEqual(sample.ForwardZone, forward.Dn));
        Assert.Equal(sample.ZoneOwnerSid, forward.OwnerSid);
        Assert.Equal(DnsDynamicUpdate.SecureOnly, forward.Properties.DynamicUpdate);
        Assert.True(forward.Properties.AgingEnabled);
        Assert.Equal(TimeSpan.FromDays(7), forward.Properties.RefreshInterval);
        Assert.Equal(["192.0.2.10"], forward.Properties.ScavengingServers.Select(a => a.ToString()));
        Assert.Equal(DnsPartitionKind.Domain, forward.Partition.Kind);
        var forwarder = catalog.Zones.Single(z => z.Name == "partner.test");
        Assert.Equal(DnsZoneType.Forwarder, forwarder.Properties.ZoneType);
        Assert.Equal(["198.51.100.53", "2001:db8::53"], forwarder.Properties.MasterServers.Select(a => a.ToString()));
        Assert.Equal(DnsDynamicUpdate.NonsecureAndSecure, catalog.Zones.Single(z => z.Kind == DnsZoneKind.Reverse).Properties.DynamicUpdate);
        Assert.Null(catalog.Zones.Single(z => z.Name == "aplikacje.test").OwnerSid);
    }

    [Fact]
    public async Task TheReads_AskForTheOwnerOnly_AndChangeNothing()
    {
        var (builder, _) = Lab();

        await Read(builder.Session);

        var zoneSearches = builder.Session.Operations.Where(o => o.Search?.Attributes.Contains(Attr.NtSecurityDescriptor) == true).ToList();
        Assert.Equal(4, zoneSearches.Count);
        Assert.All(zoneSearches, o =>
        {
            Assert.True(o.Search!.ReadSecurityDescriptor);
            Assert.Equal(SecurityDescriptorRights.Owner, o.Search.SecurityDescriptorParts);
            Assert.Equal(SearchScope.OneLevel, o.Search.Scope);
        });
        Assert.Empty(builder.Session.Writes);
    }

    [Theory]
    [InlineData(DirectoryErrorKind.Referral, DnsPartitionStatus.NotHeld)]
    [InlineData(DirectoryErrorKind.NoSuchObject, DnsPartitionStatus.NotHeld)]
    [InlineData(DirectoryErrorKind.AccessDenied, DnsPartitionStatus.AccessDenied)]
    public async Task APartitionHeadThatCannotBeRead_IsReported(DirectoryErrorKind error, DnsPartitionStatus status)
    {
        var (builder, _) = Lab();
        builder.Session.FailNext(FakeOperationKind.Get, builder.ForestDnsZonesDn, error);

        var catalog = await Read(builder.Session);

        var forest = catalog.Partitions.Single(p => p.Kind == DnsPartitionKind.Forest);
        Assert.Equal(status, forest.Status);
        Assert.Equal(["DC01", "DC02"], forest.ReplicaServers);
        Assert.DoesNotContain(catalog.Zones, z => z.Partition.Kind == DnsPartitionKind.Forest);
        Assert.Contains(catalog.Zones, z => z.Name == "contoso.test");
    }

    [Fact]
    public async Task AContainerThatMayNotBeRead_IsAccessDenied()
    {
        var (builder, _) = Lab();
        builder.Session.FailNext(FakeOperationKind.Search, $"CN=MicrosoftDNS,{builder.ForestDnsZonesDn}", DirectoryErrorKind.AccessDenied);
        builder.Session.FailNext(FakeOperationKind.Get, $"CN=MicrosoftDNS,CN=System,{builder.DomainDn}", DirectoryErrorKind.AccessDenied);

        var catalog = await Read(builder.Session);

        Assert.Equal(DnsPartitionStatus.AccessDenied, catalog.Partitions.Single(p => p.Kind == DnsPartitionKind.Forest).Status);
        var system = catalog.Partitions.Single(p => p.Kind == DnsPartitionKind.System);
        Assert.Equal(DnsPartitionStatus.AccessDenied, system.Status);
        Assert.Null(system.ContainerDn);
        Assert.DoesNotContain(catalog.Zones, z => z.Name is "stara-firma.test" or "_msdcs.contoso.test");
    }

    [Fact]
    public async Task OtherErrors_Propagate()
    {
        var (builder, _) = Lab();
        builder.Session.FailNext(FakeOperationKind.Get, builder.DomainDnsZonesDn, DirectoryErrorKind.ServerUnavailable);

        var error = await Assert.ThrowsAsync<DirectoryException>(() => Read(builder.Session));

        Assert.Equal(DirectoryErrorKind.ServerUnavailable, error.Kind);
    }

    [Fact]
    public async Task AForestWithoutDns_GivesAnEmptyCatalog()
    {
        var builder = new FakeDirectoryBuilder();

        var catalog = await Read(builder.Session);

        Assert.Empty(catalog.Partitions);
        Assert.Empty(catalog.Zones);
    }

    [Fact]
    public async Task ACancelledRead_Stops()
    {
        var (builder, _) = Lab();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DnsZoneCatalogReader.ReadAsync(builder.Session, 100, cancellation.Token));
    }

    [Fact]
    public async Task OneZone_CanBeReadAgainByItsDn()
    {
        var (builder, sample) = Lab();

        var forward = await DnsZoneCatalogReader.ReadZoneAsync(builder.Session, sample.ForwardZone, Ct);
        var legacy = await DnsZoneCatalogReader.ReadZoneAsync(builder.Session, sample.LegacyZone, Ct);
        var custom = await DnsZoneCatalogReader.ReadZoneAsync(builder.Session, sample.CustomZone, Ct);
        var missing = await DnsZoneCatalogReader.ReadZoneAsync(builder.Session, sample.ForwardZone.Replace("DC=contoso.test", "DC=brak.test", StringComparison.Ordinal), Ct);
        var notAZone = await DnsZoneCatalogReader.ReadZoneAsync(builder.Session, $"CN=Users,{builder.DomainDn}", Ct);

        Assert.Equal(("contoso.test", DnsPartitionKind.Domain, builder.DomainDnsZonesDn), (forward!.Name, forward.Partition.Kind, forward.Partition.NamingContextDn));
        Assert.Equal(sample.ZoneOwnerSid, forward.OwnerSid);
        Assert.Equal((DnsPartitionKind.System, builder.DomainDn), (legacy!.Partition.Kind, legacy.Partition.NamingContextDn));
        Assert.Equal(DnsPartitionKind.Custom, custom!.Partition.Kind);
        Assert.Null(missing);
        Assert.Null(notAZone);
    }

    [Theory]
    [InlineData("contoso.test", null, DnsZoneKind.Forward)]
    [InlineData("10.in-addr.arpa", null, DnsZoneKind.Reverse)]
    [InlineData("IN-ADDR.ARPA", null, DnsZoneKind.Reverse)]
    [InlineData("8.b.d.0.1.0.0.2.ip6.arpa", null, DnsZoneKind.Reverse)]
    [InlineData("moja-in-addr.arpa", null, DnsZoneKind.Forward)]
    [InlineData("partner.test", DnsZoneType.Forwarder, DnsZoneKind.ConditionalForwarder)]
    [InlineData("10.in-addr.arpa", DnsZoneType.Stub, DnsZoneKind.Stub)]
    [InlineData("RootDNSServers", DnsZoneType.Cache, DnsZoneKind.RootHints)]
    [InlineData("..TrustAnchors", DnsZoneType.Primary, DnsZoneKind.TrustAnchors)]
    [InlineData("..Deleted-contoso.test", DnsZoneType.Primary, DnsZoneKind.Deleted)]
    public void TheKind_ComesFromTheNameAndType(string name, DnsZoneType? type, DnsZoneKind kind) =>
        Assert.Equal(kind, DnsZone.KindOf(name, type));

    [Fact]
    public async Task ToString_ShowsNoNames()
    {
        var (builder, _) = Lab();

        var catalog = await Read(builder.Session);

        Assert.Equal("DnsZoneCatalog(5 partitions, 7 zones)", catalog.ToString());
        Assert.All(catalog.Partitions, p => Assert.DoesNotContain("contoso", p.ToString(), StringComparison.OrdinalIgnoreCase));
        Assert.All(catalog.Zones, z => Assert.DoesNotContain("test", z.ToString(), StringComparison.OrdinalIgnoreCase));
    }
}
