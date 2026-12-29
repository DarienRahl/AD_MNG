using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.MailAddresses;
using AdMng.Testing;
using static AdMng.Core.Tests.MailAddresses.MailTestBed;

namespace AdMng.Core.Tests.MailAddresses;

public sealed class MailOperationTests
{
    private const string JanMail = "jan.kowalski@contoso.test";
    private const string LukaszMail = "lukasz.wisniewski@contoso.test";

    private readonly MailTestBed _bed = new();

    private SampleCompany Company => _bed.Company;

    private string Jan => Company.JanKowalski;

    private string Lukasz => Company.LukaszWisniewski;

    private void SetJanAddresses() => _bed.SetProxy(Jan,
        "X500:/o=Contoso/cn=Jan", "SMTP:" + JanMail, "smtp:jk@contoso.test", "SIP:jan.kowalski@contoso.test");

    // ------------------------------------------------------------------ add an alias

    [Fact]
    public async Task AddAlias_AppendsInTheNewDomainAndLeavesEverythingElse()
    {
        SetJanAddresses();

        var plan = await _bed.PlanOneAsync(Jan, Alias("firma.test"));

        var change = Change(plan, Attr.ProxyAddresses)!;
        Assert.Equal(AttributeChangeKind.Replace, change.Kind);
        Assert.Equal(
            ["X500:/o=Contoso/cn=Jan", "SMTP:" + JanMail, "smtp:jk@contoso.test", "SIP:jan.kowalski@contoso.test", "smtp:jan.kowalski@firma.test"],
            change.NewValues);
        Assert.Null(Change(plan, Attr.Mail));
        Assert.Empty(MailCodes(plan));
        Assert.False(plan.HasErrors);
    }

    [Fact]
    public async Task AddAlias_WithoutAPrimaryAddsTheMailAsPrimaryFirst()
    {
        var plan = await _bed.PlanOneAsync(Lukasz, Alias("firma.test"));

        Assert.Equal(["SMTP:" + LukaszMail, "smtp:lukasz.wisniewski@firma.test"], Change(plan, Attr.ProxyAddresses)!.NewValues);
        var info = Issue(plan, MailIssueCodes.PrimaryFromMail);
        Assert.Equal(IssueSeverity.Info, info.Severity);
        Assert.Equal([LukaszMail], info.Arguments);
        Assert.Null(Change(plan, Attr.Mail));
    }

    [Fact]
    public async Task AddAlias_PromotesAnAliasEqualToTheMailWhenThereIsNoPrimary()
    {
        _bed.SetProxy(Lukasz, "smtp:" + LukaszMail.ToUpperInvariant());

        var plan = await _bed.PlanOneAsync(Lukasz, Alias("firma.test"));

        // The alias is promoted in its stored spelling; the local part of the new alias is that of mail.
        Assert.Equal(
            ["SMTP:" + LukaszMail.ToUpperInvariant(), "smtp:lukasz.wisniewski@firma.test"],
            Change(plan, Attr.ProxyAddresses)!.NewValues);
    }

    [Fact]
    public async Task AddAlias_UsesTheTemplateOfTheBatchEditor()
    {
        var plan = await _bed.PlanOneAsync(Lukasz, Alias("firma.test", "{givenName|nodiacritics|lower}.{sn|nodiacritics|lower}"));

        Assert.Contains("smtp:lukasz.wisniewski@firma.test", Change(plan, Attr.ProxyAddresses)!.NewValues);
    }

    [Fact]
    public async Task AddAlias_CleansTheRenderedLocalPart()
    {
        var plan = await _bed.PlanOneAsync(Company.ZanetaSzymanska, Alias("firma.test", " {givenName}  ({sn}). "));

        Assert.Contains("smtp:ZanetaSzymanska@firma.test", Change(plan, Attr.ProxyAddresses)!.NewValues);
    }

    [Fact]
    public async Task AddAlias_OfAnAddressTheObjectHasIsNoChange()
    {
        SetJanAddresses();

        var plan = await _bed.PlanOneAsync(Jan, Alias("CONTOSO.TEST", "JK"));

        Assert.True(plan.IsNoOp);
        Assert.Contains(plan.Issues, i => i.Code == IssueCodes.NoChange);
    }

    [Fact]
    public async Task AddAlias_WithoutMailAndPrimaryIsSkipped()
    {
        var contact = _bed.Builder.AddContact("Ewa", "Zielińska", Company.SalesOu);

        var plan = await _bed.PlanOneAsync(contact, Alias("firma.test", "{sn|nodiacritics|lower}"));

        Assert.True(plan.IsNoOp);
        Assert.False(plan.HasErrors);
        Assert.Equal(IssueSeverity.Warning, Issue(plan, MailIssueCodes.NoPrimary).Severity);
    }

    [Fact]
    public async Task AddAlias_ExecutesUndoesAndASecondRunDoesNothing()
    {
        SetJanAddresses();
        var before = _bed.Proxy(Jan);

        var result = await _bed.RunAsync([Jan, Lukasz], Alias("firma.test"));

        Assert.Equal([.. before, "smtp:jan.kowalski@firma.test"], _bed.Proxy(Jan));
        Assert.Equal(["SMTP:" + LukaszMail, "smtp:lukasz.wisniewski@firma.test"], _bed.Proxy(Lukasz));
        Assert.Equal(JanMail, _bed.Mail(Jan));
        var again = await _bed.PlanAsync([Jan, Lukasz], Alias("firma.test"));
        Assert.Equal(2, again.NoOpCount);

        await _bed.UndoAsync(result);

        Assert.Equal(before, _bed.Proxy(Jan));
        Assert.Empty(_bed.Proxy(Lukasz));
    }

    [Fact]
    public async Task AddAlias_WorksForGroupsAndContactsAndSkipsComputers()
    {
        var contact = _bed.Builder.AddContact("Ewa", "Zielińska", Company.SalesOu,
            new Dictionary<string, object?> { [Attr.Mail] = "ewa.zielinska@partner.test" });
        _bed.Session.SetValues(Company.Computer1, Attr.Mail, "pc@contoso.test");

        var plan = await _bed.PlanAsync([contact, Company.Computer1], Alias("firma.test"));

        Assert.Equal(
            ["SMTP:ewa.zielinska@partner.test", "smtp:ewa.zielinska@firma.test"],
            Change(plan.Objects[0], Attr.ProxyAddresses)!.NewValues);
        var computer = plan.Objects[1];
        Assert.True(computer.IsNoOp);
        Assert.Equal(IssueSeverity.Warning, Issue(computer, IssueCodes.NotApplicable).Severity);
    }

    [Fact]
    public async Task AddAlias_OfAGroupUsesItsMail()
    {
        var group = Company.GroupIt;
        _bed.Session.SetValues(group, Attr.Mail, "it@contoso.test");

        var plan = await _bed.PlanOneAsync(group, Alias("firma.test"));

        Assert.Equal(["SMTP:it@contoso.test", "smtp:it@firma.test"], Change(plan, Attr.ProxyAddresses)!.NewValues);
    }

    // ------------------------------------------------------------------ the primary address

    [Fact]
    public async Task SetPrimary_PromotesAnAliasAndFollowsWithMail()
    {
        SetJanAddresses();

        var result = await _bed.RunAsync([Jan], Primary("contoso.test", "jk"));

        Assert.Equal(
            ["X500:/o=Contoso/cn=Jan", "smtp:" + JanMail, "SMTP:jk@contoso.test", "SIP:jan.kowalski@contoso.test"],
            _bed.Proxy(Jan));
        Assert.Equal("jk@contoso.test", _bed.Mail(Jan));
        Assert.True((await _bed.PlanOneAsync(Jan, Primary("contoso.test", "jk"))).IsNoOp);

        await _bed.UndoAsync(result);

        Assert.Equal(["X500:/o=Contoso/cn=Jan", "SMTP:" + JanMail, "smtp:jk@contoso.test", "SIP:jan.kowalski@contoso.test"], _bed.Proxy(Jan));
        Assert.Equal(JanMail, _bed.Mail(Jan));
    }

    [Fact]
    public async Task SetPrimary_KeepsTheLocalPartInTheNewDomain()
    {
        SetJanAddresses();

        var plan = await _bed.PlanOneAsync(Jan, Primary("nowa.test"));

        Assert.Equal(
            ["X500:/o=Contoso/cn=Jan", "smtp:" + JanMail, "smtp:jk@contoso.test", "SIP:jan.kowalski@contoso.test", "SMTP:jan.kowalski@nowa.test"],
            Change(plan, Attr.ProxyAddresses)!.NewValues);
        Assert.Equal(["jan.kowalski@nowa.test"], Change(plan, Attr.Mail)!.NewValues);
    }

    [Fact]
    public async Task SetPrimary_WithoutKeepingDropsTheOldPrimary()
    {
        SetJanAddresses();

        var plan = await _bed.PlanOneAsync(Jan, Primary("nowa.test", keepOld: false));

        Assert.Equal(
            ["X500:/o=Contoso/cn=Jan", "smtp:jk@contoso.test", "SIP:jan.kowalski@contoso.test", "SMTP:jan.kowalski@nowa.test"],
            Change(plan, Attr.ProxyAddresses)!.NewValues);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SetPrimary_WithoutAPrimaryTreatsTheMailAsTheOldAddress(bool keepOld)
    {
        var plan = await _bed.PlanOneAsync(Lukasz, Primary("nowa.test", keepOld: keepOld));

        string[] expected = keepOld
            ? ["smtp:" + LukaszMail, "SMTP:lukasz.wisniewski@nowa.test"]
            : ["SMTP:lukasz.wisniewski@nowa.test"];
        Assert.Equal(expected, Change(plan, Attr.ProxyAddresses)!.NewValues);
        Assert.Equal(["lukasz.wisniewski@nowa.test"], Change(plan, Attr.Mail)!.NewValues);
    }

    [Fact]
    public async Task SetPrimary_DoesNotRewriteASpellingForCaseAlone()
    {
        _bed.SetProxy(Jan, "SMTP:Jan.Kowalski@contoso.test");
        _bed.Session.SetValues(Jan, Attr.Mail, JanMail);

        var same = await _bed.PlanOneAsync(Jan, Primary("CONTOSO.TEST", "JAN.KOWALSKI"));
        _bed.SetProxy(Jan, "SMTP:x@contoso.test", "smtp:Jan.Kowalski@contoso.test");
        var promoted = await _bed.PlanOneAsync(Jan, Primary("CONTOSO.TEST", "JAN.KOWALSKI"));

        Assert.True(same.IsNoOp);
        Assert.Equal(["smtp:x@contoso.test", "SMTP:Jan.Kowalski@contoso.test"], Change(promoted, Attr.ProxyAddresses)!.NewValues);
        Assert.Null(Change(promoted, Attr.Mail));
    }

    [Fact]
    public async Task SetPrimary_RepairsSeveralPrimaries()
    {
        _bed.SetProxy(Jan, "SMTP:a@contoso.test", "SMTP:b@contoso.test");

        var plan = await _bed.PlanOneAsync(Jan, Primary("contoso.test", "b"));

        Assert.Equal(["smtp:a@contoso.test", "SMTP:b@contoso.test"], Change(plan, Attr.ProxyAddresses)!.NewValues);
        Assert.False(plan.HasErrors);
    }

    [Fact]
    public async Task SetPrimary_WithoutAnythingToTakeTheLocalPartFromIsSkipped()
    {
        var contact = _bed.Builder.AddContact("Ewa", "Zielińska", Company.SalesOu);

        var plan = await _bed.PlanOneAsync(contact, Primary("firma.test"));

        Assert.True(plan.IsNoOp);
        Assert.Equal(IssueSeverity.Warning, Issue(plan, MailIssueCodes.NoPrimary).Severity);
    }

    [Fact]
    public async Task SetPrimary_WithATemplateNeedsNoOldAddress()
    {
        var contact = _bed.Builder.AddContact("Ewa", "Zielińska", Company.SalesOu);

        var plan = await _bed.PlanOneAsync(contact, Primary("firma.test", "{sn|nodiacritics|lower}"));

        Assert.Equal(["SMTP:zielinska@firma.test"], Change(plan, Attr.ProxyAddresses)!.NewValues);
        Assert.Equal(["zielinska@firma.test"], Change(plan, Attr.Mail)!.NewValues);
    }

    [Fact]
    public async Task Operations_SeeTheValuesOfEarlierOnes()
    {
        var plan = await _bed.PlanOneAsync(Lukasz,
            new SetAttributeOperation(Attr.GivenName, "Adam"),
            Primary("firma.test", "{givenName|lower}"),
            Alias("contoso.test", "biuro"));

        Assert.Equal(
            ["smtp:" + LukaszMail, "SMTP:adam@firma.test", "smtp:biuro@contoso.test"],
            Change(plan, Attr.ProxyAddresses)!.NewValues);
        Assert.Equal(["adam@firma.test"], Change(plan, Attr.Mail)!.NewValues);
    }

    [Fact]
    public async Task Operations_OnOneObjectMakeOneReplaceEvenAfterAddedValues()
    {
        SetJanAddresses();

        var plan = await _bed.PlanOneAsync(Jan,
            new AddValuesOperation(Attr.ProxyAddresses, ["smtp:dodany@firma.test"]),
            Alias("firma.test", "drugi"));

        var step = Assert.Single(plan.Changes);
        var change = Assert.Single(step.Attributes);
        Assert.Equal(AttributeChangeKind.Replace, change.Kind);
        Assert.Contains("smtp:dodany@firma.test", change.NewValues);
        Assert.Contains("smtp:drugi@firma.test", change.NewValues);
    }

    // ------------------------------------------------------------------ remove a domain

    [Fact]
    public async Task RemoveDomain_DropsTheAliasesAndWarnsAboutWhatStays()
    {
        _bed.SetProxy(Jan, "SMTP:" + JanMail, "smtp:jk@old.test", "smtp:jan@old.test", "x500:jan@old.test");
        _bed.SetProxy(Lukasz, "SMTP:lukasz@old.test", "smtp:lw@old.test");
        _bed.Session.SetValues(Lukasz, Attr.Mail, "lukasz@old.test");

        var plan = await _bed.PlanAsync([Jan, Lukasz], new RemoveMailDomainOperation("@Old.Test"));

        Assert.Equal(["SMTP:" + JanMail, "x500:jan@old.test"], Change(plan.Objects[0], Attr.ProxyAddresses)!.NewValues);
        Assert.Empty(MailCodes(plan.Objects[0]));
        var lukasz = plan.Objects[1];
        Assert.Equal(["SMTP:lukasz@old.test"], Change(lukasz, Attr.ProxyAddresses)!.NewValues);
        Assert.Null(Change(lukasz, Attr.Mail));
        Assert.Equal(
            [MailIssueCodes.MailInRemovedDomain, MailIssueCodes.PrimaryInRemovedDomain],
            MailCodes(lukasz));
        Assert.Equal(["Old.Test"], Issue(lukasz, MailIssueCodes.PrimaryInRemovedDomain).Arguments);
        Assert.False(lukasz.HasErrors);
    }

    [Fact]
    public async Task RemoveDomain_ExecutesUndoesAndASecondRunDoesNothing()
    {
        _bed.SetProxy(Jan, "SMTP:" + JanMail, "smtp:jk@old.test");

        var result = await _bed.RunAsync([Jan, Lukasz], new RemoveMailDomainOperation("old.test"));

        Assert.Equal(["SMTP:" + JanMail], _bed.Proxy(Jan));
        Assert.Equal(1, result.SucceededCount);
        Assert.Equal(2, (await _bed.PlanAsync([Jan, Lukasz], new RemoveMailDomainOperation("old.test"))).NoOpCount);

        await _bed.UndoAsync(result);

        Assert.Equal(["SMTP:" + JanMail, "smtp:jk@old.test"], _bed.Proxy(Jan));
    }

    [Fact]
    public async Task RemoveDomain_CanRemoveEveryValue()
    {
        _bed.SetProxy(Lukasz, "smtp:lw@old.test");

        var result = await _bed.RunAsync([Lukasz], new RemoveMailDomainOperation("old.test"));

        Assert.Empty(_bed.Proxy(Lukasz));
        await _bed.UndoAsync(result);
        Assert.Equal(["smtp:lw@old.test"], _bed.Proxy(Lukasz));
    }

    // ------------------------------------------------------------------ mail follows the primary

    [Fact]
    public async Task Align_SetsMailToThePrimary()
    {
        _bed.SetProxy(Jan, "SMTP:jan@firma.test", "smtp:" + JanMail);
        _bed.SetProxy(Lukasz, "SMTP:" + LukaszMail.ToUpperInvariant());

        var result = await _bed.RunAsync([Jan, Lukasz], new AlignMailOperation());

        Assert.Equal("jan@firma.test", _bed.Mail(Jan));
        Assert.Equal(LukaszMail, _bed.Mail(Lukasz));
        Assert.Equal(1, result.SucceededCount);
        Assert.True((await _bed.PlanOneAsync(Jan, new AlignMailOperation())).IsNoOp);

        await _bed.UndoAsync(result);

        Assert.Equal(JanMail, _bed.Mail(Jan));
    }

    [Fact]
    public async Task Align_WithoutOrWithSeveralPrimariesDoesNothing()
    {
        _bed.SetProxy(Lukasz, "SMTP:a@contoso.test", "SMTP:b@contoso.test");

        var plan = await _bed.PlanAsync([Jan, Lukasz], new AlignMailOperation());

        Assert.Equal(IssueSeverity.Warning, Issue(plan.Objects[0], MailIssueCodes.NoPrimary).Severity);
        Assert.False(plan.Objects[0].HasErrors);
        Assert.Equal(IssueSeverity.Error, Issue(plan.Objects[1], MailIssueCodes.PrimaryCount).Severity);
        Assert.True(plan.Objects[1].HasErrors);
    }

    // ------------------------------------------------------------------ errors of the operation

    [Fact]
    public async Task Template_ErrorsAreErrorsOfTheObjects()
    {
        var broken = await _bed.PlanOneAsync(Jan, Alias("firma.test", "{givenName|nosuchfunction}"));
        var empty = await _bed.PlanOneAsync(Jan, Alias("firma.test", "{info}"));
        var at = await _bed.PlanOneAsync(Jan, Alias("firma.test", "{mail}"));
        var tooLong = await _bed.PlanOneAsync(Jan, Alias("firma.test", new string('a', 65)));

        Assert.Equal(IssueSeverity.Error, Issue(broken, IssueCodes.TemplateError).Severity);
        Assert.Equal(["@firma.test"], Issue(empty, MailIssueCodes.AddressInvalid).Arguments);
        Assert.Equal([JanMail + "@firma.test"], Issue(at, MailIssueCodes.AddressInvalid).Arguments);
        Assert.Equal(IssueSeverity.Error, Issue(tooLong, MailIssueCodes.AddressInvalid).Severity);
        Assert.All([broken, empty, at, tooLong], p => Assert.True(p.HasErrors));
    }

    [Theory]
    [InlineData("")]
    [InlineData("firma test")]
    [InlineData("a@b")]
    public async Task InvalidDomain_IsAnErrorOfEveryObject(string domain)
    {
        var plan = await _bed.PlanAsync([Jan, Lukasz], Alias(domain));
        var removed = await _bed.PlanOneAsync(Jan, new RemoveMailDomainOperation(domain));

        Assert.All(plan.Objects, o => Assert.Equal(IssueSeverity.Error, Issue(o, MailIssueCodes.AddressInvalid).Severity));
        Assert.Equal(0, plan.ExecutableCount);
        Assert.True(removed.HasErrors);
    }

    [Fact]
    public async Task Planning_ReadsTheMailAttributesAndTheTemplatesOnes()
    {
        await _bed.PlanOneAsync(Jan, Alias("firma.test", "{givenName|lower}"));

        var read = Assert.Single(_bed.Session.Operations, o => o.Kind == FakeOperationKind.Get && o.DistinguishedName == Jan);
        Assert.Contains(Attr.ProxyAddresses, read.Attributes);
        Assert.Contains(Attr.Mail, read.Attributes);
        Assert.Contains(Attr.ObjectGuid, read.Attributes);
        Assert.Contains(Attr.GivenName, read.Attributes);
        Assert.Contains(MailAddressRules.PoliciesExcludedAttribute, read.Attributes);
    }

    [Fact]
    public async Task ChangedListBetweenPreviewAndExecution_IsAConflict()
    {
        SetJanAddresses();
        var plan = await _bed.PlanAsync([Jan], Alias("firma.test"));
        _bed.SetProxy(Jan, "SMTP:" + JanMail);

        var result = await _bed.ExecuteAsync(plan);

        Assert.Equal(1, result.FailedCount);
        Assert.False(Assert.Single(result.Objects).Changes[0].Succeeded);
        Assert.Equal(["SMTP:" + JanMail], _bed.Proxy(Jan));
    }

    [Fact]
    public async Task MailOperations_NeverWriteExchangeAttributes()
    {
        SetJanAddresses();
        _bed.Session.SetValues(Jan, MailAddressRules.RecipientDisplayTypeAttribute, "1073741824");

        var plan = await _bed.PlanOneAsync(Jan, Primary("nowa.test"));

        Assert.All(
            plan.Changes.SelectMany(c => c.Attributes),
            a => Assert.Contains(a.Attribute, new[] { Attr.ProxyAddresses, Attr.Mail }));
    }
}
