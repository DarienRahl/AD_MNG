using System.Net;
using AdMng.Core.Directory;
using AdMng.Core.DnsZones;
using AdMng.Testing;

namespace AdMng.Core.Tests.DnsZones;

public class DnsZoneSearchTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(FakeDirectoryBuilder Builder, SampleDns Sample, IReadOnlyList<DnsZone> Zones)> Lab()
    {
        var builder = new FakeDirectoryBuilder();
        var sample = builder.AddSampleDns();
        var catalog = await DnsZoneCatalogReader.ReadAsync(builder.Session, 100, Ct);
        return (builder, sample, catalog.Zones);
    }

    private static async Task<List<DnsSearchHit>> Search(
        FakeDirectoryBuilder builder, IReadOnlyList<DnsZone> zones, DnsSearchQuery query, IProgress<DnsSearchProgress>? progress = null)
    {
        var hits = new List<DnsSearchHit>();
        await foreach (var hit in DnsZoneSearch.SearchAsync(builder.Session, zones, query, 2, progress, Ct))
        {
            hits.Add(hit);
        }

        return hits;
    }

    private static IEnumerable<string> Describe(IEnumerable<DnsSearchHit> hits) =>
        hits.Select(h => $"{h.Node.FullName} {h.Record?.TypeName}").Order(StringComparer.Ordinal);

    [Fact]
    public async Task ByName_EveryZoneIsSearched()
    {
        var (builder, _, zones) = await Lab();

        var hits = await Search(builder, zones, new DnsSearchQuery { Text = "crm" });

        var hit = Assert.Single(hits);
        Assert.Equal(("aplikacje.test", "crm.aplikacje.test", "192.0.2.40"), (hit.Zone.Name, hit.Node.FullName, hit.Record!.Data.Text));
    }

    [Fact]
    public async Task ByAddress_FindsARecordsAndTheReverseRecord()
    {
        var (builder, _, zones) = await Lab();

        var hits = await Search(builder, zones, new DnsSearchQuery { Address = IPAddress.Parse("192.0.2.10") });

        Assert.Equal(
            ["10.2.0.192.in-addr.arpa PTR", "contoso.test A", "dc01.contoso.test A", "gc._msdcs.contoso.test A"],
            Describe(hits));
    }

    [Fact]
    public async Task ByIpv6Address_FindsTheAaaaRecord()
    {
        var (builder, _, zones) = await Lab();

        var hits = await Search(builder, zones, new DnsSearchQuery { Address = IPAddress.Parse("2001:0db8:0000::0025") });

        Assert.Equal(["poczta.contoso.test AAAA"], Describe(hits));
    }

    [Fact]
    public async Task APtrSearch_ReadsOnlyTheNodeOfTheReverseZone()
    {
        var (builder, sample, zones) = await Lab();
        var before = builder.Session.Operations.Count;

        var hits = await Search(builder, zones, new DnsSearchQuery { Address = IPAddress.Parse("192.0.2.21"), Type = DnsRecordType.PTR });

        Assert.Equal(["21.2.0.192.in-addr.arpa PTR"], Describe(hits));
        var search = Assert.Single(builder.Session.Operations.Skip(before)).Search!;
        Assert.Equal(sample.ReverseZone, search.BaseDn);
        Assert.Equal("(&(objectClass=dnsNode)(name=21))", search.Filter);
    }

    [Fact]
    public async Task ByType_AndByNameAndType_AllPartsHaveToMatch()
    {
        var (builder, _, zones) = await Lab();

        var srv = await Search(builder, zones, new DnsSearchQuery { Type = DnsRecordType.SRV });
        var mail = await Search(builder, zones, new DnsSearchQuery { Text = "poczta", Type = DnsRecordType.A });
        var none = await Search(builder, zones, new DnsSearchQuery { Text = "poczta", Address = IPAddress.Parse("192.0.2.10") });

        Assert.Equal(["_ldap._tcp.contoso.test SRV", "_ldap._tcp.dc._msdcs.contoso.test SRV"], Describe(srv));
        Assert.Equal(["poczta.contoso.test A"], Describe(mail));
        Assert.Empty(none);
    }

    [Fact]
    public async Task ATombstonedNodeWithoutValues_IsAHitByNameOnly()
    {
        var (builder, sample, zones) = await Lab();
        builder.AddDnsNode(sample.ForwardZone, "skasowany", [], tombstoned: true);

        var byName = await Search(builder, zones, new DnsSearchQuery { Text = "skasowany" });
        var byAddress = await Search(builder, zones, new DnsSearchQuery { Text = "skasowany", Address = IPAddress.Parse("192.0.2.1") });
        var tombstones = await Search(builder, zones, new DnsSearchQuery { Type = DnsRecordType.Tombstone });

        var hit = Assert.Single(byName);
        Assert.Null(hit.Record);
        Assert.Empty(byAddress);
        Assert.Equal(["skasowany.contoso.test ", "stary-serwer.contoso.test TOMBSTONE"], Describe(tombstones));
    }

    [Fact]
    public async Task AZoneThatCannotBeRead_IsCountedAndSkipped()
    {
        var (builder, sample, zones) = await Lab();
        builder.Session.FailNext(FakeOperationKind.Search, sample.ForwardZone, DirectoryErrorKind.AccessDenied);
        var reports = new List<DnsSearchProgress>();

        var hits = await Search(
            builder, zones, new DnsSearchQuery { Address = IPAddress.Parse("192.0.2.10") }, new ListProgress(reports));

        Assert.Equal(["10.2.0.192.in-addr.arpa PTR", "gc._msdcs.contoso.test A"], Describe(hits));
        var last = reports[^1];
        Assert.Equal((zones.Count, zones.Count, 2, 1), (last.ZonesSearched, last.ZoneCount, last.Hits, last.ZonesFailed));
        Assert.True(last.Nodes > 0);
        Assert.Equal(new DnsSearchProgress(0, zones.Count, 0, 0, 0, 0, 0), reports[0]);
        Assert.True(reports.Count > zones.Count + 1); // also inside a zone, every page
    }

    [Fact]
    public async Task NamesWithoutRecordsOrReadInPart_AreCounted_AlsoWhenNothingMatches()
    {
        var (builder, _, zones) = await Lab();
        builder.Session.MaxValueRange = 1;
        var reports = new List<DnsSearchProgress>();

        // The address is the second record of "poczta": only the first one comes, so nothing is found.
        var hits = await Search(
            builder, zones, new DnsSearchQuery { Address = IPAddress.Parse("2001:db8::25") }, new ListProgress(reports));

        Assert.Empty(hits);
        var last = reports[^1];
        Assert.Equal(1, last.EmptyNodes);
        Assert.True(last.TruncatedNodes > 0);
    }

    [Fact]
    public async Task OtherErrors_Propagate()
    {
        var (builder, sample, zones) = await Lab();
        builder.Session.FailNext(FakeOperationKind.Search, sample.ForwardZone, DirectoryErrorKind.ServerUnavailable);

        await Assert.ThrowsAsync<DirectoryException>(() => Search(builder, zones, new DnsSearchQuery { Text = "dc01" }));
    }

    [Fact]
    public async Task ACancelledSearch_Stops()
    {
        var (builder, _, zones) = await Lab();
        using var cancellation = new CancellationTokenSource();
        var count = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var hit in DnsZoneSearch.SearchAsync(builder.Session, zones, new DnsSearchQuery(), 100, null, cancellation.Token))
            {
                Assert.NotNull(hit);
                count++;
                await cancellation.CancelAsync();
            }
        });

        // The records of the node in hand are still returned; the next node is not read.
        Assert.InRange(count, 1, 10);
    }

    [Theory]
    [InlineData("10.0.0.1", "10.0.0.1")]
    [InlineData(" 192.0.2.010 ", "192.0.2.10")]
    [InlineData("2001:DB8::1", "2001:db8::1")]
    public void Addresses_AreReadTheWayTheyAreWritten(string text, string expected)
    {
        Assert.True(DnsSearchQuery.TryParseAddress(text, out var address));
        Assert.Equal(expected, address.ToString());
    }

    [Theory]
    [InlineData("10.1")]
    [InlineData("3232235521")]
    [InlineData("0x0a.0.0.1")]
    [InlineData("10.0.0.256")]
    [InlineData("10.0.0.-1")]
    [InlineData("host")]
    [InlineData("a:b")]
    [InlineData("")]
    [InlineData(null)]
    public void OtherTexts_AreNotAddresses(string? text) => Assert.False(DnsSearchQuery.TryParseAddress(text, out _));

    [Fact]
    public void ReverseNames()
    {
        Assert.Equal("4.3.2.1.in-addr.arpa", DnsSearchQuery.ReverseName(IPAddress.Parse("1.2.3.4")));
        Assert.Equal("4.3.2.1.in-addr.arpa", DnsSearchQuery.ReverseName(IPAddress.Parse("::ffff:1.2.3.4")));
        Assert.Equal(
            "1.0.0.0.0.0.0.0.0.0.0.0.0.0.0.0.0.0.0.0.0.0.0.0.8.b.d.0.1.0.0.2.ip6.arpa",
            DnsSearchQuery.ReverseName(IPAddress.Parse("2001:db8::1")));
    }

    [Fact]
    public void TheQuery_KnowsWhenItIsEmpty_AndShowsNoInput()
    {
        Assert.True(new DnsSearchQuery { Text = " . " }.IsEmpty);
        Assert.False(new DnsSearchQuery { Type = DnsRecordType.A }.IsEmpty);
        var query = new DnsSearchQuery { Text = "tajne", Address = IPAddress.Parse("192.0.2.1") };
        Assert.Equal("DnsSearchQuery(2 criteria)", query.ToString());
    }

    /// <summary>Reports on the calling thread (<see cref="Progress{T}"/> would post to the thread pool).</summary>
    private sealed class ListProgress(List<DnsSearchProgress> reports) : IProgress<DnsSearchProgress>
    {
        public void Report(DnsSearchProgress value) => reports.Add(value);
    }
}
