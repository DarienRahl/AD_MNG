using AdMng.Core.ActiveDirectory;
using AdMng.Core.Security;

namespace AdMng.Testing;

/// <summary>
/// Data for the delegation review and the Delegate Control wizard (docs/dev/p6-delegation.md): the default DACLs of the
/// permission-option sample with delegations, a deny, an owner, a protected OU, a provisioning entry, an inherited entry
/// from above and a few entries the planner must not remove.
/// </summary>
public sealed partial class FakeDirectoryBuilder
{
    /// <summary>
    /// <see cref="AddAclDefinitions"/> and <see cref="AddPermissionOptionSample"/>, then:
    /// <list type="bullet">
    /// <item>OU=Firma: reset password and write <c>pwdLastSet</c> on users for GG_Helpdesk, inherited by OU=Pracownicy
    /// below it; a deny of write <c>gPLink</c> for SYSTEM;</item>
    /// <item>OU=Pracownicy: the entry that protects OU=IT (deny delete child for Everyone);</item>
    /// <item>OU=IT: protected from deletion, owner Jan Kowalski;</item>
    /// <item>OU=Grupy: write <c>gPLink</c> for Everyone (a trustee that is not a domain SID);</item>
    /// <item>OU=Sprzedaż: a conditional entry and an entry with an audit flag for GG_Helpdesk;</item>
    /// <item>OU=Domain Controllers: full control for GG_Helpdesk (Tier 0);</item>
    /// <item>CN=Users: Account Operators create users (provisioning);</item>
    /// <item>GG_IT (managed by Jan Kowalski): write <c>member</c> for him (managed);</item>
    /// <item>Jan Kowalski: full control for GG_Helpdesk (an object that only <em>All objects</em> reads).</item>
    /// </list>
    /// </summary>
    public DelegationSample AddDelegationSample(SampleCompany company)
    {
        ArgumentNullException.ThrowIfNull(company);
        AddAclDefinitions();
        AddPermissionOptionSample(company);
        var helpdeskSid = NextSid();
        var helpdesk = AddGroup("GG_Helpdesk", company.GroupsOu, attributes: new Dictionary<string, object?>
        {
            [Attr.ObjectSid] = helpdeskSid,
        });
        SetDefaultDacls(helpdesk, ComputersDn, DomainControllersDn, BuiltinDn);

        const byte descendants = SecurityDescriptorAce.ContainerInheritFlag | SecurityDescriptorAce.InheritOnlyFlag;
        var janSid = SidOf(company.JanKowalski);
        var user = AclGuids.User;
        var gpLink = SchemaIds.GpLink;

        FakeAce[] reset =
        [
            new(FakeAce.AccessAllowedObject, descendants, 0x100, helpdeskSid, AclGuids.ForceChangePassword, user),
            new(FakeAce.AccessAllowedObject, descendants, 0x30, helpdeskSid, SchemaIds.PwdLastSet, user),
        ];
        AddExplicitAces(company.CompanyOu, reset);
        AddExplicitAces(company.CompanyOu, new FakeAce(FakeAce.AccessDeniedObject, 0, 0x20, "S-1-5-18", gpLink));
        AddExplicitAces(company.EmployeesOu,
            [.. reset.Select(a => a with { Flags = (byte)(a.Flags | SecurityDescriptorAce.InheritedFlag) })]);
        AddExplicitAces(company.EmployeesOu, new FakeAce(FakeAce.AccessDenied, 0, DirectoryAccessMask.DeleteChild, "S-1-1-0"));
        AddExplicitAces(company.ItOu, new FakeAce(FakeAce.AccessDenied, 0, DirectoryAccessMask.Delete | DirectoryAccessMask.DeleteTree, "S-1-1-0"));
        SetDescriptorOwner(company.ItOu, janSid);
        AddExplicitAces(company.GroupsOu, new FakeAce(FakeAce.AccessAllowedObject, SecurityDescriptorAce.ContainerInheritFlag, 0x30, "S-1-1-0", gpLink));
        AddExplicitAces(
            company.SalesOu,
            new FakeAce(0x09, 0, DirectoryAccessMask.ReadProperty, helpdeskSid),
            new FakeAce(FakeAce.AccessAllowed, 0x40, DirectoryAccessMask.ListChildren, helpdeskSid));
        AddExplicitAces(DomainControllersDn, new FakeAce(FakeAce.AccessAllowed, 0, DirectoryAccessMask.FullControl, helpdeskSid));
        AddExplicitAces(UsersDn, new FakeAce(FakeAce.AccessAllowedObject, 0, 0x3, "S-1-5-32-548", user));
        AddExplicitAces(company.GroupIt, new FakeAce(FakeAce.AccessAllowedObject, 0, DirectoryAccessMask.WriteProperty, janSid, SchemaIds.Member));
        AddExplicitAces(company.JanKowalski, new FakeAce(FakeAce.AccessAllowed, 0, DirectoryAccessMask.FullControl, helpdeskSid));
        return new DelegationSample(helpdesk, helpdeskSid, janSid);
    }

    /// <summary>Appends entries to the DACL of an object (before its inherited ones), keeping its owner.</summary>
    public void AddExplicitAces(string distinguishedName, params FakeAce[] aces)
    {
        var (owner, existing) = ReadDescriptor(distinguishedName);
        var explicitAces = existing.Where(a => (a.Flags & SecurityDescriptorAce.InheritedFlag) == 0).ToList();
        var inherited = existing.Where(a => (a.Flags & SecurityDescriptorAce.InheritedFlag) != 0).ToList();
        SetSecurityDescriptor(distinguishedName, owner, [.. explicitAces, .. aces, .. inherited]);
    }

    /// <summary>Sets the owner of an object, keeping its DACL.</summary>
    public void SetDescriptorOwner(string distinguishedName, string ownerSid)
    {
        var (_, aces) = ReadDescriptor(distinguishedName);
        SetSecurityDescriptor(distinguishedName, ownerSid, aces);
    }

    private (string Owner, IReadOnlyList<FakeAce> Aces) ReadDescriptor(string distinguishedName)
    {
        var bytes = (byte[])Session.Snapshot(distinguishedName)!.Attributes[Attr.NtSecurityDescriptor][0];
        if (!SecurityDescriptorSummary.TryParse(bytes, out var summary))
        {
            throw new InvalidOperationException($"The descriptor of {distinguishedName} cannot be read.");
        }

        return (
            summary!.Owner ?? $"{DomainSid}-{WellKnownRids.DomainAdmins}",
            [.. summary.Aces.Select(a => new FakeAce(a.Type, a.Flags, a.Mask, a.Sid, a.ObjectType, a.InheritedObjectType))]);
    }
}

/// <summary>What <see cref="FakeDirectoryBuilder.AddDelegationSample"/> added.</summary>
/// <param name="Helpdesk">The DN of GG_Helpdesk.</param>
/// <param name="HelpdeskSid">Its SID.</param>
/// <param name="JanSid">Jan Kowalski's SID (owner of OU=IT, manager of GG_IT).</param>
public sealed record DelegationSample(string Helpdesk, string HelpdeskSid, string JanSid);
