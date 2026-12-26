using System.Runtime.CompilerServices;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Core.SecurityView;
using AdMng.Testing;

namespace AdMng.Core.Tests.SecurityView;

public class PrincipalNameResolverTests
{
    private const string ChildSid = "S-1-5-21-2004336348-1177238915-682003331";
    private const string ChildDomain = "oddzial.contoso.test";

    private readonly FakeDirectoryBuilder _builder = new();
    private readonly SampleCompany _company;

    public PrincipalNameResolverTests()
    {
        _company = _builder.AddSampleCompany();
        Session.Info = Session.Info with { IsGlobalCatalogReady = true };
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeDirectorySession Session => _builder.Session;

    private string Sid(FakeDirectorySession session, string dn) => session.GetValues(dn, Attr.ObjectSid).Single();

    private Task<PrincipalNames> ResolveAsync(PrincipalNameResolver resolver, params string[] sids) =>
        resolver.ResolveAsync(sids, _builder.DomainSid, Ct);

    private (FakeDirectoryBuilder Child, FakeGlobalCatalogReader Catalog, string UserSid) AddChildDomain()
    {
        var child = new FakeDirectoryBuilder(ChildDomain, guidNamespace: 2, domainSid: ChildSid);
        var user = child.AddUser("Łucja", "Żółć", child.UsersDn);
        return (child, new FakeGlobalCatalogReader(Session, child.Session), Sid(child.Session, user));
    }

    [Fact]
    public async Task ADomainPrincipal_IsNamed()
    {
        var jan = Sid(Session, _company.JanKowalski);
        var group = Sid(Session, _company.GroupIt);

        var names = await ResolveAsync(new PrincipalNameResolver(Session), jan, group, jan.ToLowerInvariant());

        var user = names.Names[jan];
        Assert.Equal(("Jan Kowalski", "CONTOSO", ObjectKind.User, false), (user.Name, user.Domain, user.Kind, user.IsGroup));
        Assert.Equal((_company.JanKowalski, false), (user.DistinguishedName, user.FoundInCatalog));
        Assert.Equal(Session.GetValues(_company.JanKowalski, Attr.SamAccountName).Single(), user.AccountName);
        Assert.True(names.Names[group].IsGroup);
        Assert.False(names.DomainLookupFailed);
        Assert.False(names.CatalogLookupFailed);
        Assert.Equal(2, names.Names.Count);
    }

    [Fact]
    public async Task TheSearches_AreBatchedAndEscaped()
    {
        var sids = Enumerable.Range(0, 120).Select(i => $"{_builder.DomainSid}-{5000 + i}").ToList();
        Session.ClearOperations();

        var names = await ResolveAsync(new PrincipalNameResolver(Session), [.. sids, .. sids]);

        Assert.Empty(names.Names); // nothing has these SIDs: they stay SIDs
        var searches = Session.Operations.Where(o => o.Kind == FakeOperationKind.Search).Select(o => o.Search!).ToList();
        Assert.Equal(3, searches.Count);
        Assert.All(searches, s => Assert.Equal((_builder.DomainDn, SearchScope.Subtree), (s.BaseDn, s.Scope)));
        Assert.All(searches, s => Assert.Equal(
            [Attr.ObjectSid, Attr.Name, Attr.SamAccountName, Attr.ObjectClass], s.Attributes));
        Assert.Equal(50, searches[0].Filter.Split("(objectSid=").Length - 1);
        Assert.Equal(20, searches[2].Filter.Split("(objectSid=").Length - 1);
    }

    [Fact]
    public async Task WellKnownSids_AreNotSearched()
    {
        Session.ClearOperations();

        var names = await ResolveAsync(new PrincipalNameResolver(Session), "S-1-1-0", "S-1-5-10", "S-1-5-11", "S-1-5-18", "S-1-3-0", string.Empty);

        Assert.Empty(names.Names);
        Assert.Empty(Session.Operations);
    }

    [Fact]
    public async Task ABuiltinGroup_IsSearchedInTheDomain()
    {
        Session.Seed($"CN=Administratorzy,{_builder.BuiltinDn}", new Dictionary<string, object?>
        {
            [Attr.ObjectClass] = new[] { "top", ObjectClasses.Group },
            [Attr.ObjectSid] = "S-1-5-32-544",
            [Attr.SamAccountName] = "Administratorzy",
        });

        var names = await ResolveAsync(new PrincipalNameResolver(Session), "S-1-5-32-544");

        var group = names.Names["S-1-5-32-544"];
        Assert.Equal(("Administratorzy", "BUILTIN", true), (group.Name, group.Domain, group.IsGroup));
    }

    [Fact]
    public async Task AForeignSecurityPrincipal_IsNotAName()
    {
        var (_, catalog, userSid) = AddChildDomain();
        var container = _builder.AddContainer("ForeignSecurityPrincipals", _builder.DomainDn);
        Session.Seed($"CN={userSid},{container}", new Dictionary<string, object?>
        {
            [Attr.ObjectClass] = new[] { "top", ObjectClasses.ForeignSecurityPrincipal },
            [Attr.ObjectSid] = userSid,
        });

        var plain = await ResolveAsync(new PrincipalNameResolver(Session), userSid);
        var forest = await ResolveAsync(new PrincipalNameResolver(Session, _ => Task.FromResult<IDirectoryReader?>(catalog)), userSid);

        Assert.Empty(plain.Names);
        Assert.Equal("Łucja Żółć", forest.Names[userSid].Name);
    }

    [Fact]
    public async Task OtherDomains_AreNamedByTheCatalog_OnlyForWhatWasNotFound()
    {
        var (_, catalog, userSid) = AddChildDomain();
        var jan = Sid(Session, _company.JanKowalski);
        var deleted = $"{_builder.DomainSid}-7777"; // of this domain: the catalog is not asked for it
        var opened = 0;
        var resolver = new PrincipalNameResolver(Session, _ =>
        {
            opened++;
            return Task.FromResult<IDirectoryReader?>(catalog);
        });

        var names = await ResolveAsync(resolver, jan, userSid, deleted, "S-1-5-21-1-2-3-4444");

        var user = names.Names[userSid];
        Assert.Equal(("Łucja Żółć", ChildDomain, true), (user.Name, user.Domain, user.FoundInCatalog));
        Assert.False(names.Names[jan].FoundInCatalog);
        Assert.False(names.Names.ContainsKey(deleted));
        Assert.Equal(1, opened);
        Assert.Equal(1, catalog.SearchCount);
        Assert.False(names.CatalogLookupFailed);
    }

    [Fact]
    public async Task TheDomainNames_ComeFirst_AndSayWhatTheCatalogIsAskedFor()
    {
        var (_, catalog, userSid) = AddChildDomain();
        var jan = Sid(Session, _company.JanKowalski);
        var opened = 0;
        var resolver = new PrincipalNameResolver(Session, _ =>
        {
            opened++;
            return Task.FromResult<IDirectoryReader?>(catalog);
        });

        var domain = await resolver.ResolveDomainAsync([jan, userSid], _builder.DomainSid, Ct);

        Assert.Equal((0, userSid), (opened, Assert.Single(domain.CatalogSids)));
        Assert.Equal([jan], domain.Names.Keys);

        var all = await resolver.ResolveCatalogAsync(domain, Ct);

        Assert.Equal(1, opened);
        Assert.Equal(("Jan Kowalski", "Łucja Żółć"), (all.Names[jan].Name, all.Names[userSid].Name));
        Assert.Empty(all.CatalogSids);
        Assert.Single(domain.Names); // what was handed out first stays as it was
        Assert.Same(all, await resolver.ResolveCatalogAsync(all, Ct)); // nothing left to ask
        Assert.Equal(1, opened);
    }

    [Fact]
    public async Task ACatalogThatFailsAfterACancel_IsTheCancel()
    {
        var (_, _, userSid) = AddChildDomain();
        using var cancelled = new CancellationTokenSource();
        var resolver = new PrincipalNameResolver(Session, _ =>
        {
            cancelled.Cancel();
            throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "Test");
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => resolver.ResolveAsync([userSid], _builder.DomainSid, cancelled.Token));
    }

    [Fact]
    public async Task WithoutForeignSids_TheCatalogIsNotOpened()
    {
        var resolver = new PrincipalNameResolver(Session, _ => throw new InvalidOperationException("The catalog must not be opened."));

        var names = await ResolveAsync(resolver, Sid(Session, _company.JanKowalski), $"{_builder.DomainSid}-7777", "S-1-5-32-999");

        Assert.Single(names.Names);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public async Task ADcWithoutTheCatalog_IsNotAsked(bool? ready)
    {
        var (_, _, userSid) = AddChildDomain();
        Session.Info = Session.Info with { IsGlobalCatalogReady = ready };
        var resolver = new PrincipalNameResolver(Session, _ => throw new InvalidOperationException("The catalog must not be opened."));

        var names = await ResolveAsync(resolver, userSid);

        Assert.Empty(names.Names);
        Assert.False(names.CatalogLookupFailed);
    }

    [Fact]
    public async Task ACatalogThatCannotBeOpened_IsANote()
    {
        var (_, _, userSid) = AddChildDomain();
        var jan = Sid(Session, _company.JanKowalski);
        var resolver = new PrincipalNameResolver(
            Session, _ => throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "Test"));

        var names = await ResolveAsync(resolver, jan, userSid);

        Assert.True(names.CatalogLookupFailed);
        Assert.False(names.DomainLookupFailed);
        Assert.Equal("Jan Kowalski", names.Names[jan].Name);
        Assert.False(names.Names.ContainsKey(userSid));
    }

    [Fact]
    public async Task AConnectorWithoutACatalog_IsANote()
    {
        var (_, _, userSid) = AddChildDomain();
        var resolver = new PrincipalNameResolver(Session, _ => Task.FromException<IDirectoryReader?>(new NotSupportedException("Test")));

        var names = await ResolveAsync(resolver, userSid);

        Assert.True(names.CatalogLookupFailed);
        Assert.Empty(names.Names);
    }

    [Fact]
    public async Task ACatalogThatRefusesTheEmptyBase_IsSearchedFromTheForestRoot()
    {
        // The child domain is below the forest root's DN, so a search from there reaches it.
        var (_, catalog, userSid) = AddChildDomain();
        var refusing = new RefusesEmptyBase(catalog);

        var names = await ResolveAsync(new PrincipalNameResolver(Session, _ => Task.FromResult<IDirectoryReader?>(refusing)), userSid);

        Assert.Equal("Łucja Żółć", names.Names[userSid].Name);
        Assert.False(names.CatalogLookupFailed);
    }

    [Fact]
    public async Task ADomainSearchThatFails_IsANote()
    {
        var jan = Sid(Session, _company.JanKowalski);
        Session.FailNext(FakeOperationKind.Search, _builder.DomainDn, DirectoryErrorKind.Busy);

        var names = await ResolveAsync(new PrincipalNameResolver(Session), jan);

        Assert.True(names.DomainLookupFailed);
        Assert.Empty(names.Names);
    }

    [Fact]
    public async Task Cancelled_Throws()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new PrincipalNameResolver(Session).ResolveAsync([Sid(Session, _company.JanKowalski)], _builder.DomainSid, cancelled.Token));
    }

    [Fact]
    public async Task ValuesStayOutOfToString()
    {
        var names = await ResolveAsync(new PrincipalNameResolver(Session), Sid(Session, _company.JanKowalski));

        Assert.Equal("PrincipalNames (1 names)", names.ToString());
        Assert.Equal("ResolvedPrincipal", names.Names.Values.Single().ToString());
    }

    /// <summary>A catalog whose server refuses the empty base.</summary>
    private sealed class RefusesEmptyBase(IDirectoryReader inner) : IDirectoryReader
    {
        public SessionInfo Info => inner.Info;

        public ISchemaCatalog Schema => inner.Schema;

        public async IAsyncEnumerable<DirectoryObject> SearchAsync(DirectorySearch search, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            if (search.BaseDn.Length == 0)
            {
                throw new DirectoryException(DirectoryErrorKind.UnwillingToPerform, "Test");
            }

            await foreach (var item in inner.SearchAsync(search, cancellationToken).ConfigureAwait(false))
            {
                yield return item;
            }
        }

        public Task<DirectoryObject?> GetAsync(string distinguishedName, IReadOnlyList<string> attributes, CancellationToken cancellationToken) =>
            inner.GetAsync(distinguishedName, attributes, cancellationToken);

        public IAsyncEnumerable<string> GetAllValuesAsync(string distinguishedName, string attribute, CancellationToken cancellationToken) =>
            inner.GetAllValuesAsync(distinguishedName, attribute, cancellationToken);
    }
}
