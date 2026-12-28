using System.Globalization;
using AdMng.Core.PrivilegedAccess;

namespace AdMng.Core.Pki.Repair;

/// <summary>What the operator chose in the repair dialog (docs/dev/p3-pki-remediation.md 4), in memory only.</summary>
/// <param name="TemplateDn">The template's DN as the review read it.</param>
/// <param name="Kinds">The chosen repairs.</param>
public sealed record PkiRepairRequest(string TemplateDn, IReadOnlyList<PkiRepairKind> Kinds)
{
    /// <summary>The principals <see cref="PkiRepairKind.RemoveEnrollmentRights"/> takes Enroll and Autoenroll from.</summary>
    public IReadOnlyList<string> EnrollmentTrustees { get; init; } = [];

    /// <summary>The principals <see cref="PkiRepairKind.RemoveWriteRights"/> takes the write rights from.</summary>
    public IReadOnlyList<string> WriteTrustees { get; init; } = [];

    /// <summary>The codes of the findings being repaired (an approval that only lowers one is warned about).</summary>
    public IReadOnlyList<string> FindingCodes { get; init; } = [];

    /// <summary>The plan's title (localized by the caller).</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>Counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(PkiRepairRequest)}({Kinds.Count} repairs, {EnrollmentTrustees.Count} enrollment trustees, {WriteTrustees.Count} write trustees)");
}

/// <summary>What the planner needs besides the session (the caller reads it with the review, docs/dev/p3-pki-remediation.md 4).</summary>
/// <param name="Types">The object-type GUIDs (<see cref="AclObjectTypes.ReadAsync"/>).</param>
/// <param name="Classifier">The principal classes, with the Tier 0 accounts the review's expansion found.</param>
/// <param name="Groups">The group graph of the expansion.</param>
/// <param name="EnterpriseCas">The enterprise CAs (who publishes the template).</param>
public sealed record PkiRepairContext(
    AclObjectTypes Types,
    PrincipalClassifier Classifier,
    GroupGraph Groups,
    IReadOnlyList<PkiEnrollmentService> EnterpriseCas)
{
    /// <summary>The clock of <see cref="Batch.ChangePlan.CreatedAt"/>.</summary>
    public TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>Counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(PkiRepairContext)}({EnterpriseCas.Count} CAs)");
}
