using AdMng.Core.ActiveDirectory;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Pending;
using AdMng.Core.Directory;
using AdMng.Core.Security;
using AdMng.Core.Templates;
using AdMng.Testing;

namespace AdMng.Core.Tests.Security;

/// <summary>
/// Protection from accidental deletion as a state (docs/dev/p5-protection.md 4 and 7): the rules, the reader with its scan
/// below an object, and the warnings of delete and move plans.
/// </summary>
public sealed class DeletionProtectionTests
{
    private const string Everyone = "S-1-1-0";

    private readonly ManualTimeProvider _time = new();
    private readonly FakeDirectoryBuilder _builder;
    private readonly SampleCompany _company;

    public DeletionProtectionTests()
    {
        _builder = new FakeDirectoryBuilder(timeProvider: _time);
        _company = _builder.AddSampleCompany();
        _builder.SetDefaultDacls(
            _builder.DomainDn, _company.CompanyOu, _company.EmployeesOu, _company.ItOu, _company.AccountingOu, _company.SalesOu,
            _company.GroupsOu, _company.JanKowalski, _company.LukaszWisniewski, _company.PawelLewandowski);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeDirectorySession Session => _builder.Session;

    private DeletionProtectionReader Reader => new(Session);

    private void Protect(params string[] dns)
    {
        var admins = $"{_builder.DomainSid}-{WellKnownRids.DomainAdmins}";
        foreach (var dn in dns)
        {
            var kind = Core.Model.ObjectKinds.FromObjectClasses(Session.GetValues(dn, Attr.ObjectClass));
            _builder.SetSecurityDescriptor(dn, admins, [new FakeAce(FakeAce.AccessDenied, 0, 0x10040, Everyone), .. _builder.DefaultDacl(kind)]);
        }
    }

    private Task<ChangePlan> PlanAsync(IReadOnlyList<string> targets, BatchOperation operation, PlanningOptions? options = null) =>
        new ChangePlanner(new TemplateEngine(), new PasswordGenerator(), _time)
            .PlanAsync(Session, new BatchRequest(targets, [operation]), options, null, Ct);

    private static ObjectPlan Only(ChangePlan plan) => Assert.Single(plan.Objects);

    private static ValidationIssue[] StepIssues(ObjectPlan plan) => [.. Assert.Single(plan.Changes).Issues];

    private static string[] StepCodes(ObjectPlan plan) => [.. StepIssues(plan).Select(i => i.Code)];

    private bool ReadsDacls() => Session.Operations.Any(o => o.Attributes.Contains(Attr.NtSecurityDescriptor)
        || o.Search?.Attributes.Contains(Attr.NtSecurityDescriptor) == true);

    // ------------------------------------------------------------------ the rules

    [Theory]
    [InlineData(0x10000, true)] // Delete alone is enough: warn rather than miss
    [InlineData(0x40, true)]
    [InlineData(0x10040, true)]
    [InlineData(0x2, false)] // the entry of a parent says nothing about the object itself
    [InlineData(0x20000, false)]
    public void IsProtected_isAnExplicitDenyOfDeleteOrDeleteSubtreeForEveryone(int mask, bool expected) =>
        Assert.Equal(expected, DeletionProtection.IsProtected([Ace(AceQualifier.Deny, mask)]));

    [Fact]
    public void IsProtected_ignoresAllowEntries_otherTrusteesAndInheritedOnlyEntries()
    {
        Assert.False(DeletionProtection.IsProtected([]));
        Assert.False(DeletionProtection.IsProtected([Ace(AceQualifier.Allow, 0x10040)]));
        Assert.False(DeletionProtection.IsProtected([Ace(AceQualifier.Deny, 0x10040) with { TrusteeSid = "S-1-5-11" }]));
        Assert.False(DeletionProtection.IsProtected([Ace(AceQualifier.Deny, 0x10040) with { Flags = SecurityDescriptorAce.InheritOnlyFlag }]));
    }

    [Fact]
    public async Task An_inherited_deny_does_not_protect()
    {
        _builder.SetSecurityDescriptor(_company.JanKowalski, Everyone,
            [new FakeAce(FakeAce.AccessDenied, SecurityDescriptorAce.InheritedFlag, 0x10040, Everyone), .. _builder.DefaultDacl(Core.Model.ObjectKind.User)]);

        Assert.Equal(DeletionProtectionState.NotProtected, await Reader.ReadAsync(_company.JanKowalski, Ct));
    }

    [Fact]
    public void A_step_protects_only_with_the_deny_requirement_and_never_as_a_parents_entry()
    {
        var protect = new PlannedChange
        {
            Action = ChangeAction.ModifySecurity,
            AceRequirements = PermissionOptionRules.ForObject(PermissionOption.ProtectFromDeletion, enabled: true),
        };
        var unprotect = protect with { AceRequirements = PermissionOptionRules.ForObject(PermissionOption.ProtectFromDeletion, enabled: false) };
        var parent = protect with
        {
            AceRequirements = PermissionOptionRules.ForParent(PermissionOption.ProtectFromDeletion, enabled: true),
            IsParentEntry = true,
        };
        var password = protect with { AceRequirements = PermissionOptionRules.ForObject(PermissionOption.CannotChangePassword, enabled: true) };

        Assert.True(DeletionProtection.Protects(protect));
        Assert.False(DeletionProtection.Protects(unprotect));
        Assert.False(DeletionProtection.Requested(unprotect));
        Assert.Null(DeletionProtection.Requested(parent));
        Assert.Null(DeletionProtection.Requested(password));
        Assert.Null(DeletionProtection.Requested(new PlannedChange { Action = ChangeAction.Delete }));
    }

    // ------------------------------------------------------------------ the reader

    [Fact]
    public async Task ReadAsync_saysProtected_NotProtected_OrUnreadable()
    {
        Protect(_company.JanKowalski);
        Session.SetValues(_company.LukaszWisniewski, Attr.NtSecurityDescriptor);

        Assert.Equal(DeletionProtectionState.Protected, await Reader.ReadAsync(_company.JanKowalski, Ct));
        Assert.Equal(DeletionProtectionState.NotProtected, await Reader.ReadAsync(_company.PawelLewandowski, Ct));
        Assert.Equal(DeletionProtectionState.Unreadable, await Reader.ReadAsync(_company.LukaszWisniewski, Ct));
        Assert.Equal(DeletionProtectionState.Unreadable, await Reader.ReadAsync("CN=Nikt," + _company.ItOu, Ct));
        Assert.All(Session.Operations.Where(o => o.Search is not null), o => Assert.Equal(SecurityDescriptorRights.Dacl, o.Search!.SecurityDescriptorParts));
    }

    [Fact]
    public async Task ScanBelow_countsTheObjectsUnderIt_andKeepsFiveNames()
    {
        var protectedUsers = new[] { _company.JanKowalski, _company.LukaszWisniewski, _company.PawelLewandowski };
        Protect(protectedUsers);
        Protect(_company.ItOu); // the object itself is not counted

        var scan = await Reader.ScanBelowAsync(_company.ItOu, null, Ct);

        var below = Session.DistinguishedNames.Count(d => d.EndsWith("," + _company.ItOu, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(below, scan.Checked);
        Assert.Equal(2, scan.Protected); // Jan Kowalski and Łukasz Wiśniewski are in IT
        Assert.Equal(["Jan Kowalski", "Łukasz Wiśniewski"], scan.Names.Order(StringComparer.Ordinal));
        Assert.DoesNotContain("Jan", scan.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ScanBelow_keepsAtMostFiveNames_andSaysThereAreMore()
    {
        var names = Enumerable.Range(1, 7).Select(i => $"Test {i}").ToList();
        foreach (var name in names)
        {
            var dn = $"CN={name},{_company.SalesOu}";
            Session.Seed(dn, new Dictionary<string, object?> { [Attr.ObjectClass] = new[] { "top", "person", "organizationalPerson", "user" } });
            _builder.SetDefaultDacls(dn);
            Protect(dn);
        }

        var scan = await Reader.ScanBelowAsync(_company.SalesOu, null, Ct);

        Assert.Equal(7, scan.Protected);
        Assert.Equal(ProtectionScan.MaxNames, scan.Names.Count);
        Assert.EndsWith(", …", scan.NamesText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ScanBelow_readsInPagesWithTheDaclOnly_andReportsItsProgress_andCanBeStopped()
    {
        for (var i = 0; i < 250; i++)
        {
            Session.Seed($"CN=c{i},{_company.SalesOu}", new Dictionary<string, object?> { [Attr.ObjectClass] = new[] { "top", "contact" } });
        }

        var reported = new List<int>();
        var scan = await Reader.ScanBelowAsync(_company.SalesOu, new Reported(reported.Add), Ct);

        var search = Assert.Single(Session.Operations, o => o.Kind == FakeOperationKind.Search).Search!;
        Assert.Equal((500, SearchScope.Subtree, SecurityDescriptorRights.Dacl), (search.PageSize, search.Scope, search.SecurityDescriptorParts));
        Assert.Equal([Attr.Name, Attr.NtSecurityDescriptor], search.Attributes);
        Assert.Equal(scan.Checked, reported[^1]);
        Assert.Equal([100, 200, scan.Checked], reported);
        Assert.Equal(scan.Checked, scan.Unreadable + scan.Protected + Session.DistinguishedNames.Count(
            d => d.EndsWith("," + _company.SalesOu, StringComparison.OrdinalIgnoreCase) && Session.Snapshot(d)!.GetBytes(Attr.NtSecurityDescriptor) is not null));

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Reader.ScanBelowAsync(_company.SalesOu, new Reported(_ => stop.Cancel()), stop.Token));
    }

    // ------------------------------------------------------------------ delete

    [Fact]
    public async Task Deleting_a_protected_object_warns_and_the_plan_still_runs()
    {
        Protect(_company.JanKowalski);

        var plan = await PlanAsync([_company.JanKowalski], new DeleteOperation());

        var issue = Assert.Single(StepIssues(Only(plan)));
        Assert.Equal((IssueCodes.ProtectedFromDeletion, IssueSeverity.Warning), (issue.Code, issue.Severity));
        Assert.Equal(1, plan.ExecutableCount);
        Session.RefusesProtectedDeletes = true;
        var result = await new BatchExecutor(new InMemoryAuditLog(), _time).ExecuteAsync(Session, plan, null, null, Ct);
        Assert.Equal(DirectoryErrorKind.AccessDenied, Assert.Single(Assert.Single(result.Objects).Changes).ErrorKind);
    }

    [Fact]
    public async Task Deleting_an_unprotected_object_says_nothing_and_an_unreadable_one_that_it_cannot_tell()
    {
        var plain = await PlanAsync([_company.JanKowalski], new DeleteOperation());
        Assert.Empty(StepIssues(Only(plain)));

        Session.SetValues(_company.JanKowalski, Attr.NtSecurityDescriptor);
        var unreadable = await PlanAsync([_company.JanKowalski], new DeleteOperation());
        Assert.Equal([IssueCodes.ProtectionUnknown], StepCodes(Only(unreadable)));
    }

    [Fact]
    public async Task Deleting_with_the_content_warns_about_protected_and_unreadable_objects_inside()
    {
        Protect(_company.JanKowalski, _company.LukaszWisniewski);
        Session.SetValues(_company.ItOu, Attr.NtSecurityDescriptor);

        var plan = await PlanAsync([_company.EmployeesOu], new DeleteOperation(IncludeSubtree: true));

        var issues = StepIssues(Only(plan));
        var content = Assert.Single(issues, i => i.Code == IssueCodes.ProtectedContent);
        Assert.Equal("2", content.Arguments[0]);
        Assert.Contains("Jan Kowalski", content.Arguments[1], StringComparison.Ordinal);
        var unreadable = Assert.Single(issues, i => i.Code == IssueCodes.ContentProtectionUnknown);
        Assert.NotEqual("0", unreadable.Arguments[0]);
        Assert.All(issues, i => Assert.DoesNotContain("Kowalski", i.Message, StringComparison.Ordinal));
        Assert.All(issues, i => Assert.Equal(IssueSeverity.Warning, i.Severity));
    }

    [Fact]
    public async Task A_step_with_errors_is_not_read()
    {
        var plan = await PlanAsync([_company.ItOu], new DeleteOperation());

        Assert.Equal([IssueCodes.HasChildren], StepCodes(Only(plan)));
        Assert.False(ReadsDacls());
    }

    [Fact]
    public async Task The_check_can_be_turned_off()
    {
        Protect(_company.JanKowalski);

        var plan = await PlanAsync([_company.JanKowalski], new DeleteOperation(), new PlanningOptions { CheckDeletionProtection = false });

        Assert.Empty(StepIssues(Only(plan)));
        Assert.False(ReadsDacls());
    }

    // ------------------------------------------------------------------ move

    [Fact]
    public async Task Moving_a_protected_object_warns_and_an_unreadable_one_cannot_be_told()
    {
        Protect(_company.JanKowalski);
        _builder.SetDefaultDacls(_company.MalgorzataWojcik);
        Session.SetValues(_company.LukaszWisniewski, Attr.NtSecurityDescriptor);

        var plan = await PlanAsync([_company.JanKowalski, _company.LukaszWisniewski, _company.MalgorzataWojcik], new MoveOperation(_company.SalesOu));

        Assert.Equal([IssueCodes.ProtectedFromMove], plan.Objects[0].Changes.Single().Issues.Select(i => i.Code));
        Assert.Equal([IssueCodes.ProtectionUnknown], plan.Objects[1].Changes.Single().Issues.Select(i => i.Code));
        Assert.Empty(plan.Objects[2].Changes.Single().Issues);
    }

    [Fact]
    public async Task A_move_into_the_same_container_reads_nothing()
    {
        Protect(_company.JanKowalski);

        var plan = await PlanAsync([_company.JanKowalski], new MoveOperation(_company.ItOu));

        Assert.True(Only(plan).IsNoOp);
        Assert.False(ReadsDacls());
    }

    [Fact]
    public async Task The_pending_plan_warns_too()
    {
        Protect(_company.JanKowalski);
        var composer = new PendingPlanComposer(new TemplateEngine(), new PasswordGenerator(), _time);
        var jan = Session.Snapshot(_company.JanKowalski)!;
        var change = new PendingChange(
            new PendingTarget(jan.ObjectGuid!.Value, jan.DistinguishedName, jan.Name, jan.Kind), [new DeleteOperation()]);

        var plan = await composer.ComposeAsync(Session, [change], null, null, Ct);

        Assert.Equal([IssueCodes.ProtectedFromDeletion], StepCodes(Only(plan)));
    }

    private static AceSpec Ace(AceQualifier qualifier, int mask) => new() { Qualifier = qualifier, Mask = mask, TrusteeSid = Everyone };

    private sealed class Reported(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }
}
