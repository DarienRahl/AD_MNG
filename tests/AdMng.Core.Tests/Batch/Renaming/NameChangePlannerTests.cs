using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Renaming;
using AdMng.Core.MailAddresses;
using AdMng.Testing;

namespace AdMng.Core.Tests.Batch.Renaming;

public sealed class NameChangePlannerTests
{
    private const string HomePath = @"\\fs01\home$\anna.kowalska";

    private readonly WizardForest _forest = new();
    private readonly string _anna;

    public NameChangePlannerTests()
    {
        _anna = Builder.AddUser("Anna", "Kowalska", _forest.Bed.Company.ItOu, new Dictionary<string, object?>
        {
            [Attr.Mail] = "anna.kowalska@contoso.test",
            [Attr.ProxyAddresses] = new[] { "SMTP:anna.kowalska@contoso.test", "smtp:a.kowalska@contoso.test" },
            [Attr.HomeDirectory] = HomePath,
            [Attr.Department] = "Dział IT",
        });
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeDirectoryBuilder Builder => _forest.Bed.Builder;

    private FakeDirectorySession Session => _forest.Bed.Session;

    private NameChangePlanner Planner => new(_forest.Bed.Planner);

    private Task<NameChangeAccount> ReadAsync(string? dn = null) => NameChangeReader.ReadAsync(Session, dn ?? _anna, [], Ct);

    private async Task<NameChangeChoice> ChoiceAsync(string surname)
    {
        var account = await ReadAsync();
        return NameChangeChoice.From(NameChangeProposer.Propose(account, new NameChangeInput(surname)));
    }

    private async Task<ChangePlan> PlanAsync(NameChangeChoice choice, PlanningOptions? options = null) =>
        await Planner.PlanAsync(Session, await ReadAsync(), choice, options ?? _forest.WithCatalog, "Zmiana nazwiska", null, Ct);

    private static IEnumerable<ValidationIssue> Issues(ObjectPlan plan) => plan.Issues.Concat(plan.Changes.SelectMany(c => c.Issues));

    private static string[] Errors(ObjectPlan plan) => [.. Issues(plan).Where(i => i.Severity == IssueSeverity.Error).Select(i => i.Code)];

    private string[] Values(string dn, string attribute) => [.. Session.GetValues(dn, attribute)];

    [Fact]
    public async Task TheReader_ReadsTheAccount_AndItsProxyAddressesInRanges()
    {
        Session.SetValues(_anna, Attr.ProxyAddresses,
            [.. Enumerable.Range(1, 6).Select(i => (object)$"smtp:alias{i}@contoso.test"), "SMTP:anna.kowalska@contoso.test"]);
        Session.MaxValueRange = 5;

        var account = await ReadAsync();

        Assert.True(account.CanChange);
        Assert.Equal(("Anna Kowalska", "Anna", "Kowalska"), (account.Name, account.GivenName, account.Surname));
        Assert.Equal(7, account.ProxyAddresses.Count);
        Assert.Equal("anna.kowalska@contoso.test", account.PrimaryAddress);
        Assert.Equal(HomePath, account.HomeDirectory);
        Assert.False(account.MailDiffersFromPrimary);
    }

    [Fact]
    public async Task TheReader_RefusesWhatIsNoPerson()
    {
        var computer = await ReadAsync(_forest.Bed.Company.Computer1);
        var missing = await ReadAsync($"CN=Nikt,{_forest.Bed.Company.ItOu}");

        Assert.False(computer.CanChange);
        Assert.Equal(IssueCodes.NotApplicable, Assert.Single(computer.Issues).Code);
        Assert.False(missing.CanChange);
        Assert.Equal(IssueCodes.NotFound, Assert.Single(missing.Issues).Code);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            Planner.PlanAsync(Session, computer, new NameChangeChoice(), null, "x", null, Ct));
    }

    [Fact]
    public async Task TheReader_ReadsTheAttributesOfTheRules_ButNoSecret()
    {
        var account = await NameChangeReader.ReadAsync(Session, _anna, [Attr.Department, "unicodePwd"], Ct);

        Assert.Equal(["Dział IT"], account.RuleValues[Attr.Department]);
        Assert.DoesNotContain("unicodePwd", account.RuleValues.Keys);
    }

    [Fact]
    public async Task ASurnameChange_WritesTheNames_KeepsTheOldAddress_AndCanBeUndone()
    {
        var plan = await PlanAsync(await ChoiceAsync("Żak"));

        var objectPlan = Assert.Single(plan.Objects);
        Assert.Empty(Errors(objectPlan));
        Assert.Equal(ChangeAction.Rename, objectPlan.Changes[^1].Action);
        var result = await _forest.Bed.ExecuteAsync(plan);
        Assert.Equal(0, result.FailedCount);

        var renamed = $"CN=Anna Żak,{_forest.Bed.Company.ItOu}";
        Assert.Equal(renamed, result.Objects[0].FinalDn);
        Assert.Equal(["Żak"], Values(renamed, Attr.Sn));
        Assert.Equal(["Anna Żak"], Values(renamed, Attr.DisplayName));
        Assert.Equal(["anna.zak@contoso.test"], Values(renamed, Attr.UserPrincipalName));
        Assert.Equal(["anna.zak@contoso.test"], Values(renamed, Attr.Mail));
        Assert.Equal(
            ["SMTP:anna.zak@contoso.test", "smtp:a.kowalska@contoso.test", "smtp:anna.kowalska@contoso.test"],
            Values(renamed, Attr.ProxyAddresses).Order(StringComparer.Ordinal));

        // The logon name was not asked for.
        Assert.Equal(["anna.kowalska"], Values(renamed, Attr.SamAccountName));

        await _forest.Bed.UndoAsync(result);

        Assert.Equal(["Kowalska"], Values(_anna, Attr.Sn));
        Assert.Equal(["Anna Kowalska"], Values(_anna, Attr.DisplayName));
        Assert.Equal(["anna.kowalska@contoso.test"], Values(_anna, Attr.UserPrincipalName));
        Assert.Equal(["anna.kowalska@contoso.test"], Values(_anna, Attr.Mail));
        Assert.Equal(["SMTP:anna.kowalska@contoso.test", "smtp:a.kowalska@contoso.test"], Values(_anna, Attr.ProxyAddresses));
    }

    [Fact]
    public async Task TheOldAddressCanGo_AndTheTypedAddressIsKeptAsTyped()
    {
        var choice = await ChoiceAsync("Żak") with { Mail = "Anna.Żak@contoso.test", KeepOldAddress = false, FullName = null };

        var plan = await PlanAsync(choice);
        await _forest.Bed.ExecuteAsync(plan);

        Assert.Equal(["Anna.Żak@contoso.test"], Values(_anna, Attr.Mail));
        Assert.Equal(["SMTP:Anna.Żak@contoso.test", "smtp:a.kowalska@contoso.test"], Values(_anna, Attr.ProxyAddresses).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task TheLogonNameChangesOnlyWhenChosen_WithItsWarnings()
    {
        var account = await ReadAsync();
        var proposal = NameChangeProposer.Propose(account, new NameChangeInput("Żak"));
        var choice = NameChangeChoice.From(proposal) with { SamAccountName = proposal[NameChangeField.SamAccountName].Proposed };

        var without = await PlanAsync(NameChangeChoice.From(proposal));
        var with = Assert.Single((await PlanAsync(choice)).Objects);

        Assert.DoesNotContain(Issues(Assert.Single(without.Objects)), i => i.Code == WizardIssueCodes.NameChangeSamAccountName);
        var warning = Assert.Single(Issues(with), i => i.Code == WizardIssueCodes.NameChangeSamAccountName);
        Assert.Equal(IssueSeverity.Warning, warning.Severity);
        var path = Assert.Single(Issues(with), i => i.Code == WizardIssueCodes.NameChangePathKeepsOldName);
        Assert.Equal((IssueSeverity.Info, Attr.HomeDirectory), (path.Severity, path.Attribute));
        Assert.Contains(with.Changes.SelectMany(c => c.Attributes), a => a.Attribute == Attr.SamAccountName && a.NewValues[0] == "anna.zak");
    }

    [Fact]
    public async Task ASmartCardAccountWithServicePrincipalNames_IsWarnedWhenTheUpnChanges()
    {
        Session.SetValues(_anna, Attr.UserAccountControl,
            (int)(UserAccountControl.NormalAccount | UserAccountControl.SmartcardRequired));
        Session.SetValues(_anna, Attr.ServicePrincipalName, "HTTP/anna");

        var plan = Assert.Single((await PlanAsync(await ChoiceAsync("Żak"))).Objects);

        Assert.Contains(Issues(plan), i => i.Code == WizardIssueCodes.UpnSmartCard);
        Assert.Contains(Issues(plan), i => i.Code == WizardIssueCodes.UpnServicePrincipalNames);
    }

    // ------------------------------------------------------------------ collisions

    [Fact]
    public async Task ATakenUpn_IsAnError()
    {
        Builder.AddUser("Inna", "Osoba", attributes: new Dictionary<string, object?> { [Attr.UserPrincipalName] = "anna.zak@contoso.test" });

        var plan = Assert.Single((await PlanAsync(await ChoiceAsync("Żak"))).Objects);

        Assert.Single(Issues(plan), i => i.Code == IssueCodes.Duplicate && i.Attribute == Attr.UserPrincipalName);
    }

    [Fact]
    public async Task ATakenAddress_IsAnError()
    {
        Session.SetValues(_forest.Bed.Company.JanKowalski, Attr.ProxyAddresses, "SMTP:anna.zak@contoso.test");

        var plan = Assert.Single((await PlanAsync(await ChoiceAsync("Żak"))).Objects);

        Assert.Single(Issues(plan), i => i.Code == MailIssueCodes.AddressInUse);
    }

    [Fact]
    public async Task ATakenNameInTheContainer_AndATakenLogonName_AreErrors()
    {
        Builder.AddUser("Anna", "Żak", _forest.Bed.Company.ItOu);
        var choice = await ChoiceAsync("Żak") with { SamAccountName = "jan.kowalski" };

        var plan = Assert.Single((await PlanAsync(choice)).Objects);

        Assert.Contains(plan.Changes.Single(c => c.Action == ChangeAction.Rename).Issues, i => i.Code == IssueCodes.Duplicate);
        Assert.Contains(Issues(plan), i => i.Code == IssueCodes.Duplicate && i.Attribute == Attr.SamAccountName);
    }

    [Fact]
    public async Task AUpnOrAddressOfAnotherDomain_IsFoundThroughTheGlobalCatalog()
    {
        _forest.AddForeignUser("anna.zak@contoso.test", "anna.zak@contoso.test");

        var plan = Assert.Single((await PlanAsync(await ChoiceAsync("Żak"))).Objects);

        Assert.Single(Issues(plan), i => i.Code == IssueCodes.Duplicate && i.Attribute == Attr.UserPrincipalName);
        Assert.Single(Issues(plan), i => i.Code == MailIssueCodes.AddressInUse);
    }

    [Fact]
    public async Task WithoutAGlobalCatalog_TheCheckSaysSo()
    {
        _forest.AddForeignUser("anna.zak@contoso.test");

        var plan = Assert.Single((await PlanAsync(await ChoiceAsync("Żak"), new PlanningOptions())).Objects);

        Assert.Empty(Errors(plan));
        Assert.Single(Issues(plan), i => i.Code == WizardIssueCodes.UpnCheckedInDomainOnly);
        Assert.Single(Issues(plan), i => i.Code == MailIssueCodes.CheckedInDomainOnly);
    }

    [Fact]
    public async Task AValueThatIsNotTheirs_IsNotReportedTwice()
    {
        Builder.AddUser("Inna", "Osoba", attributes: new Dictionary<string, object?> { [Attr.UserPrincipalName] = "anna.zak@contoso.test" });

        var plan = Assert.Single((await PlanAsync(await ChoiceAsync("Żak"))).Objects);

        Assert.Single(Issues(plan), i => i.Code == IssueCodes.Duplicate);
    }

    [Fact]
    public async Task ValuesOfTheAccountItself_AreNoCollision()
    {
        // The new address is an alias of the person already, and the new UPN equals nothing else.
        Session.SetValues(_anna, Attr.ProxyAddresses, "SMTP:anna.kowalska@contoso.test", "smtp:anna.zak@contoso.test");

        var plan = Assert.Single((await PlanAsync(await ChoiceAsync("Żak"))).Objects);

        Assert.Empty(Errors(plan));
    }

    [Fact]
    public async Task ChangedValues_AreNoticedBeforePlanning()
    {
        var read = await ReadAsync();
        Assert.True(read.HasSameValues(await ReadAsync()));

        Session.SetValues(_anna, Attr.DisplayName, "Ania Kowalska");

        Assert.False(read.HasSameValues(await ReadAsync()));
    }

    [Fact]
    public async Task AnInvalidTypedAddress_IsAnError()
    {
        var choice = new NameChangeChoice { Mail = "anna zak@contoso.test" };

        var plan = Assert.Single((await PlanAsync(choice)).Objects);

        Assert.Single(Issues(plan), i => i.Code == MailIssueCodes.AddressInvalid);
    }

    [Fact]
    public void TheOperations_PrintNoValues()
    {
        var address = new SetPrimaryMailAddressOperation("anna.zak@contoso.test").ToString();
        var suffix = new ChangeUpnSuffixOperation("firma.pl", ["stara.pl"]).ToString();

        Assert.DoesNotContain("zak", address, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(".pl", suffix, StringComparison.OrdinalIgnoreCase);
    }
}
