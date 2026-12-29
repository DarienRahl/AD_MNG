using System.Globalization;
using AdMng.Core.Batch;

namespace AdMng.Core.Pki.Repair;

/// <summary>
/// The result of <see cref="PkiRepairPlanner.PlanAsync"/>: the plan for the preview, what it changes for the accounts and
/// what the operator must know. In memory only (CLAUDE.md rule 1).
/// </summary>
/// <param name="Plan">At most two steps on the template: the settings, then the permissions.</param>
/// <param name="Impact">Who can enroll before and after.</param>
public sealed record PkiRepairPlan(ChangePlan Plan, PkiRepairImpact Impact)
{
    /// <summary>The warnings the preview shows as notes, most important first.</summary>
    public IReadOnlyList<PkiRepairWarning> Warnings { get; init; } = [];

    /// <summary>The template as read (null when it could not be read).</summary>
    public CertificateTemplate? Before { get; init; }

    /// <summary>The template as the plan leaves it: the before and after of the preview (null when nothing changes).</summary>
    public CertificateTemplate? After { get; init; }

    /// <summary>Counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(PkiRepairPlan)}({Plan.Objects.Count} objects, {Warnings.Count} warnings)");
}

/// <summary>Who can enroll from the template before and after the plan (docs/dev/p3-pki-remediation.md 3.1).</summary>
/// <param name="AccountsBefore">Enabled accounts that hold Enroll now.</param>
/// <param name="AccountsAfter">Enabled accounts that would hold it.</param>
/// <param name="LosingEnrollment">Principals outside Tier 0 that hold Enroll now and do not afterwards.</param>
/// <param name="StillEnrolling">Principals outside Tier 0 that hold Enroll afterwards.</param>
/// <param name="StillWriting">Principals outside Tier 0 that can change the template afterwards.</param>
public sealed record PkiRepairImpact(
    int AccountsBefore,
    int AccountsAfter,
    IReadOnlyList<PkiPrincipal> LosingEnrollment,
    IReadOnlyList<PkiPrincipal> StillEnrolling,
    IReadOnlyList<PkiPrincipal> StillWriting)
{
    /// <summary>False when nothing was computed (the plan changes nothing, or the template could not be read).</summary>
    public bool IsEvaluated { get; init; } = true;

    /// <summary>Nothing computed.</summary>
    public static PkiRepairImpact NotEvaluated { get; } = new(0, 0, [], [], []) { IsEvaluated = false };

    /// <summary>Counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(PkiRepairImpact)}({AccountsBefore} -> {AccountsAfter} accounts, {LosingEnrollment.Count} losing)");
}

/// <summary>What the preview warns about (<c>PkiRepair.Warning.&lt;PkiRepairWarningCode&gt;</c>).</summary>
public enum PkiRepairWarningCode
{
    /// <summary>Who loses Enroll, and the number of accounts before and after.</summary>
    LosesEnrollment,

    /// <summary>No account at all can enroll afterwards.</summary>
    NobodyCanEnroll,

    /// <summary>Nobody outside Tier 0 can enroll afterwards.</summary>
    OnlyTier0CanEnroll,

    /// <summary>Principals outside Tier 0 still enroll (inherited or inheriting entries, others), so the finding stays.</summary>
    StillCanEnroll,

    /// <summary>The same principals still enroll, but a setting chosen beside the enrollment repair takes the finding away.</summary>
    StillCanEnrollFindingRemoved,

    /// <summary>Principals whose right to change the template is taken still hold the right to enroll.</summary>
    KeepsEnrollment,

    /// <summary>Principals outside Tier 0 can still change the template, so they can give the rights back.</summary>
    StillCanWrite,

    /// <summary>Requests wait for a CA certificate manager, also those of autoenrollment.</summary>
    ManagerApproval,

    /// <summary>Approval only lowers a finding being repaired, and no other chosen repair takes it away: the finding stays.</summary>
    ApprovalLowersOnly,

    /// <summary>Only an enrollment agent can request, autoenrollment stops; an open agent template defeats it.</summary>
    AuthorizedSignature,

    /// <summary>Requests that name their own subject or SAN get the account's name instead.</summary>
    SubjectFromDirectory,

    /// <summary>No enterprise CA publishes the template.</summary>
    NotPublished,

    /// <summary>The CA uses the change only after it has reloaded its templates.</summary>
    CaReload,
}

/// <summary>One warning with what its text names.</summary>
/// <param name="Code">What is warned about.</param>
public sealed record PkiRepairWarning(PkiRepairWarningCode Code)
{
    /// <summary>The principals the text lists, with their account counts.</summary>
    public IReadOnlyList<PkiPrincipal> Principals { get; init; } = [];

    /// <summary>Accounts that can enroll now (<see cref="PkiRepairWarningCode.LosesEnrollment"/>).</summary>
    public int? AccountsBefore { get; init; }

    /// <summary>Accounts that could enroll afterwards (<see cref="PkiRepairWarningCode.LosesEnrollment"/>).</summary>
    public int? AccountsAfter { get; init; }

    /// <summary>Code and count only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(PkiRepairWarning)}({Code}, {Principals.Count} principals)");
}
