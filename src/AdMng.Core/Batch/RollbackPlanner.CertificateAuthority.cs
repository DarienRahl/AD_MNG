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
    private static void InvertCertificateAuthority(PlannedChange change, CaStepOutcome? outcome, List<PlannedChange> steps, List<ValidationIssue> issues) =>
        throw new NotImplementedException("P4a B: RollbackPlanner.InvertCertificateAuthority (3.5).");
}
