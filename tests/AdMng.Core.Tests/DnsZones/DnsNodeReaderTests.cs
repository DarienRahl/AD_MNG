using System.Runtime.CompilerServices;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.DnsZones;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Testing;

namespace AdMng.Core.Tests.DnsZones;

public class DnsNodeReaderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(FakeDirectoryBuilder Builder, SampleDns Sample, DnsZoneCatalog Catalog)> Lab()
    {
        var builder = new FakeDirectoryBuilder();
        var sample = builder.AddSampleDns();
        var catalog = await DnsZoneCatalogReader.ReadAsync(builder.Session, 100, Ct);
        return (builder, sample, catalog);
    }

    private static DnsZone Zone(DnsZoneCatalog catalog, string name) => catalog.Zones.Single(z => z.Name == name);

    private static async Task<List<DnsNode>> Read(
        FakeDirectoryBuilder builder, DnsZone zone, string? name = null, int pageSize = 100, DnsNodeCounters? counters = null)
    {
        var nodes = new List<DnsNode>();
        await foreach (var node in DnsNodeReader.ReadAsync(builder.Session, zone, name, pageSize, counters, Ct))
        {
            nodes.Add(node);
        }

        return nodes;
    }

    [Fact]
    public async Task AZone_IsReadWithFullNamesRecordsAndStates()
    {
        var (builder, sample, catalog) = await Lab();
        var counters = new DnsNodeCounters();

        var nodes = await Read(builder, Zone(catalog, "contoso.test"), counters: counters);

        Assert.Equal(10, nodes.Count);
        Assert.Equal((10, 1, 0), (counters.Listed, counters.Empty, counters.Truncated));
        Assert.DoesNotContain(nodes, n => n.Name == "pusty");
        var apex = nodes.Single(n => n.Name == "@");
        Assert.Equal("contoso.test", apex.FullName);
        Assert.Equal([DnsRecordType.SOA, DnsRecordType.NS, DnsRecordType.A, DnsRecordType.MX], apex.Records.Select(r => r.Type));
        Assert.All(nodes, n => Assert.All(n.Records, r => Assert.False(r.IsMalformed)));
        var printer = nodes.Single(n => n.Name == "drukarka-łódź");
        Assert.Equal("drukarka-łódź.contoso.test", printer.FullName);
        Assert.Equal("waw-pc001.contoso.test.", printer.Records[0].Data.Text);
        Assert.Equal(sample.ComputerSid, nodes.Single(n => n.Name == "waw-pc001").OwnerSid);
        Assert.True(nodes.Single(n => n.Name == "stary-serwer").IsTombstoned);
        Assert.Single(nodes, n => n.IsTombstoned);
        Assert.Equal("\"Zażółć gęślą jaźń\" \"v=spf1 -all\"", nodes.Single(n => n.Name == "notatki").Records[0].Data.Text);
    }

    [Fact]
    public async Task TheSearch_IsOneLevelPagedAndAsksForTheOwnerOnly()
    {
        var (builder, sample, catalog) = await Lab();
        var before = builder.Session.Operations.Count;

        await Read(builder, Zone(catalog, "contoso.test"), pageSize: 3);

        var search = Assert.Single(builder.Session.Operations.Skip(before)).Search!;
        Assert.Equal(sample.ForwardZone, search.BaseDn);
        Assert.Equal(SearchScope.OneLevel, search.Scope);
        Assert.Equal("(objectClass=dnsNode)", search.Filter);
        Assert.Equal(3, search.PageSize);
        Assert.Equal(["name", "dnsRecord", "dNSTombstoned", "nTSecurityDescriptor"], search.Attributes);
        Assert.True(search.ReadSecurityDescriptor);
        Assert.Equal(SecurityDescriptorRights.Owner, search.SecurityDescriptorParts);
        Assert.Empty(builder.Session.Writes);
    }

    [Theory]
    [InlineData("pc00", "(&(objectClass=dnsNode)(name=*pc00*))", new[] { "waw-pc001", "waw-pc002" })]
    [InlineData("pc002.contoso", "(&(objectClass=dnsNode)(name=*pc002*))", new[] { "waw-pc002" })]
    [InlineData("WAW-PC001.contoso.test.", "(&(objectClass=dnsNode)(name=*WAW-PC001*))", new[] { "waw-pc001" })]
    [InlineData("_ldap._tcp", "(&(objectClass=dnsNode)(name=*_ldap*))", new[] { "_ldap._tcp" })]
    [InlineData("drukarka-łó", "(&(objectClass=dnsNode)(name=*drukarka-łó*))", new[] { "drukarka-łódź" })]
    public async Task ANameText_IsNarrowedOnTheServerAndCheckedOnTheFullName(string text, string filter, string[] expected)
    {
        var (builder, _, catalog) = await Lab();
        var before = builder.Session.Operations.Count;

        var nodes = await Read(builder, Zone(catalog, "contoso.test"), text);

        Assert.Equal(filter, Assert.Single(builder.Session.Operations.Skip(before)).Search!.Filter);
        Assert.Equal(expected.Order(StringComparer.Ordinal), nodes.Select(n => n.Name).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("contoso")]
    [InlineData(".contoso.test")]
    [InlineData("so.test")]
    [InlineData(".")]
    [InlineData("  ")]
    public async Task ATextInTheZoneName_NeedsNoNameFilter(string text)
    {
        var (builder, _, catalog) = await Lab();
        var before = builder.Session.Operations.Count;

        var nodes = await Read(builder, Zone(catalog, "contoso.test"), text);

        Assert.Equal("(objectClass=dnsNode)", Assert.Single(builder.Session.Operations.Skip(before)).Search!.Filter);
        Assert.Equal(text == ".contoso.test" ? 9 : 10, nodes.Count);
    }

    [Fact]
    public async Task FilterCharacters_AreEscaped()
    {
        var (builder, _, catalog) = await Lab();
        var before = builder.Session.Operations.Count;

        var nodes = await Read(builder, Zone(catalog, "contoso.test"), "*)(x\\");

        Assert.Empty(nodes);
        Assert.Equal(@"(&(objectClass=dnsNode)(name=*\2a\29\28x\5c*))", Assert.Single(builder.Session.Operations.Skip(before)).Search!.Filter);
    }

    [Fact]
    public async Task RootHints_HaveFullNodeNames()
    {
        var (builder, _, catalog) = await Lab();

        var nodes = await Read(builder, Zone(catalog, "RootDNSServers"));

        Assert.Equal([".", "a.root-servers.net"], nodes.Select(n => n.FullName).Order(StringComparer.Ordinal));
        var narrowed = await Read(builder, Zone(catalog, "RootDNSServers"), "servers.net");
        Assert.Equal("a.root-servers.net", Assert.Single(narrowed).FullName);
        Assert.Empty(await Read(builder, Zone(catalog, "RootDNSServers"), "root-servers.org"));
    }

    [Fact]
    public async Task ANodeWithControlCharacters_HasAPrintableName()
    {
        var (builder, sample, catalog) = await Lab();
        builder.AddDnsNode(sample.ReverseZone, "a\u202Eb", [FakeDnsData.Ptr("x.contoso.test")]);

        var nodes = await Read(builder, Zone(catalog, "2.0.192.in-addr.arpa"));

        Assert.Contains(nodes, n => n.Name == @"a\226\128\174b");
    }

    [Fact]
    public async Task TheNodes_AreStreamed_AndCancellationStops()
    {
        var (builder, _, catalog) = await Lab();
        var zone = Zone(catalog, "contoso.test");
        var counters = new DnsNodeCounters();
        using var cancellation = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var node in DnsNodeReader.ReadAsync(builder.Session, zone, null, 100, counters, cancellation.Token))
            {
                Assert.NotNull(node);
                await cancellation.CancelAsync();
            }
        });

        Assert.Equal(1, counters.Listed);
    }

    [Fact]
    public async Task AZoneThatIsGone_Throws()
    {
        var (builder, sample, catalog) = await Lab();
        builder.Session.FailNext(FakeOperationKind.Search, sample.ForwardZone, DirectoryErrorKind.NoSuchObject);

        var error = await Assert.ThrowsAsync<DirectoryException>(() => Read(builder, Zone(catalog, "contoso.test")));

        Assert.Equal(DirectoryErrorKind.NoSuchObject, error.Kind);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARangedAnswer_MarksTheNodeAsTruncated(bool? emptyFirst)
    {
        // Beyond MaxValRange values the server answers "dnsRecord;range=0-…", AD also with an empty "dnsRecord".
        var (builder, _, catalog) = await Lab();
        var zone = Zone(catalog, "contoso.test");
        builder.Session.MaxValueRange = 1;
        IDirectoryReader reader = emptyFirst is { } first ? new EmptyNextToRanged(builder.Session, first) : builder.Session;
        var counters = new DnsNodeCounters();

        var nodes = new List<DnsNode>();
        await foreach (var node in DnsNodeReader.ReadAsync(reader, zone, "poczta", 100, counters, Ct))
        {
            nodes.Add(node);
        }

        var mail = Assert.Single(nodes);
        Assert.True(mail.IsTruncated);
        Assert.Equal("192.0.2.25", Assert.Single(mail.Records).Data.Text);
        Assert.Equal(1, counters.Truncated);
    }

    [Fact]
    public async Task ToString_ShowsNoNames()
    {
        var (builder, _, catalog) = await Lab();

        var nodes = await Read(builder, Zone(catalog, "contoso.test"), "dc01");

        Assert.Equal("DnsNode(1 records)", nodes[0].ToString());
    }

    /// <summary>Adds the empty plain attribute AD sends next to a ranged one.</summary>
    private sealed class EmptyNextToRanged(FakeDirectorySession session, bool emptyFirst) : IDirectoryReader
    {
        public SessionInfo Info => session.Info;

        public ISchemaCatalog Schema => session.Schema;

        public async IAsyncEnumerable<DirectoryObject> SearchAsync(
            DirectorySearch search, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await foreach (var obj in session.SearchAsync(search, cancellationToken))
            {
                var attributes = obj.Attributes.Values.ToList();
                var ranged = attributes.FindIndex(a => a.Name.StartsWith("dnsRecord;range=", StringComparison.Ordinal));
                if (ranged >= 0)
                {
                    attributes.Insert(emptyFirst ? ranged : ranged + 1, new AttributeValues("dnsRecord", []));
                }

                yield return new DirectoryObject(obj.DistinguishedName, attributes);
            }
        }

        public Task<DirectoryObject?> GetAsync(string distinguishedName, IReadOnlyList<string> attributes, CancellationToken cancellationToken) =>
            session.GetAsync(distinguishedName, attributes, cancellationToken);

        public IAsyncEnumerable<string> GetAllValuesAsync(string distinguishedName, string attribute, CancellationToken cancellationToken) =>
            session.GetAllValuesAsync(distinguishedName, attribute, cancellationToken);
    }
}
