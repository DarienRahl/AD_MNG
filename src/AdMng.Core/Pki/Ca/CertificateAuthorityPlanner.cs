using System.Globalization;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Pki.Inventory;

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

    /// <summary>The operator-facing title of the plan (<see cref="ChangePlan.Title"/>, localized by the caller).</summary>
    public string Title { get; init; } = string.Empty;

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
    /// <summary>The native tool of the PowerShell equivalent.</summary>
    internal const string Certutil = "certutil";

    /// <summary>
    /// The plan of <paramref name="request"/>: one object per row (a row whose request ID repeats an earlier one is a
    /// <see cref="IssueCodes.DuplicateInBatch"/> error), or one object – the CA's enrollment service – for
    /// <see cref="ChangeAction.PublishCrl"/>. The requesters of the rows are resolved on the session DC
    /// (<see cref="CaRequesterResolver"/>); an unresolved one (another domain, a deleted or renamed account) leaves the step under
    /// the CA's object with a <see cref="CaIssueCodes.RequesterUnresolved"/> warning. Nothing is sent to the CA.
    /// </summary>
    /// <exception cref="ArgumentException">The action is none of the five CA actions of this planner.</exception>
    public static async Task<ChangePlan> PlanAsync(IDirectorySession session, CaActionRequest request, CaPlanContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        if (request.Action is not (ChangeAction.ApproveCertificateRequest or ChangeAction.DenyCertificateRequest
            or ChangeAction.RevokeCertificate or ChangeAction.UnrevokeCertificate or ChangeAction.PublishCrl))
        {
            throw new ArgumentException("The action is not a CA action of this planner.", nameof(request));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var caDn = EnrollmentServiceDn(session, request.Ca, context.Snapshot);
        var objects = new List<ObjectPlan>();
        if (request.Action == ChangeAction.PublishCrl)
        {
            objects.Add(PublishCrlObject(request, context, caDn));
        }
        else
        {
            var requesters = request.Rows.Select(r => r.RequesterName).OfType<string>().ToList();
            var resolved = requesters.Count == 0
                ? new Dictionary<string, RequesterAccount>(StringComparer.OrdinalIgnoreCase)
                : await CaRequesterResolver.ResolveAsync(session, session.Info.ConfigurationNamingContext, requesters, cancellationToken).ConfigureAwait(false);
            var seen = new HashSet<int>();
            foreach (var row in request.Rows)
            {
                objects.Add(RowObject(request, context, row, caDn, resolved, duplicate: !seen.Add(row.RequestId)));
            }
        }

        return new ChangePlan
        {
            Objects = objects,
            Title = request.Title,
            CreatedAt = context.Now,
            Server = session.Info.Server,
            OneAtATime = true,
        };
    }

    /// <summary>The <c>certutil</c> equivalent of one step (no <c>#Requires</c>: the module is empty).</summary>
    internal static PowerShellCommand Equivalent(CaTarget ca, ChangeAction action, CertificateAuthorityChange change)
    {
        var parameters = new List<PowerShellParameter> { PowerShellParameter.Literal("config", ca.ConfigString) };
        string? comment = null;
        switch (action)
        {
            case ChangeAction.ApproveCertificateRequest:
                parameters.Add(PowerShellParameter.Switch("resubmit"));
                parameters.Add(PowerShellParameter.Positional("request", Text(change.RequestId ?? 0)));
                break;
            case ChangeAction.DenyCertificateRequest:
                parameters.Add(PowerShellParameter.Switch("deny"));
                parameters.Add(PowerShellParameter.Positional("request", Text(change.RequestId ?? 0)));
                break;
            case ChangeAction.RevokeCertificate:
                parameters.Add(PowerShellParameter.Switch("revoke"));
                parameters.Add(PowerShellParameter.Positional("serial", change.SerialNumber ?? string.Empty));
                parameters.Add(PowerShellParameter.Positional("reason", Text((int)(change.Reason ?? CaRevocationReason.Unspecified))));
                if (change.EffectiveAt is { } effective)
                {
                    comment = string.Create(CultureInfo.InvariantCulture,
                        $"The plan's revocation takes effect at {effective.ToUniversalTime():yyyy-MM-dd HH:mm} UTC; certutil -revoke revokes now.");
                }

                break;
            case ChangeAction.UnrevokeCertificate:
                parameters.Add(PowerShellParameter.Switch("revoke"));
                parameters.Add(PowerShellParameter.Positional("serial", change.SerialNumber ?? string.Empty));
                parameters.Add(PowerShellParameter.Positional("reason", "unrevoke"));
                break;
            case ChangeAction.PublishCrl:
                parameters.Add(PowerShellParameter.Switch("crl"));
                if (change.Crl == CaCrlPublish.Delta)
                {
                    parameters.Add(PowerShellParameter.Positional("kind", "delta"));
                }
                else if (!change.Crl.HasFlag(CaCrlPublish.Delta))
                {
                    // certutil has no switch for the base CRL alone (the plan step publishes CA_CRL_BASE only).
                    comment = "certutil -crl also publishes a delta CRL when the CA has delta CRLs; the plan publishes the base CRL only.";
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(action));
        }

        return new PowerShellCommand(Certutil, parameters) { Module = string.Empty, Comment = comment };
    }

    private static ObjectPlan PublishCrlObject(CaActionRequest request, CaPlanContext context, string caDn)
    {
        var crl = request.Crl == CaCrlPublish.None ? CaCrlPublish.Base : request.Crl;
        var change = new CertificateAuthorityChange { Ca = request.Ca, Crl = crl };
        var issues = new List<ValidationIssue>();
        Validate(request.Action, null, context, issues);
        return new ObjectPlan
        {
            DistinguishedName = caDn,
            DisplayName = request.Ca.CaName,
            Kind = ObjectKind.Unknown,
            ObjectClasses = [PkiClasses.EnrollmentService],
            Changes = [new PlannedChange { Action = request.Action, CertificateAuthority = change, Issues = issues }],
            PowerShell = PowerShellEquivalent.Of(Equivalent(request.Ca, request.Action, change)),
        };
    }

    private static ObjectPlan RowObject(
        CaActionRequest request,
        CaPlanContext context,
        CaRow row,
        string caDn,
        IReadOnlyDictionary<string, RequesterAccount> resolved,
        bool duplicate)
    {
        var change = new CertificateAuthorityChange
        {
            Ca = request.Ca,
            RequestId = row.RequestId,
            SerialNumber = request.Action is ChangeAction.RevokeCertificate or ChangeAction.UnrevokeCertificate ? row.SerialNumber : null,
            Reason = request.Action == ChangeAction.RevokeCertificate ? request.Reason : null,
            EffectiveAt = request.Action == ChangeAction.RevokeCertificate ? request.EffectiveAt : null,
            TemplateCn = TemplateCn(row.Template, context.Snapshot),
            RequesterName = row.RequesterName,
            PlannedDisposition = row.Disposition,
        };

        var stepIssues = new List<ValidationIssue>();
        Validate(request.Action, row, context, stepIssues, change.Reason);
        if (request.Action == ChangeAction.RevokeCertificate)
        {
            if (!CaViews.OfferedReasons.Contains(request.Reason))
            {
                stepIssues.Add(new ValidationIssue(IssueSeverity.Error, IssueCodes.InvalidValue, "The revocation reason is not one the window offers."));
            }

            if (request.Reason != CaRevocationReason.CertificateHold)
            {
                stepIssues.Add(new ValidationIssue(IssueSeverity.Warning, IssueCodes.NotReversible,
                    "Only a revocation with the reason certificateHold can be undone."));
            }
        }

        if (duplicate)
        {
            stepIssues.Add(new ValidationIssue(IssueSeverity.Error, IssueCodes.DuplicateInBatch, "The request is listed twice; it is acted on once."));
        }

        var objectIssues = new List<ValidationIssue>();
        var account = row.RequesterName is { } requester && resolved.TryGetValue(requester, out var found) ? found : null;
        string dn;
        ObjectKind kind;
        if (account?.DistinguishedName is { } accountDn)
        {
            dn = accountDn;
            kind = row.RequesterName!.EndsWith('$') ? ObjectKind.Computer : ObjectKind.User;
        }
        else
        {
            dn = caDn;
            kind = ObjectKind.Unknown;
            objectIssues.Add(new ValidationIssue(IssueSeverity.Warning, CaIssueCodes.RequesterUnresolved,
                "The requester does not resolve to an account; the step is recorded under the certification authority's object."));
        }

        return new ObjectPlan
        {
            DistinguishedName = dn,
            DisplayName = DisplayName(row, request.Ca),
            Kind = kind,
            ObjectClasses = kind == ObjectKind.Unknown ? [PkiClasses.EnrollmentService] : [],
            Changes = [new PlannedChange { Action = request.Action, CertificateAuthority = change, Issues = stepIssues }],
            Issues = objectIssues,
            PowerShell = PowerShellEquivalent.Of(Equivalent(request.Ca, request.Action, change)),
        };
    }

    /// <summary>
    /// The validation of one step before any CA call: the CA can be reached, the operator holds the role, the row's disposition
    /// allows the action (with <paramref name="reason"/>, a revocation's: a held certificate may only move to a final reason);
    /// and what cannot be undone.
    /// </summary>
    private static void Validate(ChangeAction action, CaRow? row, CaPlanContext context, List<ValidationIssue> issues, CaRevocationReason? reason = null)
    {
        if (context.Availability.State != CaClientState.Available)
        {
            issues.Add(new ValidationIssue(IssueSeverity.Error, CaIssueCodes.Unavailable,
                "The certification authority cannot be reached from this window; nothing is sent.")
            {
                Arguments = [context.Availability.State.ToString()],
            });
        }

        if (!CaPermissions.Allows(context.Roles, action))
        {
            issues.Add(new ValidationIssue(IssueSeverity.Error, CaIssueCodes.RoleMissing, "The operator lacks the role this action needs on the certification authority.")
            {
                Arguments = [CaPermissions.Required(action).ToString()],
            });
        }

        switch (action)
        {
            case ChangeAction.ApproveCertificateRequest or ChangeAction.DenyCertificateRequest when row?.Disposition != CaRowDisposition.Pending:
                issues.Add(new ValidationIssue(IssueSeverity.Error, CaIssueCodes.NotPending, "The request does not pend (any more)."));
                break;
            case ChangeAction.RevokeCertificate when !IsRevocable(row):
                issues.Add(new ValidationIssue(IssueSeverity.Error, CaIssueCodes.NotIssued, "The certificate is not issued (it may be revoked already)."));
                break;
            case ChangeAction.RevokeCertificate when reason == CaRevocationReason.CertificateHold && row is { Disposition: CaRowDisposition.Revoked }:
                // On hold already: holding it again changes nothing, and the rollback of the step (an unrevocation) would release a
                // hold that was there before the plan.
                issues.Add(new ValidationIssue(IssueSeverity.Error, CaIssueCodes.NotIssued, "The certificate is on hold already; only a final reason can follow a hold."));
                break;
            case ChangeAction.UnrevokeCertificate when row is not { Disposition: CaRowDisposition.Revoked, RevokedReason: CaRevocationReason.CertificateHold } || string.IsNullOrEmpty(row.SerialNumber):
                issues.Add(new ValidationIssue(IssueSeverity.Error, CaIssueCodes.NotOnHold, "The certificate is not on hold (certificateHold)."));
                break;
        }

        var notReversible = action switch
        {
            ChangeAction.ApproveCertificateRequest => "An approved request is issued; that cannot be undone (the certificate can be revoked).",
            ChangeAction.DenyCertificateRequest => "A denied request cannot be submitted again.",
            ChangeAction.PublishCrl => "A published CRL cannot be withdrawn.",
            _ => null,
        };
        if (notReversible is not null)
        {
            issues.Add(new ValidationIssue(IssueSeverity.Warning, IssueCodes.NotReversible, notReversible));
        }
    }

    /// <summary>
    /// An issued certificate, or one on hold (a hold can be turned into a final revocation – not held again, which
    /// <see cref="Validate"/> refuses); never one revoked for good. The reversibility warning of a revocation depends on its reason
    /// and is added by the caller.
    /// </summary>
    private static bool IsRevocable(CaRow? row) =>
        row is not null
        && !string.IsNullOrEmpty(row.SerialNumber)
        && (row.Disposition == CaRowDisposition.Issued
            || (row.Disposition == CaRowDisposition.Revoked && row.RevokedReason == CaRevocationReason.CertificateHold));

    /// <summary>The template's <c>cn</c> for the <c>CertificateTemplate</c> column: the OID of a v2+ template, the name of a v1 template.</summary>
    internal static string? TemplateCn(string? column, PkiSnapshot snapshot)
    {
        if (string.IsNullOrWhiteSpace(column))
        {
            return null;
        }

        var template = snapshot.Templates.FirstOrDefault(t => string.Equals(t.Oid, column, StringComparison.Ordinal))
            ?? snapshot.Templates.FirstOrDefault(t => string.Equals(t.Cn, column, StringComparison.OrdinalIgnoreCase));
        if (template is not null)
        {
            return template.Cn;
        }

        // An OID the snapshot does not know names nothing the operator could read; a v1 name is the cn itself.
        return IsOid(column) ? null : column;
    }

    private static bool IsOid(string value) =>
        value.Length > 2 && char.IsAsciiDigit(value[0]) && value.Contains('.', StringComparison.Ordinal)
        && value.All(c => char.IsAsciiDigit(c) || c == '.');

    /// <summary>The CA's enrollment-service object: the target's DN, the snapshot's, else its place under the configuration NC.</summary>
    internal static string EnrollmentServiceDn(IDirectorySession session, CaTarget ca, PkiSnapshot snapshot)
    {
        if (!string.IsNullOrEmpty(ca.EnrollmentServiceDn))
        {
            return ca.EnrollmentServiceDn;
        }

        if (snapshot.EnterpriseCas.FirstOrDefault(s => CaTarget.Of(s) == ca) is { } service)
        {
            return service.Dn;
        }

        var configuration = string.IsNullOrEmpty(snapshot.ConfigurationDn) ? session.Info.ConfigurationNamingContext : snapshot.ConfigurationDn;
        return DistinguishedName.Parse(configuration)
            .Child("CN", "Services")
            .Child("CN", "Public Key Services")
            .Child("CN", "Enrollment Services")
            .Child("CN", ca.CaName)
            .ToString();
    }

    private static string DisplayName(CaRow row, CaTarget ca) =>
        !string.IsNullOrWhiteSpace(row.CommonName) ? row.CommonName
        : !string.IsNullOrWhiteSpace(row.RequesterName) ? row.RequesterName
        : string.Create(CultureInfo.InvariantCulture, $"{ca.CaName} #{row.RequestId}");

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);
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
