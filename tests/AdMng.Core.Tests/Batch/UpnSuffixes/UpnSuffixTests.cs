using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Batch.UpnSuffixes;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Testing;

namespace AdMng.Core.Tests.Batch.UpnSuffixes;

public sealed class UpnSuffixTests
{
    private const string New = "firma.pl";

    private readonly WizardForest _forest = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeDirectoryBuilder Builder => _forest.Bed.Builder;

    private FakeDirectorySession Session => _forest.Bed.Session;

    private string ItOu => _forest.Bed.Company.ItOu;

    private string Jan => _forest.Bed.Company.JanKowalski;

    private string Lukasz => _forest.Bed.Company.LukaszWisniewski;

    private string Upn(string dn) => Assert.Single(Session.GetValues(dn, Attr.UserPrincipalName));

    private string User(string name, string? upn, params (string Attribute, object? Value)[] extra)
    {
        var attributes = new Dictionary<string, object?> { [Attr.UserPrincipalName] = upn };
        foreach (var (attribute, value) in extra)
        {
            attributes[attribute] = value;
        }

        return Builder.AddUser(name, "Testowy", ItOu, attributes);
    }

    private async Task<List<UpnAccount>> ReadAsync(ExtractionSource source)
    {
        var accounts = new List<UpnAccount>();
        await foreach (var account in UpnAccountReader.ReadAsync(Session, source, Ct))
        {
            accounts.Add(account);
        }

        return accounts;
    }

    private Task<ChangePlan> PlanAsync(IReadOnlyList<string> targets, PlanningOptions? options = null, params string[] from) =>
        _forest.Bed.Planner.PlanAsync(Session, new BatchRequest(targets, [new ChangeUpnSuffixOperation(New, from)]) { Title = "UPN" },
            options ?? (_forest.WithCatalog with { CheckUpnForest = true }), null, Ct);

    private static IEnumerable<ValidationIssue> Issues(ObjectPlan plan) => plan.Issues.Concat(plan.Changes.SelectMany(c => c.Issues));

    private static ObjectPlan Plan(ChangePlan plan, string dn) => plan.Objects.Single(o => o.DistinguishedName == dn);

    // ------------------------------------------------------------------ rules

    [Theory]
    [InlineData("jan@contoso.test", null, "jan@firma.pl", UpnAccountState.WillChange)]
    [InlineData("jan@sub@contoso.test", null, "jan@sub@firma.pl", UpnAccountState.WillChange)]
    [InlineData(null, null, null, UpnAccountState.NoUpn)]
    [InlineData("jan", null, null, UpnAccountState.NoUpn)]
    [InlineData("@contoso.test", null, null, UpnAccountState.NoUpn)]
    [InlineData("jan@", null, null, UpnAccountState.NoUpn)]
    [InlineData("jan@FIRMA.pl", null, null, UpnAccountState.SameSuffix)]
    [InlineData("jan@inna.pl", null, null, UpnAccountState.OtherSuffix)]
    [InlineData("HTTP/srv01@contoso.test", null, null, UpnAccountState.ServicePrincipal)]
    [InlineData("krbtgt@contoso.test", "krbtgt", null, UpnAccountState.Krbtgt)]
    [InlineData("k@contoso.test", "krbtgt_12345", null, UpnAccountState.Krbtgt)]
    public void TheRule_ChangesTheSuffixAfterTheLastAt(string? upn, string? sam, string? expected, UpnAccountState state)
    {
        var change = UpnSuffixRules.Change(upn, sam, New, ["contoso.test"]);

        Assert.Equal((expected, state), (change.NewUpn, change.State));
        Assert.Equal(state == UpnAccountState.WillChange, change.CanChange);
        Assert.Equal(state == UpnAccountState.WillChange, change.SelectedByDefault);
    }

    [Fact]
    public void WithoutAFilter_EverySuffixCounts()
    {
        Assert.Equal("jan@firma.pl", UpnSuffixRules.Change("jan@inna.pl", "jan", New, []).NewUpn);
    }

    [Theory]
    [InlineData("firma.pl", true)]
    [InlineData("contoso", true)]
    [InlineData("a_b.test", true)]
    [InlineData("", false)]
    [InlineData(".firma.pl", false)]
    [InlineData("firma..pl", false)]
    [InlineData("firma pl", false)]
    [InlineData("a@b", false)]
    public void ASuffixIsADnsLikeName(string suffix, bool valid)
    {
        Assert.Equal(valid, UpnSuffixRules.IsValidSuffix(suffix));
        Assert.Equal("firma.pl", UpnSuffixRules.Normalize(" @firma.pl "));
    }

    [Fact]
    public void ProtectedAccounts_AreNotCheckedAtTheStart()
    {
        var administrator = new UpnAccount
        {
            DistinguishedName = "CN=Administrator,CN=Users,DC=contoso,DC=test",
            UserPrincipalName = "administrator@contoso.test",
            Sid = "S-1-5-21-1-2-3-500",
        };
        var admin = administrator with { Sid = "S-1-5-21-1-2-3-1234", IsAdminProtected = true };

        foreach (var account in new[] { administrator, admin })
        {
            var change = UpnSuffixRules.Evaluate(account, New, []);

            Assert.Equal(UpnAccountState.Protected, change.State);
            Assert.True(change.CanChange);
            Assert.False(change.SelectedByDefault);
        }
    }

    [Fact]
    public void TheSameNewUpnTwice_IsAConflict()
    {
        static UpnAccount Account(string upn) => new() { DistinguishedName = $"CN={upn}", UserPrincipalName = upn };
        var accounts = new[]
        {
            Account("jan@contoso.test"), Account("JAN@stara.pl"), Account("ewa@contoso.test"),
            Account("piotr@contoso.test"), Account("piotr@firma.pl"),
        };

        var changes = UpnSuffixRules.EvaluateList(accounts, New, []);

        Assert.Equal(
            [UpnAccountState.Duplicate, UpnAccountState.Duplicate, UpnAccountState.WillChange, UpnAccountState.Duplicate, UpnAccountState.SameSuffix],
            changes.Select(c => c.State));
        Assert.False(changes[0].SelectedByDefault);
        Assert.True(changes[0].CanChange);
    }

    // ------------------------------------------------------------------ reading

    [Fact]
    public async Task TheAccountsOfAContainer_UsersWithDisabledOnes_NoComputers()
    {
        var disabled = User("Wyłączony", "off@contoso.test", (Attr.UserAccountControl, (int)(UserAccountControl.NormalAccount | UserAccountControl.AccountDisable)));
        var flagged = User("Karta", "karta@contoso.test",
            (Attr.UserAccountControl, (int)(UserAccountControl.NormalAccount | UserAccountControl.SmartcardRequired)),
            (Attr.ServicePrincipalName, "HTTP/karta"), (Attr.AdminCount, 1));
        Builder.AddComputer("WAW-PC900", ItOu);

        var accounts = await ReadAsync(new ExtractionSource.Query(ItOu, SearchScope.OneLevel));

        Assert.Equal(4, accounts.Count);
        Assert.True(accounts.Single(a => a.DistinguishedName == disabled).IsDisabled);
        var card = accounts.Single(a => a.DistinguishedName == flagged);
        Assert.True(card is { RequiresSmartCard: true, HasServicePrincipalName: true, IsAdminProtected: true });
        Assert.All(accounts, a => Assert.False(a.IsBuiltInAdministrator));
    }

    [Fact]
    public async Task TheAccountsOfASelectionAndOfAGroup()
    {
        var selected = await ReadAsync(new ExtractionSource.Objects([Lukasz, Jan, _forest.Bed.Company.Computer1]));
        var members = await ReadAsync(new ExtractionSource.GroupMembers(_forest.Bed.Company.GroupIt));

        Assert.Equal([Lukasz, Jan], selected.Select(a => a.DistinguishedName));
        Assert.Equal(new[] { Jan, Lukasz }.Order(), members.Select(a => a.DistinguishedName).Order());
    }

    [Fact]
    public async Task AStoppedRead_Throws()
    {
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in UpnAccountReader.ReadAsync(Session, new ExtractionSource.Query(ItOu, SearchScope.Subtree), stop.Token))
            {
            }
        });
    }

    [Fact]
    public async Task TheSuffixes_AreTheDomainsAndTheUpnSuffixes()
    {
        Session.SetValues($"CN=Partitions,{_forest.Bed.ConfigurationDn}", "uPNSuffixes", "zakupy.pl", "Firma.pl", "contoso.test");

        var suffixes = await UpnSuffixList.ReadAsync(Session, Ct);

        Assert.Equal(["contoso.test", "child.contoso.test", "Firma.pl", "zakupy.pl"], suffixes);
    }

    // ------------------------------------------------------------------ planning

    [Fact]
    public async Task TheChange_IsPlannedFromFreshValues_Executed_AndUndone()
    {
        var plan = await PlanAsync([Jan, Lukasz]);

        Assert.Equal(0, plan.ErrorCount);
        var result = await _forest.Bed.ExecuteAsync(plan);
        Assert.Equal(2, result.SucceededCount);
        Assert.Equal("jan.kowalski@firma.pl", Upn(Jan));
        Assert.Equal("lukasz.wisniewski@firma.pl", Upn(Lukasz));

        await _forest.Bed.UndoAsync(result);

        Assert.Equal("jan.kowalski@contoso.test", Upn(Jan));
        Assert.Equal("lukasz.wisniewski@contoso.test", Upn(Lukasz));
    }

    [Fact]
    public async Task AccountsThatAreNotChanged_SayWhy()
    {
        var none = User("Bez", null);
        var other = User("Inny", "inny@stara.pl");
        var same = User("Taki", "taki@firma.pl");
        var service = User("Usługa", "HTTP/web01@contoso.test");
        var computer = _forest.Bed.Company.Computer1;

        var plan = await PlanAsync([none, other, same, service, Builder.KrbtgtDn, computer], from: "contoso.test");

        Assert.Equal(0, plan.ExecutableCount);
        Assert.Contains(Issues(Plan(plan, none)), i => i.Code == WizardIssueCodes.UpnNone);
        Assert.Contains(Issues(Plan(plan, other)), i => i.Code == WizardIssueCodes.UpnOtherSuffix);
        Assert.Contains(Issues(Plan(plan, same)), i => i.Code == IssueCodes.NoChange);
        Assert.Contains(Issues(Plan(plan, service)), i => i.Code == WizardIssueCodes.UpnServiceAccount);
        Assert.Contains(Issues(Plan(plan, Builder.KrbtgtDn)), i => i.Code == WizardIssueCodes.UpnServiceAccount);
        Assert.Contains(Issues(Plan(plan, computer)), i => i.Code == IssueCodes.NotApplicable);
        Assert.Equal(0, plan.ErrorCount);
    }

    [Fact]
    public async Task SmartCardAndServicePrincipalNames_AreWarnings()
    {
        var card = User("Karta", "karta@contoso.test",
            (Attr.UserAccountControl, (int)(UserAccountControl.NormalAccount | UserAccountControl.SmartcardRequired)),
            (Attr.ServicePrincipalName, "HTTP/karta"), (Attr.AdminCount, 1));

        var objectPlan = Assert.Single((await PlanAsync([card])).Objects);

        Assert.Equal(1, (await PlanAsync([card])).ExecutableCount);
        foreach (var code in new[] { WizardIssueCodes.UpnSmartCard, WizardIssueCodes.UpnServicePrincipalNames, IssueCodes.AdminSdHolder })
        {
            Assert.Equal(IssueSeverity.Warning, Assert.Single(Issues(objectPlan), i => i.Code == code).Severity);
        }
    }

    [Fact]
    public async Task AUpnTakenInTheDomain_AndTwiceInThePlan_AreErrors()
    {
        var first = User("Pierwszy", "ewa@contoso.test");
        var second = User("Drugi", "ewa@stara.pl");
        User("Zajęty", "jan.kowalski@firma.pl");

        var plan = await PlanAsync([Jan, first, second]);

        Assert.Contains(Issues(Plan(plan, Jan)), i => i.Code == IssueCodes.Duplicate);
        Assert.Contains(Issues(Plan(plan, first)), i => i.Code == IssueCodes.DuplicateInBatch);
        Assert.Contains(Issues(Plan(plan, second)), i => i.Code == IssueCodes.DuplicateInBatch);
    }

    [Fact]
    public async Task AUpnTakenInAnotherDomain_IsFoundThroughTheGlobalCatalog()
    {
        _forest.AddForeignUser("jan.kowalski@firma.pl");

        var plan = await PlanAsync([Jan, Lukasz]);

        var error = Assert.Single(Issues(Plan(plan, Jan)), i => i.Code == IssueCodes.Duplicate);
        Assert.Equal(Attr.UserPrincipalName, error.Attribute);
        Assert.False(Plan(plan, Lukasz).HasErrors);
    }

    [Fact]
    public async Task WithoutTheForestCheck_NothingChanges_AndWithoutACatalogItSaysSo()
    {
        _forest.AddForeignUser("jan.kowalski@firma.pl");

        var off = await PlanAsync([Jan], new PlanningOptions { ForestReader = _forest.Catalog });
        var noCatalog = await PlanAsync([Jan], new PlanningOptions { CheckUpnForest = true });

        Assert.False(Assert.Single(off.Objects).HasErrors);
        Assert.DoesNotContain(Issues(off.Objects[0]), i => i.Code == WizardIssueCodes.UpnCheckedInDomainOnly);
        Assert.False(Assert.Single(noCatalog.Objects).HasErrors);
        Assert.Contains(Issues(noCatalog.Objects[0]), i => i.Code == WizardIssueCodes.UpnCheckedInDomainOnly);
    }

    [Fact]
    public async Task AnInvalidSuffix_IsAnError()
    {
        var plan = await _forest.Bed.Planner.PlanAsync(Session,
            new BatchRequest([Jan], [new ChangeUpnSuffixOperation("not a domain", [])]) { Title = "UPN" }, null, null, Ct);

        Assert.Contains(Issues(Assert.Single(plan.Objects)), i => i.Code == IssueCodes.InvalidValue);
    }

    [Fact]
    public void ToStrings_ShowNoValues()
    {
        var account = new UpnAccount { DistinguishedName = "CN=Jan", UserPrincipalName = "jan@contoso.test", DisplayName = "Jan" };
        var change = UpnSuffixRules.Evaluate(account, New, []);

        Assert.All(new[] { account.ToString(), change.ToString() }, t => Assert.DoesNotMatch("(?i)jan|contoso|firma", t));
    }
}
