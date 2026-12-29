using AdMng.Core.ActiveDirectory;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Model;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Core.Tests.Pki.Ca;

/// <summary>
/// <see cref="CertificateAuthorityPlanner"/> (docs/dev/p-certificate-services.md 3.5, rule 5): one object per row under the
/// requester's account (else the CA's enrollment service), validation before any CA call (availability, roles, the dispositions
/// the caller re-read), the <c>certutil</c> equivalents with positional arguments, what cannot be undone – and the plan run by
/// the executor against <see cref="FakeCertificateAuthority"/>.
/// </summary>
public sealed class CertificateAuthorityPlannerTests
{
    private static readonly CaTarget Ca = KeyFileSamples.IssuingCa;

    private readonly ManualTimeProvider _time = new(PkiSamples.Now);
    private readonly FakeDirectoryBuilder _builder;
    private readonly SampleCompany _company;
    private readonly CertificateInventorySample _sample;
    private PkiSnapshot? _snapshot;

    public CertificateAuthorityPlannerTests()
    {
        _builder = new FakeDirectoryBuilder(timeProvider: _time);
        _company = _builder.AddSampleCompany();
        _sample = _builder.AddCertificateInventorySample(_company);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Requester(string dn) => @"CONTOSO\" + _builder.Session.GetValues(dn, Attr.SamAccountName).Single();

    private async Task<PkiSnapshot> SnapshotAsync() =>
        _snapshot ??= await PkiOverviewReader.ReadAsync(_builder.Session, new PkiReadOptions { Time = _time }, null, Ct);

    private async Task<CaPlanContext> ContextAsync(CaRoles roles = CaRoles.Officer | CaRoles.Administrator | CaRoles.Read | CaRoles.Enroll) =>
        new(roles, await SnapshotAsync(), PkiSamples.Now);

    private async Task<string> TemplateOidAsync(string cn) => (await SnapshotAsync()).Templates.Single(t => t.Cn == cn).Oid!;

    [Fact]
    public async Task ARevocation_IsPlannedPerRow_UnderTheRequestersAccount_OrTheCa()
    {
        var oid = await TemplateOidAsync(PublicKeyTemplates.Esc1Safe);
        var request = new CaActionRequest(Ca, ChangeAction.RevokeCertificate,
        [
            new CaRow(11, CaRowDisposition.Issued) { RequesterName = Requester(_company.JanKowalski), SerialNumber = "5A11", Template = oid, CommonName = "Jan Kowalski" },
            new CaRow(12, CaRowDisposition.Issued) { RequesterName = @"ODDZIAL\lucja.zolc", SerialNumber = "5A12", Template = "User" },
            new CaRow(13, CaRowDisposition.Revoked) { RequesterName = Requester(_company.PawelLewandowski), SerialNumber = "5A13", RevokedReason = CaRevocationReason.KeyCompromise },
            new CaRow(14, CaRowDisposition.Revoked) { RequesterName = Requester(_company.PawelLewandowski), SerialNumber = "5A14", RevokedReason = CaRevocationReason.CertificateHold },
        ])
        {
            Reason = CaRevocationReason.Superseded,
            Title = "Odwołaj certyfikaty",
        };

        var plan = await CertificateAuthorityPlanner.PlanAsync(_builder.Session, request, await ContextAsync(), Ct);

        Assert.True(plan.OneAtATime);
        Assert.Equal("Odwołaj certyfikaty", plan.Title);
        Assert.Equal(PkiSamples.Now, plan.CreatedAt);
        Assert.Equal(_builder.Session.Info.Server, plan.Server);
        Assert.Equal(4, plan.Objects.Count);

        var jan = plan.Objects[0];
        Assert.True(AdMng.Core.Ldap.DistinguishedName.AreEqual(_company.JanKowalski, jan.DistinguishedName));
        Assert.Equal("Jan Kowalski", jan.DisplayName);
        Assert.Equal(ObjectKind.User, jan.Kind);
        Assert.Empty(jan.Issues);
        var step = Assert.Single(jan.Changes);
        Assert.Equal(ChangeAction.RevokeCertificate, step.Action);
        var ca = step.CertificateAuthority!;
        Assert.Equal((Ca, 11, "5A11", CaRevocationReason.Superseded), (ca.Ca, ca.RequestId!.Value, ca.SerialNumber, ca.Reason!.Value));
        Assert.Equal(PublicKeyTemplates.Esc1Safe, ca.TemplateCn);
        Assert.Equal(CaRowDisposition.Issued, ca.PlannedDisposition);
        Assert.Equal(Requester(_company.JanKowalski), ca.RequesterName);
        Assert.False(step.HasErrors);
        Assert.Contains(step.Issues, i => i.Code == IssueCodes.NotReversible && i.Severity == IssueSeverity.Warning);

        var unresolved = plan.Objects[1];
        Assert.True(AdMng.Core.Ldap.DistinguishedName.AreEqual(_sample.Pki.IssuingCa, unresolved.DistinguishedName));
        Assert.Equal(@"ODDZIAL\lucja.zolc", unresolved.DisplayName);
        Assert.Contains(unresolved.Issues, i => i.Code == CaIssueCodes.RequesterUnresolved && i.Severity == IssueSeverity.Warning);
        Assert.Equal("User", unresolved.Changes[0].CertificateAuthority!.TemplateCn);
        Assert.False(unresolved.HasErrors);

        Assert.Contains(plan.Objects[2].Changes[0].Issues, i => i.Code == CaIssueCodes.NotIssued && i.Severity == IssueSeverity.Error);
        Assert.False(plan.Objects[3].HasErrors);
        Assert.Equal(3, plan.ExecutableCount);
    }

    [Fact]
    public async Task TheEquivalents_AreCertutilWithPositionalArguments_AndNoModule()
    {
        var context = await ContextAsync();
        var revoke = await CertificateAuthorityPlanner.PlanAsync(_builder.Session, new CaActionRequest(Ca, ChangeAction.RevokeCertificate,
            [new CaRow(11, CaRowDisposition.Issued) { SerialNumber = "5A11" }])
        {
            Reason = CaRevocationReason.KeyCompromise,
            EffectiveAt = new DateTimeOffset(2026, 10, 20, 6, 30, 0, TimeSpan.Zero),
        }, context, Ct);
        var approve = await CertificateAuthorityPlanner.PlanAsync(_builder.Session, new CaActionRequest(Ca, ChangeAction.ApproveCertificateRequest,
            [new CaRow(21, CaRowDisposition.Pending)]), context, Ct);
        var deny = await CertificateAuthorityPlanner.PlanAsync(_builder.Session, new CaActionRequest(Ca, ChangeAction.DenyCertificateRequest,
            [new CaRow(22, CaRowDisposition.Pending)]), context, Ct);
        var unrevoke = await CertificateAuthorityPlanner.PlanAsync(_builder.Session, new CaActionRequest(Ca, ChangeAction.UnrevokeCertificate,
            [new CaRow(23, CaRowDisposition.Revoked) { SerialNumber = "5A23", RevokedReason = CaRevocationReason.CertificateHold }]), context, Ct);
        var crl = await CertificateAuthorityPlanner.PlanAsync(_builder.Session, new CaActionRequest(Ca, ChangeAction.PublishCrl, []) { Crl = CaCrlPublish.Base | CaCrlPublish.Delta }, context, Ct);
        var delta = await CertificateAuthorityPlanner.PlanAsync(_builder.Session, new CaActionRequest(Ca, ChangeAction.PublishCrl, []) { Crl = CaCrlPublish.Delta }, context, Ct);
        var baseOnly = await CertificateAuthorityPlanner.PlanAsync(_builder.Session, new CaActionRequest(Ca, ChangeAction.PublishCrl, []) { Crl = CaCrlPublish.Base }, context, Ct);
        var config = "-config '" + Ca.ConfigString + "'";

        var scripts = new[] { revoke, approve, deny, unrevoke, crl, delta, baseOnly }.Select(p => new PowerShellExporter().Export(p, PkiSamples.DcHost)).ToList();

        Assert.Contains($"certutil {config} -revoke '5A11' '1'", scripts[0], StringComparison.Ordinal);
        Assert.Contains("# The plan's revocation takes effect at 2026-10-20 06:30 UTC; certutil -revoke revokes now.", scripts[0], StringComparison.Ordinal);
        Assert.Contains($"certutil {config} -resubmit '21'", scripts[1], StringComparison.Ordinal);
        Assert.Contains($"certutil {config} -deny '22'", scripts[2], StringComparison.Ordinal);
        Assert.Contains($"certutil {config} -revoke '5A23' 'unrevoke'", scripts[3], StringComparison.Ordinal);
        Assert.Contains($"certutil {config} -crl", scripts[4], StringComparison.Ordinal);
        Assert.DoesNotContain("'delta'", scripts[4], StringComparison.Ordinal);
        Assert.Contains($"certutil {config} -crl 'delta'", scripts[5], StringComparison.Ordinal);

        // certutil has no switch for the base CRL alone: the equivalent of a base-only step says that -crl does more.
        Assert.Contains($"certutil {config} -crl", scripts[6], StringComparison.Ordinal);
        Assert.Contains("# certutil -crl also publishes a delta CRL when the CA has delta CRLs; the plan publishes the base CRL only.", scripts[6], StringComparison.Ordinal);
        Assert.All([crl, delta], p => Assert.Null(p.Objects[0].PowerShell!.Commands.Single().Comment));
        Assert.All(scripts, s => Assert.DoesNotContain("#Requires", s, StringComparison.Ordinal));
        Assert.All([revoke, approve, deny, unrevoke, crl], p => Assert.Equal(string.Empty, p.Objects[0].PowerShell!.Commands.Single().Module));
        Assert.Equal(new DateTimeOffset(2026, 10, 20, 6, 30, 0, TimeSpan.Zero), revoke.Objects[0].Changes[0].CertificateAuthority!.EffectiveAt);
    }

    [Fact]
    public async Task ApproveAndDeny_NeedAPendingRequest_AndCannotBeUndone()
    {
        var context = await ContextAsync();
        var rows = new[] { new CaRow(21, CaRowDisposition.Pending), new CaRow(22, CaRowDisposition.Issued) { SerialNumber = "5A22" }, new CaRow(23, CaRowDisposition.Denied) };

        foreach (var action in new[] { ChangeAction.ApproveCertificateRequest, ChangeAction.DenyCertificateRequest })
        {
            var plan = await CertificateAuthorityPlanner.PlanAsync(_builder.Session, new CaActionRequest(Ca, action, rows), context, Ct);

            Assert.False(plan.Objects[0].HasErrors);
            Assert.All(plan.Objects.Skip(1), o => Assert.Contains(o.Changes[0].Issues, i => i.Code == CaIssueCodes.NotPending));
            Assert.All(plan.Objects, o => Assert.Contains(o.Changes[0].Issues, i => i.Code == IssueCodes.NotReversible));
            Assert.Equal(21, plan.Objects[0].Changes[0].CertificateAuthority!.RequestId);
            Assert.Null(plan.Objects[0].Changes[0].CertificateAuthority!.SerialNumber);
            Assert.Equal(CaRowDisposition.Pending, plan.Objects[0].Changes[0].CertificateAuthority!.PlannedDisposition);
        }
    }

    [Fact]
    public async Task Unrevoke_NeedsAHold_AndIsReversible()
    {
        var plan = await CertificateAuthorityPlanner.PlanAsync(_builder.Session, new CaActionRequest(Ca, ChangeAction.UnrevokeCertificate,
        [
            new CaRow(31, CaRowDisposition.Revoked) { SerialNumber = "5A31", RevokedReason = CaRevocationReason.CertificateHold },
            new CaRow(32, CaRowDisposition.Revoked) { SerialNumber = "5A32", RevokedReason = CaRevocationReason.KeyCompromise },
            new CaRow(33, CaRowDisposition.Issued) { SerialNumber = "5A33" },
        ]), await ContextAsync(), Ct);

        Assert.Empty(plan.Objects[0].Changes[0].Issues);
        Assert.Equal("5A31", plan.Objects[0].Changes[0].CertificateAuthority!.SerialNumber);
        Assert.Null(plan.Objects[0].Changes[0].CertificateAuthority!.Reason);
        Assert.All(plan.Objects.Skip(1), o => Assert.Contains(o.Changes[0].Issues, i => i.Code == CaIssueCodes.NotOnHold && i.Severity == IssueSeverity.Error));
    }

    [Fact]
    public async Task AHoldIsReversible_AndAReasonTheWindowDoesNotOffer_IsAnError()
    {
        var context = await ContextAsync();
        var row = new CaRow(11, CaRowDisposition.Issued) { SerialNumber = "5A11" };

        var hold = await CertificateAuthorityPlanner.PlanAsync(_builder.Session, new CaActionRequest(Ca, ChangeAction.RevokeCertificate, [row]) { Reason = CaRevocationReason.CertificateHold }, context, Ct);
        var caCompromise = await CertificateAuthorityPlanner.PlanAsync(_builder.Session, new CaActionRequest(Ca, ChangeAction.RevokeCertificate, [row]) { Reason = CaRevocationReason.CaCompromise }, context, Ct);
        var twice = await CertificateAuthorityPlanner.PlanAsync(_builder.Session, new CaActionRequest(Ca, ChangeAction.RevokeCertificate, [row, row]), context, Ct);

        Assert.DoesNotContain(hold.Objects[0].Changes[0].Issues, i => i.Code == IssueCodes.NotReversible);
        Assert.Contains(caCompromise.Objects[0].Changes[0].Issues, i => i.Code == IssueCodes.InvalidValue && i.Severity == IssueSeverity.Error);
        Assert.False(twice.Objects[0].HasErrors);
        Assert.Contains(twice.Objects[1].Changes[0].Issues, i => i.Code == IssueCodes.DuplicateInBatch);
    }

    [Fact]
    public async Task AHeldCertificate_MayOnlyMoveToAFinalReason_AndItsRollbackNeverReleasesTheEarlierHold()
    {
        var context = await ContextAsync();
        var held = new CaRow(14, CaRowDisposition.Revoked) { SerialNumber = "5A14", RevokedReason = CaRevocationReason.CertificateHold };

        var again = await CertificateAuthorityPlanner.PlanAsync(_builder.Session, new CaActionRequest(Ca, ChangeAction.RevokeCertificate, [held]) { Reason = CaRevocationReason.CertificateHold }, context, Ct);
        var final = await CertificateAuthorityPlanner.PlanAsync(_builder.Session, new CaActionRequest(Ca, ChangeAction.RevokeCertificate, [held]) { Reason = CaRevocationReason.Superseded }, context, Ct);

        var refused = Assert.Single(again.Objects[0].Changes[0].Issues, i => i.Severity == IssueSeverity.Error);
        Assert.Equal(CaIssueCodes.NotIssued, refused.Code);
        Assert.False(final.Objects[0].HasErrors);
        Assert.Contains(final.Objects[0].Changes[0].Issues, i => i.Code == IssueCodes.NotReversible);

        // Had such a step run (an older plan), its undo would not take the certificate off a hold it had before.
        var step = again.Objects[0].Changes[0];
        var result = new BatchResult(again,
            [new ObjectResult(again.Objects[0], ObjectResultStatus.Succeeded, [new ChangeResult(step, true) { CertificateAuthority = new CaStepOutcome() }], again.Objects[0].DistinguishedName, PkiSamples.Now, PkiSamples.Now)],
            PkiSamples.DcHost, "operator", PkiSamples.Now, PkiSamples.Now, false);
        var rollback = Assert.Single(new RollbackPlanner().CreateRollbackPlan(result).Objects);
        Assert.Empty(rollback.Changes);
        Assert.Single(rollback.Issues, i => i.Code == IssueCodes.NotReversible);
    }

    [Fact]
    public async Task ARoleTheOperatorLacks_AndACaThatCannotBeReached_AreErrorsOfEveryStep()
    {
        var readOnly = await ContextAsync(CaRoles.Read | CaRoles.Enroll);
        var officer = await ContextAsync(CaRoles.Officer);
        var unreachable = (await ContextAsync()) with { Availability = new CaClientAvailability(CaClientState.NeedsWindowsAccount) { AccountName = @"CONTOSO\operator" } };
        var rows = new[] { new CaRow(11, CaRowDisposition.Issued) { SerialNumber = "5A11" }, new CaRow(12, CaRowDisposition.Issued) { SerialNumber = "5A12" } };

        var revoke = await CertificateAuthorityPlanner.PlanAsync(_builder.Session, new CaActionRequest(Ca, ChangeAction.RevokeCertificate, rows), readOnly, Ct);
        var crl = await CertificateAuthorityPlanner.PlanAsync(_builder.Session, new CaActionRequest(Ca, ChangeAction.PublishCrl, []), officer, Ct);
        var offline = await CertificateAuthorityPlanner.PlanAsync(_builder.Session, new CaActionRequest(Ca, ChangeAction.RevokeCertificate, rows), unreachable, Ct);

        Assert.All(revoke.Objects, o => Assert.Equal(["Officer"], o.Changes[0].Issues.Single(i => i.Code == CaIssueCodes.RoleMissing).Arguments));
        Assert.Equal(["Administrator"], crl.Objects.Single().Changes[0].Issues.Single(i => i.Code == CaIssueCodes.RoleMissing).Arguments);
        Assert.All(offline.Objects, o => Assert.Equal(["NeedsWindowsAccount"], o.Changes[0].Issues.Single(i => i.Code == CaIssueCodes.Unavailable).Arguments));
        Assert.Equal(0, offline.ExecutableCount);

        // Nothing is sent: the executor skips every object with errors.
        var fake = new FakeCertificateAuthority(_time);
        var result = await new BatchExecutor(new InMemoryAuditLog(), _time, caClient: fake).ExecuteAsync(_builder.Session, offline, null, null, Ct);
        Assert.Empty(fake.Calls);
        Assert.Equal(0, result.SucceededCount);
    }

    [Fact]
    public async Task PublishingACrl_IsOneStepOnTheCasObject()
    {
        var plan = await CertificateAuthorityPlanner.PlanAsync(_builder.Session, new CaActionRequest(Ca, ChangeAction.PublishCrl, [new CaRow(1, CaRowDisposition.Issued)])
        {
            Crl = CaCrlPublish.None,
        }, await ContextAsync(), Ct);

        var crl = Assert.Single(plan.Objects);
        Assert.True(AdMng.Core.Ldap.DistinguishedName.AreEqual(_sample.Pki.IssuingCa, crl.DistinguishedName));
        Assert.Equal(PkiSamples.IssuingCaName, crl.DisplayName);
        Assert.Equal(CaCrlPublish.Base, crl.Changes[0].CertificateAuthority!.Crl);
        Assert.Contains(crl.Changes[0].Issues, i => i.Code == IssueCodes.NotReversible);
    }

    [Fact]
    public async Task ACaTheSnapshotDoesNotKnow_IsPlacedUnderEnrollmentServices()
    {
        var other = new CaTarget("srv-ca09.contoso.test", "Inny urząd");

        var plan = await CertificateAuthorityPlanner.PlanAsync(_builder.Session, new CaActionRequest(other, ChangeAction.PublishCrl, []), await ContextAsync(), Ct);

        Assert.Equal("CN=Inny urząd,CN=Enrollment Services,CN=Public Key Services,CN=Services,CN=Configuration,DC=contoso,DC=test", plan.Objects[0].DistinguishedName);
    }

    [Fact]
    public async Task TheTemplateColumn_NamesTheTemplatesCn()
    {
        var snapshot = await SnapshotAsync();
        var oid = await TemplateOidAsync(PublicKeyTemplates.Esc1Safe);

        Assert.Equal(PublicKeyTemplates.Esc1Safe, CertificateAuthorityPlanner.TemplateCn(oid, snapshot));
        Assert.Equal(PublicKeyTemplates.User, CertificateAuthorityPlanner.TemplateCn("user", snapshot));
        Assert.Equal("StaryWzór", CertificateAuthorityPlanner.TemplateCn("StaryWzór", snapshot));
        Assert.Null(CertificateAuthorityPlanner.TemplateCn("1.3.6.1.4.1.311.21.8.999.1", snapshot));
        Assert.Null(CertificateAuthorityPlanner.TemplateCn(" ", snapshot));
    }

    [Fact]
    public async Task OnlyTheFiveCaActions_ArePlanned()
    {
        var context = await ContextAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => CertificateAuthorityPlanner.PlanAsync(_builder.Session, new CaActionRequest(Ca, ChangeAction.IssueCertificate, []), context, Ct));
        await Assert.ThrowsAsync<ArgumentException>(() => CertificateAuthorityPlanner.PlanAsync(_builder.Session, new CaActionRequest(Ca, ChangeAction.Modify, []), context, Ct));
        Assert.Equal("CaActionRequest(RevokeCertificate, 0 rows)", new CaActionRequest(Ca, ChangeAction.RevokeCertificate, []) { Title = "Odwołaj" }.ToString());
    }

    [Fact]
    public async Task ThePlan_RunsAgainstTheCa_AndIsAuditedUnderTheAccount()
    {
        var fake = new FakeCertificateAuthority(_time);
        var janRequester = Requester(_company.JanKowalski);
        var issued = fake[Ca].AddIssued(CertificateInventorySamples.InPartition(0x5A41, 0), janRequester, "User", PkiSamples.Now.AddDays(-20));
        var other = fake[Ca].AddIssued(CertificateInventorySamples.InPartition(0x5A42, 0), @"CONTOSO\ktos.usuniety", "User", PkiSamples.Now.AddDays(-20));
        var rows = new List<CaRow>();
        await using (var session = await fake.ConnectAsync(Ca, _builder.Session, Ct))
        {
            foreach (var id in new[] { issued.RequestId, other.RequestId })
            {
                await foreach (var batch in session.ReadViewAsync(new CaViewQuery(null) { RequestId = id }, Ct))
                {
                    rows.AddRange(batch);
                }
            }
        }

        var plan = await CertificateAuthorityPlanner.PlanAsync(_builder.Session, new CaActionRequest(Ca, ChangeAction.RevokeCertificate, rows)
        {
            Reason = CaRevocationReason.KeyCompromise,
        }, await ContextAsync(), Ct);
        var audit = new InMemoryAuditLog();
        var result = await new BatchExecutor(audit, _time, caClient: fake).ExecuteAsync(_builder.Session, plan, null, null, Ct);

        Assert.Equal(2, result.SucceededCount);
        Assert.Equal(CaRowDisposition.Revoked, issued.Disposition);
        Assert.Equal(CaRevocationReason.KeyCompromise, other.RevokedReason);
        Assert.True(AdMng.Core.Ldap.DistinguishedName.AreEqual(_company.JanKowalski, audit.Entries[0].DistinguishedName));
        Assert.True(AdMng.Core.Ldap.DistinguishedName.AreEqual(_sample.Pki.IssuingCa, audit.Entries[1].DistinguishedName));
        Assert.All(audit.Entries, e => Assert.Equal(Ca.ConfigString, e.Server));
        Assert.Equal("Reason=KeyCompromise", audit.Entries[0].NewValue);
        Assert.Equal(PublicKeyTemplates.User, audit.Entries[0].Attribute);
    }
}
