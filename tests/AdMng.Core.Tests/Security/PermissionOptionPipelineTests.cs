using AdMng.Core.ActiveDirectory;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Core.Security;
using AdMng.Core.Templates;
using AdMng.Testing;

namespace AdMng.Core.Tests.Security;

/// <summary><see cref="SetPermissionOptionOperation"/> through planning, execution, audit, rollback and the export.</summary>
public class PermissionOptionPipelineTests
{
    private static readonly BatchOptions Fast = new() { InitialRetryDelay = TimeSpan.FromMilliseconds(1) };

    private readonly ManualTimeProvider _time = new();
    private readonly FakeDirectoryBuilder _builder;
    private readonly SampleCompany _company;
    private readonly PermissionOptionSample _sample;
    private readonly InMemoryAuditLog _audit = new();

    public PermissionOptionPipelineTests()
    {
        _builder = new FakeDirectoryBuilder(timeProvider: _time);
        _company = _builder.AddSampleCompany();
        _sample = _builder.AddPermissionOptionSample(_company);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeDirectorySession Session => _builder.Session;

    private string Admins => $"{_builder.DomainSid}-512";

    private static SetPermissionOptionOperation Protect(bool enabled = true) => new(PermissionOption.ProtectFromDeletion, enabled);

    private static SetPermissionOptionOperation NoPasswordChange(bool enabled = true) => new(PermissionOption.CannotChangePassword, enabled);

    private static SetPermissionOptionOperation ManagerWrites(bool enabled = true) => new(PermissionOption.ManagerCanUpdateMembership, enabled);

    private Task<ChangePlan> PlanAsync(IReadOnlyList<string> targets, params BatchOperation[] operations) =>
        PlanAsync(targets, null, operations);

    private Task<ChangePlan> PlanAsync(IReadOnlyList<string> targets, PlanningOptions? options, params BatchOperation[] operations) =>
        new ChangePlanner(new TemplateEngine(), new PasswordGenerator(), _time)
            .PlanAsync(Session, new BatchRequest(targets, operations) { Title = "Uprawnienia" }, options, null, Ct);

    private Task<BatchResult> ExecuteAsync(ChangePlan plan) => new BatchExecutor(_audit, _time).ExecuteAsync(Session, plan, Fast, null, Ct);

    private IReadOnlyList<SecurityDescriptorAce> Aces(string dn)
    {
        var descriptor = (byte[])Session.Snapshot(dn)!.Attributes[Attr.NtSecurityDescriptor][0];
        Assert.True(SecurityDescriptorSummary.TryParse(descriptor, out var summary));
        return summary!.Aces;
    }

    private byte[] Descriptor(string dn) => (byte[])Session.Snapshot(dn)!.Attributes[Attr.NtSecurityDescriptor][0];

    private async Task<PermissionOptionReading> ReadAsync(string dn) => await new PermissionOptionReader(Session).ReadAsync(dn, Ct);

    private static ObjectPlan PlanOf(ChangePlan plan, string dn) => Assert.Single(plan.Objects, o => o.DistinguishedName == dn);

    private static PlannedChange StepOf(ObjectPlan plan) => Assert.Single(plan.Changes, c => c.Action == ChangeAction.ModifySecurity);

    private static IReadOnlyList<string> Errors(ObjectPlan plan) =>
        [.. plan.Issues.Concat(plan.Changes.SelectMany(c => c.Issues)).Where(i => i.Severity == IssueSeverity.Error).Select(i => i.Code)];

    private static IReadOnlyList<string> Warnings(ObjectPlan plan) =>
        [.. plan.Issues.Where(i => i.Severity == IssueSeverity.Warning).Select(i => i.Code)];

    private void AddAces(string dn, params FakeAce[] extra)
    {
        var kind = ObjectKinds.FromObjectClasses(Session.GetValues(dn, Attr.ObjectClass).OfType<string>());
        _builder.SetSecurityDescriptor(dn, Admins, [.. extra, .. _builder.DefaultDacl(kind)]);
    }

    [Fact]
    public async Task Protect_AddsTheEntryToEachObject_AndOneToTheirParentContainer()
    {
        var plan = await PlanAsync([_company.JanKowalski, _company.LukaszWisniewski], Protect());

        Assert.Equal([_company.ItOu, _company.JanKowalski, _company.LukaszWisniewski], plan.Objects.Select(o => o.DistinguishedName));
        var parent = plan.Objects[0];
        Assert.Equal(("IT", ObjectKind.OrganizationalUnit), (parent.DisplayName, parent.Kind));
        var parentStep = StepOf(parent);
        Assert.Equal(0x2, Assert.Single(parentStep.Acl!.Added).Mask);
        Assert.True(parentStep.Acl.KeepsOrder);
        Assert.Single(parentStep.AceRequirements);
        var userStep = StepOf(plan.Objects[1]);
        Assert.Equal(0x10040, Assert.Single(userStep.Acl!.Added).Mask);
        Assert.Contains(plan.Objects[1].Issues, i => i.Code == IssueCodes.ParentProtectionAdded && i.Severity == IssueSeverity.Info && i.Arguments is ["IT"]);
        Assert.Empty(plan.Objects.SelectMany(Errors));

        var result = await ExecuteAsync(plan);

        Assert.Equal(3, result.SucceededCount);
        foreach (var dn in new[] { _company.JanKowalski, _company.LukaszWisniewski })
        {
            Assert.Equal(PermissionOptionValue.On, (await ReadAsync(dn)).ProtectFromDeletion);
        }

        Assert.Equal("S-1-1-0", Aces(_company.ItOu)[0].Sid); // a deny goes in front
        Assert.All(Session.Writes, w => Assert.Equal(SecurityDescriptorRights.Dacl, w.ModifyOptions!.SecurityDescriptorFlags));
    }

    [Fact]
    public async Task Protect_AParentThatIsATargetTooWritesTheEntryOfItsChildrenFirst_ThenItsOwn()
    {
        var plan = await PlanAsync([_company.ItOu, _company.JanKowalski], new SetValuesOperation(Attr.Description, ["notatka"]), Protect());

        Assert.Equal([_company.EmployeesOu, _company.ItOu, _company.JanKowalski], plan.Objects.Select(o => o.DistinguishedName));
        var container = PlanOf(plan, _company.ItOu);
        Assert.Equal(
            [ChangeAction.ModifySecurity, ChangeAction.Modify, ChangeAction.ModifySecurity], container.Changes.Select(c => c.Action));
        Assert.Same(container.ParentProtection!.EntryStep, container.Changes[0]);
        Assert.Equal([true, false, false], container.Changes.Select(c => c.IsParentEntry));
        Assert.Equal(0x2, Assert.Single(container.Changes[0].Acl!.Added).Mask);
        Assert.Equal(0x10040, Assert.Single(container.Changes[2].Acl!.Added).Mask);

        await ExecuteAsync(plan);

        // Two writes one after the other, the second from the DACL the first left.
        Assert.Equal(2, Session.Writes.Count(w => w.DistinguishedName == _company.ItOu && w.Modifications[0].Attribute == Attr.NtSecurityDescriptor));
        Assert.True(DeniesChildDelete(_company.ItOu));
        Assert.Equal(PermissionOptionValue.On, (await ReadAsync(_company.ItOu)).ProtectFromDeletion);
        Assert.Equal(PermissionOptionValue.On, (await ReadAsync(_company.JanKowalski)).ProtectFromDeletion);
    }

    [Fact]
    public async Task Protect_AContainerWhoseOtherChangeFailsStillWritesTheEntryOfItsChildren()
    {
        var plan = await PlanAsync([_company.ItOu, _company.JanKowalski], new SetValuesOperation(Attr.Description, ["notatka"]), Protect());
        Session.BeforeOperation = operation =>
        {
            if (operation.DistinguishedName == _company.ItOu && operation.Modifications.Any(m => m.Attribute == Attr.Description))
            {
                throw new DirectoryException(DirectoryErrorKind.AccessDenied, "The description of the container is refused.");
            }
        };

        var result = await ExecuteAsync(plan);

        var container = Assert.Single(result.Objects, o => o.Plan.DistinguishedName == _company.ItOu);
        Assert.Equal(ObjectResultStatus.PartiallySucceeded, container.Status);
        Assert.Equal([true, false], container.Changes.Select(c => c.Succeeded));
        Assert.True(DeniesChildDelete(_company.ItOu));
        Assert.Equal(PermissionOptionValue.On, (await ReadAsync(_company.JanKowalski)).ProtectFromDeletion);
    }

    [Fact]
    public async Task Protect_AParentThatAlreadyHasTheEntryIsLeftAlone()
    {
        AddAces(_company.ItOu, new FakeAce(FakeAce.AccessDenied, 0, 0x10042, "S-1-1-0"));

        var plan = await PlanAsync([_company.JanKowalski], Protect());

        Assert.Equal(_company.JanKowalski, Assert.Single(plan.Objects).DistinguishedName);
    }

    [Fact]
    public async Task Protect_AnObjectWithoutTheParentEntry_ChangesOnlyTheParent()
    {
        AddAces(_company.JanKowalski, new FakeAce(FakeAce.AccessDenied, 0, 0x10040, "S-1-1-0"));

        var plan = await PlanAsync([_company.JanKowalski], Protect());

        var child = PlanOf(plan, _company.JanKowalski);
        Assert.Empty(child.Changes);
        Assert.DoesNotContain(child.Issues, i => i.Code == IssueCodes.NoChange);
        Assert.Contains(child.Issues, i => i.Code == IssueCodes.ParentProtectionAdded);
        Assert.Equal(1, plan.ExecutableCount);
    }

    [Fact]
    public async Task Protect_AlreadyOn_IsNothingToDo()
    {
        await ExecuteAsync(await PlanAsync([_company.JanKowalski], Protect()));

        var plan = await PlanAsync([_company.JanKowalski], Protect());

        var only = Assert.Single(plan.Objects);
        Assert.True(only.IsNoOp);
        Assert.Contains(only.Issues, i => i.Code == IssueCodes.NoChange);
    }

    [Fact]
    public async Task ProtectOff_KeepsTheParentEntry_AndOtherRightsOfAMergedEntry()
    {
        AddAces(_company.JanKowalski, new FakeAce(FakeAce.AccessDenied, 0, 0x10042, "S-1-1-0"));
        AddAces(_company.ItOu, new FakeAce(FakeAce.AccessDenied, 0, 0x2, "S-1-1-0"));

        var plan = await PlanAsync([_company.JanKowalski], Protect(false));
        var result = await ExecuteAsync(plan);

        Assert.Equal(1, result.SucceededCount);
        Assert.Equal(_company.JanKowalski, Assert.Single(plan.Objects).DistinguishedName);
        Assert.Contains(Aces(_company.JanKowalski), a => a is { Sid: "S-1-1-0", Mask: 0x2 });
        Assert.DoesNotContain(Aces(_company.JanKowalski), a => a.Sid == "S-1-1-0" && (a.Mask & 0x10000) != 0);
        Assert.Contains(Aces(_company.ItOu), a => a is { Sid: "S-1-1-0", Mask: 0x2 });
    }

    [Fact]
    public async Task Protect_AnInheritingEntryThatStillHoldsIt_IsAnError()
    {
        AddAces(_company.ItOu, new FakeAce(FakeAce.AccessDenied, SecurityDescriptorAce.ContainerInheritFlag, 0x10040, "S-1-1-0"));

        var plan = await PlanAsync([_company.ItOu], Protect(false));

        Assert.Equal([IssueCodes.PermissionOptionHeld], Errors(Assert.Single(plan.Objects)));
        Assert.Equal(0, plan.ExecutableCount);
    }

    [Fact]
    public async Task Protect_AParentThatCannotBeRead_BlocksItsChildren()
    {
        Session.SetValues(_company.ItOu, Attr.NtSecurityDescriptor);

        var plan = await PlanAsync([_company.JanKowalski, _company.LukaszWisniewski, _company.PawelLewandowski], Protect());

        Assert.Equal([IssueCodes.ParentSecurityNotReadable], Errors(PlanOf(plan, _company.JanKowalski)));
        Assert.Equal([IssueCodes.ParentSecurityNotReadable], Errors(PlanOf(plan, _company.LukaszWisniewski)));
        Assert.Empty(Errors(PlanOf(plan, _company.PawelLewandowski))); // another parent
        Assert.DoesNotContain(plan.Objects, o => o.DistinguishedName == _company.ItOu);
        Assert.Contains(plan.Objects, o => o.DistinguishedName == _company.SalesOu);
    }

    [Fact]
    public async Task Protect_AParentThatMayNotBeWritten_BlocksItsChildren_UnlessPermissionsAreNotChecked()
    {
        Session.SetPermissions(_company.ItOu, new EffectivePermissions { IsKnown = true });

        var plan = await PlanAsync([_company.JanKowalski], Protect());

        Assert.Equal([IssueCodes.ParentSecurityNotWritable], Errors(Assert.Single(plan.Objects)));
        Assert.Equal(["IT"], Assert.Single(Assert.Single(plan.Objects).Issues, i => i.Code == IssueCodes.ParentSecurityNotWritable).Arguments);

        var unchecked_ = await PlanAsync([_company.JanKowalski], new PlanningOptions { CheckPermissions = false }, Protect());
        Assert.Equal(2, unchecked_.ExecutableCount);
    }

    [Fact]
    public async Task Protect_AnObjectThatMayNotBeWritten_IsAnError_AndAsksNothingOfItsParent()
    {
        Session.SetPermissions(_company.JanKowalski, new EffectivePermissions { IsKnown = true });

        var plan = await PlanAsync([_company.JanKowalski], Protect());

        Assert.Equal([IssueCodes.SecurityNotWritable], Errors(Assert.Single(plan.Objects)));
    }

    [Fact]
    public async Task Protect_AParentTargetWithErrors_BlocksItsChildren()
    {
        Session.SetValues(_company.EmployeesOu, Attr.NtSecurityDescriptor); // IT's own parent cannot be read

        var plan = await PlanAsync([_company.ItOu, _company.JanKowalski], Protect());

        Assert.Equal([IssueCodes.ParentSecurityNotReadable], Errors(PlanOf(plan, _company.ItOu)));
        Assert.Equal([IssueCodes.ParentHasErrors], Errors(PlanOf(plan, _company.JanKowalski)));
        Assert.Equal(0, plan.ExecutableCount);
    }

    [Fact]
    public async Task Protect_UnderTheDomainHead_ChangesTheDomainHead_WhichItselfCannotBeProtected()
    {
        var plan = await PlanAsync([_company.CompanyOu], Protect());

        Assert.Equal([_builder.DomainDn, _company.CompanyOu], plan.Objects.Select(o => o.DistinguishedName));
        var domain = await PlanAsync([_builder.DomainDn], Protect());
        Assert.Equal([IssueCodes.ProtectNotApplicable], Errors(Assert.Single(domain.Objects)));
    }

    [Fact]
    public async Task Password_TurnsTheAllowEntriesIntoDenyEntries_AndBack()
    {
        var plan = await PlanAsync([_company.JanKowalski], NoPasswordChange());
        var step = StepOf(Assert.Single(plan.Objects));
        Assert.Equal((2, 2), (step.Acl!.Added.Count, step.Acl.Removed.Count));

        await ExecuteAsync(plan);

        Assert.Equal(PermissionOptionValue.On, (await ReadAsync(_company.JanKowalski)).CannotChangePassword);
        Assert.DoesNotContain(Aces(_company.JanKowalski), a => a.IsAllow && a.ObjectType == ExtendedRights.ChangePassword);
        Assert.Equal(1, Aces(_company.JanKowalski).Count(a => a.IsInherited));

        await ExecuteAsync(await PlanAsync([_company.JanKowalski], NoPasswordChange(false)));

        Assert.Equal(PermissionOptionValue.Off, (await ReadAsync(_company.JanKowalski)).CannotChangePassword);
        Assert.Equal(2, Aces(_company.JanKowalski).Count(a => a.IsAllow && a.ObjectType == ExtendedRights.ChangePassword));
        Assert.DoesNotContain(Aces(_company.JanKowalski), a => a.IsDeny);
    }

    [Fact]
    public async Task Password_WhatIsAlreadySoIsLeftAlone()
    {
        var off = await PlanAsync([_company.JanKowalski], NoPasswordChange(false));

        Assert.True(Assert.Single(off.Objects).IsNoOp);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Password_CannotBeForbiddenWhenItMustBeChangedAtNextLogon(bool setInThisRequest)
    {
        BatchOperation[] operations = setInThisRequest ? [NoPasswordChange(), new RequirePasswordChangeOperation(true)] : [NoPasswordChange()];
        if (!setInThisRequest)
        {
            Session.SetValues(_company.JanKowalski, Attr.PwdLastSet, "0");
        }

        var plan = await PlanAsync([_company.JanKowalski], operations);

        Assert.Contains(IssueCodes.CannotChangePasswordMustChange, Errors(Assert.Single(plan.Objects)));
        Assert.Equal(0, plan.ExecutableCount);
    }

    [Fact]
    public async Task Password_MustChangeClearedInTheSameRequest_IsAccepted()
    {
        Session.SetValues(_company.JanKowalski, Attr.PwdLastSet, "0");

        var plan = await PlanAsync([_company.JanKowalski], NoPasswordChange(), new RequirePasswordChangeOperation(false));
        var reset = await PlanAsync([_company.JanKowalski], NoPasswordChange(),
            new ResetPasswordOperation(PasswordMode.GenerateUnique, MustChangeAtNextLogon: false));
        var resetAndForce = await PlanAsync([_company.JanKowalski], NoPasswordChange(),
            new ResetPasswordOperation(PasswordMode.GenerateUnique, MustChangeAtNextLogon: true));

        Assert.Empty(Errors(Assert.Single(plan.Objects)));
        Assert.Empty(Errors(Assert.Single(reset.Objects)));
        Assert.Contains(IssueCodes.CannotChangePasswordMustChange, Errors(Assert.Single(resetAndForce.Objects)));
    }

    [Fact]
    public async Task Password_AppliesToUsersOnly()
    {
        var plan = await PlanAsync([_company.Computer1, _company.GroupSales], NoPasswordChange());

        Assert.All(plan.Objects, o => Assert.Equal([IssueCodes.CannotChangePasswordNotApplicable], Errors(o)));
    }

    [Fact]
    public async Task SeveralOptions_WhatCannotApplyIsAWarning_AndTheOtherOptionsStillRun()
    {
        var plan = await PlanAsync([_company.JanKowalski, _company.Computer1, _company.GroupSales], Protect(), NoPasswordChange(), ManagerWrites());

        Assert.Equal(0, plan.ErrorCount);
        Assert.Equal(
            [IssueCodes.CannotChangePasswordNotApplicable, IssueCodes.ManagerUpdateNotApplicable],
            Warnings(PlanOf(plan, _company.Computer1)));
        // A group without a manager is one the manager option cannot apply to.
        Assert.Equal(
            [IssueCodes.CannotChangePasswordNotApplicable, IssueCodes.GroupWithoutManager],
            Warnings(PlanOf(plan, _company.GroupSales)));
        Assert.Equal([IssueCodes.ManagerUpdateNotApplicable], Warnings(PlanOf(plan, _company.JanKowalski)));

        await ExecuteAsync(plan);

        Assert.Equal(PermissionOptionValue.On, (await ReadAsync(_company.Computer1)).ProtectFromDeletion);
        Assert.Equal(PermissionOptionValue.On, (await ReadAsync(_company.GroupSales)).ProtectFromDeletion);
        Assert.Equal(PermissionOptionValue.On, (await ReadAsync(_company.JanKowalski)).CannotChangePassword);
        Assert.Equal(PermissionOptionValue.On, (await ReadAsync(_company.JanKowalski)).ProtectFromDeletion);
    }

    [Fact]
    public async Task SeveralOptions_NoneCanApply_AreErrors()
    {
        var plan = await PlanAsync([_company.Computer1], NoPasswordChange(), ManagerWrites());

        Assert.Equal(
            [IssueCodes.CannotChangePasswordNotApplicable, IssueCodes.ManagerUpdateNotApplicable],
            Errors(Assert.Single(plan.Objects)));
        Assert.Equal(0, plan.ExecutableCount);
    }

    [Fact]
    public async Task Manager_GetsAndLosesTheWriteMembersEntry()
    {
        var jan = Session.Snapshot(_company.JanKowalski)!.ObjectSid!;

        var plan = await PlanAsync([_sample.ManagedGroup], ManagerWrites());
        var added = Assert.Single(StepOf(Assert.Single(plan.Objects)).Acl!.Added);
        Assert.Equal((jan, "Jan Kowalski"), (added.TrusteeSid, added.TrusteeName));
        await ExecuteAsync(plan);

        Assert.Equal(PermissionOptionValue.On, (await ReadAsync(_sample.ManagedGroup)).ManagerCanUpdateMembership);
        Assert.Contains(Aces(_sample.ManagedGroup), a => a.Sid == jan && a.ObjectType == PermissionOptionRules.MemberAttribute && a.Mask == 0x20);

        await ExecuteAsync(await PlanAsync([_sample.ManagedGroup], ManagerWrites(false)));

        Assert.Equal(PermissionOptionValue.Off, (await ReadAsync(_sample.ManagedGroup)).ManagerCanUpdateMembership);
        Assert.DoesNotContain(Aces(_sample.ManagedGroup), a => a.Sid == jan);
    }

    [Fact]
    public async Task Manager_ChangedInTheSameRequest_MovesTheEntry()
    {
        var jan = Session.Snapshot(_company.JanKowalski)!.ObjectSid!;
        var pawel = Session.Snapshot(_company.PawelLewandowski)!.ObjectSid!;
        await ExecuteAsync(await PlanAsync([_sample.ManagedGroup], ManagerWrites()));

        var plan = await PlanAsync([_sample.ManagedGroup], new SetAttributeOperation(Attr.ManagedBy, _company.PawelLewandowski), ManagerWrites());
        var step = StepOf(Assert.Single(plan.Objects));
        Assert.Equal(pawel, Assert.Single(step.Acl!.Added).TrusteeSid);
        Assert.Equal(jan, Assert.Single(step.Acl.Removed).TrusteeSid);

        var result = await ExecuteAsync(plan);

        Assert.Equal(1, result.SucceededCount);
        Assert.Equal([_company.PawelLewandowski], Session.GetValues(_sample.ManagedGroup, Attr.ManagedBy));
        Assert.Contains(Aces(_sample.ManagedGroup), a => a.Sid == pawel);
        Assert.DoesNotContain(Aces(_sample.ManagedGroup), a => a.Sid == jan);
    }

    [Fact]
    public async Task Manager_ClearedInTheSameRequest_LosesTheEntryWhenTurnedOff()
    {
        var jan = Session.Snapshot(_company.JanKowalski)!.ObjectSid!;
        await ExecuteAsync(await PlanAsync([_sample.ManagedGroup], ManagerWrites()));

        var on = await PlanAsync([_sample.ManagedGroup], new ClearAttributeOperation(Attr.ManagedBy), ManagerWrites());
        Assert.Contains(IssueCodes.GroupWithoutManager, Errors(Assert.Single(on.Objects)));

        var off = await PlanAsync([_sample.ManagedGroup], new ClearAttributeOperation(Attr.ManagedBy), ManagerWrites(false));
        await ExecuteAsync(off);

        Assert.DoesNotContain(Aces(_sample.ManagedGroup), a => a.Sid == jan);
    }

    [Fact]
    public async Task Manager_WithoutManagerOrSid_IsAnError_AndTurningOffIsNothingToDo()
    {
        var contact = _builder.AddContact("Helena", "Nowak", _company.GroupsOu);
        Session.SetValues(_company.GroupAccounting, Attr.ManagedBy, contact);
        _builder.SetDefaultDacls(_company.GroupAccounting);

        var on = await PlanAsync([_company.GroupSales, _company.GroupAccounting, _company.JanKowalski], ManagerWrites());
        Assert.Equal([IssueCodes.GroupWithoutManager], Errors(PlanOf(on, _company.GroupSales)));
        Assert.Equal([IssueCodes.GroupManagerWithoutSid], Errors(PlanOf(on, _company.GroupAccounting)));
        Assert.Equal(["Helena Nowak"], PlanOf(on, _company.GroupAccounting).Issues.Single(i => i.Code == IssueCodes.GroupManagerWithoutSid).Arguments);
        Assert.Equal([IssueCodes.ManagerUpdateNotApplicable], Errors(PlanOf(on, _company.JanKowalski)));

        var off = await PlanAsync([_company.GroupSales, _company.GroupAccounting], ManagerWrites(false));
        Assert.All(off.Objects, o => Assert.True(o.IsNoOp));
        Assert.All(off.Objects, o => Assert.Empty(Errors(o)));
    }

    [Fact]
    public async Task UnreadableDacl_IsAnError()
    {
        Session.SetValues(_company.JanKowalski, Attr.NtSecurityDescriptor);

        var plan = await PlanAsync([_company.JanKowalski], NoPasswordChange(), Protect());

        Assert.Equal([IssueCodes.SecurityNotReadable], Errors(Assert.Single(plan.Objects)));
        Assert.Single(plan.Objects); // nothing is asked of the parent of an object that cannot be changed
    }

    [Fact]
    public async Task Conflicts_AreRefused()
    {
        var opposite = await PlanAsync([_company.JanKowalski], Protect(), Protect(false));
        var moved = await PlanAsync([_company.JanKowalski], Protect(), new MoveOperation(_company.SalesOu));
        var renamed = await PlanAsync([_company.JanKowalski], NoPasswordChange(), new RenameOperation("Jan Nowak"));
        var deleted = await PlanAsync([_company.JanKowalski], Protect(false), new DeleteOperation());

        Assert.All(new[] { opposite, moved, renamed, deleted }, p =>
        {
            Assert.Equal([IssueCodes.InvalidCombination], Errors(Assert.Single(p.Objects)));
            Assert.Equal(0, p.ExecutableCount);
        });
    }

    [Fact]
    public async Task ProtectedAccounts_GetTheAdminSdHolderWarning()
    {
        _builder.SetDefaultDacls(_builder.AdministratorDn);

        var plan = await PlanAsync([_builder.AdministratorDn], Protect());

        Assert.Contains(PlanOf(plan, _builder.AdministratorDn).Issues, i => i.Code == IssueCodes.AdminSdHolder);
    }

    [Fact]
    public async Task SeveralOptions_AreOneStep()
    {
        var plan = await PlanAsync([_company.JanKowalski], NoPasswordChange(), Protect());

        var step = StepOf(PlanOf(plan, _company.JanKowalski));
        Assert.Equal(3, step.Acl!.Added.Count);
        Assert.Equal(5, step.AceRequirements.Count);
    }

    [Fact]
    public async Task Execution_AppliesTheWantedStateToTheDaclOfThatMoment_AndKeepsChangesOfOthers()
    {
        var plan = await PlanAsync([_company.JanKowalski], NoPasswordChange());
        var other = new FakeAce(FakeAce.AccessAllowedObject, 0, 0x08, $"{_builder.DomainSid}-1300", ExtendedRightIds.ValidatedWriteDnsHostName);

        // Meanwhile somebody removed the allow entry of Everyone and added an entry of their own.
        var remaining = _builder.DefaultDacl(ObjectKind.User)
            .Where(a => !(a.Sid == "S-1-1-0" && a.ObjectType == ExtendedRights.ChangePassword));
        _builder.SetSecurityDescriptor(_company.JanKowalski, Admins, [other, .. remaining]);
        var expected = Descriptor(_company.JanKowalski);

        Session.ClearOperations();
        var result = await ExecuteAsync(plan);

        Assert.Equal(1, result.SucceededCount);
        var read = Assert.Single(Session.Operations, o => o.Kind == FakeOperationKind.Search);
        Assert.Equal(SecurityDescriptorRights.Dacl, read.Search!.SecurityDescriptorParts);
        Assert.Equal(PermissionOptionValue.On, (await ReadAsync(_company.JanKowalski)).CannotChangePassword);
        Assert.Contains(Aces(_company.JanKowalski), a => a.Sid == other.Sid && a.ObjectType == other.ObjectType);
        var applied = Assert.Single(Assert.Single(result.Objects).Changes).AppliedAcl!;
        Assert.Single(applied.Removed); // only SELF's allow entry was still there
        Assert.Equal(2, applied.Added.Count);
        Assert.NotEqual(expected, Descriptor(_company.JanKowalski));
    }

    [Fact]
    public async Task Execution_ARetryAfterALostResponseKeepsWhatTheFirstAttemptChanged()
    {
        var plan = await PlanAsync([_company.JanKowalski], NoPasswordChange());
        Session.LoseNextResponse(FakeOperationKind.Modify, _company.JanKowalski);

        var result = await ExecuteAsync(plan);

        var change = Assert.Single(Assert.Single(result.Objects).Changes);
        Assert.True(change.Succeeded);
        Assert.True(change.AppliedAcl!.KeepsOrder);
        Assert.Equal((2, 2), (change.AppliedAcl.Added.Count, change.AppliedAcl.Removed.Count));
    }

    [Fact]
    public async Task Audit_RecordsRightsAndSids_NotNames()
    {
        await ExecuteAsync(await PlanAsync([_sample.ManagedGroup], ManagerWrites()));

        var entry = Assert.Single(_audit.Entries);
        Assert.Equal((nameof(ChangeAction.ModifySecurity), Attr.NtSecurityDescriptor, true), (entry.Action, entry.Attribute, entry.Succeeded));
        Assert.Contains("write property member", entry.NewValue, StringComparison.Ordinal);
        Assert.DoesNotContain("Kowalski", entry.NewValue, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rollback_RestoresTheDacls_AndTheManager()
    {
        var before = new[] { _company.ItOu, _company.JanKowalski }.ToDictionary(dn => dn, Descriptor);
        var protect = await ExecuteAsync(await PlanAsync([_company.JanKowalski], Protect()));

        var undo = new RollbackPlanner().CreateRollbackPlan(protect);
        var undone = await ExecuteAsync(undo);

        Assert.Equal(2, undone.SucceededCount);
        foreach (var (dn, descriptor) in before)
        {
            Assert.Equal(descriptor, Descriptor(dn));
        }

        // The manager moved by one request comes back with its entry.
        await ExecuteAsync(await PlanAsync([_sample.ManagedGroup], ManagerWrites()));
        var aces = Aces(_sample.ManagedGroup).Select(a => a.ToSummaryValue()).Order().ToList();
        var moved = await ExecuteAsync(await PlanAsync(
            [_sample.ManagedGroup], new SetAttributeOperation(Attr.ManagedBy, _company.PawelLewandowski), ManagerWrites()));
        await ExecuteAsync(new RollbackPlanner().CreateRollbackPlan(moved));

        Assert.Equal([_company.JanKowalski], Session.GetValues(_sample.ManagedGroup, Attr.ManagedBy));
        Assert.Equal(aces, Aces(_sample.ManagedGroup).Select(a => a.ToSummaryValue()).Order().ToList());
    }

    [Fact]
    public async Task Rollback_OfThePasswordOptionPutsTheAllowEntriesBack()
    {
        var before = Aces(_company.JanKowalski).Select(a => a.ToSummaryValue()).Order().ToList();
        var result = await ExecuteAsync(await PlanAsync([_company.JanKowalski], NoPasswordChange()));

        var undo = new RollbackPlanner().CreateRollbackPlan(result);
        await ExecuteAsync(undo);

        Assert.True(Assert.Single(undo.Objects).Changes[0].Acl!.KeepsOrder);
        Assert.Equal(before, Aces(_company.JanKowalski).Select(a => a.ToSummaryValue()).Order().ToList());
    }

    [Fact]
    public async Task Export_WritesGetAclAndSetAclForObjectAndParent()
    {
        var plan = await PlanAsync([_company.JanKowalski], Protect());

        var script = new PowerShellExporter().Export(plan, Session.Info.Server);

        // The object's own protection is Set-ADObject's (docs/dev/p5-protection.md 5); the parent's entry stays Set-Acl.
        Assert.Equal(1, script.Split("Set-Acl ", StringSplitOptions.None).Length - 1);
        Assert.Contains("Set-ADObject -Identity $dn -ProtectedFromAccidentalDeletion $true", script, StringComparison.Ordinal);
        Assert.DoesNotContain("'DeleteTree, Delete'", script, StringComparison.Ordinal);
        Assert.Contains("'DeleteChild'", script, StringComparison.Ordinal);
        Assert.Contains("'Deny'", script, StringComparison.Ordinal);
        Assert.Contains("S-1-1-0", script, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_OfUnprotecting_IsSetADObjectToo_AlsoForAMergedEntry()
    {
        AddAces(_company.JanKowalski, new FakeAce(FakeAce.AccessDenied, 0, 0x10042, "S-1-1-0"));
        AddAces(_company.ItOu, new FakeAce(FakeAce.AccessDenied, 0, 0x2, "S-1-1-0"));

        var script = new PowerShellExporter().Export(await PlanAsync([_company.JanKowalski], Protect(false)), null);

        Assert.Contains("Set-ADObject -Identity $dn -ProtectedFromAccidentalDeletion $false", script, StringComparison.Ordinal);
        Assert.DoesNotContain("Set-Acl", script, StringComparison.Ordinal);
    }

    private bool DeniesChildDelete(string dn) => Aces(dn).Any(a => a.Sid == "S-1-1-0" && a.IsDeny && (a.Mask & 0x2) != 0);

    private async Task<PermissionOptionState> ProtectionAsync(string dn) => (await ReadAsync(dn)).ProtectFromDeletion.State;

    [Fact]
    public async Task Protect_ContainersRunFirst_AlsoWhenTheyAreTargetsListedLast()
    {
        var plan = await PlanAsync([_company.JanKowalski, _company.ItOu], Protect());

        Assert.Equal([_company.EmployeesOu, _company.ItOu, _company.JanKowalski], plan.Objects.Select(o => o.DistinguishedName));
        Assert.True(plan.Objects[0].ForChildrenOnly);
        Assert.False(plan.Objects[1].ForChildrenOnly);
        Assert.Equal([_company.JanKowalski], plan.Objects[1].ParentProtection!.Children);
        Assert.Equal(0x2, Assert.Single(plan.Objects[1].ParentProtection!.EntryStep.Acl!.Added).Mask);
        Assert.Equal(0x10040, Assert.Single(plan.Objects[1].WithoutParentEntry()!.Changes).Acl!.Added[0].Mask);
        Assert.Null(plan.Objects[2].ParentProtection);
    }

    [Fact]
    public async Task Protect_ADomainHeadThatIsATargetStillTakesTheEntryOfItsChildren()
    {
        var plan = await PlanAsync([_builder.DomainDn, _company.CompanyOu], Protect(), NoPasswordChange());

        var head = PlanOf(plan, _builder.DomainDn);
        Assert.Empty(Errors(head));
        Assert.Contains(IssueCodes.ProtectNotApplicable, Warnings(head));
        Assert.Contains(IssueCodes.CannotChangePasswordNotApplicable, Warnings(head));
        Assert.Equal(0x2, Assert.Single(StepOf(head).Acl!.Added).Mask);
        Assert.Empty(Errors(PlanOf(plan, _company.CompanyOu)));

        var result = await ExecuteAsync(plan);

        Assert.Equal(0, result.FailedCount);
        Assert.Equal(PermissionOptionState.On, await ProtectionAsync(_company.CompanyOu));
        Assert.True(DeniesChildDelete(_builder.DomainDn));
    }

    [Fact]
    public async Task ParentEntryDns_PlanOnlyTheEntryOfTheContainer()
    {
        var planner = new ChangePlanner(new TemplateEngine(), new PasswordGenerator(), _time);
        var request = new BatchRequest([], [new SetValuesOperation(Attr.Description, ["notatka"]), Protect()])
        {
            ParentEntryDns = [_company.JanKowalski],
        };

        var plan = await planner.PlanAsync(Session, request, null, null, Ct);

        Assert.Equal([_company.ItOu, _company.JanKowalski], plan.Objects.Select(o => o.DistinguishedName));
        Assert.True(plan.Objects[0].ForChildrenOnly);
        Assert.Equal([_company.JanKowalski], plan.Objects[0].ParentProtection!.Children);
        Assert.Empty(plan.Objects[1].Changes);
        Assert.Contains(plan.Objects[1].Issues, i => i.Code == IssueCodes.ParentProtectionAdded);

        await ExecuteAsync(plan);

        Assert.Equal(_company.ItOu, Assert.Single(Session.Writes).DistinguishedName);
        Assert.Empty(Session.GetValues(_company.JanKowalski, Attr.Description));
    }

    [Fact]
    public async Task Rollback_TakesAContainersEntryAfterTheProtectionBelowIt_AlsoWhenStopped()
    {
        var result = await ExecuteAsync(await PlanAsync([_company.ItOu, _company.JanKowalski, _company.LukaszWisniewski], Protect()));

        var rollback = new RollbackPlanner().CreateRollbackPlan(result);

        Assert.Equal(
            [_company.LukaszWisniewski, _company.JanKowalski, _company.ItOu, _company.EmployeesOu],
            rollback.Objects.Select(o => o.DistinguishedName));
        Assert.True(rollback.Objects[2].ParentProtection!.RemovesEntry);
        Assert.True(rollback.Objects[3].ForChildrenOnly);

        using var stop = new CancellationTokenSource();
        var stopped = await new BatchExecutor(_audit, _time).ExecuteAsync(
            Session, rollback, Fast with { MaxDegreeOfParallelism = 1 }, new SynchronousProgress(_ => stop.Cancel()), stop.Token);

        Assert.Equal(ObjectResultStatus.Succeeded, stopped.Objects[0].Status);
        Assert.All(stopped.Objects.Skip(1), o => Assert.Equal(ObjectResultStatus.Cancelled, o.Status));
        Assert.Equal(PermissionOptionState.Off, await ProtectionAsync(_company.LukaszWisniewski));
        Assert.Equal(PermissionOptionState.On, await ProtectionAsync(_company.JanKowalski));
        Assert.True(DeniesChildDelete(_company.ItOu));
    }

    [Fact]
    public async Task Rollback_KeepsAContainersEntry_WhenTheProtectionBelowCouldNotBeRemoved()
    {
        var result = await ExecuteAsync(await PlanAsync([_company.JanKowalski, _company.LukaszWisniewski], Protect()));
        var rollback = new RollbackPlanner().CreateRollbackPlan(result);
        Session.FailNext(FakeOperationKind.Modify, _company.JanKowalski, DirectoryErrorKind.AccessDenied);
        Session.ClearOperations();

        var undone = await ExecuteAsync(rollback);

        var container = Assert.Single(undone.Objects, o => o.Plan.DistinguishedName == _company.ItOu);
        Assert.Equal(ObjectResultStatus.Failed, container.Status);
        Assert.Equal(BatchExecutor.ParentEntryKeptMessage, Assert.Single(container.Changes).ErrorMessage);
        Assert.DoesNotContain(Session.Writes, w => w.DistinguishedName == _company.ItOu);
        Assert.Equal(PermissionOptionState.On, await ProtectionAsync(_company.JanKowalski));
        Assert.Equal(PermissionOptionState.Off, await ProtectionAsync(_company.LukaszWisniewski));
    }

    [Fact]
    public async Task Rollback_OfAContainerThatIsATargetUndoesItsOwnProtection_AndKeepsOnlyTheEntry()
    {
        var result = await ExecuteAsync(await PlanAsync([_company.ItOu, _company.JanKowalski], Protect()));
        var rollback = new RollbackPlanner().CreateRollbackPlan(result);
        Session.FailNext(FakeOperationKind.Modify, _company.JanKowalski, DirectoryErrorKind.AccessDenied);

        var undone = await ExecuteAsync(rollback);

        var container = Assert.Single(undone.Objects, o => o.Plan.DistinguishedName == _company.ItOu);
        Assert.Equal(ObjectResultStatus.PartiallySucceeded, container.Status);
        Assert.Equal(PermissionOptionState.Off, await ProtectionAsync(_company.ItOu));
        Assert.True(DeniesChildDelete(_company.ItOu));
        Assert.Equal(PermissionOptionState.On, await ProtectionAsync(_company.JanKowalski));
    }

    [Fact]
    public async Task Rollback_OfAContainerThatIsATargetTakesItsEntryOutLast()
    {
        var result = await ExecuteAsync(await PlanAsync([_company.ItOu, _company.JanKowalski], new SetValuesOperation(Attr.Description, ["notatka"]), Protect()));

        var rollback = new RollbackPlanner().CreateRollbackPlan(result);

        var container = PlanOf(rollback, _company.ItOu);
        Assert.Equal([false, false, true], container.Changes.Select(c => c.IsParentEntry));
        Assert.Same(container.ParentProtection!.EntryStep, container.Changes[2]);
        Assert.True(container.ParentProtection.RemovesEntry);
        Assert.Equal([ChangeAction.ModifySecurity, ChangeAction.Modify], container.WithoutParentEntry()!.Changes.Select(c => c.Action));
        await ExecuteAsync(rollback);
        Assert.False(DeniesChildDelete(_company.ItOu));
        Assert.Equal(PermissionOptionState.Off, await ProtectionAsync(_company.ItOu));
        Assert.Empty(Session.GetValues(_company.ItOu, Attr.Description));
    }

    [Fact]
    public async Task Rollback_OfTheRollbackPutsTheContainerFirstAgain()
    {
        var first = await ExecuteAsync(await PlanAsync([_company.JanKowalski], Protect()));
        var undone = await ExecuteAsync(new RollbackPlanner().CreateRollbackPlan(first));

        var redo = new RollbackPlanner().CreateRollbackPlan(undone);

        Assert.Equal([_company.ItOu, _company.JanKowalski], redo.Objects.Select(o => o.DistinguishedName));
        Assert.False(redo.Objects[0].ParentProtection!.RemovesEntry);
        await ExecuteAsync(redo);
        Assert.Equal(PermissionOptionState.On, await ProtectionAsync(_company.JanKowalski));
    }

    [Fact]
    public async Task Manager_ThatCannotBeReadMayKeepTheEntry_AndThePlanSaysSo()
    {
        var group = _sample.ManagedGroup;
        await ExecuteAsync(await PlanAsync([group], ManagerWrites()));
        Session.SetValues(group, Attr.ManagedBy, "CN=Gone,OU=IT,DC=contoso,DC=test");

        var off = PlanOf(await PlanAsync([group], ManagerWrites(false)), group);

        Assert.Empty(off.Changes);
        var warning = Assert.Single(off.Issues, i => i.Code == IssueCodes.GroupManagerEntryMayRemain);
        Assert.Equal((IssueSeverity.Warning, "Gone"), (warning.Severity, (string)warning.Arguments[0]));
        Assert.DoesNotContain(off.Issues, i => i.Code == IssueCodes.NoChange);

        // Replaced by someone who can be read: the old entry cannot be named either way.
        var moved = PlanOf(await PlanAsync([group], new SetValuesOperation(Attr.ManagedBy, [_company.PawelLewandowski]), ManagerWrites()), group);
        Assert.Contains(IssueCodes.GroupManagerEntryMayRemain, Warnings(moved));
        Assert.Contains(moved.Changes, c => c.Action == ChangeAction.ModifySecurity);
    }

    private sealed class SynchronousProgress(Action<BatchProgress> report) : IProgress<BatchProgress>
    {
        public void Report(BatchProgress value) => report(value);
    }
}
