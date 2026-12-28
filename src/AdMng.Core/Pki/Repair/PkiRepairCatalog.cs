using AdMng.Core.PrivilegedAccess;

namespace AdMng.Core.Pki.Repair;

/// <summary>
/// Which repairs a finding offers and whom a DACL repair can take rights from (docs/dev/p3-pki-remediation.md 1, 3.4), pure:
/// the finding, the template as the review read it and its DACL. The planner decides again on the template it reads live.
/// </summary>
public static class PkiRepairCatalog
{
    private static readonly PkiRepairKind[] SubjectFromRequest =
    [
        PkiRepairKind.RequireManagerApproval, PkiRepairKind.ClearSubjectFromRequest,
        PkiRepairKind.RequireAuthorizedSignature, PkiRepairKind.RemoveEnrollmentRights,
    ];

    private static readonly PkiRepairKind[] AnyPurpose =
        [PkiRepairKind.RequireManagerApproval, PkiRepairKind.RequireAuthorizedSignature, PkiRepairKind.RemoveEnrollmentRights];

    private static readonly PkiRepairKind[] EnrollmentAgent =
        [PkiRepairKind.RequireManagerApproval, PkiRepairKind.RemoveEnrollmentRights];

    private static readonly PkiRepairKind[] Writeable = [PkiRepairKind.RemoveWriteRights];

    private static readonly PkiRepairKind[] NoSecurityExtension =
        [PkiRepairKind.ClearNoSecurityExtension, PkiRepairKind.RemoveEnrollmentRights, PkiRepairKind.RequireManagerApproval];

    private static readonly PkiRepairKind[] LinkedPolicy =
        [PkiRepairKind.RemoveEnrollmentRights, PkiRepairKind.RequireManagerApproval];

    private static readonly PkiRepairKind[] Version1 =
        [PkiRepairKind.RemoveEnrollmentRights, PkiRepairKind.RequireManagerApproval, PkiRepairKind.ClearSubjectFromRequest];

    /// <summary>
    /// The repairs of a finding code, in the order the dialog lists them; empty for a finding the program cannot repair
    /// (ESC5 and ESC14: other objects; docs/dev/p3-pki-remediation.md 2).
    /// </summary>
    public static IReadOnlyList<PkiRepairKind> KindsFor(string findingCode) => findingCode switch
    {
        PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth or PkiFindingCodes.EnrolleeSuppliesSubjectServerAuth => SubjectFromRequest,
        PkiFindingCodes.AnyPurposeOrNoEku => AnyPurpose,
        PkiFindingCodes.EnrollmentAgentTemplate or PkiFindingCodes.EnrollmentAgentTargetTemplate => EnrollmentAgent,
        PkiFindingCodes.TemplateWriteable => Writeable,
        PkiFindingCodes.NoSecurityExtensionClientAuth => NoSecurityExtension,
        PkiFindingCodes.IssuancePolicyLinkedToGroup => LinkedPolicy,
        PkiFindingCodes.SchemaV1EnrolleeSuppliesSubject => Version1,
        _ => [],
    };

    /// <summary>The finding is about one certificate template and at least one repair exists for its code.</summary>
    public static bool IsRepairable(PkiFinding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);
        return finding.Area == PkiFindingArea.Template && KindsFor(finding.Code).Count > 0;
    }

    /// <summary>Approval only lowers this finding by one level (ESC9, ESC13, ESC15), so it stays.</summary>
    public static bool ApprovalOnlyLowers(string findingCode) =>
        PkiFindingCodes.All.Any(d => d.Code == findingCode && d.Approval == PkiApprovalEffect.Lowers);

    /// <summary>
    /// The repairs of <paramref name="finding"/> on <paramref name="template"/>: each with the reason it is not available, and
    /// for the two DACL repairs the principals outside Tier 0 that hold an entry to edit (their names and account counts from
    /// the finding, else from the group graph). Empty when the finding is not repairable.
    /// </summary>
    public static IReadOnlyList<PkiRepairOffer> Offers(
        PkiFinding finding, CertificateTemplate template, AclObjectTypes types, PrincipalClassifier classifier)
    {
        ArgumentNullException.ThrowIfNull(finding);
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(types);
        ArgumentNullException.ThrowIfNull(classifier);
        if (!IsRepairable(finding))
        {
            return [];
        }

        var dacl = PkiRepairDacl.Read(template.SecurityDescriptor, types);
        var lowers = ApprovalOnlyLowers(finding.Code);
        return [.. KindsFor(finding.Code).Select(kind => Offer(kind, finding, template, dacl, classifier, lowers))];
    }

    private static PkiRepairOffer Offer(
        PkiRepairKind kind, PkiFinding finding, CertificateTemplate template, PkiRepairDacl? dacl, PrincipalClassifier classifier, bool lowers)
    {
        // Without the permissions nothing can be planned: the planner needs them for the impact of every repair.
        var blocker = dacl is null ? PkiRepairBlocker.PermissionsNotReadable
            : PkiRepairRules.IsDaclRepair(kind) ? dacl.Blocker(kind, classifier)
            : PkiRepairRules.SettingsBlocker(kind, template);
        return new PkiRepairOffer(kind, blocker)
        {
            LowersOnly = lowers && kind == PkiRepairKind.RequireManagerApproval,
            Trustees = dacl is not null && blocker == PkiRepairBlocker.None && PkiRepairRules.IsDaclRepair(kind)
                ? [.. dacl.Candidates(kind, classifier).Select(sid => Trustee(sid, finding, classifier))]
                : [],
        };
    }

    private static PkiRepairTrustee Trustee(string sid, PkiFinding finding, PrincipalClassifier classifier)
    {
        var principal = finding.Principals.FirstOrDefault(p => string.Equals(p.Sid, sid, StringComparison.OrdinalIgnoreCase));
        return new PkiRepairTrustee(sid, principal?.Name ?? classifier.NameOf(sid), classifier.Classify(sid), principal?.AccountCount ?? -1);
    }
}
