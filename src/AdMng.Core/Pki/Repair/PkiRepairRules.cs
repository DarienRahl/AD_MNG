using AdMng.Core.Security;

namespace AdMng.Core.Pki.Repair;

/// <summary>
/// The pure rules of the repairs (docs/dev/p3-pki-remediation.md 1 and 3): which settings a repair changes and why it cannot.
/// Shared by the catalogue (offers) and the planner (the live template).
/// </summary>
internal static class PkiRepairRules
{
    /// <summary><c>CT_FLAG_ENROLLEE_SUPPLIES_SUBJECT</c> and <c>CT_FLAG_ENROLLEE_SUPPLIES_SUBJECT_ALT_NAME</c>.</summary>
    public const uint SuppliedSubjectBits = 0x1 | 0x10000;

    /// <summary>Every <c>CT_FLAG_SUBJECT_REQUIRE_*</c> and <c>CT_FLAG_SUBJECT_ALT_REQUIRE_*</c> bit (MS-CRTD 2.28).</summary>
    public const uint SubjectSourceBits = 0xFFC00000;

    /// <summary>A user template without a subject source gets the directory path and the UPN in the SAN (3.2).</summary>
    public const uint UserSubjectSource = 0x80000000 | 0x02000000;

    /// <summary>A computer template gets the DNS name as the common name and in the SAN (3.2).</summary>
    public const uint ComputerSubjectSource = 0x10000000 | 0x08000000;

    /// <summary><c>CT_FLAG_PEND_ALL_REQUESTS</c> of the enrollment flag.</summary>
    public const uint ManagerApprovalBit = 0x2;

    /// <summary><c>CT_FLAG_NO_SECURITY_EXTENSION</c> of the enrollment flag.</summary>
    public const uint NoSecurityExtensionBit = 0x80000;

    /// <summary><c>CT_FLAG_MACHINE_TYPE</c> of the general flags.</summary>
    public const uint MachineTypeBit = 0x40;

    /// <summary>Why a settings repair does not apply to <paramref name="template"/> (the DACL repairs are decided with the DACL).</summary>
    public static PkiRepairBlocker SettingsBlocker(PkiRepairKind kind, CertificateTemplate template) => kind switch
    {
        PkiRepairKind.RequireManagerApproval => template.RequiresManagerApproval ? PkiRepairBlocker.AlreadySet : Version2(template),
        PkiRepairKind.ClearSubjectFromRequest => (template.NameFlag & SuppliedSubjectBits) == 0 ? PkiRepairBlocker.AlreadySet : Version2(template),
        PkiRepairKind.ClearNoSecurityExtension => !template.NoSecurityExtension ? PkiRepairBlocker.AlreadySet : Version2(template),
        PkiRepairKind.RequireAuthorizedSignature => Signature(template),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not a settings repair."),
    };

    /// <summary>The repair edits the DACL.</summary>
    public static bool IsDaclRepair(PkiRepairKind kind) =>
        kind is PkiRepairKind.RemoveEnrollmentRights or PkiRepairKind.RemoveWriteRights;

    /// <summary>
    /// The template as the settings repairs of <paramref name="kinds"/> leave it (DACL repairs are not settings; the security
    /// descriptor is unchanged). The flag values are the unsigned view of the signed integers the directory holds.
    /// </summary>
    public static CertificateTemplate ApplySettings(CertificateTemplate template, IReadOnlyCollection<PkiRepairKind> kinds)
    {
        var nameFlag = template.NameFlag;
        var enrollmentFlag = template.EnrollmentFlag;
        var signatures = template.RaSignatures;
        var policies = template.RaApplicationPolicies;
        if (kinds.Contains(PkiRepairKind.RequireManagerApproval))
        {
            enrollmentFlag |= ManagerApprovalBit;
        }

        if (kinds.Contains(PkiRepairKind.ClearNoSecurityExtension))
        {
            enrollmentFlag &= ~NoSecurityExtensionBit;
        }

        if (kinds.Contains(PkiRepairKind.ClearSubjectFromRequest))
        {
            nameFlag &= ~SuppliedSubjectBits;
            if ((nameFlag & SubjectSourceBits) == 0)
            {
                nameFlag |= (template.GeneralFlag & MachineTypeBit) != 0 ? ComputerSubjectSource : UserSubjectSource;
            }
        }

        if (kinds.Contains(PkiRepairKind.RequireAuthorizedSignature))
        {
            signatures = 1;
            policies = [PkiFlags.CertificateRequestAgent];
        }

        return template with
        {
            NameFlag = nameFlag,
            EnrollmentFlag = enrollmentFlag,
            RaSignatures = signatures,
            RaApplicationPolicies = policies,
        };
    }

    /// <summary>
    /// The settings of <paramref name="after"/> alone leave no finding of <paramref name="findingCode"/>: approval or a
    /// signature that suppresses it, or its own condition gone (the rules of <see cref="PkiEscAnalyzer"/>; the permissions
    /// are judged by who still enrolls). False for a code a setting never takes away.
    /// </summary>
    public static bool SettingsRemoveFinding(string findingCode, CertificateTemplate after)
    {
        var approval = PkiFindingCodes.All.FirstOrDefault(d => d.Code == findingCode)?.Approval;
        if ((approval == PkiApprovalEffect.Suppresses && (after.RequiresManagerApproval || after.RequiresAuthorizedSignature))
            || (approval == PkiApprovalEffect.ManagerApprovalSuppresses && after.RequiresManagerApproval))
        {
            return true;
        }

        return findingCode switch
        {
            PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth or PkiFindingCodes.EnrolleeSuppliesSubjectServerAuth
                or PkiFindingCodes.SchemaV1EnrolleeSuppliesSubject => !after.EnrolleeSuppliesSubject,
            PkiFindingCodes.NoSecurityExtensionClientAuth => !after.NoSecurityExtension,
            _ => false,
        };
    }

    /// <summary>The directory's text of a flag value: a signed 32-bit integer (<c>0x80000000</c> is negative).</summary>
    public static string Signed(uint value) => unchecked((int)value).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The account-level rights a DACL holds that let a principal change the template.</summary>
    public static bool IsWriteRight(TemplateRight right) => right is TemplateRight.FullControl or TemplateRight.WriteDacl
        or TemplateRight.WriteOwner or TemplateRight.WriteAllProperties or TemplateRight.WriteSensitiveProperty
        or TemplateRight.WriteOtherProperty or TemplateRight.Owner;

    /// <summary>The right lets a principal ask for a certificate (autoenrollment goes with it).</summary>
    public static bool IsEnrollmentRight(TemplateRight right) => right is TemplateRight.Enroll or TemplateRight.AutoEnroll or TemplateRight.FullControl;

    private static PkiRepairBlocker Version2(CertificateTemplate template) =>
        template.SchemaVersion < 2 ? PkiRepairBlocker.TemplateVersion : PkiRepairBlocker.None;

    /// <summary>Only schema 2 without a signature and without a policy a signature must carry (3 and 4 hold a packed list).</summary>
    private static PkiRepairBlocker Signature(CertificateTemplate template)
    {
        if (template.RaSignatures >= 1)
        {
            return PkiRepairBlocker.AlreadySet;
        }

        if (template.SchemaVersion != 2)
        {
            return PkiRepairBlocker.TemplateVersion;
        }

        return template.RaApplicationPolicies.Count > 0 || template.RaIssuancePolicies.Count > 0 || template.CryptoSettings.Count > 0
            ? PkiRepairBlocker.ExistingSignaturePolicy
            : PkiRepairBlocker.None;
    }

    /// <summary>The object types whose explicit allow entries give Enroll or Autoenroll (null: a plain entry).</summary>
    public static IReadOnlyList<Guid?> EnrollmentObjectTypes { get; } =
    [
        null,
        ExtendedRightIds.CertificateEnrollment,
        ExtendedRightIds.CertificateAutoEnrollment,
        CertificateTemplateClass,
    ];

    /// <summary>schemaIDGUID of <c>pKICertificateTemplate</c> (an object entry for the class covers the whole object).</summary>
    private static Guid CertificateTemplateClass => new("e5209ca2-3bba-11d2-90cc-00c04fd91ab1");
}
