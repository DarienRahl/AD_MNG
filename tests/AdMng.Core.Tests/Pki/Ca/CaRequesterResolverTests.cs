using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Schema;
using AdMng.Testing;

namespace AdMng.Core.Tests.Pki.Ca;

/// <summary>
/// <see cref="CaRequesterResolver"/> (docs/dev/p-certificate-services.md 3.5, 3.6): <c>DOMAIN\name</c> through the <c>crossRef</c>
/// of the NetBIOS name and <c>sAMAccountName</c>, another domain only through a global catalog, a deleted or renamed account as
/// a null DN, filters escaped (rule 3), names in batches.
/// </summary>
public sealed class CaRequesterResolverTests
{
    private const string ChildDomain = "oddzial.contoso.test";

    private readonly FakeDirectoryBuilder _builder;
    private readonly SampleCompany _company;

    public CaRequesterResolverTests()
    {
        _builder = new FakeDirectoryBuilder();
        _company = _builder.AddSampleCompany();
        _builder.AddCertificateInventorySample(_company);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Configuration => _builder.Session.Info.ConfigurationNamingContext;

    private string Sam(string dn) => _builder.Session.GetValues(dn, Attr.SamAccountName).Single();

    [Fact]
    public async Task NamesOfTheWindowsDomain_ResolveToTheirAccounts()
    {
        var jan = @"CONTOSO\" + Sam(_company.JanKowalski);
        var disabled = @"contoso\" + Sam(_company.ZbigniewKazmierczak).ToUpperInvariant();
        var computer = @"CONTOSO\" + Sam(_company.Computer1);

        var resolved = await CaRequesterResolver.ResolveAsync(_builder.Session, Configuration, [jan, disabled, computer, jan], Ct);

        Assert.Equal(3, resolved.Count);
        Assert.True(DistinguishedNameEquals(_company.JanKowalski, resolved[jan].DistinguishedName));
        Assert.False(resolved[jan].Disabled);
        Assert.True(DistinguishedNameEquals(_company.ZbigniewKazmierczak, resolved[disabled].DistinguishedName));
        Assert.True(resolved[disabled].Disabled);
        Assert.True(DistinguishedNameEquals(_company.Computer1, resolved[computer].DistinguishedName));

        // Keys are case-insensitive.
        Assert.True(resolved.ContainsKey(jan.ToUpperInvariant()));
    }

    [Fact]
    public async Task ADeletedOrRenamedAccount_IsANullDn_AndWhatCannotBeResolved_IsMissing()
    {
        var gone = @"CONTOSO\ktos.usuniety";
        var resolved = await CaRequesterResolver.ResolveAsync(_builder.Session, Configuration,
            [gone, @"NIEZNANA\jan.kowalski", "jan.kowalski", @"CONTOSO\", @"\jan", @"CONTOSO\a\b", "", "   "], Ct);

        var single = Assert.Single(resolved);
        Assert.Equal(gone, single.Key);
        Assert.Null(single.Value.DistinguishedName);
        Assert.False(single.Value.Disabled);
    }

    [Fact]
    public async Task AccountNames_AreEscapedInTheFilter()
    {
        // An unescaped "*" would match every account whose name starts with "jan".
        var wildcard = @"CONTOSO\jan*";
        var parenthesis = @"CONTOSO\jan)(sAMAccountName=*";

        var resolved = await CaRequesterResolver.ResolveAsync(_builder.Session, Configuration, [wildcard, parenthesis], Ct);

        Assert.Null(resolved[wildcard].DistinguishedName);
        Assert.Null(resolved[parenthesis].DistinguishedName);
    }

    [Fact]
    public async Task AnotherDomain_ResolvesOnlyThroughAGlobalCatalog()
    {
        var child = new FakeDirectoryBuilder(ChildDomain, guidNamespace: 2, domainSid: "S-1-5-21-2004336348-1177238915-682003331");
        var childUser = child.AddUser("Łucja", "Żółć", child.UsersDn);
        _builder.Session.Seed($"CN=ODDZIAL,{_builder.PartitionsDn}", new Dictionary<string, object?>
        {
            [Attr.ObjectClass] = new[] { "top", "crossRef" },
            ["systemFlags"] = 3,
            ["dnsRoot"] = ChildDomain,
            [CaRequesterResolver.NamingContextAttribute] = child.DomainDn,
            [CaRequesterResolver.NetBiosNameAttribute] = "ODDZIAL",
        });
        var requester = @"ODDZIAL\" + child.Session.GetValues(childUser, Attr.SamAccountName).Single();
        var local = @"CONTOSO\" + Sam(_company.JanKowalski);
        var gc = new FakeGlobalCatalogReader(_builder.Session, child.Session);

        var throughSession = await CaRequesterResolver.ResolveAsync(_builder.Session, Configuration, [requester, local], Ct);
        var throughGc = await CaRequesterResolver.ResolveAsync(gc, Configuration, [requester, local], Ct);

        Assert.False(throughSession.ContainsKey(requester));
        Assert.True(DistinguishedNameEquals(_company.JanKowalski, throughSession[local].DistinguishedName));
        Assert.True(DistinguishedNameEquals(childUser, throughGc[requester].DistinguishedName));
        Assert.True(DistinguishedNameEquals(_company.JanKowalski, throughGc[local].DistinguishedName));
    }

    [Fact]
    public async Task TheCrossRefsAreReadOnce_AndTheNamesInBatches()
    {
        var reader = new RecordingReader(_builder.Session);
        var names = Enumerable.Range(0, 250).Select(i => $@"CONTOSO\osoba{i:D3}").Append(@"CONTOSO\" + Sam(_company.JanKowalski)).ToList();

        var resolved = await CaRequesterResolver.ResolveAsync(reader, Configuration, names, Ct);

        Assert.Equal(251, resolved.Count);
        Assert.Single(reader.Searches, s => s.Filter.Contains("crossRef", StringComparison.Ordinal));
        Assert.Equal(3, reader.Searches.Count(s => s.Filter.Contains("sAMAccountName", StringComparison.Ordinal)));
        Assert.All(reader.Searches.Where(s => s.Filter.Contains("sAMAccountName", StringComparison.Ordinal)),
            s => Assert.True(DistinguishedNameEquals(_builder.DomainDn, s.BaseDn)));
    }

    [Fact]
    public async Task NoNames_ReadNothing_AndTheTokenEndsTheReads()
    {
        var reader = new RecordingReader(_builder.Session);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var none = await CaRequesterResolver.ResolveAsync(reader, Configuration, ["bez-domeny"], Ct);

        Assert.Empty(none);
        Assert.Empty(reader.Searches);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CaRequesterResolver.ResolveAsync(reader, Configuration, [@"CONTOSO\jan"], cancelled.Token));
    }

    private static bool DistinguishedNameEquals(string expected, string? actual) => AdMng.Core.Ldap.DistinguishedName.AreEqual(expected, actual);

    /// <summary>A reader that records the searches it forwards.</summary>
    private sealed class RecordingReader(IDirectoryReader inner) : IDirectoryReader
    {
        private readonly List<DirectorySearch> _searches = [];

        public IReadOnlyList<DirectorySearch> Searches => _searches;

        public SessionInfo Info => inner.Info;

        public ISchemaCatalog Schema => inner.Schema;

        public IAsyncEnumerable<DirectoryObject> SearchAsync(DirectorySearch search, CancellationToken cancellationToken)
        {
            _searches.Add(search);
            return inner.SearchAsync(search, cancellationToken);
        }

        public Task<DirectoryObject?> GetAsync(string distinguishedName, IReadOnlyList<string> attributes, CancellationToken cancellationToken) =>
            inner.GetAsync(distinguishedName, attributes, cancellationToken);

        public IAsyncEnumerable<string> GetAllValuesAsync(string distinguishedName, string attribute, CancellationToken cancellationToken) =>
            inner.GetAllValuesAsync(distinguishedName, attribute, cancellationToken);
    }
}
