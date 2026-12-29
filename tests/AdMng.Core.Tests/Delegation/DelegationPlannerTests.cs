using AdMng.Core.ActiveDirectory;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Delegation;
using AdMng.Core.Directory;
using AdMng.Core.Security;
using AdMng.Testing;

namespace AdMng.Core.Tests.Delegation;

/// <summary>The wizard's plan and the removal plan (docs/dev/p6-delegation.md 5), executed and undone on the fake DC.</summary>
public class DelegationPlannerTests
{
    private static readonly BatchOptions Fast = new() { InitialRetryDelay = TimeSpan.FromMilliseconds(1) };

    private readonly ManualTimeProvider _time = new();
    private readonly FakeDirectoryBuilder _builder;
    private readonly SampleCompany _company;
    private readonly DelegationSample _sample;
    private readonly InMemoryAuditLog _audit = new();

    public DelegationPlannerTests()
    {
        _builder = new FakeDirectoryBuilder(timeProvider: _time);
        _company = _builder.AddSampleCompany();
        _sample = _builder.AddDelegationSample(_company);
        Session.ComputesTokenGroups = true;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeDirectorySession Session => _builder.Session;

    private DelegationPlanner Planner => new(Session, _time);

    private BatchExecutor Executor => new(_audit, _time);

    private string Target => _company.AccountingOu;

    // ---------------------------------------------------------------- the wizard's plan

    [Fact]
    public async Task Grant_PlansTheMissingEntriesOfTheTasks_WithoutAnyFinding()
    {
        var plan = await GrantAsync(Target, [_sample.Helpdesk], DelegationTask.ResetPasswords);

        Assert.False(plan.NeedsTypedConfirmation);
        var target = Assert.Single(plan.Plan.Objects);
        Assert.Equal(Target, target.DistinguishedName);
        Assert.Empty(target.Issues);
        var step = Assert.Single(target.Changes);
        Assert.Equal(ChangeAction.ModifySecurity, step.Action);
        Assert.True(step.Acl!.ExpectsPlanned);
        Assert.True(step.Acl.KeepsOrder);
        Assert.Empty(step.Acl.Removed);
        Assert.Equal(2, step.Acl.Added.Count);
        Assert.All(step.Acl.Added, a => Assert.Equal(@"CONTOSO\GG_Helpdesk", a.TrusteeName));
        Assert.NotEmpty(step.Acl.PlannedFrom);
        Assert.Equal(Session.Info.Server, plan.Plan.Server);
    }

    [Fact]
    public async Task Grant_LeavesOutWhatIsThere_AndWhatAnotherEntryCovers()
    {
        var all = await GrantAsync(Target, [_sample.Helpdesk], DelegationTask.ReadUsers, DelegationTask.ManageUsers);

        // Read all user information is covered by the full control of the descendant users.
        Assert.Equal(2, Assert.Single(Assert.Single(all.Plan.Objects).Changes).Acl!.Added.Count);

        // OU=Firma already lets GG_Helpdesk reset passwords: nothing to change.
        var none = await GrantAsync(_company.CompanyOu, [_sample.Helpdesk], DelegationTask.ResetPasswords);
        Assert.True(Assert.Single(none.Plan.Objects).IsNoOp);
    }

    [Fact]
    public async Task Grant_IsWritten_ToTheExplicitEntriesOnly_AndUndone()
    {
        var before = Entries(Target);
        var plan = await GrantAsync(Target, [_sample.Helpdesk], DelegationTask.ResetPasswords, DelegationTask.LinkPolicies);
        Session.ClearOperations();

        var result = await Executor.ExecuteAsync(Session, plan.Plan, Fast, null, Ct);

        Assert.Equal(1, result.SucceededCount);
        var write = Assert.Single(Session.Writes);
        Assert.Equal(SecurityDescriptorRights.Dacl, write.ModifyOptions!.SecurityDescriptorFlags);
        var after = Entries(Target);
        Assert.Equal(before.Count + 4, after.Count);
        Assert.Equal(before.Where(a => a.IsInherited), after.Where(a => a.IsInherited));
        Assert.Equal(Owner(Target), $"{_builder.DomainSid}-512");
        Assert.All(after.Where(a => a.Sid == _sample.HelpdeskSid), a => Assert.False(a.IsInherited));

        var undo = await Executor.ExecuteAsync(Session, new RollbackPlanner().CreateRollbackPlan(result), Fast, null, Ct);
        Assert.Equal(1, undo.SucceededCount);
        Assert.Equal(before, Entries(Target));
    }

    [Theory]
    [InlineData("contact", IssueCodes.DelegationPrincipalWithoutSid)]
    [InlineData("distribution", IssueCodes.DelegationDistributionGroup)]
    [InlineData("missing", IssueCodes.DelegationPrincipalNotFound)]
    public async Task Grant_RefusesAPrincipalThatCannotHoldRights(string principal, string code)
    {
        var dn = principal switch
        {
            "contact" => _builder.AddContact("Zofia", "Kontaktowa", _company.GroupsOu),
            "distribution" => _company.GroupAll,
            _ => $"CN=Brak,{_company.GroupsOu}",
        };

        var plan = await GrantAsync(Target, [dn], DelegationTask.ReadUsers);

        var target = Assert.Single(plan.Plan.Objects);
        var issue = Assert.Single(target.Issues, i => i.Severity == IssueSeverity.Error);
        Assert.Equal(code, issue.Code);
        Assert.Single(issue.Arguments);
        Assert.True(target.HasErrors);
        Assert.Equal(0, plan.Plan.ExecutableCount);
    }

    [Fact]
    public async Task Grant_RefusesATargetWhosePermissionsMayNotBeChanged_OrThatIsNoOu()
    {
        Session.SetPermissions(Target, new EffectivePermissions { IsKnown = true, SecurityDescriptorRights = SecurityDescriptorRights.Owner });
        var locked = await GrantAsync(Target, [_sample.Helpdesk], DelegationTask.ReadUsers);
        Assert.Contains(Assert.Single(locked.Plan.Objects).Issues, i => i.Code == IssueCodes.SecurityNotWritable && i.Severity == IssueSeverity.Error);

        var container = await GrantAsync(_builder.UsersDn, [_sample.Helpdesk], DelegationTask.ReadUsers);
        Assert.Contains(Assert.Single(container.Plan.Objects).Issues, i => i.Code == IssueCodes.NotApplicable);

        var unreadable = _builder.AddOu("Bez uprawnień", _company.CompanyOu);
        var blind = await GrantAsync(unreadable, [_sample.Helpdesk], DelegationTask.ReadUsers);
        Assert.Contains(
            Assert.Single(Assert.Single(blind.Plan.Objects).Changes).Issues, i => i.Code == IssueCodes.SecurityNotReadable);
    }

    [Fact]
    public async Task Grant_WarnsAboutAnAccount_WithoutConfirmation()
    {
        var plan = await GrantAsync(Target, [_company.JanKowalski], DelegationTask.ReadUsers);

        Assert.Equal([IssueCodes.DelegationAccountPrincipal], Codes(plan));
        Assert.False(plan.NeedsTypedConfirmation);
    }

    [Fact]
    public async Task Grant_ToABroadPrincipal_AsksForTheTypedConfirmation()
    {
        var plan = await GrantAsync(Target, [_builder.DomainUsersDn], DelegationTask.ReadUsers);

        Assert.Equal([IssueCodes.DelegationBroadPrincipal], Codes(plan));
        Assert.True(plan.NeedsTypedConfirmation);
    }

    [Fact]
    public async Task Grant_ToATier0Principal_AsksForTheTypedConfirmation()
    {
        var nested = _builder.AddGroup("GG_Zagnieżdżona", _company.GroupsOu);
        _builder.AddMembers(_builder.DomainAdminsDn, nested);
        var dnsAdmins = _builder.AddGroup("DnsAdmins", _builder.UsersDn, AdMng.Core.ActiveDirectory.GroupScope.DomainLocal);
        var dnsOperator = _builder.AddUser("Hubert", "Żak", _company.SalesOu);
        _builder.AddMembers(dnsAdmins, dnsOperator);

        foreach (var principal in new[] { _builder.DomainAdminsDn, nested, dnsOperator, _builder.AdministratorDn, _builder.DomainControllerDn })
        {
            var plan = await GrantAsync(Target, [principal], DelegationTask.ReadUsers);

            Assert.Contains(IssueCodes.DelegationTier0Principal, Codes(plan));
            Assert.True(plan.NeedsTypedConfirmation);
        }

        // Without tokenGroups the membership is found by search.
        Session.ComputesTokenGroups = false;
        var fallback = await GrantAsync(Target, [dnsOperator], DelegationTask.ReadUsers);
        Assert.Contains(IssueCodes.DelegationTier0Principal, Codes(fallback));
    }

    [Fact]
    public async Task Grant_OnATier0Target_AsksForTheTypedConfirmation()
    {
        var head = await GrantAsync(_builder.DomainDn, [_sample.Helpdesk], DelegationTask.LinkPolicies);
        Assert.Equal([IssueCodes.DelegationTier0Target], Codes(head));
        Assert.True(head.NeedsTypedConfirmation);

        var controllers = await GrantAsync(_builder.DomainControllersDn, [_sample.Helpdesk], DelegationTask.LinkPolicies);
        Assert.Contains(IssueCodes.DelegationTier0Target, Codes(controllers));

        var quiet = await GrantAsync(_company.ItOu, [_sample.Helpdesk], DelegationTask.ReadUsers);
        Assert.DoesNotContain(IssueCodes.DelegationTier0Target, Codes(quiet));

        _builder.Session.SetValues(_company.LukaszWisniewski, Attr.AdminCount, 1);
        var privileged = await GrantAsync(_company.ItOu, [_sample.Helpdesk], DelegationTask.ReadUsers);
        Assert.Contains(IssueCodes.DelegationTier0Target, Codes(privileged));
        Assert.True(privileged.NeedsTypedConfirmation);
    }

    [Fact]
    public async Task Grant_OnAnOuThatHoldsAMemberOfAGroupFoundByName_IsTier0()
    {
        var dnsAdmins = _builder.AddGroup("DnsAdmins", _builder.UsersDn, AdMng.Core.ActiveDirectory.GroupScope.DomainLocal);
        _builder.AddMembers(dnsAdmins, _company.LukaszWisniewski);

        var plan = await GrantAsync(_company.ItOu, [_sample.Helpdesk], DelegationTask.ReadUsers);

        Assert.Contains(IssueCodes.DelegationTier0Target, Codes(plan));
    }

    [Fact]
    public async Task Grant_WhenTheTier0ChecksFail_AsksForTheTypedConfirmation()
    {
        Session.BeforeOperation = operation =>
        {
            if (operation.Search is { SizeLimit: 1 })
            {
                throw new DirectoryException(DirectoryErrorKind.Timeout, "No answer.");
            }
        };

        var plan = await GrantAsync(Target, [_sample.Helpdesk], DelegationTask.ReadUsers);

        Assert.Equal([IssueCodes.DelegationTier0NotChecked], Codes(plan));
        Assert.True(plan.NeedsTypedConfirmation);
    }

    // ---------------------------------------------------------------- the removal plan

    [Fact]
    public async Task Remove_TakesOutTheChosenEntries_AndUndoPutsThemBack()
    {
        var before = Entries(_company.CompanyOu);
        var rows = await RowsAsync(_company.CompanyOu, e => e.TrusteeSid == _sample.HelpdeskSid && e.ObjectDn == _company.CompanyOu);

        var plan = await Planner.PlanRemoveAsync(rows, null, Ct);

        Assert.False(plan.NeedsTypedConfirmation);
        var step = Assert.Single(Assert.Single(plan.Plan.Objects).Changes);
        Assert.Empty(step.Acl!.Added);
        Assert.Equal(2, step.Acl.Removed.Count);
        Assert.True(step.Acl.ExpectsPlanned);

        var result = await Executor.ExecuteAsync(Session, plan.Plan, Fast, null, Ct);
        Assert.Equal(1, result.SucceededCount);
        Assert.Equal(before.Where(a => a.Sid != _sample.HelpdeskSid), Entries(_company.CompanyOu));

        var undo = await Executor.ExecuteAsync(Session, new RollbackPlanner().CreateRollbackPlan(result), Fast, null, Ct);
        Assert.Equal(1, undo.SucceededCount);
        Assert.Equal(before.Select(a => a.ToSummaryValue()).Order(), Entries(_company.CompanyOu).Select(a => a.ToSummaryValue()).Order());
    }

    [Theory]
    [InlineData(true)] // both entries removed, the broader one first
    [InlineData(false)] // only the narrower one removed: the broader one stays
    public async Task Remove_UndoPutsBackAnEntryThatAnotherOneCovers(bool both)
    {
        const byte descendants = SecurityDescriptorAce.ContainerInheritFlag | SecurityDescriptorAce.InheritOnlyFlag;
        _builder.AddExplicitAces(
            Target,
            new FakeAce(FakeAce.AccessAllowedObject, descendants, 0xF01FF, _sample.HelpdeskSid, null, SchemaIds.User),
            new FakeAce(FakeAce.AccessAllowedObject, descendants, DirectoryAccessMask.ReadProperty, _sample.HelpdeskSid, null, SchemaIds.User));
        var before = Entries(Target).Select(a => a.ToSummaryValue()).Order().ToList();
        var rows = await RowsAsync(
            Target,
            e => e.ObjectDn == Target && e.TrusteeSid == _sample.HelpdeskSid && e.Removable
                && (both || e.Ace!.Mask == DirectoryAccessMask.ReadProperty));
        Assert.Equal(both ? 2 : 1, rows.Count);
        var plan = await Planner.PlanRemoveAsync(rows, null, Ct);
        var result = await Executor.ExecuteAsync(Session, plan.Plan, Fast, null, Ct);
        Assert.Equal(1, result.SucceededCount);
        Assert.Equal(before.Count - rows.Count, Entries(Target).Count);

        var undo = await Executor.ExecuteAsync(Session, new RollbackPlanner().CreateRollbackPlan(result), Fast, null, Ct);

        Assert.Equal(1, undo.SucceededCount);
        Assert.Equal(before, Entries(Target).Select(a => a.ToSummaryValue()).Order());
    }

    [Fact]
    public async Task Remove_RefusesAGroupPolicyObject_WhoseSysvolFolderItWouldNotChange()
    {
        var gpo = _builder.AddGroupPolicy("Pulpit – ustawienia");
        _builder.SetSecurityDescriptor(
            gpo, $"{_builder.DomainSid}-{WellKnownRids.DomainAdmins}",
            new FakeAce(FakeAce.AccessAllowed, SecurityDescriptorAce.ContainerInheritFlag, DirectoryAccessMask.WriteProperty, _sample.HelpdeskSid));
        var rows = await RowsAsync(_builder.DomainDn, e => e.ObjectDn == gpo);

        // Even a caller that says the row is removable gets no step.
        var plan = await Planner.PlanRemoveAsync([.. rows.Select(r => r with { Removable = true })], null, Ct);

        var target = Assert.Single(plan.Plan.Objects);
        Assert.Empty(target.Changes);
        var issue = Assert.Single(target.Issues);
        Assert.Equal((IssueSeverity.Error, IssueCodes.DelegationGroupPolicy), (issue.Severity, issue.Code));
    }

    [Fact]
    public async Task Remove_AnEntryThatIsAlreadyGone_PlansNothing()
    {
        var rows = await RowsAsync(_company.CompanyOu, e => e.TrusteeSid == _sample.HelpdeskSid && e.ObjectDn == _company.CompanyOu);
        _builder.SetDefaultDacls(_company.CompanyOu);

        var plan = await Planner.PlanRemoveAsync(rows, null, Ct);

        Assert.True(Assert.Single(plan.Plan.Objects).IsNoOp);
    }

    [Fact]
    public async Task Remove_WarnsAboutForeignTrusteesAndTier0_AndAsksForConfirmation()
    {
        var everyone = await RowsAsync(_company.CompanyOu, e => e.TrusteeSid == "S-1-1-0");
        var plan = await Planner.PlanRemoveAsync(everyone, null, Ct);
        Assert.Equal([IssueCodes.DelegationNonDomainTrustee], Codes(plan));
        Assert.Equal(["S-1-1-0"], Assert.Single(Assert.Single(plan.Plan.Objects).Issues).Arguments);
        Assert.True(plan.NeedsTypedConfirmation);

        var controllers = await RowsAsync(_builder.DomainControllersDn, e => e.TrusteeSid == _sample.HelpdeskSid);
        var tier0 = await Planner.PlanRemoveAsync(controllers, null, Ct);
        Assert.Equal([IssueCodes.DelegationTier0Object], Codes(tier0));
        Assert.True(tier0.NeedsTypedConfirmation);
    }

    [Fact]
    public async Task Remove_OfAProtectedAccountsEntry_WarnsThatItComesBack()
    {
        Session.SetValues(_company.JanKowalski, Attr.AdminCount, 1);
        var rows = await RowsAsync(_company.ItOu, e => e.ObjectDn == _company.JanKowalski && e.TrusteeSid == _sample.HelpdeskSid, allObjects: true);

        var plan = await Planner.PlanRemoveAsync(rows, null, Ct);

        Assert.Contains(IssueCodes.AdminSdHolder, Codes(plan));
        Assert.Contains(IssueCodes.DelegationTier0Object, Codes(plan));
    }

    [Fact]
    public async Task Remove_NeverTakesAnEntryThatIsNotRemovable()
    {
        var rows = await RowsAsync(_company.CompanyOu, e => !e.Removable, includeDefaults: true);
        Assert.NotEmpty(rows);

        var plan = await Planner.PlanRemoveAsync(rows, null, Ct);

        Assert.Empty(plan.Plan.Objects);
    }

    // ---------------------------------------------------------------- the conflict check

    [Fact]
    public async Task Execute_AfterAnExplicitEntryChanged_FailsAsAConflictAndWritesNothing()
    {
        var plan = await GrantAsync(Target, [_sample.Helpdesk], DelegationTask.ReadUsers);
        _builder.AddExplicitAces(Target, new FakeAce(FakeAce.AccessAllowed, 0, DirectoryAccessMask.ReadProperty, _sample.JanSid));
        var changed = Entries(Target);
        Session.ClearOperations();

        var result = await Executor.ExecuteAsync(Session, plan.Plan, Fast, null, Ct);

        var failed = Assert.Single(Assert.Single(result.Objects).Changes);
        Assert.False(failed.Succeeded);
        Assert.StartsWith(BatchExecutor.ConflictMessagePrefix, failed.ErrorMessage, StringComparison.Ordinal);
        Assert.Empty(Session.Writes);
        Assert.Equal(changed, Entries(Target));
    }

    [Fact]
    public async Task Execute_AfterOnlyInheritedEntriesChanged_Writes()
    {
        var plan = await GrantAsync(Target, [_sample.Helpdesk], DelegationTask.ReadUsers);
        _builder.AddExplicitAces(Target, new FakeAce(FakeAce.AccessAllowed, SecurityDescriptorAce.InheritedFlag, 0x10, _sample.JanSid));

        var result = await Executor.ExecuteAsync(Session, plan.Plan, Fast, null, Ct);

        Assert.Equal(1, result.SucceededCount);
        Assert.Contains(Entries(Target), a => a.Sid == _sample.HelpdeskSid);
    }

    [Fact]
    public async Task Execute_ARetryAfterALostResponse_IsNoConflict()
    {
        var plan = await GrantAsync(Target, [_sample.Helpdesk], DelegationTask.ReadUsers);
        Session.LoseNextResponse(FakeOperationKind.Modify, Target);

        var result = await Executor.ExecuteAsync(Session, plan.Plan, Fast, null, Ct);

        Assert.Equal(1, result.SucceededCount);
        Assert.Single(Assert.Single(Assert.Single(result.Objects).Changes).AppliedAcl!.Added);
    }

    [Fact]
    public async Task Undo_KeepsWhatOthersChangedSince()
    {
        var plan = await GrantAsync(Target, [_sample.Helpdesk], DelegationTask.ReadUsers);
        var result = await Executor.ExecuteAsync(Session, plan.Plan, Fast, null, Ct);
        _builder.AddExplicitAces(Target, new FakeAce(FakeAce.AccessAllowed, 0, DirectoryAccessMask.ReadProperty, _sample.JanSid));

        var rollback = new RollbackPlanner().CreateRollbackPlan(result);
        var undone = await Executor.ExecuteAsync(Session, rollback, Fast, null, Ct);

        Assert.False(Assert.Single(Assert.Single(rollback.Objects).Changes).Acl!.ExpectsPlanned);
        Assert.Equal(1, undone.SucceededCount);
        Assert.Contains(Entries(Target), a => a.Sid == _sample.JanSid && !a.IsInherited);
        Assert.DoesNotContain(Entries(Target), a => a.Sid == _sample.HelpdeskSid);
    }

    private Task<DelegationPlan> GrantAsync(string target, IReadOnlyList<string> principals, params DelegationTask[] tasks) =>
        Planner.PlanGrantAsync(target, principals, tasks, Ct);

    private static List<string> Codes(DelegationPlan plan) => [.. plan.Plan.Objects.SelectMany(o => o.Issues).Select(i => i.Code)];

    private async Task<IReadOnlyList<DelegationEntry>> RowsAsync(
        string root, Func<DelegationEntry, bool> choose, bool allObjects = false, bool includeDefaults = false)
    {
        var rows = new List<DelegationEntry>();
        var request = new DelegationReviewRequest { RootDn = root, AllObjects = allObjects, IncludeDefaults = includeDefaults };
        await foreach (var part in new DelegationReviewReader(Session).ReadAsync(request, Ct))
        {
            rows.AddRange(part.Entries.Where(choose));
        }

        Assert.NotEmpty(rows);
        return rows;
    }

    private IReadOnlyList<SecurityDescriptorAce> Entries(string dn) => Summary(dn).Aces;

    private string? Owner(string dn) => Summary(dn).Owner;

    private SecurityDescriptorSummary Summary(string dn)
    {
        var descriptor = (byte[])Session.Snapshot(dn)!.Attributes[Attr.NtSecurityDescriptor][0];
        Assert.True(SecurityDescriptorSummary.TryParse(descriptor, out var summary));
        return summary!;
    }
}
