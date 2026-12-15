using System.Globalization;
using AdMng.Core.Batch;
using AdMng.Core.Directory;

namespace AdMng.Core.Pki.Ca;

/// <summary>
/// The CA actions the operator asked for on <i>W bazie urzędu</i> or <i>Kontrole</i> (docs/dev/p-certificate-services.md 3.5):
/// one of <see cref="ChangeAction.ApproveCertificateRequest"/>, <see cref="ChangeAction.DenyCertificateRequest"/>,
/// <see cref="ChangeAction.RevokeCertificate"/>, <see cref="ChangeAction.UnrevokeCertificate"/> (one step per row) or
/// <see cref="ChangeAction.PublishCrl"/> (no rows). <see cref="ToString"/> prints the action and counts.
/// </summary>
/// <param name="Ca">The CA.</param>
/// <param name="Action">The action.</param>
/// <param name="Rows">
/// The rows it applies to, as the <b>caller</b> read them again right before planning (<c>ICaDatabaseService.PlanAsync</c> reads
/// each row by its ID); the planner re-reads nothing – it has no CA session – and validates the dispositions it is given.
/// </param>
public sealed record CaActionRequest(CaTarget Ca, ChangeAction Action, IReadOnlyList<CaRow> Rows)
{
    /// <summary>The reason of <see cref="ChangeAction.RevokeCertificate"/> (one of <see cref="CaViews.OfferedReasons"/>).</summary>
    public CaRevocationReason Reason { get; init; } = CaRevocationReason.Unspecified;

    /// <summary>When a revocation takes effect; null: now.</summary>
    public DateTimeOffset? EffectiveAt { get; init; }

    /// <summary>The CRLs of <see cref="ChangeAction.PublishCrl"/>.</summary>
    public CaCrlPublish Crl { get; init; } = CaCrlPublish.Base;

    /// <summary>The action and counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{nameof(CaActionRequest)}({Action}, {Rows.Count} rows)");
}

/// <summary>
/// What the CA planner reads besides the request: the operator's roles on the CA, whether the CA can be reached, the snapshot
/// (templates by OID), the clock.
/// </summary>
/// <param name="Roles">The operator's roles on the CA (<c>GetMyRoles</c>).</param>
/// <param name="Snapshot">The window's PKI snapshot.</param>
/// <param name="Now">The window's clock.</param>
public sealed record CaPlanContext(CaRoles Roles, PkiSnapshot Snapshot, DateTimeOffset Now)
{
    /// <summary>
    /// Whether the CA can be reached from this window (<c>ICaDatabaseService.Availability</c>, which the caller passes). Not
    /// <see cref="CaClientState.Available"/>: every step gets the error <see cref="CaIssueCodes.Unavailable"/> (the preview says
    /// why and which account the CA calls would use; nothing is sent). Default: available.
    /// </summary>
    public CaClientAvailability Availability { get; init; } = new(CaClientState.Available);

    /// <summary>The roles and the state only.</summary>
    public override string ToString() => $"{nameof(CaPlanContext)}({Roles}, {Availability.State})";
}

/// <summary>
/// Builds the change plan of CA actions (3.5, rule 5): one <see cref="ObjectPlan"/> per row – the account the requester resolves
/// to (<see cref="CaRequesterResolver"/> on the session DC), else the CA's enrollment-service object – with one step whose
/// <see cref="PlannedChange.CertificateAuthority"/> names the CA, the request ID or serial, the reason and the effective time;
/// validation before any CA call (<see cref="CaPlanContext.Availability"/>, the role of <see cref="CaPermissions"/>, the row's
/// disposition); the semantic PowerShell
/// (<c>certutil -config … -resubmit / -deny / -revoke / -crl</c>, <see cref="PowerShellCommand.Module"/> empty) on each
/// object; <see cref="IssueCodes.NotReversible"/> where it cannot be undone. Plans run one object at a time
/// (<see cref="ChangePlan.OneAtATime"/>).
/// </summary>
public static class CertificateAuthorityPlanner
{
    /// <summary>The plan of <paramref name="request"/>.</summary>
    public static Task<ChangePlan> PlanAsync(IDirectorySession session, CaActionRequest request, CaPlanContext context, CancellationToken cancellationToken) =>
        throw new NotImplementedException("P4a B: CertificateAuthorityPlanner.PlanAsync (3.5).");
}

/// <summary>
/// The validation codes of the CA action plans (3.5); the UI shows <c>Issue.&lt;code&gt;</c> (both languages, a test checks
/// <see cref="All"/>). Arguments as documented; never a secret.
/// </summary>
public static class CaIssueCodes
{
    /// <summary>The operator lacks the role the action needs ({0}: the role).</summary>
    public const string RoleMissing = "CaRoleMissing";

    /// <summary>
    /// The CA cannot be reached from this window ({0}: the <see cref="CaClientState"/>): <see cref="CaPlanContext.Availability"/>
    /// or <c>IssuancePlanContext.Availability</c> is not <see cref="CaClientState.Available"/> – an error on every CA step.
    /// </summary>
    public const string Unavailable = "CaUnavailable";

    /// <summary>Approve or deny on a request that does not pend (any more).</summary>
    public const string NotPending = "CaNotPending";

    /// <summary>Revoke on a certificate that is not issued (already revoked, expired before the call is fine).</summary>
    public const string NotIssued = "CaNotIssued";

    /// <summary>Unrevoke on a certificate that is not revoked with <i>wstrzymanie</i> (certificateHold).</summary>
    public const string NotOnHold = "CaNotOnHold";

    /// <summary>The requester does not resolve to an account; the step is recorded under the CA's object.</summary>
    public const string RequesterUnresolved = "CaRequesterUnresolved";

    /// <summary>Every code, for the localization tests.</summary>
    public static IReadOnlyList<string> All { get; } = [RoleMissing, Unavailable, NotPending, NotIssued, NotOnHold, RequesterUnresolved];
}
