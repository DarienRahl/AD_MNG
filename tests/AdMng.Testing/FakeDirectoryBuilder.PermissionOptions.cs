using AdMng.Core.ActiveDirectory;
using AdMng.Core.Model;
using AdMng.Core.Security;

namespace AdMng.Testing;

/// <summary>
/// Descriptors for the permission-based account options (docs/dev/p5-acl.md): the DACL an object of a class starts with
/// (the class defaultSecurityDescriptor of <see cref="DefaultSecurityDescriptors"/>, so a user has the change password
/// entries of SELF and Everyone, plus one inherited ACE), and a managed group on the sample company.
/// </summary>
public sealed partial class FakeDirectoryBuilder
{
    private const string ContactDefaultDacl =
        "D:(A;;RPWPCRCCDCLCLORCWOWDSDDTSW;;;DA)(A;;RPWPCRCCDCLCLORCWOWDSDDTSW;;;SY)(A;;RPLCLORC;;;AU)";

    /// <summary>The inherited ACE of <see cref="DefaultDacl"/>: full control of Domain Admins from above.</summary>
    public FakeAce InheritedAdminsAce => new(
        FakeAce.AccessAllowed,
        SecurityDescriptorAce.InheritedFlag | SecurityDescriptorAce.ContainerInheritFlag,
        DirectoryAccessMask.FullControl,
        $"{DomainSid}-{WellKnownRids.DomainAdmins}");

    /// <summary>The DACL an object of <paramref name="kind"/> starts with: the class default, then the inherited ACE.</summary>
    public IReadOnlyList<FakeAce> DefaultDacl(ObjectKind kind)
    {
        var sddl = kind switch
        {
            ObjectKind.User or ObjectKind.InetOrgPerson => DefaultSecurityDescriptors[ObjectClasses.User],
            ObjectKind.Computer => DefaultSecurityDescriptors[ObjectClasses.Computer],
            ObjectKind.Group => DefaultSecurityDescriptors[ObjectClasses.Group],
            ObjectKind.OrganizationalUnit => DefaultSecurityDescriptors[ObjectClasses.OrganizationalUnit],
            ObjectKind.Domain => DefaultSecurityDescriptors["domainDNS"],
            ObjectKind.Contact => ContactDefaultDacl,
            _ => DefaultSecurityDescriptors[ObjectClasses.Container],
        };
        return
        [
            .. Sddl.ParseDacl(sddl, DomainSid).Select(a => new FakeAce(a.Type, a.Flags, a.Mask, a.Sid, a.ObjectType, a.InheritedObjectType)),
            InheritedAdminsAce,
        ];
    }

    /// <summary>Gives each object the <see cref="DefaultDacl"/> of its class (owner and group: Domain Admins).</summary>
    public void SetDefaultDacls(params string[] distinguishedNames)
    {
        var admins = $"{DomainSid}-{WellKnownRids.DomainAdmins}";
        foreach (var dn in distinguishedNames)
        {
            var kind = ObjectKinds.FromObjectClasses(Session.GetValues(dn, Attr.ObjectClass).OfType<string>());
            SetSecurityDescriptor(dn, admins, DefaultDacl(kind));
        }
    }

    /// <summary>
    /// Default DACLs on the domain head, CN=Users and every object of <paramref name="company"/>, and Jan Kowalski as the
    /// manager (<c>managedBy</c>) of GG_IT.
    /// </summary>
    public PermissionOptionSample AddPermissionOptionSample(SampleCompany company)
    {
        ArgumentNullException.ThrowIfNull(company);
        SetDefaultDacls(
            DomainDn, UsersDn,
            company.CompanyOu, company.EmployeesOu, company.ItOu, company.AccountingOu, company.SalesOu, company.ComputersOu, company.GroupsOu,
            company.JanKowalski, company.LukaszWisniewski, company.MalgorzataWojcik, company.GrazynaDabrowska, company.ZbigniewKazmierczak,
            company.PawelLewandowski, company.ZanetaSzymanska, company.BartlomiejKozlowski,
            company.Computer1, company.Computer2, company.Laptop,
            company.GroupIt, company.GroupAccounting, company.GroupSales, company.GroupAll);
        Session.SetValues(company.GroupIt, Attr.ManagedBy, company.JanKowalski);
        return new PermissionOptionSample(company.GroupIt, company.JanKowalski);
    }
}

/// <summary>DNs of <see cref="FakeDirectoryBuilder.AddPermissionOptionSample"/>.</summary>
public sealed record PermissionOptionSample(string ManagedGroup, string Manager);
