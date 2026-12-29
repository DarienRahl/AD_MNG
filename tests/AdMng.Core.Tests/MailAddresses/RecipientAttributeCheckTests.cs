using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Pending;
using AdMng.Core.MailAddresses;
using AdMng.Core.Security;
using AdMng.Core.Templates;
using AdMng.Testing;
using static AdMng.Core.Tests.MailAddresses.MailTestBed;

namespace AdMng.Core.Tests.MailAddresses;

/// <summary>The checks of <c>mailNickname</c> and <c>targetAddress</c> (docs/dev/p3-exchange-attributes.md 4).</summary>
public sealed class RecipientAttributeCheckTests
{
    private static readonly PlanningOptions Checks = new() { CheckMailAddresses = true };

    private readonly MailTestBed _bed = new(() => FakeSchema.CreateForExchangeRecipients());

    private SampleCompany Company => _bed.Company;

    private string Jan => Company.JanKowalski;

    private string Lukasz => Company.LukaszWisniewski;

    private static SetValuesOperation Set(string attribute, params string[] values) => new(attribute, values);

    private static SetValuesOperation Nickname(string value) => Set(Attr.MailNickname, value);

    private static SetValuesOperation Target(string value) => Set(Attr.TargetAddress, value);

    private string[] Searches(string attribute) =>
        [.. _bed.Session.Operations
            .Where(o => o.Kind == FakeOperationKind.Search && o.Search!.Filter.Contains($"({attribute}=", StringComparison.Ordinal))
            .Select(o => o.Search!.Filter)];

    /// <summary>A plan where each object has its own operation (the pending plan of the PowerShell window).</summary>
    private Task<ChangePlan> ComposeAsync(params (string Dn, BatchOperation Operation)[] changes)
    {
        var composer = new PendingPlanComposer(new TemplateEngine(), new PasswordGenerator(), TimeProvider.System);
        var pending = changes.Select(c =>
        {
            var obj = _bed.Session.Snapshot(c.Dn)!;
            return new PendingChange(new PendingTarget(obj.ObjectGuid!.Value, obj.DistinguishedName, obj.Name, obj.Kind), [c.Operation]);
        });

        return composer.ComposeAsync(_bed.Session, [.. pending], Checks, null, Ct);
    }

    // ------------------------------------------------------------------ the alias

    [Fact]
    public async Task AnAliasOfAnotherObject_IsInUseWhateverItsCase()
    {
        _bed.Session.SetValues(Lukasz, Attr.MailNickname, "LWisniewski");

        var plan = await _bed.PlanOneAsync(Jan, Checks, Nickname("lwisniewski"));

        var issue = Issue(plan, MailIssueCodes.NicknameInUse);
        Assert.Equal(IssueSeverity.Error, issue.Severity);
        Assert.Equal(Attr.MailNickname, issue.Attribute);
        Assert.Equal(["lwisniewski", "Łukasz Wiśniewski"], issue.Arguments);
        Assert.True(plan.HasErrors);
    }

    [Fact]
    public async Task TwoObjectsOfThePlan_WouldGetOneAlias()
    {
        var plan = await _bed.PlanAsync([Jan, Lukasz], Checks, Nickname("kontakt"));

        Assert.All(plan.Objects, o =>
        {
            var issue = Issue(o, MailIssueCodes.NicknameInBatch);
            Assert.Equal(["kontakt"], issue.Arguments);
            Assert.Equal(Attr.MailNickname, issue.Attribute);
            Assert.True(o.HasErrors);
        });
    }

    [Fact]
    public async Task ACaseChangeOfTheOwnAlias_IsNotSearched()
    {
        _bed.Session.SetValues(Jan, Attr.MailNickname, "jk");
        _bed.Session.SetValues(Lukasz, Attr.MailNickname, "JK");
        _bed.Session.ClearOperations();

        var plan = await _bed.PlanOneAsync(Jan, Checks, Nickname("Jk"));

        Assert.Empty(MailCodes(plan));
        Assert.Empty(Searches(Attr.MailNickname));
    }

    [Fact]
    public async Task AnUntouchedDuplicate_NeverBlocks()
    {
        _bed.Session.SetValues(Jan, Attr.MailNickname, "x");
        _bed.Session.SetValues(Lukasz, Attr.MailNickname, "x");

        var plan = await _bed.PlanOneAsync(Jan, Checks, Nickname("x"), Set(Attr.Info, "note"));

        Assert.False(plan.HasErrors);
        Assert.Empty(MailCodes(plan));
    }

    [Fact]
    public async Task AnAlias_IsSearchedByItsEscapedValue()
    {
        _bed.Session.SetValues(Lukasz, Attr.MailNickname, "axb");
        _bed.Session.ClearOperations();

        var plan = await _bed.PlanOneAsync(Jan, Checks, Nickname("a*b"));

        Assert.False(Has(plan, MailIssueCodes.NicknameInUse));
        Assert.Equal(["(mailNickname=a\\2ab)"], Searches(Attr.MailNickname));
    }

    // ------------------------------------------------------------------ the target address

    [Theory]
    [InlineData(Attr.TargetAddress, "SMTP:Jan@Partner.Test")]
    [InlineData(Attr.ProxyAddresses, "smtp:jan@partner.test")]
    [InlineData(Attr.Mail, "jan@partner.test")]
    public async Task ATargetAddressOfAnotherObject_IsInUse(string attribute, string stored)
    {
        _bed.Builder.AddContact("Jan", "Partner", Company.ItOu, new Dictionary<string, object?> { [attribute] = stored });

        var plan = await _bed.PlanOneAsync(Jan, Checks, Target("SMTP:jan@partner.test"));

        var issue = Issue(plan, MailIssueCodes.AddressInUse);
        Assert.Equal(IssueSeverity.Error, issue.Severity);
        Assert.Equal(Attr.TargetAddress, issue.Attribute);
        Assert.Equal(["jan@partner.test", "Jan Partner"], issue.Arguments);
    }

    [Fact]
    public async Task ATargetAddress_IsSearchedInThreeAttributes()
    {
        _bed.Session.ClearOperations();

        await _bed.PlanOneAsync(Jan, Checks, Target("SMTP:jan@partner.test"));

        Assert.Equal(
            ["(|(proxyAddresses=smtp:jan@partner.test)(mail=jan@partner.test)(targetAddress=SMTP:jan@partner.test)(targetAddress=jan@partner.test))"],
            Searches(Attr.TargetAddress));
    }

    // The batch editor, CSV import and the sheet write what was typed: an address without SMTP: is taken all the same.
    [Theory]
    [InlineData(Attr.TargetAddress, "SMTP:jan@partner.test")]
    [InlineData(Attr.TargetAddress, "Jan@Partner.Test")]
    [InlineData(Attr.ProxyAddresses, "SMTP:jan@partner.test")]
    [InlineData(Attr.Mail, "jan@partner.test")]
    public async Task ABareTargetAddressOfAnotherObject_IsInUseAndKeepsItsWarning(string attribute, string stored)
    {
        _bed.Builder.AddContact("Jan", "Partner", Company.ItOu, new Dictionary<string, object?> { [attribute] = stored });

        var plan = await _bed.PlanOneAsync(Jan, Checks, new SetAttributeOperation(Attr.TargetAddress, "jan@partner.test"));

        var issue = Issue(plan, MailIssueCodes.AddressInUse);
        Assert.Equal(IssueSeverity.Error, issue.Severity);
        Assert.Equal(Attr.TargetAddress, issue.Attribute);
        Assert.Equal(["jan@partner.test", "Jan Partner"], issue.Arguments);
        Assert.Equal(IssueSeverity.Warning, Issue(plan, MailIssueCodes.TargetAddressFormat).Severity);
        // The value is written as typed, when it is written at all.
        Assert.Equal(["jan@partner.test"], Assert.Single(plan.Changes.SelectMany(c => c.Attributes)).ResultValues);
    }

    [Fact]
    public async Task ATargetAddressWithAndWithoutThePrefix_IsOneAddressInThePlan()
    {
        var plan = await ComposeAsync((Jan, Target("SMTP:x@partner.test")), (Lukasz, Target("x@partner.test")));

        Assert.All(plan.Objects, o => Assert.Equal(["x@partner.test"], Issue(o, MailIssueCodes.AddressInBatch).Arguments));
    }

    [Fact]
    public async Task TheOwnAddresses_AreNoConflictOfATargetAddress()
    {
        _bed.SetProxy(Jan, "SMTP:jan.kowalski@contoso.test", "smtp:jk@partner.test");

        var plan = await _bed.PlanOneAsync(Jan, Checks, Target("SMTP:jk@partner.test"));

        Assert.False(plan.HasErrors);
        Assert.Empty(MailCodes(plan));
    }

    [Fact]
    public async Task TwoObjectsOfThePlan_OneTargetingWhatTheOtherAdds_AreInBatch()
    {
        var plan = await ComposeAsync(
            (Jan, Target("SMTP:x@partner.test")),
            (Lukasz, new AddValuesOperation(Attr.ProxyAddresses, ["smtp:x@partner.test"])));

        Assert.All(plan.Objects, o => Assert.Equal(["x@partner.test"], Issue(o, MailIssueCodes.AddressInBatch).Arguments));
        Assert.Equal(Attr.TargetAddress, Issue(plan.Objects[0], MailIssueCodes.AddressInBatch).Attribute);
        Assert.Equal(Attr.ProxyAddresses, Issue(plan.Objects[1], MailIssueCodes.AddressInBatch).Attribute);
    }

    [Fact]
    public async Task AnAddressHeldInATargetAddressOnly_CountsForTargetAddressesOnly()
    {
        _bed.Builder.AddContact("Jan", "Partner", Company.ItOu,
            new Dictionary<string, object?> { [Attr.TargetAddress] = "SMTP:x@partner.test" });

        var alone = await _bed.PlanOneAsync(Lukasz, Checks, new AddValuesOperation(Attr.ProxyAddresses, ["smtp:x@partner.test"]));
        var plan = await ComposeAsync(
            (Lukasz, new AddValuesOperation(Attr.ProxyAddresses, ["smtp:x@partner.test"])),
            (Jan, Target("SMTP:x@partner.test")));

        Assert.False(Has(alone, MailIssueCodes.AddressInUse));
        // What the other object of the plan does changes nothing for the proxy address.
        Assert.False(Has(plan.Objects[0], MailIssueCodes.AddressInUse));
        Assert.Equal(["x@partner.test", "Jan Partner"], Issue(plan.Objects[1], MailIssueCodes.AddressInUse).Arguments);
    }

    [Theory]
    [InlineData("jan")]
    [InlineData("SMTP:brak")]
    [InlineData("X500:/o=Contoso/cn=Jan")]
    public async Task AnInvalidTargetAddress_WarnsAndIsNotSearched(string value)
    {
        _bed.Session.ClearOperations();

        var plan = await _bed.PlanOneAsync(Jan, Checks, Target(value));

        Assert.Equal(IssueSeverity.Warning, Issue(plan, MailIssueCodes.TargetAddressFormat).Severity);
        Assert.False(plan.HasErrors);
        Assert.Empty(Searches(Attr.TargetAddress));
    }

    // ------------------------------------------------------------------ mailboxes

    [Theory]
    [InlineData(MailAddressRules.HomeMailboxDatabaseAttribute, "CN=DB1,CN=Databases,DC=contoso,DC=test")]
    [InlineData(MailAddressRules.RemoteRecipientTypeAttribute, "4")]
    public async Task ATargetAddressOfAnAccountWithAMailbox_Warns(string attribute, string value)
    {
        _bed.Session.SetValues(Jan, attribute, value);

        var plan = await _bed.PlanOneAsync(Jan, Checks, Target("SMTP:jan@partner.test"));

        var issue = Issue(plan, MailIssueCodes.TargetAddressOnMailbox);
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal(Attr.TargetAddress, issue.Attribute);
        Assert.False(plan.HasErrors);
    }

    [Fact]
    public async Task WithoutANewTargetAddress_AMailboxGivesNoWarning()
    {
        _bed.Session.SetValues(Jan, MailAddressRules.HomeMailboxDatabaseAttribute, "CN=DB1,DC=contoso,DC=test");
        _bed.Session.SetValues(Jan, Attr.TargetAddress, "SMTP:jan@partner.test");

        var caseChange = await _bed.PlanOneAsync(Jan, Checks, Target("smtp:Jan@partner.test"));
        var cleared = await _bed.PlanOneAsync(Jan, Checks, new ClearAttributeOperation(Attr.TargetAddress));

        Assert.False(Has(caseChange, MailIssueCodes.TargetAddressOnMailbox));
        Assert.False(Has(cleared, MailIssueCodes.TargetAddressOnMailbox));
    }

    [Fact]
    public async Task AMailUser_HasNoMailboxWarning()
    {
        var plan = await _bed.PlanOneAsync(Jan, Checks, Target("SMTP:jan@partner.test"));

        Assert.False(Has(plan, MailIssueCodes.TargetAddressOnMailbox));
    }

    // ------------------------------------------------------------------ the forest

    [Fact]
    public async Task AnAliasAndATargetAddressOfAnotherDomain_AreFoundThroughTheCatalog()
    {
        var child = _bed.AddChildDomain();
        child.AddContact("Anna", "Zielona", attributes: new Dictionary<string, object?>
        {
            [Attr.MailNickname] = "azielona",
            [Attr.TargetAddress] = "SMTP:anna@partner.test",
        });
        var gc = new FakeGlobalCatalogReader(_bed.Session, child.Session);

        var plan = await _bed.PlanOneAsync(Jan, new PlanningOptions { CheckMailAddresses = true, ForestReader = gc },
            Nickname("azielona"), Target("SMTP:anna@partner.test"));

        Assert.Equal(["azielona", "Anna Zielona"], Issue(plan, MailIssueCodes.NicknameInUse).Arguments);
        Assert.Equal(["anna@partner.test", "Anna Zielona"], Issue(plan, MailIssueCodes.AddressInUse).Arguments);
        Assert.False(Has(plan, MailIssueCodes.CheckedInDomainOnly));
    }

    [Fact]
    public async Task AnAliasOutsideTheCatalog_IsSearchedInThisDomainOnly()
    {
        var bed = new MailTestBed(() => FakeSchema.CreateForExchangeRecipients(Attr.MailNickname));
        var child = bed.AddChildDomain();
        child.AddContact("Anna", "Zielona", attributes: new Dictionary<string, object?> { [Attr.MailNickname] = "azielona" });
        bed.Session.SetValues(bed.Company.LukaszWisniewski, Attr.MailNickname, "lukasz");
        var options = new PlanningOptions { CheckMailAddresses = true, ForestReader = new FakeGlobalCatalogReader(bed.Session, child.Session) };

        var other = await bed.PlanOneAsync(bed.Company.JanKowalski, options, Nickname("azielona"));
        var own = await bed.PlanOneAsync(bed.Company.JanKowalski, options, Nickname("lukasz"));

        Assert.False(Has(other, MailIssueCodes.NicknameInUse));
        var info = Issue(other, MailIssueCodes.CheckedInDomainOnly);
        Assert.Equal(IssueSeverity.Info, info.Severity);
        Assert.Equal(Attr.MailNickname, info.Attribute);
        Assert.True(Has(own, MailIssueCodes.NicknameInUse));
    }

    [Fact]
    public async Task ATargetAddressOutsideTheCatalog_IsSearchedInThisDomainAndTheAddressesInTheForest()
    {
        var bed = new MailTestBed(() => FakeSchema.CreateForExchangeRecipients(Attr.TargetAddress));
        var child = bed.AddChildDomain();
        child.AddContact("Anna", "Zielona", attributes: new Dictionary<string, object?> { [Attr.TargetAddress] = "SMTP:anna@partner.test" });
        child.AddContact("Ewa", "Zielona", attributes: new Dictionary<string, object?> { [Attr.Mail] = "ewa@partner.test" });
        bed.Builder.AddContact("Jan", "Partner", bed.Company.ItOu,
            new Dictionary<string, object?> { [Attr.TargetAddress] = "SMTP:jan@partner.test" });
        var options = new PlanningOptions { CheckMailAddresses = true, ForestReader = new FakeGlobalCatalogReader(bed.Session, child.Session) };

        var inTargetOfTheChild = await bed.PlanOneAsync(bed.Company.JanKowalski, options, Target("SMTP:anna@partner.test"));
        var inMailOfTheChild = await bed.PlanOneAsync(bed.Company.JanKowalski, options, Target("SMTP:ewa@partner.test"));
        var inTargetHere = await bed.PlanOneAsync(bed.Company.JanKowalski, options, Target("SMTP:jan@partner.test"));

        Assert.False(Has(inTargetOfTheChild, MailIssueCodes.AddressInUse));
        Assert.Equal(Attr.TargetAddress, Issue(inTargetOfTheChild, MailIssueCodes.CheckedInDomainOnly).Attribute);
        Assert.Equal(["ewa@partner.test", "Ewa Zielona"], Issue(inMailOfTheChild, MailIssueCodes.AddressInUse).Arguments);
        Assert.Equal(["jan@partner.test", "Jan Partner"], Issue(inTargetHere, MailIssueCodes.AddressInUse).Arguments);
    }

    [Fact]
    public async Task WithoutAGlobalCatalog_AnAliasIsCheckedInThisDomainOnly()
    {
        var child = _bed.AddChildDomain();
        child.AddContact("Anna", "Zielona", attributes: new Dictionary<string, object?> { [Attr.MailNickname] = "azielona" });

        var plan = await _bed.PlanOneAsync(Jan, Checks, Nickname("azielona"));

        Assert.False(plan.HasErrors);
        Assert.Equal(Attr.MailNickname, Issue(plan, MailIssueCodes.CheckedInDomainOnly).Attribute);
    }

    // ------------------------------------------------------------------ off and on

    [Fact]
    public async Task WithoutUniquenessChecks_NothingIsSearched()
    {
        _bed.Session.SetValues(Lukasz, Attr.MailNickname, "lw");
        _bed.Session.ClearOperations();

        var plan = await _bed.PlanOneAsync(Jan, new PlanningOptions { CheckMailAddresses = true, CheckUniqueness = false },
            Nickname("lw"), Target("SMTP:lukasz.wisniewski@contoso.test"));

        Assert.False(plan.HasErrors);
        Assert.Empty(MailCodes(plan));
        Assert.Empty(Searches(Attr.MailNickname));
    }

    [Fact]
    public async Task WithTheChecksOff_AnAliasIsNotSearched()
    {
        _bed.Session.SetValues(Lukasz, Attr.MailNickname, "lw");
        _bed.Session.ClearOperations();

        var plan = await _bed.PlanOneAsync(Jan, Nickname("lw"));

        Assert.False(plan.HasErrors);
        Assert.Empty(MailCodes(plan));
        Assert.Empty(Searches(Attr.MailNickname));
    }

    [Fact]
    public async Task AMailOperation_RunsTheAliasCheckToo()
    {
        _bed.Session.SetValues(Lukasz, Attr.MailNickname, "lw");

        var plan = await _bed.PlanOneAsync(Jan, Alias("firma.test"), Nickname("lw"));

        Assert.True(Has(plan, MailIssueCodes.NicknameInUse));
    }

    // ------------------------------------------------------------------ rules

    public static TheoryData<BatchOperation, bool> Operations => new()
    {
        { new SetAttributeOperation("mailNickname", "{sn}"), true },
        { new SetValuesOperation("TARGETADDRESS", ["SMTP:a@contoso.test"]), true },
        { new ClearAttributeOperation("proxyAddresses"), true },
        { new AddValuesOperation("proxyAddresses", ["smtp:a@contoso.test"]), true },
        { new RemoveValuesOperation("proxyAddresses", ["smtp:a@contoso.test"]), true },
        { new FindReplaceOperation("mailNickname", "a", "b"), true },
        { Alias("contoso.test"), true },
        { Primary("contoso.test"), true },
        { new SetPrimaryMailAddressOperation("a@contoso.test"), true },
        { new RemoveMailDomainOperation("contoso.test"), true },
        { new AlignMailOperation(), true },
        { new SetValuesOperation("mail", ["a@contoso.test"]), false },
        { new SetValuesOperation("msExchHideFromAddressLists", ["TRUE"]), false },
        { new SetValuesOperation("extensionAttribute1", ["x"]), false },
        { new SetAttributeOperation("title", "x"), false },
        { new UnlockAccountOperation(), false },
    };

    [Theory]
    [MemberData(nameof(Operations))]
    public void NeedsChecks_FollowsWhatIsWritten(BatchOperation operation, bool expected)
    {
        Assert.Equal(expected, MailAddressRules.NeedsChecks([operation]));
        Assert.Equal(expected, MailAddressRules.NeedsChecks([new SetAttributeOperation("title", "x"), operation]));
    }

    [Fact]
    public void NeedsChecks_OfColumnsIgnoresCaseAndMail()
    {
        Assert.True(MailAddressRules.NeedsChecks(["title", "MailNickname"]));
        Assert.True(MailAddressRules.NeedsChecks(["targetaddress"]));
        Assert.True(MailAddressRules.NeedsChecks(["proxyAddresses"]));
        Assert.False(MailAddressRules.NeedsChecks(["mail", "title", "msExchHideFromAddressLists"]));
        Assert.False(MailAddressRules.NeedsChecks(Array.Empty<string>()));
        Assert.False(MailAddressRules.NeedsChecks(Array.Empty<BatchOperation>()));
    }

    [Theory]
    [InlineData("jan@partner.test", "SMTP:jan@partner.test")]
    [InlineData("  jan@partner.test  ", "SMTP:jan@partner.test")]
    [InlineData("smtp:jan@partner.test", "SMTP:jan@partner.test")]
    [InlineData("Smtp:Jan@Partner.Test", "SMTP:Jan@Partner.Test")]
    [InlineData("SMTP:jan@partner.test", "SMTP:jan@partner.test")]
    [InlineData("X500:/o=Contoso/cn=Jan", "X500:/o=Contoso/cn=Jan")]
    [InlineData("   ", "")]
    public void NormalizeTargetAddress_GivesTheSmtpForm(string typed, string stored) =>
        Assert.Equal(stored, MailAddressRules.NormalizeTargetAddress(typed));

    [Theory]
    [InlineData(MailAddressRules.HomeMailboxDatabaseAttribute, true)]
    [InlineData(MailAddressRules.RemoteRecipientTypeAttribute, true)]
    [InlineData(MailAddressRules.RecipientDisplayTypeAttribute, false)]
    public void HasMailbox_IsItsDatabaseOrItsRemoteType(string attribute, bool expected)
    {
        _bed.Session.SetValues(Jan, attribute, "1");

        Assert.Equal(expected, MailAddressRules.HasMailbox(_bed.Session.Snapshot(Jan)!));
        Assert.False(MailAddressRules.HasMailbox(_bed.Session.Snapshot(Lukasz)!));
    }

    [Fact]
    public void TheCustomAttributes_AreTheFifteenOfExchange()
    {
        Assert.Equal(15, MailAddressRules.CustomAttributes.Count);
        Assert.Equal("extensionAttribute1", MailAddressRules.CustomAttributes[0]);
        Assert.Equal("extensionAttribute15", MailAddressRules.CustomAttributes[14]);
    }

    [Fact]
    public void TheReadAttributes_HoldTheMailboxMarks()
    {
        Assert.Contains(MailAddressRules.HomeMailboxDatabaseAttribute, MailAddressRules.RecipientAttributes);
        Assert.Contains(MailAddressRules.RemoteRecipientTypeAttribute, MailAddressRules.RecipientAttributes);
    }
}
