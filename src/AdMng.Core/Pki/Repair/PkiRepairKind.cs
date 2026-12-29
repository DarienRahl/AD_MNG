namespace AdMng.Core.Pki.Repair;

/// <summary>
/// A repair of one certificate template (docs/dev/p3-pki-remediation.md 1; <c>PkiRepair.Kind.&lt;PkiRepairKind&gt;</c>).
/// Every repair writes the template object in the configuration partition and nothing else.
/// </summary>
public enum PkiRepairKind
{
    /// <summary>Sets <c>CT_FLAG_PEND_ALL_REQUESTS</c> in <c>msPKI-Enrollment-Flag</c>: a CA certificate manager approves each request.</summary>
    RequireManagerApproval,

    /// <summary>
    /// Clears the two "enrollee supplies subject" bits of <c>msPKI-Certificate-Name-Flag</c> and, when no subject source is
    /// left, adds one from Active Directory.
    /// </summary>
    ClearSubjectFromRequest,

    /// <summary>Clears <c>CT_FLAG_NO_SECURITY_EXTENSION</c> in <c>msPKI-Enrollment-Flag</c> (ESC9).</summary>
    ClearNoSecurityExtension,

    /// <summary>Requires one signature of an enrollment agent (<c>msPKI-RA-Signature</c>, Certificate Request Agent).</summary>
    RequireAuthorizedSignature,

    /// <summary>Takes Enroll and Autoenroll from the chosen principals in the DACL.</summary>
    RemoveEnrollmentRights,

    /// <summary>Takes the rights that change or delete the template from the chosen principals in the DACL.</summary>
    RemoveWriteRights,
}

/// <summary>Why a repair is not available (<c>PkiRepair.Blocker.&lt;PkiRepairBlocker&gt;</c>).</summary>
public enum PkiRepairBlocker
{
    /// <summary>It is available.</summary>
    None,

    /// <summary>The template is already as the repair would leave it.</summary>
    AlreadySet,

    /// <summary>
    /// The schema version does not allow the change: version 1 keeps its settings as <c>certtmpl.msc</c> does, and an
    /// authorized signature is added to schema 2 only.
    /// </summary>
    TemplateVersion,

    /// <summary>The template already names a policy an authorized signature must carry; the program does not rewrite it.</summary>
    ExistingSignaturePolicy,

    /// <summary>Nobody outside Tier 0 holds such a right.</summary>
    NothingToRemove,

    /// <summary>The right comes from inherited or inheriting entries only, which are never edited.</summary>
    InheritedOnly,

    /// <summary>The write right is the ownership only; the owner is never changed (by hand).</summary>
    OwnerOnly,

    /// <summary>The permissions of the template were not returned or cannot be read.</summary>
    PermissionsNotReadable,
}
