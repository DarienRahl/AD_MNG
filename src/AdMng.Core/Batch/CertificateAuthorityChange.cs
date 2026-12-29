using System.Globalization;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.Requests;

namespace AdMng.Core.Batch;

/// <summary>
/// Data of a CA step (docs/dev/p-certificate-services.md 3.5; the way <see cref="SysvolChange"/> carries SYSVOL steps): the
/// CA, the request ID or serial, the reason and effective time, the CRLs, the template and requester the preview and the audit
/// name, for <see cref="ChangeAction.IssueCertificate"/> the issuance specification and for
/// <see cref="ChangeAction.SubmitCertificateRequest"/> the request (P2b). In memory only;
/// <see cref="ToString"/> prints kinds and presence only (no CA, template, requester or serial – diagnostic logs are value-free).
/// </summary>
public sealed record CertificateAuthorityChange
{
    /// <summary>The CA the step goes to (for an issuance the same CA as <see cref="KeyFileIssuance.Ca"/>; the executor refuses a step where they differ).</summary>
    public required CaTarget Ca { get; init; }

    /// <summary>The request (<see cref="ChangeAction.ApproveCertificateRequest"/>, <see cref="ChangeAction.DenyCertificateRequest"/>).</summary>
    public int? RequestId { get; init; }

    /// <summary>The certificate's serial, upper-case hex (<see cref="ChangeAction.RevokeCertificate"/>, <see cref="ChangeAction.UnrevokeCertificate"/>).</summary>
    public string? SerialNumber { get; init; }

    /// <summary>The reason of <see cref="ChangeAction.RevokeCertificate"/>.</summary>
    public CaRevocationReason? Reason { get; init; }

    /// <summary>When a revocation takes effect; null: now.</summary>
    public DateTimeOffset? EffectiveAt { get; init; }

    /// <summary>The CRLs of <see cref="ChangeAction.PublishCrl"/>.</summary>
    public CaCrlPublish Crl { get; init; }

    /// <summary>
    /// The template's <c>cn</c> (the preview and the audit's <c>Attribute</c>), null when not known; an issuance step without it
    /// is audited with <see cref="KeyFileIssuance.Template"/>'s.
    /// </summary>
    public string? TemplateCn { get; init; }

    /// <summary>The requester (<c>DOMAIN\name</c>) the preview names, null when not known.</summary>
    public string? RequesterName { get; init; }

    /// <summary>The disposition of the row as the planner read it (the audit's old value).</summary>
    public CaRowDisposition? PlannedDisposition { get; init; }

    /// <summary>The specification of <see cref="ChangeAction.IssueCertificate"/>.</summary>
    public KeyFileIssuance? Issuance { get; init; }

    /// <summary>The request of <see cref="ChangeAction.SubmitCertificateRequest"/> (its <see cref="CertificateRequestStep.Ca"/> is <see cref="Ca"/>).</summary>
    public CertificateRequestStep? Request { get; init; }

    /// <summary>
    /// The revocation of the previous certificate on a re-issue (decision 7; the same CA and serial as the issuance's
    /// <see cref="KeyFileIssuance.Previous"/>): runs only when the object's <see cref="ChangeAction.IssueCertificate"/> step issued
    /// and wrote the files; after a pending issuance it is reported succeeded with <see cref="CaStepOutcome.Deferred"/> and sends
    /// nothing – the window plans it from <see cref="KeyFileIssuance.Previous"/> after <i>Odbierz</i>
    /// (<c>IIssuanceService.PlanPreviousRevocationAsync</c>), as it does after <i>Zapisz ponownie…</i> when the files were not
    /// written (the object then stopped at its failed issuance step).
    /// </summary>
    public bool AfterIssuance { get; init; }

    /// <summary>Kinds and presence only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(CertificateAuthorityChange)}(request {RequestId is not null}, serial {SerialNumber is not null}, reason {Reason?.ToString() ?? "none"}, crl {Crl}, issuance {Issuance is not null}, submission {Request?.Kind.ToString() ?? "none"}, after issuance {AfterIssuance})");
}

/// <summary>
/// What the CA answered a step (<see cref="ChangeResult.CertificateAuthority"/>): the request ID, the disposition, the serial,
/// the error kind, and for an issuance its outcome – which may hold the generated password and a key the caller then owns
/// (the <c>IssuanceSession</c>). <see cref="ToString"/> prints kinds only.
/// </summary>
public sealed record CaStepOutcome
{
    /// <summary>The CA error of a failed step.</summary>
    public CaErrorKind? Error { get; init; }

    /// <summary>The HRESULT of a failed step, when known.</summary>
    public int? StatusCode { get; init; }

    /// <summary>The request ID the step submitted or acted on.</summary>
    public int? RequestId { get; init; }

    /// <summary>The disposition after the step (issuance, approval).</summary>
    public CaSubmitDisposition? Disposition { get; init; }

    /// <summary>The serial of the certificate the step issued or revoked.</summary>
    public string? SerialNumber { get; init; }

    /// <summary>The issuance's outcome (<see cref="ChangeAction.IssueCertificate"/> only).</summary>
    public IssuanceOutcome? Issuance { get; init; }

    /// <summary>An <see cref="CertificateAuthorityChange.AfterIssuance"/> step whose issuance pends: nothing was sent.</summary>
    public bool Deferred { get; init; }

    /// <summary>
    /// The DER of the certificate a <see cref="ChangeAction.SubmitCertificateRequest"/> step was issued – what
    /// <i>Zapisz certyfikat…</i> saves; null when it pends, failed or did not come back.
    /// </summary>
    public byte[]? CertificateDer { get; init; }

    /// <summary>The CA's disposition message of a <see cref="ChangeAction.SubmitCertificateRequest"/> step (may be localized by the CA).</summary>
    public string? DispositionMessage { get; init; }

    /// <summary>The outcome of a server certificate (<see cref="ChangeAction.SubmitCertificateRequest"/>, server kind).</summary>
    public ServerCertificateOutcome? ServerCertificate { get; init; }

    /// <summary>Kinds only.</summary>
    public override string ToString() =>
        $"{nameof(CaStepOutcome)}({Disposition?.ToString() ?? "no disposition"}{(Error is { } error ? ", " + error : string.Empty)}{(Deferred ? ", deferred" : string.Empty)}, issuance {Issuance?.Status.ToString() ?? "none"}, server {ServerCertificate?.Status.ToString() ?? "none"})";
}
