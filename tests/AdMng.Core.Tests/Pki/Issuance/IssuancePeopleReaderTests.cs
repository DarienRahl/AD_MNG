using System.Runtime.CompilerServices;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Schema;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Core.Tests.Pki.Issuance;

/// <summary>
/// The people of an issuance (docs/dev/p-certificate-services.md 3.3, step <i>Osoby</i>): accounts read by DN with their
/// NetBIOS domain from <c>crossRef</c> and the Tier 0 mark, groups expanded with nesting and primary groups, OU subtrees, and
/// addresses looked up by <c>mail</c>, UPN and <c>proxyAddresses</c> – in the domain or across the forest through the GC.
/// </summary>
public sealed class IssuancePeopleReaderTests
{
    private readonly FakeDirectoryBuilder _builder = new();
    private readonly SampleCompany _company;
    private readonly KeyFileSample _sample;

    public IssuancePeopleReaderTests()
    {
        _company = _builder.AddSampleCompany();
        _sample = _builder.AddKeyFileSample(_company);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeDirectorySession Session => _builder.Session;

    [Fact]
    public async Task ReadAsync_ReadsTheUsers_InOrder_OnceEach_WithTheirNetBiosDomain()
    {
        var people = await IssuancePeopleReader.ReadAsync(Session,
            [_sample.Jan, _sample.Lucja, _company.Computer1, _sample.StaffGroup, "CN=Nikt,OU=Podpis dokumentów,OU=Firma,DC=contoso,DC=test", _sample.Disabled, _sample.Jan.ToUpperInvariant()],
            Ct);

        Assert.Equal([_sample.Jan, _sample.Lucja, _sample.Disabled], people.Select(p => p.DistinguishedName));
        var lucja = people[1];
        var expected = KeyFileSamples.Lucja;
        Assert.Equal(expected.SamAccountName, lucja.SamAccountName);
        Assert.Equal(KeyFileSamples.NetBiosDomain, lucja.NetBiosDomain);
        Assert.Equal(@"CONTOSO\lucja.zolc", lucja.RequesterName);
        Assert.Equal("contoso.test", lucja.DomainDnsName);
        Assert.Equal(expected.ObjectSid, lucja.ObjectSid);
        Assert.Equal("Łucja Żółć-Nowak", lucja.DisplayName);
        Assert.Equal("Łucja", lucja.GivenName);
        Assert.Equal("Żółć-Nowak", lucja.Surname);
        Assert.Equal(expected.Mail, lucja.Mail);
        Assert.Equal(expected.UserPrincipalName, lucja.UserPrincipalName);
        Assert.False(lucja.IsDisabled);
        Assert.False(lucja.IsTier0);

        var disabled = people[2];
        Assert.True(disabled.IsDisabled);
        Assert.Null(disabled.Mail);
        Assert.Null(disabled.UserPrincipalName);
        Assert.DoesNotContain("lucja", lucja.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ReadAsync_MarksTier0_ByNestedMembership_TheProtectedFlag_AndThePrimaryGroup()
    {
        var admins = _builder.AddGroup("GG_Administratorzy_Podpisu", _company.GroupsOu);
        _builder.AddMembers(admins, _sample.Jan);
        _builder.AddMembers(_builder.DomainAdminsDn, admins);
        Session.SetValues(_sample.Lucja, Attr.AdminCount, "1");
        var domainAdminsRid = Session.Snapshot(_builder.DomainAdminsDn)!.ObjectSid!.Split('-')[^1];
        Session.SetValues(_sample.Disabled, Attr.PrimaryGroupId, domainAdminsRid);

        var people = await IssuancePeopleReader.ReadAsync(Session, [_sample.Jan, _sample.Lucja, _sample.Disabled, _sample.Operator], Ct);

        Assert.Equal([true, true, true, false], people.Select(p => p.IsTier0));
    }

    [Fact]
    public async Task ReadAsync_WithoutUsers_ReadsNoGroups()
    {
        Session.ClearOperations();

        Assert.Empty(await IssuancePeopleReader.ReadAsync(Session, [_company.Computer1, _sample.StaffGroup], Ct));
        Assert.Empty(await IssuancePeopleReader.ReadAsync(Session, [], Ct));
        Assert.DoesNotContain(Session.Operations, o => o.Kind == FakeOperationKind.Search);
    }

    [Fact]
    public async Task ExpandAsync_AGroup_GivesItsNestedMembers_AndItsPrimaryGroupMembers()
    {
        Assert.Equal(
            new[] { _sample.Lucja, _sample.Jan, _sample.Disabled }.Order(StringComparer.OrdinalIgnoreCase),
            (await IssuancePeopleReader.ExpandAsync(Session, _sample.StaffGroup, Ct)).Order(StringComparer.OrdinalIgnoreCase));
        Assert.Equal([_sample.Jan], await IssuancePeopleReader.ExpandAsync(Session, _sample.BoardGroup, Ct));

        var staffRid = Session.Snapshot(_sample.StaffGroup)!.ObjectSid!.Split('-')[^1];
        Session.SetValues(_sample.Operator, Attr.PrimaryGroupId, staffRid);
        Assert.Contains(_sample.Operator, await IssuancePeopleReader.ExpandAsync(Session, _sample.StaffGroup, Ct));
    }

    [Fact]
    public async Task ExpandAsync_AnOu_GivesTheUsersOfItsSubtree_NeverComputersOrContacts()
    {
        var sub = _builder.AddOu("Zarząd", _sample.Ou);
        var nested = _builder.AddUser("Bożena", "Ślęzak", sub);
        _builder.AddComputer("PODPIS-PC01", _sample.Ou);
        _builder.AddContact("Zdzisław", "Źrebiec", _sample.Ou);

        var users = await IssuancePeopleReader.ExpandAsync(Session, _sample.Ou, Ct);

        Assert.Equal(
            new[] { _sample.Lucja, _sample.Jan, _sample.Disabled, nested }.Order(StringComparer.OrdinalIgnoreCase),
            users.Order(StringComparer.OrdinalIgnoreCase));
        Assert.Empty(await IssuancePeopleReader.ExpandAsync(Session, "OU=Nie ma,OU=Firma,DC=contoso,DC=test", Ct));
    }

    [Fact]
    public async Task ExpandAsync_BuildsItsFilterWithLdapFilter()
    {
        var tricky = _builder.AddGroup("GG_Podpis (stary) *", _company.GroupsOu, members: [_sample.Lucja]);
        Session.ClearOperations();

        Assert.Equal([_sample.Lucja], await IssuancePeopleReader.ExpandAsync(Session, tricky, Ct));
        var search = Session.Operations.Single(o => o.Kind == FakeOperationKind.Search);
        Assert.Contains(LdapFilter.InChain(Attr.MemberOf, tricky), search.Search!.Filter, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("lucja.zolc-nowak@contoso.test")]
    [InlineData("LUCJA.ZOLC-NOWAK@CONTOSO.TEST")]
    [InlineData("  lucja.zolc@contoso.test  ")]
    [InlineData("lucja@kontoso.example")]
    public async Task FindByAddressAsync_FindsByMailUpnOrProxyAddress(string address)
    {
        Session.SetValues(_sample.Lucja, Attr.ProxyAddresses, "SMTP:lucja.zolc-nowak@contoso.test", "smtp:lucja@kontoso.example", "X500:/o=Kontoso/cn=lucja");

        var lookup = await IssuancePeopleReader.FindByAddressAsync(Session, address, Ct);

        Assert.Equal(PersonLookupStatus.Found, lookup.Status);
        var person = Assert.Single(lookup.Matches);
        Assert.Equal(_sample.Lucja, person.DistinguishedName);
        Assert.Equal(@"CONTOSO\lucja.zolc", person.RequesterName);
        Assert.DoesNotContain("lucja", lookup.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("lucja.zolc")]
    [InlineData("@contoso.test")]
    [InlineData("lucja@")]
    [InlineData("a@b@contoso.test")]
    [InlineData("łucja żółć@contoso.test")]
    public async Task FindByAddressAsync_TextThatIsNoAddress_IsInvalid_AndNothingIsSearched(string text)
    {
        Session.ClearOperations();

        var lookup = await IssuancePeopleReader.FindByAddressAsync(Session, text, Ct);

        Assert.Equal(PersonLookupStatus.Invalid, lookup.Status);
        Assert.Empty(lookup.Matches);
        Assert.Empty(Session.Operations);
    }

    [Fact]
    public async Task FindByAddressAsync_NoMatch_IsNotFound_AndSeveral_AreAmbiguous()
    {
        Assert.Equal(PersonLookupStatus.NotFound, (await IssuancePeopleReader.FindByAddressAsync(Session, "nikt@contoso.test", Ct)).Status);

        // A contact with the address is no person of an issuance.
        _builder.AddContact("Lucyna", "Żółć", _sample.Ou, new Dictionary<string, object?> { [Attr.Mail] = "wspolny@contoso.test" });
        Assert.Equal(PersonLookupStatus.NotFound, (await IssuancePeopleReader.FindByAddressAsync(Session, "wspolny@contoso.test", Ct)).Status);

        Session.SetValues(_sample.Lucja, Attr.ProxyAddresses, "smtp:wspolny@contoso.test");
        Session.SetValues(_sample.Jan, Attr.Mail, "wspolny@contoso.test");
        var lookup = await IssuancePeopleReader.FindByAddressAsync(Session, "wspolny@contoso.test", Ct);

        Assert.Equal(PersonLookupStatus.Ambiguous, lookup.Status);
        Assert.Equal(2, lookup.Matches.Count);
    }

    [Fact]
    public async Task FindByAddressAsync_TheGlobalCatalog_FindsPeopleOfTheWholeForest_WithTheirNetBiosNames()
    {
        var child = new FakeDirectoryBuilder(FakeDirectoryBuilder.KeyFileChildDomain, guidNamespace: 2, domainSid: "S-1-5-21-2004336348-1177238915-682003331");
        var branch = child.AddUser("Mirosław", "Kęsicki", child.UsersDn, new Dictionary<string, object?> { [Attr.Mail] = "miroslaw.kesicki@oddzial.contoso.test" });
        var gc = new FakeGlobalCatalogReader(Session, child.Session);

        var lookup = await IssuancePeopleReader.FindByAddressAsync(gc, "miroslaw.kesicki@oddzial.contoso.test", Ct);

        var person = Assert.Single(lookup.Matches);
        Assert.Equal(branch, person.DistinguishedName);
        Assert.Equal(FakeDirectoryBuilder.KeyFileChildNetBios, person.NetBiosDomain);
        Assert.Equal(FakeDirectoryBuilder.KeyFileChildDomain, person.DomainDnsName);

        // The window's own session does not see the other domain.
        Assert.Equal(PersonLookupStatus.NotFound, (await IssuancePeopleReader.FindByAddressAsync(Session, "miroslaw.kesicki@oddzial.contoso.test", Ct)).Status);
    }

    [Fact]
    public async Task FindByAddressAsync_AGcThatRefusesTheEmptyBase_IsAskedFromTheForestRoot()
    {
        var refusing = new EmptyBaseRefusingReader(Session);

        var lookup = await IssuancePeopleReader.FindByAddressAsync(refusing, KeyFileSamples.Jan.Mail!, Ct);

        Assert.Equal(PersonLookupStatus.Found, lookup.Status);
        Assert.Equal(["", Session.Info.RootDomainNamingContext ?? Session.Info.DefaultNamingContext], refusing.PersonBases);
    }

    [Fact]
    public async Task ReadNetBiosNameAsync_ReadsTheCrossRefOfTheDomain()
    {
        var configuration = Session.Info.ConfigurationNamingContext;

        Assert.Equal("CONTOSO", await IssuancePeopleReader.ReadNetBiosNameAsync(Session, configuration, _builder.DomainDn, Ct));
        Assert.Equal("CONTOSO", await IssuancePeopleReader.ReadNetBiosNameAsync(Session, configuration, "dc=CONTOSO,dc=TEST", Ct));
        Assert.Equal(FakeDirectoryBuilder.KeyFileChildNetBios,
            await IssuancePeopleReader.ReadNetBiosNameAsync(Session, configuration, "DC=oddzial," + _builder.DomainDn, Ct));
        Assert.Null(await IssuancePeopleReader.ReadNetBiosNameAsync(Session, configuration, configuration, Ct));
        Assert.Null(await IssuancePeopleReader.ReadNetBiosNameAsync(Session, configuration, "DC=fabrikam,DC=test", Ct));
    }

    [Fact]
    public async Task ReadNetBiosNameAsync_EscapesTheDomainInItsFilter()
    {
        Session.ClearOperations();

        Assert.Null(await IssuancePeopleReader.ReadNetBiosNameAsync(Session, Session.Info.ConfigurationNamingContext, "DC=a*)(nETBIOSName=*,DC=test", Ct));
        var search = Session.Operations.Single(o => o.Kind == FakeOperationKind.Search);
        Assert.Contains(LdapFilter.Equal(IssuancePeopleReader.NamingContextAttribute, "DC=a*)(nETBIOSName=*,DC=test"), search.Search!.Filter, StringComparison.Ordinal);
    }

    /// <summary>A global catalog whose DC refuses the empty base (2.2 of bulk create): the reader retries from the forest root.</summary>
    private sealed class EmptyBaseRefusingReader(FakeDirectorySession inner) : IDirectoryReader
    {
        public List<string> PersonBases { get; } = [];

        public SessionInfo Info { get; } = inner.Info with { IsGlobalCatalog = true };

        public ISchemaCatalog Schema => inner.Schema;

        public async IAsyncEnumerable<DirectoryObject> SearchAsync(DirectorySearch search, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            if (search.Filter.Contains("(objectCategory=person)", StringComparison.Ordinal))
            {
                PersonBases.Add(search.BaseDn);
            }

            if (search.BaseDn.Length == 0)
            {
                throw new DirectoryException(DirectoryErrorKind.NoSuchObject, "The empty base is refused.");
            }

            await foreach (var item in inner.SearchAsync(search, cancellationToken))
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
