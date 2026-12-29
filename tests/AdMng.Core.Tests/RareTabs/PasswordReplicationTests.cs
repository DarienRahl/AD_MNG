using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Csv;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Core.RareTabs;
using AdMng.Core.Templates;
using AdMng.Testing;

namespace AdMng.Core.Tests.RareTabs;

public class PasswordReplicationTests : RareTabTestBase
{
    private Task<DirectoryObject> PrincipalAsync(string dn) => ReadAsync(dn, PasswordReplicationRules.PrincipalAttributes);

    private static AddValuesOperation Allow(params string[] dns) =>
        new(Attr.RevealOnDemandGroup, [.. dns.Select(TemplateLiteral.Escape)]);

    private static RemoveValuesOperation Deny(params string[] dns) => new(Attr.NeverRevealGroup, dns);

    private static ValidationIssue Warning(ChangePlan plan, string code) =>
        Assert.Single(AllIssues(plan), i => i.Code == code && i.Severity == IssueSeverity.Warning);

    [Fact]
    public async Task OnlyARodcComputer_IsOne()
    {
        var attributes = new[] { Attr.UserAccountControl };

        Assert.True(PasswordReplicationRules.IsReadOnlyDomainController(await ReadAsync(Sample.Rodc, attributes)));
        Assert.False(PasswordReplicationRules.IsReadOnlyDomainController(await ReadAsync(Builder.DomainControllerDn, attributes)));
        Assert.False(PasswordReplicationRules.IsReadOnlyDomainController(await ReadAsync(Sample.CachedComputer, attributes)));
    }

    [Fact]
    public async Task Privileged_Broad_AndDefaultDenyPrincipals_AreRecognised()
    {
        var protectedUser = Builder.AddUser("Adam", "Ćma", Sample.Ou, new Dictionary<string, object?> { [Attr.AdminCount] = 1 });
        var dnsAdmins = Builder.AddGroup("DnsAdmins", Sample.Ou);
        var everyone = Builder.AddGroup("Wszyscy", Sample.Ou, attributes: new Dictionary<string, object?> { [Attr.ObjectSid] = "S-1-1-0" });

        foreach (var dn in new[]
        {
            protectedUser, Builder.AdministratorDn, Builder.KrbtgtDn, Builder.DomainAdminsDn, Builder.DomainControllerDn,
            Sample.Administrators, Sample.BackupOperators, dnsAdmins,
        })
        {
            Assert.True(PasswordReplicationRules.IsPrivileged(await PrincipalAsync(dn)), dn);
        }

        foreach (var dn in new[] { Sample.UnixUser, Sample.CachedComputer, Sample.AllowedGroup, Sample.DeniedGroup, Sample.Rodc, Builder.DomainUsersDn })
        {
            Assert.False(PasswordReplicationRules.IsPrivileged(await PrincipalAsync(dn)), dn);
        }

        foreach (var dn in new[] { Builder.DomainUsersDn, Builder.DomainComputersDn, everyone })
        {
            Assert.True(PasswordReplicationRules.IsBroad(await PrincipalAsync(dn)), dn);
        }

        foreach (var dn in new[] { Sample.UnixUser, Builder.DomainAdminsDn, Sample.AllowedGroup })
        {
            Assert.False(PasswordReplicationRules.IsBroad(await PrincipalAsync(dn)), dn);
        }

        foreach (var dn in new[] { Sample.Administrators, Sample.AccountOperators, Sample.ServerOperators, Sample.BackupOperators, Sample.DeniedGroup })
        {
            Assert.True(PasswordReplicationRules.IsDefaultDeny(await PrincipalAsync(dn)), dn);
        }

        foreach (var dn in new[] { Sample.AllowedGroup, Builder.DomainAdminsDn, Sample.UnixUser })
        {
            Assert.False(PasswordReplicationRules.IsDefaultDeny(await PrincipalAsync(dn)), dn);
        }
    }

    [Theory]
    [InlineData("domainUsers")]
    [InlineData("domainComputers")]
    [InlineData("domainAdmins")]
    [InlineData("administrator")]
    public async Task AllowingAPrivilegedOrBroadPrincipal_IsAWarning(string principal)
    {
        var dn = principal switch
        {
            "domainUsers" => Builder.DomainUsersDn,
            "domainComputers" => Builder.DomainComputersDn,
            "domainAdmins" => Builder.DomainAdminsDn,
            _ => Builder.AdministratorDn,
        };

        var plan = await PlanAsync(Sample.Rodc, Allow(dn));

        var warning = Warning(plan, IssueCodes.RodcCachesPrivileged);
        Assert.Equal(Attr.RevealOnDemandGroup, warning.Attribute);
        Assert.Equal([(await PrincipalAsync(dn)).Name], warning.Arguments);
        Assert.False(plan.Objects[0].HasErrors);
    }

    [Fact]
    public async Task AllowingAnOrdinaryGroup_HasNoWarning_AndIsRolledBack()
    {
        var plan = await PlanAsync(Sample.Rodc, Allow(Sample.UnixUsersGroup, Sample.UnixUser));

        Assert.Empty(AllIssues(plan));
        var result = await ExecuteAsync(plan);
        Assert.Equal(3, Values(Sample.Rodc, Attr.RevealOnDemandGroup).Count);
        await RollbackAsync(result);
        Assert.Equal([Sample.AllowedGroup], Values(Sample.Rodc, Attr.RevealOnDemandGroup));
    }

    [Fact]
    public async Task RemovingADefaultDenyEntry_IsAWarning_AndIsRolledBack()
    {
        var plan = await PlanAsync(Sample.Rodc, Deny(Sample.DeniedGroup));

        var warning = Warning(plan, IssueCodes.RodcDenyRemoved);
        Assert.Equal(Attr.NeverRevealGroup, warning.Attribute);
        Assert.Equal(["Denied RODC Password Replication Group"], warning.Arguments);
        var result = await ExecuteAsync(plan);
        Assert.DoesNotContain(Sample.DeniedGroup, Values(Sample.Rodc, Attr.NeverRevealGroup));
        await RollbackAsync(result);
        Assert.Contains(Sample.DeniedGroup, Values(Sample.Rodc, Attr.NeverRevealGroup));
    }

    [Fact]
    public async Task RemovingAnotherDenyEntry_HasNoWarning()
    {
        Session.SetValues(Sample.Rodc, Attr.NeverRevealGroup, Sample.Administrators, Sample.UnixAdminsGroup);

        var plan = await PlanAsync(Sample.Rodc, Deny(Sample.UnixAdminsGroup));

        Assert.Empty(AllIssues(plan));
    }

    [Fact]
    public async Task BothListsInOneEdit_WarnPerPrincipal_AndOtherValuesStay()
    {
        var plan = await PlanAsync(Sample.Rodc, Allow(Builder.DomainUsersDn), Deny(Sample.Administrators, Sample.ServerOperators));

        Assert.Single(AllIssues(plan), i => i.Code == IssueCodes.RodcCachesPrivileged);
        Assert.Equal(2, AllIssues(plan).Count(i => i.Code == IssueCodes.RodcDenyRemoved));
        await ExecuteAsync(plan);
        Assert.Equal([Sample.AllowedGroup, Builder.DomainUsersDn], Values(Sample.Rodc, Attr.RevealOnDemandGroup));
        Assert.Equal(
            [Sample.AccountOperators, Sample.BackupOperators, Sample.DeniedGroup],
            Values(Sample.Rodc, Attr.NeverRevealGroup));
    }

    [Fact]
    public async Task ReplacingAList_WarnsAboutWhatChanges()
    {
        var plan = await PlanAsync(Sample.Rodc,
            new SetValuesOperation(Attr.RevealOnDemandGroup, [Sample.AllowedGroup, Builder.DomainUsersDn]),
            new SetValuesOperation(Attr.NeverRevealGroup, [Sample.Administrators, Sample.DeniedGroup]));

        Assert.Single(AllIssues(plan), i => i.Code == IssueCodes.RodcCachesPrivileged);
        Assert.Equal(3, AllIssues(plan).Count(i => i.Code == IssueCodes.RodcDenyRemoved));
    }

    [Fact]
    public async Task AddingAndRemovingOnOneList_SendsThoseValuesOnly_AndIsRolledBack()
    {
        var before = Values(Sample.Rodc, Attr.NeverRevealGroup).ToList();
        var plan = await PlanAsync(Sample.Rodc,
            new AddValuesOperation(Attr.NeverRevealGroup, [Sample.UnixAdminsGroup]),
            new RemoveValuesOperation(Attr.NeverRevealGroup, [Sample.BackupOperators]));

        var changes = Assert.Single(Assert.Single(plan.Objects).Changes).Attributes;
        Assert.Equal([AttributeChangeKind.RemoveValues, AttributeChangeKind.AddValues], changes.Select(c => c.Kind));
        Assert.Equal([Sample.BackupOperators], changes[0].NewValues);
        Assert.Equal([Sample.UnixAdminsGroup], changes[1].NewValues);
        Assert.Equal(before, changes[0].OldValues);
        Assert.Equal(changes[0].ResultValues, changes[1].OldValues);
        Assert.Equal([.. before.Where(v => v != Sample.BackupOperators), Sample.UnixAdminsGroup], changes[1].ResultValues);
        var script = new PowerShellExporter().Export(plan, null);
        Assert.DoesNotContain("-Replace", script, StringComparison.Ordinal);
        Assert.Contains("-Add @{'msDS-NeverRevealGroup'=", script, StringComparison.Ordinal);
        Assert.Contains("-Remove @{'msDS-NeverRevealGroup'=", script, StringComparison.Ordinal);

        // A change somebody else makes meanwhile to the same list is kept.
        Session.SetValues(Sample.Rodc, Attr.NeverRevealGroup, [.. before.Append(Sample.UnixUsersGroup).Cast<object>()]);
        Session.ClearOperations();
        var result = await ExecuteAsync(plan);

        var write = Assert.Single(Session.Writes);
        Assert.True(write.ModifyOptions!.Permissive);
        Assert.Equal(
            [(ModificationOperation.Delete, 1), (ModificationOperation.Add, 1)],
            write.Modifications.Select(m => (m.Operation, m.Values.Count)));
        Assert.Equal(
            [.. before.Where(v => v != Sample.BackupOperators), Sample.UnixUsersGroup, Sample.UnixAdminsGroup],
            Values(Sample.Rodc, Attr.NeverRevealGroup));

        // Undone in reverse order, so that the before and after values of the two changes chain again.
        var undo = Assert.Single(Assert.Single(new RollbackPlanner().CreateRollbackPlan(result).Objects).Changes).Attributes;
        Assert.Equal([AttributeChangeKind.RemoveValues, AttributeChangeKind.AddValues], undo.Select(c => c.Kind));
        Assert.Equal(undo[0].ResultValues, undo[1].OldValues);
        await RollbackAsync(result);
        Assert.Equal(
            before.Append(Sample.UnixUsersGroup).Order(StringComparer.Ordinal),
            Values(Sample.Rodc, Attr.NeverRevealGroup).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task RemovingAndAddingBackTheSameEntry_ChangesNothing()
    {
        var plan = await PlanAsync(Sample.Rodc,
            new RemoveValuesOperation(Attr.NeverRevealGroup, [Sample.BackupOperators]),
            new AddValuesOperation(Attr.NeverRevealGroup, [Sample.BackupOperators.ToUpperInvariant()]));

        Assert.True(Assert.Single(plan.Objects).IsNoOp);
    }

    [Fact]
    public async Task AddingAndRemovingWithoutWritePermission_IsReportedOnce()
    {
        Session.SetPermissions(Sample.Rodc, new EffectivePermissions
        {
            IsKnown = true,
            WritableAttributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
        });

        var plan = await PlanAsync(Sample.Rodc,
            new AddValuesOperation(Attr.NeverRevealGroup, [Sample.UnixAdminsGroup]),
            new RemoveValuesOperation(Attr.NeverRevealGroup, [Sample.BackupOperators]));

        Assert.Single(AllIssues(plan), i => i.Code == IssueCodes.NotWritable);
    }

    [Theory]
    [InlineData(DirectoryErrorKind.Referral, false)]
    [InlineData(DirectoryErrorKind.AccessDenied, false)]
    [InlineData(DirectoryErrorKind.NoSuchObject, false)]
    [InlineData(DirectoryErrorKind.Referral, true)]
    public async Task AnEntryThatCannotBeRead_CanStillBeTakenOff_WithoutAWarning(DirectoryErrorKind kind, bool asReplace)
    {
        // A principal of another domain of the forest answers with a referral, which is not chased.
        const string foreign = "CN=GG_Obca,CN=Users,DC=child,DC=contoso,DC=test";
        Session.SetValues(Sample.Rodc, Attr.NeverRevealGroup, Sample.Administrators, foreign);
        Session.FailNext(FakeOperationKind.Get, foreign, kind);

        var plan = await PlanAsync(Sample.Rodc, asReplace
            ? new SetValuesOperation(Attr.NeverRevealGroup, [Sample.Administrators])
            : Deny(foreign));

        Assert.Empty(AllIssues(plan));
        await ExecuteAsync(plan);
        Assert.Equal([Sample.Administrators], Values(Sample.Rodc, Attr.NeverRevealGroup));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EntriesOfAnotherDomain_DoNotStopTheChange(bool asReplace)
    {
        const string first = "CN=GG_Obca,CN=Users,DC=child,DC=contoso,DC=test";
        const string second = "CN=GG_Druga,CN=Users,DC=child,DC=contoso,DC=test";
        Session.SetValues(Sample.Rodc, Attr.NeverRevealGroup, Sample.Administrators, first);
        Session.FailNext(FakeOperationKind.Get, first, DirectoryErrorKind.Referral, times: 5);
        Session.FailNext(FakeOperationKind.Get, second, DirectoryErrorKind.Referral, times: 5);

        var plan = await PlanAsync(Sample.Rodc, asReplace
            ? new SetValuesOperation(Attr.NeverRevealGroup, [first, second])
            : new AddValuesOperation(Attr.NeverRevealGroup, [second]));

        Assert.DoesNotContain(AllIssues(plan), i => i.Severity == IssueSeverity.Error);
    }

    [Fact]
    public async Task CsvImport_WarnsAboutAnAllowedBroadGroup()
    {
        var table = new CsvCodec().Read(new StringReader($"login;dozwolone\nFIL-RODC01$;\"{Sample.AllowedGroup}|{Builder.DomainUsersDn}\"\n"));
        var mapping = new CsvImportMapping
        {
            KeyColumn = "login",
            KeyAttribute = Attr.SamAccountName,
            MultiValueSeparator = "|",
            Columns = new Dictionary<string, string> { ["dozwolone"] = Attr.RevealOnDemandGroup },
        };

        var plan = await new CsvImportPlanner(Time).PlanAsync(Session, table, mapping, null, null, Ct);

        Warning(plan, IssueCodes.RodcCachesPrivileged);
    }

    [Fact]
    public async Task RevealedAccounts_AreReadWithNamesInBatches()
    {
        var accounts = new List<string> { Sample.CachedUser, Sample.CachedComputer };
        for (var i = 0; i < 150; i++)
        {
            accounts.Add(Builder.AddUser("Użytkownik", $"Numer{i:000}", Sample.Ou));
        }

        Session.SetValues(Sample.Rodc, Attr.RevealedList, [.. accounts.Cast<object>()]);
        var before = Session.Operations.Count(o => o.Kind == FakeOperationKind.Search);

        var batches = new List<IReadOnlyList<RevealedAccount>>();
        await foreach (var batch in RevealedAccountsReader.ReadAsync(Session, Sample.Rodc, Ct))
        {
            batches.Add(batch);
        }

        Assert.Equal([100, 52], batches.Select(b => b.Count));
        var all = batches.SelectMany(b => b).ToList();
        Assert.Equal(accounts, all.Select(a => a.DistinguishedName));
        Assert.Equal("Grażyna Kąkol", all[0].Name);
        Assert.Equal(ObjectKind.User, all[0].Kind);
        Assert.Equal("grazyna.kakol", all[0].SamAccountName);
        Assert.Equal(ObjectKind.Computer, all[1].Kind);
        Assert.Equal(2, Session.Operations.Count(o => o.Kind == FakeOperationKind.Search) - before);
        Assert.Contains(Session.Operations, o => o.Kind == FakeOperationKind.GetAllValues && o.Attributes!.Contains(Attr.RevealedList));
    }

    [Fact]
    public async Task RevealedAccounts_NotFoundByTheSearch_KeepTheirName()
    {
        Session.SetValues(Sample.Rodc, Attr.RevealedList, "CN=Gość z innej domeny,CN=Users,DC=inna,DC=test");

        var account = Assert.Single(await ReadAllAsync());

        Assert.Equal("Gość z innej domeny", account.Name);
        Assert.Equal(ObjectKind.Unknown, account.Kind);
        Assert.Null(account.SamAccountName);
        Assert.DoesNotContain("Gość", account.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RevealedAccounts_OfAComputerWithoutAny_AreNone()
    {
        Session.SetValues(Sample.Rodc, Attr.RevealedList, []);

        Assert.Empty(await ReadAllAsync());
    }

    private async Task<List<RevealedAccount>> ReadAllAsync()
    {
        var all = new List<RevealedAccount>();
        await foreach (var batch in RevealedAccountsReader.ReadAsync(Session, Sample.Rodc, Ct))
        {
            all.AddRange(batch);
        }

        return all;
    }
}
