using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Core.Tests.Batch;

/// <summary>
/// The rollback of CA steps (docs/dev/p-certificate-services.md 3.5, rule 5; <c>RollbackPlanner.InvertCertificateAuthority</c>):
/// an issuance is undone by revoking the new certificate or denying the pending request, a hold by an unrevocation and back;
/// the rest is not reversible; a deferred step has nothing to undo.
/// </summary>
public sealed class RollbackPlannerCertificateAuthorityTests
{
    private const string Person = "CN=Łucja Żółć-Nowak,OU=Pracownicy,DC=contoso,DC=test";
    private static readonly CaTarget Ca = KeyFileSamples.IssuingCa;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static BatchResult Result(params (PlannedChange Change, bool Succeeded, CaStepOutcome? Outcome)[] steps)
    {
        var plan = new ObjectPlan
        {
            DistinguishedName = Person,
            DisplayName = "Łucja Żółć-Nowak",
            Changes = [.. steps.Select(s => s.Change)],
        };
        var changes = steps.Select(s => new ChangeResult(s.Change, s.Succeeded) { CertificateAuthority = s.Outcome }).ToList();
        var objectResult = new ObjectResult(plan, ObjectResultStatus.Succeeded, changes, Person, PkiSamples.Now, PkiSamples.Now);
        return new BatchResult(new ChangePlan { Objects = [plan], OneAtATime = true, Title = "Certyfikaty" }, [objectResult], PkiSamples.DcHost, "operator", PkiSamples.Now, PkiSamples.Now, false);
    }

    private static PlannedChange Step(ChangeAction action, CertificateAuthorityChange ca) => new() { Action = action, CertificateAuthority = ca };

    [Fact]
    public void AHold_IsUnrevoked_AndAnUnrevocation_IsHeldAgain()
    {
        var hold = Step(ChangeAction.RevokeCertificate, new CertificateAuthorityChange
        {
            Ca = Ca,
            RequestId = 4,
            SerialNumber = "5A04",
            Reason = CaRevocationReason.CertificateHold,
            EffectiveAt = PkiSamples.Now,
            TemplateCn = "Podpis",
            RequesterName = @"CONTOSO\lucja.zolc",
        });
        var unrevoke = Step(ChangeAction.UnrevokeCertificate, new CertificateAuthorityChange { Ca = Ca, SerialNumber = "5A05" });

        var rollback = new RollbackPlanner().CreateRollbackPlan(Result((hold, true, new CaStepOutcome()), (unrevoke, true, new CaStepOutcome())));

        var plan = Assert.Single(rollback.Objects);
        Assert.True(rollback.OneAtATime);
        Assert.Equal("Rollback: Certyfikaty", rollback.Title);
        Assert.Empty(plan.Issues);
        Assert.Equal([ChangeAction.RevokeCertificate, ChangeAction.UnrevokeCertificate], plan.Changes.Select(c => c.Action));
        var heldAgain = plan.Changes[0].CertificateAuthority!;
        Assert.Equal(("5A05", CaRevocationReason.CertificateHold, CaRowDisposition.Issued), (heldAgain.SerialNumber, heldAgain.Reason!.Value, heldAgain.PlannedDisposition!.Value));
        var unheld = plan.Changes[1].CertificateAuthority!;
        Assert.Equal((Ca, 4, "5A04", CaRowDisposition.Revoked, "Podpis"), (unheld.Ca, unheld.RequestId!.Value, unheld.SerialNumber, unheld.PlannedDisposition!.Value, unheld.TemplateCn));
        Assert.Null(unheld.Reason);
        Assert.Null(unheld.EffectiveAt);
    }

    [Fact]
    public void ApproveDeny_FinalRevocations_AndCrls_AreNotReversible()
    {
        var steps = new (PlannedChange, bool, CaStepOutcome?)[]
        {
            (Step(ChangeAction.ApproveCertificateRequest, new CertificateAuthorityChange { Ca = Ca, RequestId = 1 }), true, new CaStepOutcome()),
            (Step(ChangeAction.DenyCertificateRequest, new CertificateAuthorityChange { Ca = Ca, RequestId = 2 }), true, new CaStepOutcome()),
            (Step(ChangeAction.RevokeCertificate, new CertificateAuthorityChange { Ca = Ca, SerialNumber = "5A03", Reason = CaRevocationReason.KeyCompromise }), true, new CaStepOutcome()),
            (Step(ChangeAction.PublishCrl, new CertificateAuthorityChange { Ca = Ca, Crl = CaCrlPublish.Base }), true, new CaStepOutcome()),
            (Step(ChangeAction.RevokeCertificate, new CertificateAuthorityChange { Ca = Ca, SerialNumber = "5A06", Reason = CaRevocationReason.CertificateHold }), false, null),
        };

        var plan = Assert.Single(new RollbackPlanner().CreateRollbackPlan(Result(steps)).Objects);

        Assert.Empty(plan.Changes);
        Assert.Equal(4, plan.Issues.Count);
        Assert.All(plan.Issues, i => Assert.Equal((IssueSeverity.Warning, IssueCodes.NotReversible), (i.Severity, i.Code)));
        Assert.True(plan.IsNoOp);
    }

    [Fact]
    public void AnIssuance_IsUndoneByRevokingTheNewCertificate_AndTheSupersededOneStaysRevoked()
    {
        var issuance = Step(ChangeAction.IssueCertificate, new CertificateAuthorityChange { Ca = Ca, TemplateCn = "Podpis", RequesterName = @"CONTOSO\lucja.zolc" });
        var superseded = Step(ChangeAction.RevokeCertificate, new CertificateAuthorityChange { Ca = Ca, SerialNumber = "5A01", Reason = CaRevocationReason.Superseded, AfterIssuance = true });
        var issued = new CaStepOutcome
        {
            RequestId = 9,
            Disposition = CaSubmitDisposition.Issued,
            SerialNumber = "5A09",
            Issuance = new IssuanceOutcome(IssuanceStatus.Issued),
        };

        var plan = Assert.Single(new RollbackPlanner().CreateRollbackPlan(Result((issuance, true, issued), (superseded, true, new CaStepOutcome()))).Objects);

        var revoke = Assert.Single(plan.Changes);
        Assert.Equal(ChangeAction.RevokeCertificate, revoke.Action);
        var ca = revoke.CertificateAuthority!;
        Assert.Equal((Ca, 9, "5A09", CaRevocationReason.Unspecified, "Podpis", @"CONTOSO\lucja.zolc"),
            (ca.Ca, ca.RequestId!.Value, ca.SerialNumber, ca.Reason!.Value, ca.TemplateCn, ca.RequesterName));
        Assert.Null(ca.Issuance);
        Assert.False(ca.AfterIssuance);
        Assert.Equal(2, plan.Issues.Count(i => i.Code == IssueCodes.NotReversible));
    }

    [Fact]
    public void APendingIssuance_IsUndoneByDenyingTheRequest_AndADeferredStepHasNothingToUndo()
    {
        var issuance = Step(ChangeAction.IssueCertificate, new CertificateAuthorityChange { Ca = Ca });
        var deferred = Step(ChangeAction.RevokeCertificate, new CertificateAuthorityChange { Ca = Ca, SerialNumber = "5A01", Reason = CaRevocationReason.Superseded, AfterIssuance = true });
        var pending = new CaStepOutcome { RequestId = 17, Disposition = CaSubmitDisposition.UnderSubmission, Issuance = new IssuanceOutcome(IssuanceStatus.Pending) };

        var plan = Assert.Single(new RollbackPlanner().CreateRollbackPlan(Result((issuance, true, pending), (deferred, true, new CaStepOutcome { Deferred = true }))).Objects);

        var deny = Assert.Single(plan.Changes);
        Assert.Equal(ChangeAction.DenyCertificateRequest, deny.Action);
        Assert.Equal((17, CaRowDisposition.Pending), (deny.CertificateAuthority!.RequestId!.Value, deny.CertificateAuthority.PlannedDisposition!.Value));
        Assert.Empty(plan.Issues);
    }

    [Fact]
    public void AnIssuanceWithoutItsSerialOrRequest_CannotBeUndone()
    {
        var issuance = Step(ChangeAction.IssueCertificate, new CertificateAuthorityChange { Ca = Ca });

        var issued = Assert.Single(new RollbackPlanner().CreateRollbackPlan(Result((issuance, true, new CaStepOutcome { Issuance = new IssuanceOutcome(IssuanceStatus.Issued) }))).Objects);
        var pending = Assert.Single(new RollbackPlanner().CreateRollbackPlan(Result((issuance, true, new CaStepOutcome { Disposition = CaSubmitDisposition.UnderSubmission }))).Objects);

        Assert.Empty(issued.Changes);
        Assert.Single(issued.Issues, i => i.Code == IssueCodes.NotReversible);
        Assert.Empty(pending.Changes);
        Assert.Single(pending.Issues, i => i.Code == IssueCodes.NotReversible);
    }

    [Fact]
    public async Task TheUndoOfAHold_RunsAgainstTheCa()
    {
        var time = new ManualTimeProvider(PkiSamples.Now);
        var builder = new FakeDirectoryBuilder(timeProvider: time);
        builder.AddSampleCompany();
        var fake = new FakeCertificateAuthority(time);
        var record = fake[Ca].AddIssued(CertificateInventorySamples.InPartition(0x5A07, 0), @"CONTOSO\lucja.zolc", "Podpis", PkiSamples.Now.AddDays(-5));
        var serial = record.Certificate!.SerialNumber;
        var plan = new ChangePlan
        {
            OneAtATime = true,
            Objects =
            [
                new ObjectPlan
                {
                    DistinguishedName = Person,
                    DisplayName = "Łucja Żółć-Nowak",
                    Changes = [Step(ChangeAction.RevokeCertificate, new CertificateAuthorityChange { Ca = Ca, SerialNumber = serial, Reason = CaRevocationReason.CertificateHold })],
                },
            ],
        };
        var executor = new BatchExecutor(new InMemoryAuditLog(), time, caClient: fake);

        var held = await executor.ExecuteAsync(builder.Session, plan, null, null, Ct);
        Assert.Equal(CaRevocationReason.CertificateHold, record.RevokedReason);
        var undone = await executor.ExecuteAsync(builder.Session, new RollbackPlanner().CreateRollbackPlan(held), null, null, Ct);

        Assert.Equal(1, undone.SucceededCount);
        Assert.Equal(CaRowDisposition.Issued, record.Disposition);
        Assert.Null(record.RevokedReason);
    }
}
