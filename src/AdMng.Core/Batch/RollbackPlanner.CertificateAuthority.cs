using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;

namespace AdMng.Core.Batch;

/// <summary>
/// The rollback of CA steps (docs/dev/p-certificate-services.md 3.5, rule 5; P4a item B): an issued certificate
/// (<see cref="ChangeAction.IssueCertificate"/>) → <see cref="ChangeAction.RevokeCertificate"/> of its serial with the reason
/// <i>nieokreślony</i> and a <see cref="IssueCodes.NotReversible"/> warning (the key files stay; the earlier files are in
/// <c>.bak</c>); a pending issuance → <see cref="ChangeAction.DenyCertificateRequest"/> of its request; a revocation with
/// <i>certificateHold</i> → <see cref="ChangeAction.UnrevokeCertificate"/>; an unrevocation → <see cref="ChangeAction.RevokeCertificate"/>
/// with <i>certificateHold</i>; approve, deny, other revocations and CRL publication → <see cref="IssueCodes.NotReversible"/>
/// only; a deferred step → nothing.
/// </summary>
public sealed partial class RollbackPlanner
{
    /// <summary>Adds the inverse of one succeeded CA step (with <paramref name="outcome"/>, what the CA answered) to <paramref name="steps"/>.</summary>
    private static void InvertCertificateAuthority(PlannedChange change, CaStepOutcome? outcome, List<PlannedChange> steps, List<ValidationIssue> issues)
    {
        if (outcome is { Deferred: true } || change.CertificateAuthority is not { } ca)
        {
            // A deferred step sent nothing; a step without CA data cannot have succeeded.
            return;
        }

        switch (change.Action)
        {
            case ChangeAction.IssueCertificate:
                InvertIssuance(ca, outcome, steps, issues);
                break;
            case ChangeAction.RevokeCertificate when ca.Reason == CaRevocationReason.CertificateHold && !string.IsNullOrEmpty(ca.SerialNumber):
                steps.Add(Step(ChangeAction.UnrevokeCertificate, ca with
                {
                    Reason = null,
                    EffectiveAt = null,
                    AfterIssuance = false,
                    Issuance = null,
                    PlannedDisposition = CaRowDisposition.Revoked,
                }));
                break;
            case ChangeAction.RevokeCertificate:
                issues.Add(NotReversible("A revoked certificate cannot be taken back; only a revocation with the reason certificateHold can."));
                break;
            case ChangeAction.UnrevokeCertificate when !string.IsNullOrEmpty(ca.SerialNumber):
                steps.Add(Step(ChangeAction.RevokeCertificate, ca with
                {
                    Reason = CaRevocationReason.CertificateHold,
                    EffectiveAt = null,
                    AfterIssuance = false,
                    Issuance = null,
                    PlannedDisposition = CaRowDisposition.Issued,
                }));
                break;
            case ChangeAction.ApproveCertificateRequest:
                issues.Add(NotReversible("An approved request was issued; revoke the certificate if it must not be used."));
                break;
            case ChangeAction.DenyCertificateRequest:
                issues.Add(NotReversible("A denied request cannot be submitted again."));
                break;
            case ChangeAction.PublishCrl:
                issues.Add(NotReversible("A published CRL cannot be withdrawn."));
                break;
        }
    }

    /// <summary>
    /// The undo of an issuance: the new certificate revoked (<i>nieokreślony</i>) – the person's key files stay and their earlier
    /// files keep the <c>.bak</c> names – or the pending request denied; without the serial or the request ID nothing can be
    /// planned.
    /// </summary>
    private static void InvertIssuance(CertificateAuthorityChange ca, CaStepOutcome? outcome, List<PlannedChange> steps, List<ValidationIssue> issues)
    {
        var pending = outcome?.Issuance?.Status == IssuanceStatus.Pending || outcome?.Disposition == CaSubmitDisposition.UnderSubmission;
        var requestId = outcome?.RequestId ?? outcome?.Issuance?.Submit?.RequestId;
        var serial = outcome?.SerialNumber ?? outcome?.Issuance?.Certificate?.SerialNumber;
        var undo = new CertificateAuthorityChange
        {
            Ca = ca.Ca,
            RequestId = requestId is > 0 ? requestId : null,
            TemplateCn = ca.TemplateCn ?? ca.Issuance?.Template.Cn,
            RequesterName = ca.RequesterName ?? ca.Issuance?.Person.RequesterName,
        };

        if (pending)
        {
            if (undo.RequestId is null)
            {
                issues.Add(NotReversible("The pending request has no request ID; deny it on the certification authority."));
                return;
            }

            steps.Add(Step(ChangeAction.DenyCertificateRequest, undo with { PlannedDisposition = CaRowDisposition.Pending }));
            return;
        }

        if (string.IsNullOrEmpty(serial))
        {
            issues.Add(NotReversible("The issued certificate is not known; revoke it on the certification authority."));
            return;
        }

        steps.Add(Step(ChangeAction.RevokeCertificate, undo with
        {
            SerialNumber = serial,
            Reason = CaRevocationReason.Unspecified,
            PlannedDisposition = CaRowDisposition.Issued,
        }));
        issues.Add(NotReversible("An issuance is undone by revoking the new certificate; its key files stay and the earlier files keep their .bak names."));
    }

    private static PlannedChange Step(ChangeAction action, CertificateAuthorityChange ca) => new() { Action = action, CertificateAuthority = ca };

    private static ValidationIssue NotReversible(string message) => new(IssueSeverity.Warning, IssueCodes.NotReversible, message);
}
