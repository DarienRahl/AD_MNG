using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;

namespace AdMng.Core.Batch;

/// <summary>
/// The rollback of CA steps (docs/dev/p-certificate-services.md 3.5, rule 5; P4a item B): an issued certificate
/// (<see cref="ChangeAction.IssueCertificate"/>) → <see cref="ChangeAction.RevokeCertificate"/> of its serial with the reason
/// <i>nieokreślony</i> and a <see cref="IssueCodes.NotReversible"/> warning (the key files stay; the earlier files are in
/// <c>.bak</c>); a pending issuance → <see cref="ChangeAction.DenyCertificateRequest"/> of its request, only while the CA's
/// answer pends (a request the CA issued whose certificate did not come back, <see cref="IssuanceOutcome.IssuedNotRetrieved"/>,
/// cannot be denied: <see cref="IssueCodes.NotReversible"/>); a revocation with <i>certificateHold</i> →
/// <see cref="ChangeAction.UnrevokeCertificate"/>, unless the certificate was on hold before the step; an unrevocation →
/// <see cref="ChangeAction.RevokeCertificate"/> with <i>certificateHold</i>; a submitted request
/// (<see cref="ChangeAction.SubmitCertificateRequest"/>) → revocation (<i>nieokreślony</i>) of the issued certificate or denial
/// of the pending request; approve, deny, other revocations and CRL publication → <see cref="IssueCodes.NotReversible"/> only; a deferred step → nothing. Like a forward CA plan, the rollback
/// object carries the <c>certutil</c> equivalent of its steps in <see cref="ObjectPlan.PowerShell"/>.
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
            case ChangeAction.SubmitCertificateRequest:
                InvertSubmission(ca, outcome, steps, issues);
                break;
            case ChangeAction.RevokeCertificate when ca.Reason == CaRevocationReason.CertificateHold && ca.PlannedDisposition == CaRowDisposition.Revoked:
                // The certificate was on hold before the step (the CA planner refuses such a step): an unrevocation would not restore
                // the earlier state, it would release the hold.
                issues.Add(NotReversible("The certificate was on hold before; it stays on hold."));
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
    /// planned. A denial only while the CA's answer pends (<see cref="CaSubmitDisposition.UnderSubmission"/>; a pending outcome
    /// without an answer counts as pending): a request the CA <b>issued</b> whose certificate did not come back
    /// (<see cref="IssuanceOutcome.IssuedNotRetrieved"/>) is refused by the CA as a denial, and its certificate – serial unknown –
    /// can only be revoked once fetched.
    /// </summary>
    private static void InvertIssuance(CertificateAuthorityChange ca, CaStepOutcome? outcome, List<PlannedChange> steps, List<ValidationIssue> issues)
    {
        var disposition = outcome?.Disposition ?? outcome?.Issuance?.Submit?.Disposition;
        var issued = disposition is CaSubmitDisposition.Issued or CaSubmitDisposition.IssuedOutOfBand;
        var pending = disposition == CaSubmitDisposition.UnderSubmission
            || (disposition is null && outcome?.Issuance?.Status == IssuanceStatus.Pending);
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
            issues.Add(NotReversible(issued && outcome?.Issuance?.Status == IssuanceStatus.Pending
                ? "The certificate was issued but not fetched; fetch it from the certification authority, then revoke it."
                : "The issued certificate is not known; revoke it on the certification authority."));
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

    /// <summary>
    /// The undo of a submitted request (docs/dev/p2b-certificate-issuance.md 6): a pending one is denied, an issued certificate
    /// revoked (<i>nieokreślony</i>); without the request ID or the serial nothing can be planned.
    /// </summary>
    private static void InvertSubmission(CertificateAuthorityChange ca, CaStepOutcome? outcome, List<PlannedChange> steps, List<ValidationIssue> issues)
    {
        var undo = new CertificateAuthorityChange
        {
            Ca = ca.Ca,
            RequestId = outcome?.RequestId is > 0 ? outcome.RequestId : null,
            TemplateCn = ca.TemplateCn ?? ca.Request?.TemplateCn,
        };
        if (outcome?.Disposition == CaSubmitDisposition.UnderSubmission)
        {
            if (undo.RequestId is null)
            {
                issues.Add(NotReversible("The pending request has no request ID; deny it on the certification authority."));
                return;
            }

            steps.Add(Step(ChangeAction.DenyCertificateRequest, undo with { PlannedDisposition = CaRowDisposition.Pending }));
            return;
        }

        if (string.IsNullOrEmpty(outcome?.SerialNumber))
        {
            issues.Add(NotReversible("The issued certificate is not known; revoke it on the certification authority."));
            return;
        }

        steps.Add(Step(ChangeAction.RevokeCertificate, undo with
        {
            SerialNumber = outcome.SerialNumber,
            Reason = CaRevocationReason.Unspecified,
            PlannedDisposition = CaRowDisposition.Issued,
        }));
        issues.Add(NotReversible("A requested certificate is undone by revoking it; the files saved from it stay."));
    }

    /// <summary>
    /// The semantic PowerShell of a rollback object whose every step is a CA step – the same <c>certutil -config … -revoke / -deny
    /// / …</c> commands (<see cref="CertificateAuthorityPlanner.Equivalent"/>, no module) the forward CA plans carry, so the
    /// exported undo script has the <c>certutil</c> lines and needs no ActiveDirectory module; null for any other object (its
    /// steps are written one by one).
    /// </summary>
    private static PowerShellEquivalent? CertificateAuthorityEquivalent(IReadOnlyList<PlannedChange> steps) =>
        steps.Count > 0 && steps.All(s => s.CertificateAuthority is not null && s.Action is ChangeAction.ApproveCertificateRequest
            or ChangeAction.DenyCertificateRequest or ChangeAction.RevokeCertificate or ChangeAction.UnrevokeCertificate or ChangeAction.PublishCrl)
            ? new PowerShellEquivalent([.. steps.Select(s => CertificateAuthorityPlanner.Equivalent(s.CertificateAuthority!.Ca, s.Action, s.CertificateAuthority))])
            : null;

    private static PlannedChange Step(ChangeAction action, CertificateAuthorityChange ca) => new() { Action = action, CertificateAuthority = ca };

    private static ValidationIssue NotReversible(string message) => new(IssueSeverity.Warning, IssueCodes.NotReversible, message);
}
