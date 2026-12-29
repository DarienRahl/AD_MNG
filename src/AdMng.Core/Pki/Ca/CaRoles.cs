using AdMng.Core.Batch;

namespace AdMng.Core.Pki.Ca;

/// <summary>
/// The operator's roles on a CA as <c>ICertAdminD2::GetMyRoles</c> (MS-CSRA 3.1.4.2.15) returns them – the <c>CA_ACCESS_*</c>
/// bits (docs/dev/p-certificate-services.md 3.5, <i>Roles</i>).
/// </summary>
[Flags]
public enum CaRoles
{
    None = 0,

    /// <summary><c>CA_ACCESS_ADMIN</c> – <i>Manage CA</i> (publishes CRLs).</summary>
    Administrator = 0x1,

    /// <summary><c>CA_ACCESS_OFFICER</c> – <i>Issue and Manage Certificates</i> (approve, deny, revoke, unrevoke).</summary>
    Officer = 0x2,

    /// <summary><c>CA_ACCESS_AUDITOR</c>.</summary>
    Auditor = 0x4,

    /// <summary><c>CA_ACCESS_OPERATOR</c> (backup operator).</summary>
    Operator = 0x8,

    /// <summary><c>CA_ACCESS_READ</c>.</summary>
    Read = 0x100,

    /// <summary><c>CA_ACCESS_ENROLL</c>.</summary>
    Enroll = 0x200,
}

/// <summary>
/// Which roles an operation needs (3.5): the views need <i>Read</i>, which <i>Enroll</i>, <i>Officer</i> and <i>Administrator</i>
/// imply (MS-CSRA, permissions); approve, deny, revoke and unrevoke need <i>Officer</i>; publishing a CRL needs
/// <i>Administrator</i>; issuance needs <i>Enroll</i> (<i>Request Certificates</i>) on the CA – a permission of its own that the CA
/// checks on every submit and that <i>Officer</i> or <i>Administrator</i> do not imply (the template's right is the CA's check).
/// Actions the operator may not run are disabled with the reason. Pure.
/// </summary>
public static class CaPermissions
{
    /// <summary>The roles that let the operator read the database views.</summary>
    public const CaRoles ReadRoles = CaRoles.Read | CaRoles.Enroll | CaRoles.Officer | CaRoles.Administrator;

    /// <summary>The operator may read the views.</summary>
    public static bool CanReadDatabase(CaRoles roles) => (roles & ReadRoles) != 0;

    /// <summary>The role a CA plan action needs; <see cref="CaRoles.None"/> for an action that is no CA action.</summary>
    public static CaRoles Required(ChangeAction action) => action switch
    {
        ChangeAction.IssueCertificate or ChangeAction.SubmitCertificateRequest => CaRoles.Enroll,
        ChangeAction.ApproveCertificateRequest or ChangeAction.DenyCertificateRequest
            or ChangeAction.RevokeCertificate or ChangeAction.UnrevokeCertificate => CaRoles.Officer,
        ChangeAction.PublishCrl => CaRoles.Administrator,
        _ => CaRoles.None,
    };

    /// <summary>The operator's roles include the one <paramref name="action"/> needs (<see cref="Required"/>; issuance: the <i>Enroll</i> bit itself).</summary>
    public static bool Allows(CaRoles roles, ChangeAction action) => Required(action) switch
    {
        CaRoles.None => false,
        var required => (roles & required) == required,
    };
}
