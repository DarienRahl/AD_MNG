using AdMng.Core.ActiveDirectory;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Pending;
using AdMng.Core.Batch.Planning;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Security;
using AdMng.Core.Templates;
using AdMng.Testing;

namespace AdMng.Core.Tests.Security;

/// <summary>
/// The permission steps of new objects (docs/dev/p5-protection.md 3, 5 and 7): a new organizational unit protected from
/// deletion with the entry on its parent, its undo and export, and a new user who cannot change the password.
/// </summary>
public sealed class NewObjectPermissionsTests
{
    private const string Everyone = "S-1-1-0";
    private const string Self = "S-1-5-10";

    private static readonly BatchOptions Fast = new() { InitialRetryDelay = TimeSpan.FromMilliseconds(1) };

    private readonly ManualTimeProvider _time = new();
    private readonly FakeDirectoryBuilder _builder;
    private readonly SampleCompany _company;
    private readonly PendingPlanComposer _composer;
    private readonly InMemoryAuditLog _audit = new();

    public NewObjectPermissionsTests()
    {
        _builder = new FakeDirectoryBuilder(timeProvider: _time);
        _company = _builder.AddSampleCompany();
        _builder.SetDefaultDacls(_builder.DomainDn, _company.CompanyOu, _company.ItOu);
        _composer = new PendingPlanComposer(new TemplateEngine(), new PasswordGenerator(), _time);
        var admins = Admins;
        Session.NewObjectSecurityDescriptor = dn => FakeSecurityDescriptor.Build(admins, admins,
            _builder.DefaultDacl(dn.StartsWith("OU=", StringComparison.OrdinalIgnoreCase) ? ObjectKind.OrganizationalUnit : ObjectKind.User));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeDirectorySession Session => _builder.Session;

    private string Admins => $"{_builder.DomainSid}-{WellKnownRids.DomainAdmins}";

    private string OuDn(string name, string parent) => DistinguishedName.Parse(parent).Child("OU", name).ToString();

    private PendingChange NewOu(string name, string parent, bool protect = true)
    {
        var target = new PendingTarget(Guid.NewGuid(), OuDn(name, parent), name, ObjectKind.OrganizationalUnit);
        return new PendingChange(target, [new NewObjectOperation(ObjectKind.OrganizationalUnit, []) { ProtectFromDeletion = protect }]);
    }

    private PendingChange Change(string dn, params BatchOperation[] operations)
    {
        var obj = Session.Snapshot(dn)!;
        return new PendingChange(new PendingTarget(obj.ObjectGuid!.Value, obj.DistinguishedName, obj.Name, obj.Kind), operations);
    }

    private Task<ChangePlan> ComposeAsync(params PendingChange[] changes) => _composer.ComposeAsync(Session, changes, null, null, Ct);

    private Task<BatchResult> ExecuteAsync(ChangePlan plan) => new BatchExecutor(_audit, _time).ExecuteAsync(Session, plan, Fast, null, Ct);

    private static string[] Errors(ObjectPlan plan) =>
        [.. plan.Issues.Concat(plan.Changes.SelectMany(c => c.Issues)).Where(i => i.Severity == IssueSeverity.Error).Select(i => i.Code)];

    private IReadOnlyList<AceSpec> Explicit(string dn)
    {
        var descriptor = Session.Snapshot(dn)!.GetBytes(Attr.NtSecurityDescriptor)!;
        Assert.True(DaclEditor.TryReadExplicit(descriptor, out var aces));
        return aces;
    }

    private int DeniedToEveryone(string dn) =>
        Explicit(dn).Where(a => a.Qualifier == AceQualifier.Deny && a.TrusteeSid == Everyone && a.ObjectType is null)
            .Aggregate(0, (mask, a) => mask | a.Mask);

    // ------------------------------------------------------------------ the steps

    [Fact]
    public void ProtectStep_deniesEveryoneDeleteAndDeleteSubtree()
    {
        var step = NewObjectPermissions.ProtectStep();

        Assert.Equal(ChangeAction.ModifySecurity, step.Action);
        var added = Assert.Single(step.Acl!.Added);
        Assert.Equal((AceQualifier.Deny, Everyone, 0x10040, (Guid?)null), (added.Qualifier, added.TrusteeSid, added.Mask, added.ObjectType));
        Assert.Empty(step.Acl.Removed);
        Assert.True(step.Acl.KeepsOrder);
        Assert.False(step.IsParentEntry);
        Assert.True(DeletionProtection.Protects(step));
        Assert.True(Assert.Single(step.AceRequirements).Present);
    }

    [Fact]
    public void CannotChangePasswordStep_swapsTheAllowEntriesOfANewUserForDenyEntries()
    {
        var step = NewObjectPermissions.CannotChangePasswordStep();

        Assert.Equal(2, step.Acl!.Added.Count);
        Assert.Equal(2, step.Acl.Removed.Count);
        Assert.All(step.Acl.Added, a => Assert.Equal((AceQualifier.Deny, ExtendedRights.ChangePassword), (a.Qualifier, a.ObjectType)));
        Assert.All(step.Acl.Removed, a => Assert.Equal((AceQualifier.Allow, ExtendedRights.ChangePassword), (a.Qualifier, a.ObjectType)));
        Assert.Equal([Everyone, Self], step.Acl.Added.Select(a => a.TrusteeSid).Order(StringComparer.Ordinal));
        Assert.Equal(4, step.AceRequirements.Count);
        Assert.Null(DeletionProtection.Requested(step));
    }

    [Fact]
    public async Task A_new_user_who_cannot_change_the_password_gets_the_deny_entries()
    {
        var dn = DistinguishedName.Parse(_company.ItOu).Child("CN", "Nowy").ToString();
        var plan = new ChangePlan
        {
            Server = Session.Info.Server,
            Objects =
            [
                new ObjectPlan
                {
                    DistinguishedName = dn,
                    DisplayName = "Nowy",
                    Kind = ObjectKind.User,
                    ObjectClasses = ["top", "person", "organizationalPerson", "user"],
                    Changes =
                    [
                        new PlannedChange
                        {
                            Action = ChangeAction.Create,
                            Attributes = [new AttributeChange(Attr.ObjectClass, AttributeChangeKind.Replace, [], [ObjectClasses.User])],
                        },
                        NewObjectPermissions.CannotChangePasswordStep(),
                    ],
                },
            ],
        };

        var result = await ExecuteAsync(plan);

        Assert.Equal(1, result.SucceededCount);
        Assert.True(PasswordChangeRights.IsForbidden(Explicit(dn)));
        Assert.DoesNotContain(Explicit(dn), a => a.Qualifier == AceQualifier.Allow && a.ObjectType == ExtendedRights.ChangePassword
            && (a.TrusteeSid == Self || a.TrusteeSid == Everyone));
    }

    // ------------------------------------------------------------------ the parent's entry

    [Fact]
    public async Task A_new_protected_OU_gets_its_step_after_the_creation_and_the_parent_the_entry_first()
    {
        var change = NewOu("Projekty", _company.CompanyOu);

        var plan = await ComposeAsync(change);

        Assert.True(plan.OneAtATime);
        Assert.Equal([_company.CompanyOu, change.Target.DistinguishedName], plan.Objects.Select(o => o.DistinguishedName));
        var parent = plan.Objects[0];
        Assert.True(parent.ForChildrenOnly);
        Assert.Null(parent.ObjectGuid);
        Assert.Equal(ObjectKind.OrganizationalUnit, parent.Kind);
        var entry = Assert.Single(parent.Changes);
        Assert.Same(parent.ParentProtection!.EntryStep, entry);
        Assert.True(entry.IsParentEntry);
        Assert.Equal(0x2, Assert.Single(entry.Acl!.Added).Mask);
        Assert.Equal([change.Target.DistinguishedName], parent.ParentProtection.Children);
        var ou = plan.Objects[1];
        Assert.Equal(change.Target.ObjectGuid, ou.ObjectGuid);
        Assert.Equal([ChangeAction.Create, ChangeAction.ModifySecurity], ou.Changes.Select(c => c.Action));
        Assert.Contains(ou.Issues, i => i.Code == IssueCodes.ParentProtectionAdded && i.Severity == IssueSeverity.Info && i.Arguments is ["Firma"]);
        Assert.Empty(plan.Objects.SelectMany(Errors));
        Assert.Empty(Session.Writes);

        var result = await ExecuteAsync(plan);

        Assert.Equal(2, result.SucceededCount);
        Assert.Equal(0x10040, DeniedToEveryone(change.Target.DistinguishedName));
        Assert.Equal(0x2, DeniedToEveryone(_company.CompanyOu));
        Assert.All(Session.Writes.Where(w => w.Kind == FakeOperationKind.Modify), w =>
            Assert.Equal(SecurityDescriptorRights.Dacl, w.ModifyOptions!.SecurityDescriptorFlags));
    }

    [Fact]
    public async Task Several_new_OUs_share_one_entry_merged_with_a_change_of_the_parent()
    {
        var first = NewOu("Projekty", _company.CompanyOu);
        var second = NewOu("Archiwum", _company.CompanyOu);
        var rename = Change(_company.CompanyOu, new SetValuesOperation(Attr.Description, ["notatka"]));

        var plan = await ComposeAsync(first, rename, second);

        Assert.Equal([_company.CompanyOu, first.Target.DistinguishedName, second.Target.DistinguishedName], plan.Objects.Select(o => o.DistinguishedName));
        var parent = plan.Objects[0];
        Assert.False(parent.ForChildrenOnly);
        Assert.Equal(rename.Target.ObjectGuid, parent.ObjectGuid);
        Assert.Equal([ChangeAction.ModifySecurity, ChangeAction.Modify], parent.Changes.Select(c => c.Action));
        Assert.Equal([first.Target.DistinguishedName, second.Target.DistinguishedName], parent.ParentProtection!.Children);

        var result = await ExecuteAsync(plan);

        Assert.Equal(3, result.SucceededCount);
        Assert.Equal(0x2, DeniedToEveryone(_company.CompanyOu));
    }

    [Fact]
    public async Task A_parent_that_holds_the_entry_is_left_alone()
    {
        _builder.SetSecurityDescriptor(_company.CompanyOu, Admins,
            [new FakeAce(FakeAce.AccessDenied, 0, 0x2, Everyone), .. _builder.DefaultDacl(ObjectKind.OrganizationalUnit)]);

        var plan = await ComposeAsync(NewOu("Projekty", _company.CompanyOu));

        var only = Assert.Single(plan.Objects);
        Assert.Null(only.ParentProtection);
        Assert.DoesNotContain(only.Issues, i => i.Code == IssueCodes.ParentProtectionAdded);
    }

    [Fact]
    public async Task Without_protection_the_parent_is_not_touched()
    {
        var plan = await ComposeAsync(NewOu("Projekty", _company.CompanyOu, protect: false));

        Assert.Equal([ChangeAction.Create], Assert.Single(plan.Objects).Changes.Select(c => c.Action));
    }

    [Fact]
    public async Task A_parent_whose_permissions_cannot_be_read_or_written_blocks_the_OU()
    {
        Session.SetValues(_company.ItOu, Attr.NtSecurityDescriptor);

        var unreadable = await ComposeAsync(NewOu("A", _company.ItOu));

        Assert.Equal([IssueCodes.ParentSecurityNotReadable], Errors(Assert.Single(unreadable.Objects)));
        Assert.Equal(0, unreadable.ExecutableCount);

        Session.SetPermissions(_company.CompanyOu, new EffectivePermissions
        {
            IsKnown = true,
            CreatableChildClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ObjectClasses.OrganizationalUnit },
        });
        var unwritable = await ComposeAsync(NewOu("B", _company.CompanyOu));

        Assert.Equal([IssueCodes.ParentSecurityNotWritable], Errors(Assert.Single(unwritable.Objects)));
        var unchecked_ = await _composer.ComposeAsync(
            Session, [NewOu("B", _company.CompanyOu)], new PlanningOptions { CheckPermissions = false }, null, Ct);
        Assert.Equal(2, unchecked_.ExecutableCount);
        // Without the protection the unit is created.
        var plain = await ComposeAsync(NewOu("B", _company.CompanyOu, protect: false));
        Assert.Equal(1, plain.ExecutableCount);
    }

    [Fact]
    public async Task A_parent_with_errors_in_the_plan_blocks_the_OU()
    {
        var bad = Change(_company.CompanyOu, new SetValuesOperation("unknownAttribute", ["x"]));

        var plan = await ComposeAsync(bad, NewOu("Projekty", _company.CompanyOu));

        Assert.Equal([IssueCodes.ParentHasErrors], Errors(plan.Objects[1]));
        Assert.Null(plan.Objects[0].ParentProtection);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_refused_new_OU_is_not_taken_for_the_container_that_is_there(bool childFirst)
    {
        // OU=IT exists, so its row is refused; the other row creates a unit inside the existing one.
        var taken = NewOu("IT", _company.EmployeesOu);
        var child = NewOu("Archiwum", _company.ItOu);

        var plan = childFirst ? await ComposeAsync(child, taken) : await ComposeAsync(taken, child);

        Assert.Equal(3, plan.Objects.Count);
        var container = plan.Objects[0];
        Assert.True(container.ForChildrenOnly);
        Assert.Equal(_company.ItOu, container.DistinguishedName);
        Assert.Equal([child.Target.DistinguishedName], container.ParentProtection!.Children);
        Assert.Equal([IssueCodes.AlreadyExists], Errors(Assert.Single(plan.Objects, o => o.ObjectGuid == taken.Target.ObjectGuid)));
        Assert.Empty(Errors(Assert.Single(plan.Objects, o => o.ObjectGuid == child.Target.ObjectGuid)));

        var result = await ExecuteAsync(plan);

        Assert.Equal(2, result.SucceededCount);
        Assert.Equal(0x10040, DeniedToEveryone(child.Target.DistinguishedName));
        Assert.Equal(0x2, DeniedToEveryone(_company.ItOu));
    }

    [Fact]
    public async Task The_change_of_the_container_takes_the_entry_and_a_refused_new_OU_with_its_name_stays()
    {
        var taken = NewOu("IT", _company.EmployeesOu);
        var describe = Change(_company.ItOu, new SetValuesOperation(Attr.Description, ["notatka"]));
        var child = NewOu("Archiwum", _company.ItOu);

        var plan = await ComposeAsync(taken, describe, child);

        Assert.Equal(
            [describe.Target.ObjectGuid, taken.Target.ObjectGuid, child.Target.ObjectGuid],
            plan.Objects.Select(o => o.ObjectGuid!.Value));
        Assert.False(plan.Objects[0].ForChildrenOnly);
        Assert.Equal([ChangeAction.ModifySecurity, ChangeAction.Modify], plan.Objects[0].Changes.Select(c => c.Action));
        Assert.Equal([IssueCodes.AlreadyExists], Errors(plan.Objects[1]));
        Assert.Empty(Errors(plan.Objects[2]));
    }

    [Fact]
    public async Task Only_an_organizational_unit_can_be_asked_to_be_protected()
    {
        var target = new PendingTarget(Guid.NewGuid(), "CN=x," + _company.ItOu, "x", ObjectKind.Contact);
        var change = new PendingChange(target, [new NewObjectOperation(ObjectKind.Contact, []) { ProtectFromDeletion = true }]);

        await Assert.ThrowsAsync<ArgumentException>(() => ComposeAsync(change));
    }

    // ------------------------------------------------------------------ undo and export

    [Fact]
    public async Task Undo_takes_the_protection_out_before_the_delete_and_the_parents_entry_after_it()
    {
        var change = NewOu("Projekty", _company.CompanyOu);
        var result = await ExecuteAsync(await ComposeAsync(change));
        Session.RefusesProtectedDeletes = true;
        await Assert.ThrowsAsync<DirectoryException>(() => Session.DeleteAsync(change.Target.DistinguishedName, false, Ct));

        var rollback = new RollbackPlanner().CreateRollbackPlan(result);

        Assert.Equal([change.Target.DistinguishedName, _company.CompanyOu], rollback.Objects.Select(o => o.DistinguishedName));
        var ou = rollback.Objects[0];
        Assert.Equal([ChangeAction.ModifySecurity, ChangeAction.Delete], ou.Changes.Select(c => c.Action));
        Assert.False(DeletionProtection.Requested(ou.Changes[0]));
        Assert.Equal(0x10040, Assert.Single(ou.Changes[0].Acl!.Removed).Mask);
        Assert.True(rollback.Objects[1].ParentProtection!.RemovesEntry);

        var undone = await ExecuteAsync(rollback);

        Assert.Equal(2, undone.SucceededCount);
        Assert.False(Session.Exists(change.Target.DistinguishedName));
        Assert.Equal(0, DeniedToEveryone(_company.CompanyOu));
    }

    [Fact]
    public async Task The_undo_of_the_undo_has_nothing_to_do_on_the_deleted_OU()
    {
        var change = NewOu("Projekty", _company.CompanyOu);
        var result = await ExecuteAsync(await ComposeAsync(change));
        var undone = await ExecuteAsync(new RollbackPlanner().CreateRollbackPlan(result));

        var again = new RollbackPlanner().CreateRollbackPlan(undone);

        // Nothing is written to the deleted object, and the parent's entry is not put back for it.
        Assert.Equal(0, again.ExecutableCount);
        var only = Assert.Single(again.Objects);
        Assert.Empty(only.Changes);
        Assert.Contains(only.Issues, i => i.Code == IssueCodes.NotReversible);
    }

    [Fact]
    public async Task Undo_of_an_OU_whose_protection_failed_still_deletes_it()
    {
        var change = NewOu("Projekty", _company.CompanyOu);
        var plan = await ComposeAsync(change);
        Session.BeforeOperation = operation =>
        {
            if (operation.Kind == FakeOperationKind.Modify && operation.DistinguishedName == change.Target.DistinguishedName)
            {
                throw new DirectoryException(DirectoryErrorKind.AccessDenied, "Refused.");
            }
        };
        var result = await ExecuteAsync(plan);
        Session.BeforeOperation = null;
        Session.RefusesProtectedDeletes = true;

        var rollback = new RollbackPlanner().CreateRollbackPlan(result);
        var undone = await ExecuteAsync(rollback);

        Assert.Equal(ChangeAction.ModifySecurity, rollback.Objects[0].Changes[0].Action);
        Assert.Equal(2, undone.SucceededCount);
        Assert.False(Session.Exists(change.Target.DistinguishedName));
    }

    [Fact]
    public async Task The_export_protects_with_Set_ADObject_and_keeps_Set_Acl_for_the_parents_entry()
    {
        var plan = await ComposeAsync(NewOu("Projekty", _company.CompanyOu));

        var script = new PowerShellExporter().Export(plan, "dc1.contoso.test", Session.Schema);

        Assert.Contains("Set-ADObject -Identity $dn -ProtectedFromAccidentalDeletion $true -Server $server", script, StringComparison.Ordinal);
        Assert.Contains("'DeleteChild'", script, StringComparison.Ordinal);
        Assert.DoesNotContain("'DeleteTree, Delete'", script, StringComparison.Ordinal);
        // One Set-Acl block: the parent's entry.
        Assert.Equal(1, Count(script, "Set-Acl -LiteralPath"));
        Assert.True(script.IndexOf("Set-Acl", StringComparison.Ordinal) < script.IndexOf("New-ADObject", StringComparison.Ordinal));
        Assert.True(script.IndexOf("New-ADObject", StringComparison.Ordinal) < script.IndexOf("ProtectedFromAccidentalDeletion", StringComparison.Ordinal));

        var rollback = new RollbackPlanner().CreateRollbackPlan(await ExecuteAsync(plan));
        var undo = new PowerShellExporter().Export(rollback, null, Session.Schema);

        Assert.Contains("Set-ADObject -Identity $dn -ProtectedFromAccidentalDeletion $false", undo, StringComparison.Ordinal);
        Assert.True(undo.IndexOf("ProtectedFromAccidentalDeletion", StringComparison.Ordinal) < undo.IndexOf("Remove-ADObject", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_export_of_a_permission_option_step_keeps_the_other_entries_as_Set_Acl()
    {
        _builder.SetDefaultDacls(_company.JanKowalski);
        var plan = await new ChangePlanner(new TemplateEngine(), new PasswordGenerator(), _time).PlanAsync(
            Session,
            new BatchRequest([_company.JanKowalski],
            [
                new SetPermissionOptionOperation(PermissionOption.ProtectFromDeletion, true),
                new SetPermissionOptionOperation(PermissionOption.CannotChangePassword, true),
            ]),
            null,
            null,
            Ct);

        var script = new PowerShellExporter().Export(plan, null, Session.Schema);

        Assert.Contains("Set-ADObject -Identity $dn -ProtectedFromAccidentalDeletion $true", script, StringComparison.Ordinal);
        Assert.Contains("'ExtendedRight'", script, StringComparison.Ordinal);
        Assert.DoesNotContain("'DeleteTree, Delete'", script, StringComparison.Ordinal);
    }

    private static int Count(string text, string part)
    {
        var count = 0;
        for (var at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
