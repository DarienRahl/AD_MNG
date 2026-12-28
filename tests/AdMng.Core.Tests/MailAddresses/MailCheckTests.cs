using System.Runtime.CompilerServices;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Batch.Pending;
using AdMng.Core.Directory;
using AdMng.Core.MailAddresses;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Core.Security;
using AdMng.Core.Templates;
using AdMng.Testing;
using static AdMng.Core.Tests.MailAddresses.MailTestBed;

namespace AdMng.Core.Tests.MailAddresses;

public sealed class MailCheckTests
{
    private static readonly PlanningOptions Checks = new() { CheckMailAddresses = true };

    private readonly MailTestBed _bed = new();

    private SampleCompany Company => _bed.Company;

    private string Jan => Company.JanKowalski;

    private string Lukasz => Company.LukaszWisniewski;

    private static SetValuesOperation Proxy(params string[] values) => new(Attr.ProxyAddresses, values);

    private static SetValuesOperation Set(string attribute, params string[] values) => new(attribute, values);

    // ------------------------------------------------------------------ one object

    [Theory]
    [InlineData("SMTP:a@contoso.test", "SMTP:b@contoso.test")]
    [InlineData("smtp:a@contoso.test", "smtp:b@contoso.test")]
    public async Task ProxyWithoutExactlyOnePrimary_IsAnError(string first, string second)
    {
        var plan = await _bed.PlanOneAsync(Jan, Checks, Proxy(first, second));

        Assert.Equal(IssueSeverity.Error, Issue(plan, MailIssueCodes.PrimaryCount).Severity);
        Assert.True(plan.HasErrors);
    }

    [Fact]
    public async Task RemovingAliasesOfAListWithoutAPrimary_IsAnError()
    {
        _bed.SetProxy(Jan, "smtp:a@old.test", "smtp:b@contoso.test");

        var plan = await _bed.PlanOneAsync(Jan, new RemoveMailDomainOperation("old.test"));

        Assert.Equal(IssueSeverity.Error, Issue(plan, MailIssueCodes.PrimaryCount).Severity);
    }

    [Fact]
    public async Task ProxyWithoutSmtpValues_NeedsNoPrimary()
    {
        var plan = await _bed.PlanOneAsync(Jan, Checks, Proxy("X500:/o=Contoso/cn=Jan"));

        Assert.False(plan.HasErrors);
        Assert.Empty(MailCodes(plan));
    }

    [Fact]
    public async Task InvalidNewAddresses_AreErrorsWithTheAddress()
    {
        var proxy = await _bed.PlanOneAsync(Jan, Checks, Proxy("SMTP:jan.kowalski@contoso.test", "smtp:brak"));
        var mail = await _bed.PlanOneAsync(Jan, Checks, Set(Attr.Mail, "jan kowalski@contoso.test"));

        Assert.Equal(["brak"], Issue(proxy, MailIssueCodes.AddressInvalid).Arguments);
        Assert.Equal(["jan kowalski@contoso.test"], Issue(mail, MailIssueCodes.AddressInvalid).Arguments);
        Assert.True(proxy.HasErrors);
        Assert.True(mail.HasErrors);
    }

    [Fact]
    public async Task StoredInvalidAddresses_AreNotReported()
    {
        _bed.SetProxy(Jan, "SMTP:jan.kowalski@contoso.test", "smtp:brak");

        var plan = await _bed.PlanOneAsync(Jan, Checks, new AddValuesOperation(Attr.ProxyAddresses, ["smtp:nowy@firma.test"]));

        Assert.False(plan.HasErrors);
        Assert.Empty(MailCodes(plan));
    }

    [Fact]
    public async Task MailThatIsNotThePrimary_Warns()
    {
        _bed.SetProxy(Jan, "SMTP:jan@firma.test");

        var plan = await _bed.PlanOneAsync(Jan, Alias("druga.test"));

        Assert.Equal(IssueSeverity.Warning, Issue(plan, MailIssueCodes.MailDiffersFromPrimary).Severity);
        Assert.False(plan.HasErrors);
    }

    [Fact]
    public async Task ClearedMail_WithAPrimaryWarns()
    {
        _bed.SetProxy(Jan, "SMTP:jan.kowalski@contoso.test");

        var plan = await _bed.PlanOneAsync(Jan, Checks, new ClearAttributeOperation(Attr.Mail));

        Assert.True(Has(plan, MailIssueCodes.MailDiffersFromPrimary));
    }

    [Theory]
    [InlineData("jan@partner.test", true)]
    [InlineData("SMTP:jan@partner.test", false)]
    public async Task TargetAddress_ExpectsTheSmtpForm(string value, bool warns)
    {
        var plan = await _bed.PlanOneAsync(Jan, Checks, Set(Attr.TargetAddress, value));

        Assert.Equal(warns, Has(plan, MailIssueCodes.TargetAddressFormat));
        Assert.False(plan.HasErrors);
    }

    [Theory]
    [InlineData("jan.kowalski", false)]
    [InlineData("jan kowalski", true)]
    [InlineData("jan@kowalski", true)]
    [InlineData("łukasz", true)]
    public async Task Nickname_WarnsAboutWhatExchangeRefuses(string value, bool warns)
    {
        var plan = await _bed.PlanOneAsync(Jan, Checks, Set(Attr.MailNickname, value));

        Assert.Equal(warns, Has(plan, MailIssueCodes.NicknameCharacters));
    }

    [Fact]
    public async Task AStoredNickname_IsNotReportedWhenItDoesNotChange()
    {
        _bed.Session.SetValues(Jan, Attr.MailNickname, "jan kowalski");

        var plan = await _bed.PlanOneAsync(Jan, Checks, Set(Attr.MailNickname, "jan kowalski"), Set(Attr.Info, "x"));

        Assert.False(Has(plan, MailIssueCodes.NicknameCharacters));
    }

    // ------------------------------------------------------------------ email address policies

    [Theory]
    [InlineData(MailAddressRules.PoliciesIncludedAttribute, "{B84F4A0D-0E7D-4A4A-9D6B-000000000001}")]
    [InlineData(MailAddressRules.RecipientDisplayTypeAttribute, "1073741824")]
    [InlineData(MailAddressRules.RecipientTypeDetailsAttribute, "1")]
    public async Task ARecipientUnderAPolicy_Warns(string attribute, string value)
    {
        _bed.Session.SetValues(Jan, attribute, value);

        var plan = await _bed.PlanOneAsync(Jan, Alias("firma.test"));

        Assert.Equal(IssueSeverity.Warning, Issue(plan, MailIssueCodes.PolicyMayOverwrite).Severity);
        Assert.False(plan.HasErrors);
        Assert.DoesNotContain(plan.Changes.SelectMany(c => c.Attributes), a => a.Attribute == attribute);
    }

    [Fact]
    public async Task APolicySwitchedOff_DoesNotWarn()
    {
        _bed.Session.SetValues(Jan, MailAddressRules.RecipientDisplayTypeAttribute, "1073741824");
        _bed.Session.SetValues(Jan, MailAddressRules.PoliciesExcludedAttribute, MailAddressRules.PolicyOffMark.ToLowerInvariant());

        var plan = await _bed.PlanOneAsync(Jan, Alias("firma.test"));

        Assert.False(Has(plan, MailIssueCodes.PolicyMayOverwrite));
    }

    [Fact]
    public async Task APolicy_DoesNotWarnWhenNoAddressChanges()
    {
        _bed.Session.SetValues(Jan, MailAddressRules.RecipientDisplayTypeAttribute, "1073741824");

        var plan = await _bed.PlanOneAsync(Jan, Checks, new SetValuesOperation(Attr.HideFromAddressLists, ["TRUE"]));

        Assert.Empty(MailCodes(plan));
    }

    // ------------------------------------------------------------------ uniqueness

    [Fact]
    public async Task AnAddressOfAnotherObject_InMailOnlyIsInUse()
    {
        var plan = await _bed.PlanOneAsync(Jan, Primary("contoso.test", "lukasz.wisniewski"));

        var issue = Issue(plan, MailIssueCodes.AddressInUse);
        Assert.Equal(IssueSeverity.Error, issue.Severity);
        Assert.Equal(["lukasz.wisniewski@contoso.test", "Łukasz Wiśniewski"], issue.Arguments);
        Assert.False(Has(plan, IssueCodes.Duplicate));
    }

    [Fact]
    public async Task AnAddressOfAnotherObject_InItsProxyAddressesIsInUseWhateverItsCase()
    {
        _bed.SetProxy(Lukasz, "SMTP:lukasz@contoso.test", "smtp:Biuro@Contoso.Test");

        var plan = await _bed.PlanOneAsync(Jan, Alias("contoso.test", "biuro"));

        Assert.Equal(["biuro@contoso.test", "Łukasz Wiśniewski"], Issue(plan, MailIssueCodes.AddressInUse).Arguments);
    }

    [Fact]
    public async Task AnotherValueType_IsSearchedByItsWholeValue()
    {
        _bed.SetProxy(Lukasz, "X500:/o=Contoso/cn=Jan");

        var taken = await _bed.PlanOneAsync(Jan, Checks, new AddValuesOperation(Attr.ProxyAddresses, ["x500:/o=contoso/cn=jan"]));
        var free = await _bed.PlanOneAsync(Jan, Checks, new AddValuesOperation(Attr.ProxyAddresses, ["x500:/o=Contoso/cn=Jan2"]));

        Assert.True(Has(taken, MailIssueCodes.AddressInUse));
        Assert.False(Has(free, MailIssueCodes.AddressInUse));
    }

    [Fact]
    public async Task TheOwnAddress_IsNotAConflict()
    {
        _bed.SetProxy(Jan, "SMTP:jan@firma.test", "smtp:jk@contoso.test");

        // Its own mail becomes an SMTP value: it is searched, and the object itself is not its owner.
        var plan = await _bed.PlanOneAsync(Jan, Primary("contoso.test", "jan.kowalski"));

        Assert.False(plan.HasErrors);
        Assert.Empty(MailCodes(plan));
    }

    [Fact]
    public async Task AnSmtpValueTheObjectHasAlready_IsNotSearched()
    {
        _bed.SetProxy(Jan, "SMTP:jan.kowalski@contoso.test", "smtp:jk@contoso.test");
        _bed.Session.ClearOperations();

        var plan = await _bed.PlanOneAsync(Jan, Alias("contoso.test", "jk"), new RemoveMailDomainOperation("stara.test"));

        Assert.Empty(MailCodes(plan));
        Assert.DoesNotContain(_bed.Session.Operations, o => o.Kind == FakeOperationKind.Search && o.Search!.Filter.Contains("proxyAddresses", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TwoObjectsOfThePlan_WouldGetOneAddress()
    {
        var plan = await _bed.PlanAsync([Jan, Lukasz], Alias("firma.test", "kontakt"));

        Assert.All(plan.Objects, o =>
        {
            Assert.Equal(["kontakt@firma.test"], Issue(o, MailIssueCodes.AddressInBatch).Arguments);
            Assert.True(o.HasErrors);
        });
    }

    // ------------------------------------------------------------------ an address held in mail only

    [Fact]
    public async Task ASharedMail_WrittenAsPrimaryOfTwoObjects_IsFound()
    {
        _bed.Session.SetValues(Jan, Attr.Mail, "biuro@contoso.test");
        _bed.Session.SetValues(Lukasz, Attr.Mail, "biuro@contoso.test");

        var plan = await _bed.PlanAsync([Jan, Lukasz], Alias("firma.test"));

        Assert.All(plan.Objects, o =>
        {
            Assert.True(o.HasErrors);
            Assert.Contains(Issues(o), i => i.Code == MailIssueCodes.AddressInBatch && i.Arguments![0] == "biuro@contoso.test");
            Assert.Contains(Issues(o), i => i.Code == MailIssueCodes.AddressInUse && i.Arguments![0] == "biuro@contoso.test");
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheOwnMail_HeldByAnotherObjectToo_IsInUseWhenItBecomesAnSmtpValue(bool asProxyOfTheOther)
    {
        _bed.Session.SetValues(Jan, Attr.Mail, "biuro@contoso.test");
        if (asProxyOfTheOther)
        {
            _bed.SetProxy(Lukasz, "SMTP:biuro@contoso.test");
        }
        else
        {
            _bed.Session.SetValues(Lukasz, Attr.Mail, "biuro@contoso.test");
        }

        // SMTP:biuro of its mail is added before the new alias.
        var alias = await _bed.PlanOneAsync(Jan, Alias("firma.test"));
        // The same address as the new primary.
        var primary = await _bed.PlanOneAsync(Jan, Primary("contoso.test"));

        Assert.Equal(["biuro@contoso.test", "Łukasz Wiśniewski"], Issue(alias, MailIssueCodes.AddressInUse).Arguments);
        Assert.Equal(["biuro@contoso.test", "Łukasz Wiśniewski"], Issue(primary, MailIssueCodes.AddressInUse).Arguments);
    }

    [Fact]
    public async Task TheOldMail_KeptAsAnAlias_IsInUseWhenAnotherObjectHoldsIt()
    {
        _bed.Session.SetValues(Jan, Attr.Mail, "biuro@contoso.test");
        _bed.Session.SetValues(Lukasz, Attr.Mail, "biuro@contoso.test");

        var kept = await _bed.PlanOneAsync(Jan, Primary("firma.test", "jan"));
        var dropped = await _bed.PlanOneAsync(Jan, Primary("firma.test", "jan", keepOld: false));

        Assert.Equal("biuro@contoso.test", Issue(kept, MailIssueCodes.AddressInUse).Arguments![0]);
        Assert.False(dropped.HasErrors);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APrimaryEqualToTheOwnMail_IsInUseWhenAnotherObjectHoldsIt(bool keepOld)
    {
        _bed.SetProxy(Jan, "SMTP:jan@contoso.test");
        _bed.Session.SetValues(Jan, Attr.Mail, "biuro@contoso.test");
        _bed.SetProxy(Lukasz, "SMTP:biuro@contoso.test");

        var plan = await _bed.PlanOneAsync(Jan, Primary("contoso.test", "biuro", keepOld));

        Assert.Equal(["biuro@contoso.test", "Łukasz Wiśniewski"], Issue(plan, MailIssueCodes.AddressInUse).Arguments);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MailSetToAnOwnSmtpValue_IsInUseWhenAnotherObjectHasTheMail(bool align)
    {
        _bed.SetProxy(Jan, align
            ? ["SMTP:wspolny@contoso.test"]
            : ["SMTP:jan@contoso.test", "smtp:wspolny@contoso.test"]);
        _bed.Session.SetValues(Jan, Attr.Mail, "jan@contoso.test");
        _bed.Session.SetValues(Lukasz, Attr.Mail, "wspolny@contoso.test");

        var plan = await _bed.PlanOneAsync(Jan, Checks,
            align ? new AlignMailOperation() : Set(Attr.Mail, "wspolny@contoso.test"));

        var issue = Issue(plan, MailIssueCodes.AddressInUse);
        Assert.Equal(["wspolny@contoso.test", "Łukasz Wiśniewski"], issue.Arguments);
        Assert.Equal(Attr.Mail, issue.Attribute);
        Assert.False(Has(plan, IssueCodes.Duplicate));
    }

    [Fact]
    public async Task TwoObjectsOfThePlan_WouldGetOneMail()
    {
        _bed.SetProxy(Jan, "SMTP:wspolny@contoso.test");
        _bed.SetProxy(Lukasz, "SMTP:wspolny@contoso.test");

        var plan = await _bed.PlanAsync([Jan, Lukasz], new AlignMailOperation());

        Assert.All(plan.Objects, o => Assert.Equal(["wspolny@contoso.test"], Issue(o, MailIssueCodes.AddressInBatch).Arguments));
    }

    [Fact]
    public async Task TheSameAddressInBothAttributesOfOneObject_IsOneClaim()
    {
        var plan = await _bed.PlanOneAsync(Jan, Primary("firma.test"));

        Assert.Empty(MailCodes(plan));
        Assert.False(plan.HasErrors);
    }

    [Fact]
    public async Task WithoutUniquenessChecks_OnlyTheObjectIsChecked()
    {
        var plan = await _bed.PlanOneAsync(Jan, new PlanningOptions { CheckUniqueness = false },
            Primary("contoso.test", "lukasz.wisniewski"));

        Assert.False(plan.HasErrors);
        Assert.Empty(MailCodes(plan));
    }

    [Fact]
    public async Task ManyAddresses_AreSearchedInBatchesOfFifty()
    {
        var users = Enumerable.Range(1, 60)
            .Select(i => _bed.Builder.AddUser("Osoba", $"Numer{i}", Company.ItOu,
                new Dictionary<string, object?> { [Attr.Mail] = $"osoba{i}@contoso.test" }))
            .ToArray();
        _bed.Session.ClearOperations();

        var plan = await _bed.PlanAsync(users, Alias("firma.test"));

        // Per object SMTP: of its mail and the new alias: 120 addresses.
        Assert.Equal(60, plan.ExecutableCount);
        Assert.Equal(3, _bed.Session.Operations.Count(o => o.Kind == FakeOperationKind.Search && o.Search!.Filter.Contains("proxyAddresses", StringComparison.Ordinal)));
    }

    // ------------------------------------------------------------------ the forest

    [Fact]
    public async Task SeveralDomainsWithoutAGlobalCatalog_AreCheckedInThisDomainOnly()
    {
        var child = _bed.AddChildDomain();
        child.AddUser("Jan", "Zielony", attributes: new Dictionary<string, object?> { [Attr.Mail] = "jan.zielony@contoso.test" });

        var plan = await _bed.PlanOneAsync(Jan, Alias("contoso.test", "jan.zielony"));

        Assert.False(plan.HasErrors);
        Assert.Equal(IssueSeverity.Info, Issue(plan, MailIssueCodes.CheckedInDomainOnly).Severity);
    }

    [Fact]
    public async Task SeveralDomainsWithAGlobalCatalog_AreCheckedInTheForest()
    {
        var child = _bed.AddChildDomain();
        child.AddUser("Jan", "Zielony", attributes: new Dictionary<string, object?>
        {
            [Attr.ProxyAddresses] = new[] { "smtp:jan.zielony@contoso.test" },
        });
        var gc = new FakeGlobalCatalogReader(_bed.Session, child.Session);

        var plan = await _bed.PlanOneAsync(Jan, new PlanningOptions { ForestReader = ReadOnlyDirectoryReader.Of(gc) },
            Alias("contoso.test", "jan.zielony"));

        Assert.Equal(["jan.zielony@contoso.test", "Jan Zielony"], Issue(plan, MailIssueCodes.AddressInUse).Arguments);
        Assert.False(Has(plan, MailIssueCodes.CheckedInDomainOnly));
        Assert.True(gc.SearchCount > 0);
    }

    [Fact]
    public async Task ACatalogThatRefusesTheEmptyBase_IsSearchedFromTheForestRoot()
    {
        var child = _bed.AddChildDomain();
        child.AddUser("Jan", "Zielony", attributes: new Dictionary<string, object?> { [Attr.Mail] = "jan.zielony@contoso.test" });
        var gc = new RefusesEmptyBase(new FakeGlobalCatalogReader(_bed.Session, child.Session));

        var plan = await _bed.PlanOneAsync(Jan, new PlanningOptions { ForestReader = gc }, Alias("contoso.test", "jan.zielony"));

        Assert.True(Has(plan, MailIssueCodes.AddressInUse));
        Assert.Equal(["", _bed.Builder.DomainDn], gc.Bases);
    }

    [Fact]
    public async Task OneDomain_IsCheckedWithoutTheGlobalCatalog()
    {
        var gc = new FakeGlobalCatalogReader(_bed.Session);

        var plan = await _bed.PlanOneAsync(Jan, new PlanningOptions { ForestReader = gc }, Alias("firma.test"));

        Assert.Equal(0, gc.SearchCount);
        Assert.Equal([MailIssueCodes.PrimaryFromMail], MailCodes(plan));
    }

    [Fact]
    public async Task AForestThatCannotBeRead_CountsAsTheDomainOnly()
    {
        _bed.Session.FailNext(FakeOperationKind.Search, $"CN=Partitions,{_bed.ConfigurationDn}", DirectoryErrorKind.AccessDenied);

        var plan = await _bed.PlanOneAsync(Jan, Alias("firma.test"));

        Assert.True(Has(plan, MailIssueCodes.CheckedInDomainOnly));
    }

    [Theory]
    [InlineData(1, false, UniquenessScope.ForestSingleDomain)]
    [InlineData(1, true, UniquenessScope.ForestSingleDomain)]
    [InlineData(2, false, UniquenessScope.Domain)]
    [InlineData(2, true, UniquenessScope.Forest)]
    [InlineData(0, true, UniquenessScope.Domain)]
    public void Scope_FollowsTheNumberOfDomains(int domains, bool catalog, UniquenessScope expected) =>
        Assert.Equal(expected, MailAddressScope.For(new ForestInfo(domains, []), catalog));

    [Fact]
    public void Scope_OfAnUnreadForestIsTheDomain() => Assert.Equal(UniquenessScope.Domain, MailAddressScope.For(null, hasForestReader: true));

    // ------------------------------------------------------------------ the pending plan

    [Fact]
    public async Task ThePendingPlan_ChecksTheAddressesOfAllItsObjects()
    {
        var composer = new PendingPlanComposer(new TemplateEngine(), new PasswordGenerator(), TimeProvider.System);
        PendingChange Change(string dn)
        {
            var obj = _bed.Session.Snapshot(dn)!;
            return new PendingChange(new PendingTarget(obj.ObjectGuid!.Value, obj.DistinguishedName, obj.Name, obj.Kind), [Alias("firma.test", "kontakt")]);
        }

        var plan = await composer.ComposeAsync(_bed.Session, [Change(Jan), Change(Lukasz)], null, null, Ct);

        Assert.All(plan.Objects, o => Assert.True(Has(o, MailIssueCodes.AddressInBatch)));
    }

    // ------------------------------------------------------------------ checks off and on

    [Fact]
    public async Task ChecksOff_AnOrdinaryPlanIsAsBefore()
    {
        var plan = await _bed.PlanOneAsync(Jan,
            Proxy("SMTP:a@contoso.test", "SMTP:b@contoso.test", "smtp:brak"),
            Set(Attr.Mail, "lukasz.wisniewski@contoso.test"));

        Assert.Empty(MailCodes(plan));
        // The domain-only check of mail stays.
        Assert.Equal(IssueSeverity.Error, Issue(plan, IssueCodes.Duplicate).Severity);
    }

    [Fact]
    public async Task ChecksOff_ProxyAddressesAreNotSearched()
    {
        _bed.Session.ClearOperations();

        await _bed.PlanOneAsync(Jan, new AddValuesOperation(Attr.ProxyAddresses, ["smtp:x@firma.test"]));

        Assert.DoesNotContain(_bed.Session.Operations, o => o.Kind == FakeOperationKind.Search);
    }

    [Fact]
    public async Task ChecksOn_MailIsNotSaidTwice()
    {
        var plan = await _bed.PlanOneAsync(Jan, Checks, Set(Attr.Mail, "lukasz.wisniewski@contoso.test"));

        Assert.True(Has(plan, MailIssueCodes.AddressInUse));
        Assert.False(Has(plan, IssueCodes.Duplicate));
    }

    [Fact]
    public async Task ChecksOn_TheOtherUniqueAttributesAreStillChecked()
    {
        var plan = await _bed.PlanOneAsync(Jan, Checks, Set(Attr.SamAccountName, "lukasz.wisniewski"), Set(Attr.Mail, "wolny@contoso.test"));

        Assert.Equal(Attr.SamAccountName, Issue(plan, IssueCodes.Duplicate).Attribute);
    }

    [Fact]
    public void EveryCodeIsListed()
    {
        var codes = typeof(MailIssueCodes).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).ToList();

        Assert.Equal(codes.Order(StringComparer.Ordinal), MailIssueCodes.All.Order(StringComparer.Ordinal));
        Assert.Equal(MailIssueCodes.All.Count, MailIssueCodes.All.Distinct().Count());
    }

    /// <summary>A global catalog that refuses the empty base of the whole catalog, as some servers do.</summary>
    private sealed class RefusesEmptyBase(IDirectoryReader inner) : IDirectoryReader
    {
        public List<string> Bases { get; } = [];

        public SessionInfo Info => inner.Info;

        public ISchemaCatalog Schema => inner.Schema;

        public async IAsyncEnumerable<DirectoryObject> SearchAsync(DirectorySearch search, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            Bases.Add(search.BaseDn);
            if (search.BaseDn.Length == 0)
            {
                throw new DirectoryException(DirectoryErrorKind.UnwillingToPerform, "The empty base is refused.");
            }

            await foreach (var entry in inner.SearchAsync(search, cancellationToken).ConfigureAwait(false))
            {
                yield return entry;
            }
        }

        public Task<DirectoryObject?> GetAsync(string distinguishedName, IReadOnlyList<string> attributes, CancellationToken cancellationToken) =>
            inner.GetAsync(distinguishedName, attributes, cancellationToken);

        public IAsyncEnumerable<string> GetAllValuesAsync(string distinguishedName, string attribute, CancellationToken cancellationToken) =>
            inner.GetAllValuesAsync(distinguishedName, attribute, cancellationToken);
    }
}
