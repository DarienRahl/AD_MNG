using AdMng.Core.ActiveDirectory;
using AdMng.Core.Security;
using AdMng.Testing;

namespace AdMng.Core.Tests.Security;

/// <summary>The ACEs, states and deltas of the permission-based account options (docs/dev/p5-acl.md section 2).</summary>
public class PermissionOptionRulesTests
{
    private const string DomainSid = FakeDirectorySession.DefaultDomainSid;
    private const byte Ci = SecurityDescriptorAce.ContainerInheritFlag;
    private const byte Io = SecurityDescriptorAce.InheritOnlyFlag;
    private static readonly string Manager = $"{DomainSid}-1300";
    private static readonly string Other = $"{DomainSid}-1301";
    private static readonly Guid ChangePassword = ExtendedRights.ChangePassword;
    private static readonly Guid Member = PermissionOptionRules.MemberAttribute;

    private static readonly FakeAce DenyProtect = new(FakeAce.AccessDenied, 0, 0x10040, "S-1-1-0");
    private static readonly FakeAce DenyChildren = new(FakeAce.AccessDenied, 0, 0x2, "S-1-1-0");
    private static readonly FakeAce AllowSelf = new(FakeAce.AccessAllowedObject, 0, 0x100, "S-1-5-10", ExtendedRights.ChangePassword);
    private static readonly FakeAce AllowEveryone = new(FakeAce.AccessAllowedObject, 0, 0x100, "S-1-1-0", ExtendedRights.ChangePassword);
    private static readonly FakeAce DenySelf = new(FakeAce.AccessDeniedObject, 0, 0x100, "S-1-5-10", ExtendedRights.ChangePassword);
    private static readonly FakeAce DenyEveryone = new(FakeAce.AccessDeniedObject, 0, 0x100, "S-1-1-0", ExtendedRights.ChangePassword);
    private static readonly FakeAce ManagerWrites = new(FakeAce.AccessAllowedObject, 0, 0x20, Manager, PermissionOptionRules.MemberAttribute);
    private static readonly FakeAce AdminsFull = FakeAce.FullControl($"{DomainSid}-512");

    private static byte[] Descriptor(params FakeAce[] aces) => FakeSecurityDescriptor.Build($"{DomainSid}-512", $"{DomainSid}-512", aces);

    private static IReadOnlyList<AceSpec> Dacl(params FakeAce[] aces)
    {
        Assert.True(DaclEditor.TryReadExplicit(Descriptor(aces), out var specs));
        return specs;
    }

    [Fact]
    public void Protection_DeniesDeleteAndDeleteSubtree_AndOnTheParentDeleteAllChildren()
    {
        var onObject = Assert.Single(PermissionOptionRules.ForObject(PermissionOption.ProtectFromDeletion, enabled: true));
        Assert.Equal(new AceRequirement(AceQualifier.Deny, "S-1-1-0", null, 0x10040, Present: true), onObject);
        var onParent = Assert.Single(PermissionOptionRules.ForParent(PermissionOption.ProtectFromDeletion, enabled: true));
        Assert.Equal(new AceRequirement(AceQualifier.Deny, "S-1-1-0", null, 0x2, Present: true), onParent);

        Assert.False(Assert.Single(PermissionOptionRules.ForObject(PermissionOption.ProtectFromDeletion, enabled: false)).Present);
        Assert.Empty(PermissionOptionRules.ForParent(PermissionOption.ProtectFromDeletion, enabled: false));
        Assert.Empty(PermissionOptionRules.ForParent(PermissionOption.CannotChangePassword, enabled: true));
    }

    [Fact]
    public void CannotChangePassword_IsTwoDenyEntries_WithoutTheDefaultAllowEntries()
    {
        var on = PermissionOptionRules.ForObject(PermissionOption.CannotChangePassword, enabled: true);
        Assert.Equal(
            [
                new AceRequirement(AceQualifier.Deny, "S-1-5-10", ChangePassword, 0x100, true),
                new AceRequirement(AceQualifier.Deny, "S-1-1-0", ChangePassword, 0x100, true),
                new AceRequirement(AceQualifier.Allow, "S-1-5-10", ChangePassword, 0x100, false),
                new AceRequirement(AceQualifier.Allow, "S-1-1-0", ChangePassword, 0x100, false),
            ],
            on);

        var off = PermissionOptionRules.ForObject(PermissionOption.CannotChangePassword, enabled: false);
        Assert.Equal([false, false, true, true], off.Select(r => r.Present));
    }

    [Fact]
    public void ManagerOption_IsWritePropertyOnMemberForTheManager()
    {
        var requirement = Assert.Single(PermissionOptionRules.ForObject(PermissionOption.ManagerCanUpdateMembership, true, Manager, "Jan Kowalski"));

        Assert.Equal((AceQualifier.Allow, Manager, (Guid?)Member, 0x20, true), (requirement.Qualifier, requirement.TrusteeSid, requirement.ObjectType, requirement.Mask, requirement.Present));
        Assert.Equal("Jan Kowalski", requirement.TrusteeName);
        Assert.Throws<ArgumentNullException>(() => PermissionOptionRules.ForObject(PermissionOption.ManagerCanUpdateMembership, true));
        Assert.DoesNotContain("Jan", requirement.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Manager, requirement.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ProtectionState_NeedsBothRightsAndTheParentEntry()
    {
        var parent = Dacl(AdminsFull, DenyChildren);
        var plainParent = Dacl(AdminsFull);
        PermissionOptionValue State(IReadOnlyList<AceSpec> dacl, IReadOnlyList<AceSpec>? from) =>
            PermissionOptionRules.Evaluate(PermissionOption.ProtectFromDeletion, dacl, from);

        Assert.Equal(PermissionOptionValue.On, State(Dacl(DenyProtect, AdminsFull), parent));
        Assert.Equal(PermissionOptionValue.Partial(PermissionOptionReason.ParentEntryMissing), State(Dacl(DenyProtect, AdminsFull), plainParent));
        Assert.Equal(PermissionOptionValue.Unreadable(PermissionOptionReason.ParentNotReadable), State(Dacl(DenyProtect, AdminsFull), null));
        Assert.Equal(PermissionOptionValue.Partial(PermissionOptionReason.RightMissing),
            State(Dacl(new FakeAce(FakeAce.AccessDenied, 0, 0x10000, "S-1-1-0")), parent));
        Assert.Equal(PermissionOptionValue.Off, State(Dacl(AdminsFull), parent)); // the parent's entry alone says nothing
        Assert.Equal(PermissionOptionValue.Off, State(Dacl(AdminsFull), null));
    }

    [Fact]
    public void ProtectionState_CountsMergedAndGenericAndSplitEntries_NotOthers()
    {
        var parent = Dacl(new FakeAce(FakeAce.AccessDenied, 0, 0x10042, "S-1-1-0")); // merged with its own protection
        PermissionOptionState On(params FakeAce[] aces) => PermissionOptionRules.Evaluate(PermissionOption.ProtectFromDeletion, Dacl(aces), parent).State;

        Assert.Equal(PermissionOptionState.On, On(new FakeAce(FakeAce.AccessDenied, 0, 0x10042, "S-1-1-0")));
        Assert.Equal(PermissionOptionState.On, On(new FakeAce(FakeAce.AccessDenied, 0, 0x10000000, "S-1-1-0"))); // GENERIC_ALL
        Assert.Equal(PermissionOptionState.On, On(new FakeAce(FakeAce.AccessDenied, 0, 0x10000, "S-1-1-0"), new FakeAce(FakeAce.AccessDenied, 0, 0x40, "S-1-1-0")));
        Assert.Equal(PermissionOptionState.On, On(new FakeAce(FakeAce.AccessDenied, Ci, 0x10040, "S-1-1-0"))); // applies to the object too

        Assert.Equal(PermissionOptionState.Off, On(new FakeAce(FakeAce.AccessDenied, Ci | Io, 0x10040, "S-1-1-0"))); // children only
        Assert.Equal(PermissionOptionState.Off, On(new FakeAce(FakeAce.AccessDenied, SecurityDescriptorAce.InheritedFlag, 0x10040, "S-1-1-0")));
        Assert.Equal(PermissionOptionState.Off, On(new FakeAce(FakeAce.AccessAllowed, 0, 0x10040, "S-1-1-0")));
        Assert.Equal(PermissionOptionState.Off, On(new FakeAce(FakeAce.AccessDenied, 0, 0x10040, "S-1-5-11"))); // not Everyone
    }

    [Fact]
    public void PasswordState_OfOneDenyEntryIsPartial()
    {
        PermissionOptionValue State(params FakeAce[] aces) => PermissionOptionRules.Evaluate(PermissionOption.CannotChangePassword, Dacl(aces));

        Assert.Equal(PermissionOptionValue.On, State(DenySelf, DenyEveryone, AllowSelf));
        Assert.Equal(PermissionOptionValue.Partial(PermissionOptionReason.OneOfTwoEntries), State(DenySelf, AllowEveryone));
        Assert.Equal(PermissionOptionValue.Partial(PermissionOptionReason.OneOfTwoEntries), State(DenyEveryone, AllowSelf));
        Assert.Equal(PermissionOptionValue.Off, State(AllowSelf, AllowEveryone));
        Assert.Equal(PermissionOptionValue.Off, State(AdminsFull)); // no entry at all: ADUC's box is empty too
    }

    [Fact]
    public void ManagerState_IsTheEntryForThisManager()
    {
        PermissionOptionState State(params FakeAce[] aces) =>
            PermissionOptionRules.Evaluate(PermissionOption.ManagerCanUpdateMembership, Dacl(aces), managerSid: Manager).State;

        Assert.Equal(PermissionOptionState.On, State(ManagerWrites));
        Assert.Equal(PermissionOptionState.On, State(ManagerWrites with { Mask = 0x30 }));
        Assert.Equal(PermissionOptionState.Off, State(ManagerWrites with { Sid = Other }));
        Assert.Equal(PermissionOptionState.Off, State(ManagerWrites with { ObjectType = ExtendedRights.ResetPassword }));
        Assert.Equal(PermissionOptionState.Off, State(FakeAce.FullControl(Manager))); // another delegation, not this option
    }

    [Fact]
    public void Delta_ProtectOff_KeepsTheOtherRightsOfAMergedEntry()
    {
        var merged = new FakeAce(FakeAce.AccessDenied, 0, 0x10042, "S-1-1-0");

        var delta = PermissionOptionRules.Delta(Descriptor(merged, AdminsFull), PermissionOptionRules.ForObject(PermissionOption.ProtectFromDeletion, false));

        Assert.True(delta.KeepsOrder);
        Assert.Equal(0x10042, Assert.Single(delta.Removed).Mask);
        Assert.Equal(0x2, Assert.Single(delta.Added).Mask);
        Assert.Equal(2, delta.PlannedFrom.Count);
    }

    [Fact]
    public void Delta_AGenericAllDeny_KeepsEveryOtherRight()
    {
        var delta = PermissionOptionRules.Delta(
            Descriptor(new FakeAce(FakeAce.AccessDenied, 0, 0x10000000, "S-1-1-0")),
            PermissionOptionRules.ForObject(PermissionOption.ProtectFromDeletion, false));

        Assert.Equal(DirectoryAccessMask.FullControl & ~0x10040, Assert.Single(delta.Added).Mask);
    }

    [Fact]
    public void Delta_NeverEditsAnInheritingEntry()
    {
        var inheriting = new FakeAce(FakeAce.AccessDenied, Ci, 0x10040, "S-1-1-0");
        var requirements = PermissionOptionRules.ForObject(PermissionOption.ProtectFromDeletion, false);

        var delta = PermissionOptionRules.Delta(Descriptor(inheriting), requirements);

        Assert.True(delta.IsEmpty);
        Assert.False(PermissionOptionRules.IsSatisfied(Dacl(inheriting), requirements[0]));
    }

    [Fact]
    public void Delta_PasswordOnAndOff_TurnsTheEntriesOver()
    {
        var start = Descriptor(AllowSelf, AdminsFull, AllowEveryone);

        var on = PermissionOptionRules.Delta(start, PermissionOptionRules.ForObject(PermissionOption.CannotChangePassword, true));
        Assert.Equal(["S-1-5-10", "S-1-1-0"], on.Removed.Select(a => a.TrusteeSid));
        Assert.Equal([AceQualifier.Deny, AceQualifier.Deny], on.Added.Select(a => a.Qualifier));
        var protectedDescriptor = DaclEditor.Apply(start, on).Descriptor;

        var off = PermissionOptionRules.Delta(protectedDescriptor, PermissionOptionRules.ForObject(PermissionOption.CannotChangePassword, false));
        Assert.All(off.Removed, a => Assert.Equal(AceQualifier.Deny, a.Qualifier));
        Assert.All(off.Added, a => Assert.Equal(AceQualifier.Allow, a.Qualifier));
        Assert.Equal((2, 2), (off.Removed.Count, off.Added.Count));
    }

    [Fact]
    public void Delta_IsEmptyWhenTheDaclIsAlreadyThere_AndNamesTheManager()
    {
        var on = PermissionOptionRules.ForObject(PermissionOption.ManagerCanUpdateMembership, true, Manager, "Żaneta Szymańska");
        Assert.True(PermissionOptionRules.Delta(Descriptor(ManagerWrites), on).IsEmpty);

        var added = Assert.Single(PermissionOptionRules.Delta(Descriptor(AdminsFull), on).Added);
        Assert.Equal("Żaneta Szymańska", added.TrusteeName);

        var off = PermissionOptionRules.Delta(
            Descriptor(ManagerWrites with { Mask = 0x30 }),
            PermissionOptionRules.ForObject(PermissionOption.ManagerCanUpdateMembership, false, Manager, "Żaneta Szymańska"));
        Assert.Equal("Żaneta Szymańska", Assert.Single(off.Removed).TrusteeName);
        Assert.Equal(0x10, Assert.Single(off.Added).Mask); // read property stays
    }

    [Fact]
    public void Delta_OfADescriptorWithoutDaclThrows()
    {
        var noDacl = SecurityDescriptorWriter.Build(0, "S-1-5-18", null, null);

        Assert.Throws<FormatException>(() => PermissionOptionRules.Delta(noDacl, PermissionOptionRules.ForObject(PermissionOption.ProtectFromDeletion, true)));
    }

    [Theory]
    [InlineData(PermissionOption.CannotChangePassword)]
    [InlineData(PermissionOption.ProtectFromDeletion)]
    public void Apply_KeepingOrder_EqualsTheCanonicalResultForACanonicalDacl(PermissionOption option)
    {
        var start = Descriptor(
            new FakeAce(FakeAce.AccessDenied, 0, 0x100, Other),
            AdminsFull,
            AllowSelf,
            AllowEveryone,
            new FakeAce(FakeAce.AccessAllowed, SecurityDescriptorAce.InheritedFlag, 0x20094, "S-1-5-11"));
        var delta = PermissionOptionRules.Delta(start, PermissionOptionRules.ForObject(option, true));

        var kept = DaclEditor.Apply(start, delta);
        var canonical = DaclEditor.Apply(start, delta with { KeepsOrder = false });

        Assert.Equal(canonical.Descriptor, kept.Descriptor);
        Assert.True(kept.Applied.KeepsOrder);
        Assert.False(canonical.Applied.KeepsOrder);
    }

    [Fact]
    public void Apply_KeepingOrder_LeavesANonCanonicalDaclInItsOrder()
    {
        // Allow before deny, an ACE type the editor does not decode (a callback ACE) and an inherited ACE: nothing moves.
        var callback = new FakeAce(0x09, 0, 0x20, Other);
        var deny = new FakeAce(FakeAce.AccessDenied, 0, 0x40000, Other);
        var inherited = new FakeAce(FakeAce.AccessAllowed, SecurityDescriptorAce.InheritedFlag, 0x20094, "S-1-5-11");
        var start = Descriptor(AllowSelf, callback, deny, AllowEveryone, inherited);
        var change = new AclChange(
            [new AceSpec { Qualifier = AceQualifier.Deny, TrusteeSid = "S-1-1-0", Mask = 0x10040 }, AceSpec.Allow(Manager, 0x20, Member)],
            [])
        { KeepsOrder = true };

        var result = DaclEditor.Apply(start, change);

        Assert.True(SecurityDescriptorSummary.TryParse(start, out var before));
        Assert.True(SecurityDescriptorSummary.TryParse(result.Descriptor, out var after));
        Assert.Equal(
            [
                new SecurityDescriptorAce { Type = 1, Flags = 0, Mask = 0x10040, Sid = "S-1-1-0" }.ToSummaryValue(),
                before!.Aces[0].ToSummaryValue(),
                before.Aces[1].ToSummaryValue(),
                before.Aces[2].ToSummaryValue(),
                before.Aces[3].ToSummaryValue(),
                AceSpec.Allow(Manager, 0x20, Member).ToAce().ToSummaryValue(),
                before.Aces[4].ToSummaryValue(),
            ],
            after!.Aces.Select(a => a.ToSummaryValue()));

        // Without the flag the editor sorts, as before.
        var sorted = DaclEditor.Apply(start, change with { KeepsOrder = false }).Descriptor;
        Assert.True(SecurityDescriptorSummary.TryParse(sorted, out var canonical));
        Assert.Equal(before.Aces[2].ToSummaryValue(), canonical!.Aces[0].ToSummaryValue());
    }

    [Fact]
    public void Apply_KeepingOrder_PutsANewDenyAfterTheLeadingDenies()
    {
        var first = new FakeAce(FakeAce.AccessDenied, 0, 0x40000, Other);
        var second = new FakeAce(FakeAce.AccessDeniedObject, 0, 0x100, Other, ExtendedRights.ResetPassword);
        var late = new FakeAce(FakeAce.AccessDenied, 0, 0x80000, Other);
        var start = Descriptor(first, second, AdminsFull, late);

        var result = DaclEditor.Apply(start, new AclChange([new AceSpec { Qualifier = AceQualifier.Deny, TrusteeSid = "S-1-1-0", Mask = 0x2 }], []) { KeepsOrder = true });

        Assert.True(SecurityDescriptorSummary.TryParse(result.Descriptor, out var after));
        Assert.Equal([Other, Other, "S-1-1-0", $"{DomainSid}-512", Other], after!.Aces.Select(a => a.Sid));
    }

    [Fact]
    public void Inverse_KeepsTheFlag()
    {
        var change = new AclChange([AceSpec.Allow(Manager, 0x20, Member)], []) { KeepsOrder = true };

        Assert.True(change.Inverse().KeepsOrder);
        Assert.False(new AclChange([], []).Inverse().KeepsOrder);
    }

    [Fact]
    public void IsPartitionHead_IsTheDomainAndThePartitionsOnly()
    {
        var info = new FakeDirectoryBuilder().Session.Info;

        Assert.True(PermissionOptionRules.IsPartitionHead(info, info.DefaultNamingContext, Core.Model.ObjectKind.Domain));
        Assert.True(PermissionOptionRules.IsPartitionHead(info, info.ConfigurationNamingContext, Core.Model.ObjectKind.Container));
        Assert.True(PermissionOptionRules.IsPartitionHead(info, info.SchemaNamingContext, Core.Model.ObjectKind.Unknown));
        Assert.False(PermissionOptionRules.IsPartitionHead(info, $"OU=Firma,{info.DefaultNamingContext}", Core.Model.ObjectKind.OrganizationalUnit));
        Assert.False(PermissionOptionRules.IsPartitionHead(info, $"CN=Sites,{info.ConfigurationNamingContext}", Core.Model.ObjectKind.Container));
    }
}
