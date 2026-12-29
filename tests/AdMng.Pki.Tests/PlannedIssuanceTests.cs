using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Testing;
using AdMng.Testing.Pki;
using static AdMng.Pki.Tests.IssuanceTestKit;

namespace AdMng.Pki.Tests;

/// <summary>
/// The whole issuance as the window runs it (docs/dev/p-certificate-services.md 3.3, 3.12): the people read from AD,
/// <see cref="KeyFileIssuancePlanner"/>'s plan over the live folders, then the batch executor with the real
/// <see cref="CertificateIssuer"/> against <see cref="FakeCertificateAuthority"/> – a re-issue writes over <c>.bak</c> names
/// and revokes the previous certificate the planner found, in the same run (a run without <c>.sig</c> files keeps the folder's
/// <c>.sig</c> and revokes nothing); a folder of another person and an expired agent certificate never reach the CA.
/// </summary>
public sealed class PlannedIssuanceTests : IDisposable
{
    private readonly ManualTimeProvider _time = new(PkiSamples.Now);
    private readonly InMemoryAuditLog _audit = new();
    private readonly FakeCertificateAuthority _ca;
    private readonly FakeKeyFileStore _store;
    private readonly KeyFileWriter _writer;
    private readonly FakeDirectoryBuilder _builder;
    private readonly KeyFileSample _sample;
    private readonly FakeEnrollmentAgentStore _agents = new();
    private readonly BatchExecutor _executor;
    private readonly List<IssuanceOutcome> _outcomes = [];

    public PlannedIssuanceTests()
    {
        _ca = new FakeCertificateAuthority(_time);
        _store = new FakeKeyFileStore(_time);
        _writer = new KeyFileWriter(_store);
        _builder = new FakeDirectoryBuilder(timeProvider: _time);
        _sample = _builder.AddKeyFileSample(_builder.AddSampleCompany());
        _executor = new BatchExecutor(_audit, _time, caClient: _ca, issuer: new CertificateIssuer(_agents, _writer, _time));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        foreach (var outcome in _outcomes)
        {
            outcome.Password?.Clear();
            outcome.SealingPassword?.Clear();
            outcome.HeldKey?.Dispose();
        }
    }

    [Fact]
    public async Task ThePlannersReissue_WritesTheNewFiles_AndRevokesThePreviousCertificateInTheSameRun()
    {
        var snapshot = await PkiOverviewReader.ReadAsync(_builder.Session, new PkiReadOptions(), null, Ct);
        var template = snapshot.Templates.Single(t => t.Cn == KeyFileTemplates.Signing);
        var (sig, certificate) = EarlierSig(KeyFileSamples.Lucja, 0x6A01);
        var previous = _ca[Ca].AddIssued(certificate, @"CONTOSO\lucja.zolc", template.Oid, PkiSamples.Now.AddDays(-40));
        _store.AddFile(Pfx(KeyFileSamples.Lucja), [1, 2, 3]);
        _store.AddFile(Sig(KeyFileSamples.Lucja), sig);
        var people = await IssuancePeopleReader.ReadAsync(_builder.Session, [_sample.Lucja, _sample.Jan], Ct);
        var request = new IssuancePlanRequest(people, Ca, template, KeyFileSamples.AgentCandidate.Agent, KeyFileSamples.Root);
        var context = new IssuancePlanContext(snapshot, CaAgentRestrictions.None, PkiSamples.Now)
        {
            LocalNow = RunTime,
            Roles = new Dictionary<CaTarget, CaRoles> { [Ca] = CaRoles.Enroll | CaRoles.Officer },
            AgentCandidates = await _agents.ListAsync(snapshot.TrustMaterial, null, PkiSamples.Now, Ct),
        };

        var plan = await KeyFileIssuancePlanner.PlanAsync(_builder.Session, _store, request, context, null, Ct);
        Assert.Equal(0, plan.ErrorCount);
        Assert.Empty(_ca.Calls);
        var result = await _executor.ExecuteAsync(_builder.Session, plan, null, null, Ct);

        Assert.All(result.Objects, o => Assert.Equal(ObjectResultStatus.Succeeded, o.Status));
        var lucja = Outcome(result.Objects[0]);
        Assert.Equal(IssuanceStatus.Issued, lucja.Status);
        Assert.Equal(new SupersededCertificate(Ca, FakeCertificateAuthorityExtensions.SerialOf(certificate)), lucja.Issuance?.Previous);
        Assert.Equal([Backup(KeyFileSamples.Lucja, ".pfx"), Backup(KeyFileSamples.Lucja, ".sig")], lucja.Files?.BackupFiles);
        Assert.Equal(lucja.CertificateDer, SigContainer.Read(_store.Content(Sig(KeyFileSamples.Lucja))).CertificateDer);
        using (var pfx = await _writer.ReadPfxAsync(Pfx(KeyFileSamples.Lucja), lucja.Password!, Ct))
        {
            Assert.Equal(PfxReadStatus.Ok, pfx.Status);
            // The chain the planner took from the snapshot: the issuing CA and the root, no downloads.
            Assert.Equal(KeyFileSamples.SigningChain.Order(ByteOrder.Instance), pfx.Chain.Order(ByteOrder.Instance), ByteEquality.Instance);
        }

        Assert.Equal(CaRowDisposition.Revoked, previous.Disposition);
        Assert.Equal(CaRevocationReason.Superseded, previous.RevokedReason);
        var jan = Outcome(result.Objects[1]);
        Assert.Equal(IssuanceStatus.Issued, jan.Status);
        Assert.Null(jan.Issuance?.Previous);
        Assert.Empty(jan.Files!.BackupFiles);
        Assert.Equal(["IssueCertificate", "RevokeCertificate", "IssueCertificate"], _audit.Entries.Select(e => e.Action));
        Assert.Equal(["Submit", "Revoke", "Submit"], _ca.Calls.Select(c => c.Operation).Where(o => o is "Submit" or "Revoke"));
        Assert.Equal(0, _ca.OpenSessions);
    }

    [Fact]
    public async Task AFolderOfAnotherPerson_StopsThatPersonBeforeAnyCaCall()
    {
        var snapshot = await PkiOverviewReader.ReadAsync(_builder.Session, new PkiReadOptions(), null, Ct);
        var template = snapshot.Templates.Single(t => t.Cn == KeyFileTemplates.Signing);
        var (sig, _) = EarlierSig(KeyFileSamples.Jan, 0x6A02);
        _store.AddFile(Sig(KeyFileSamples.Lucja), sig);
        var people = await IssuancePeopleReader.ReadAsync(_builder.Session, [_sample.Lucja, _sample.Jan], Ct);
        var request = new IssuancePlanRequest(people, Ca, template, KeyFileSamples.AgentCandidate.Agent, KeyFileSamples.Root);

        var plan = await KeyFileIssuancePlanner.PlanAsync(_builder.Session, _store, request, new IssuancePlanContext(snapshot, CaAgentRestrictions.None, PkiSamples.Now), null, Ct);
        var result = await _executor.ExecuteAsync(_builder.Session, plan, null, null, Ct);

        Assert.Contains(plan.Objects[0].Issues, i => i.Code == KeyFileIssueCodes.OwnerMismatch);
        Assert.NotEqual(ObjectResultStatus.Succeeded, result.Objects[0].Status);
        Assert.Equal(ObjectResultStatus.Succeeded, result.Objects[1].Status);
        _outcomes.Add(result.Objects[1].Changes[0].CertificateAuthority!.Issuance!);
        Assert.Single(_ca.Calls, c => c.Operation == "Submit");
        Assert.Equal(sig, _store.Content(Sig(KeyFileSamples.Lucja)));
    }

    [Fact]
    public async Task ARunWithoutSig_WritesThePfx_KeepsTheSig_AndRevokesNothing()
    {
        var snapshot = await PkiOverviewReader.ReadAsync(_builder.Session, new PkiReadOptions(), null, Ct);
        var template = snapshot.Templates.Single(t => t.Cn == KeyFileTemplates.Signing);
        var (sig, certificate) = EarlierSig(KeyFileSamples.Lucja, 0x6A01);
        var previous = _ca[Ca].AddIssued(certificate, @"CONTOSO\lucja.zolc", template.Oid, PkiSamples.Now.AddDays(-40));
        _store.AddFile(Pfx(KeyFileSamples.Lucja), [1, 2, 3]);
        _store.AddFile(Sig(KeyFileSamples.Lucja), sig);
        var people = await IssuancePeopleReader.ReadAsync(_builder.Session, [_sample.Lucja], Ct);
        var request = new IssuancePlanRequest(people, Ca, template, KeyFileSamples.AgentCandidate.Agent, KeyFileSamples.Root) { WriteSig = false };
        var context = new IssuancePlanContext(snapshot, CaAgentRestrictions.None, PkiSamples.Now)
        {
            LocalNow = RunTime,
            Roles = new Dictionary<CaTarget, CaRoles> { [Ca] = CaRoles.Enroll | CaRoles.Officer },
        };

        var plan = await KeyFileIssuancePlanner.PlanAsync(_builder.Session, _store, request, context, null, Ct);
        var result = await _executor.ExecuteAsync(_builder.Session, plan, null, null, Ct);

        Assert.Contains(plan.Objects[0].Changes[0].Issues, i => i.Code == KeyFileIssueCodes.SigKeepsPrevious);
        var obj = Assert.Single(result.Objects);
        Assert.Equal(ObjectResultStatus.Succeeded, obj.Status);
        Assert.Single(obj.Changes);
        var lucja = Outcome(obj);
        Assert.Equal(IssuanceStatus.Issued, lucja.Status);
        Assert.Null(lucja.Issuance?.Previous);
        Assert.Equal([Pfx(KeyFileSamples.Lucja)], lucja.Files?.WrittenFiles);
        Assert.Equal([Backup(KeyFileSamples.Lucja, ".pfx")], lucja.Files?.BackupFiles);
        Assert.Equal(sig, _store.Content(Sig(KeyFileSamples.Lucja)));
        Assert.Null(_store.Content(Backup(KeyFileSamples.Lucja, ".sig")));
        Assert.Equal(CaRowDisposition.Issued, previous.Disposition);
        Assert.DoesNotContain(_ca.Calls, c => c.Operation == "Revoke");
        Assert.Equal(["IssueCertificate"], _audit.Entries.Select(e => e.Action));
    }

    [Fact]
    public async Task AnExpiredAgentCertificate_FromTheRealStore_IsNotUsable_NotGone()
    {
        var expiredAt = KeyFileSamples.AgentCertificate.NotAfter.ToUniversalTime().AddDays(1);
        var agents = new EnrollmentAgentStore(location =>
            location == EnrollmentAgentLocation.CurrentUser ? [EnrollmentAgentStoreTests.Copy(KeyFileSamples.AgentCertificate)] : []);
        var snapshot = await PkiOverviewReader.ReadAsync(_builder.Session, new PkiReadOptions(), null, Ct);
        var template = snapshot.Templates.Single(t => t.Cn == KeyFileTemplates.Signing);
        var people = await IssuancePeopleReader.ReadAsync(_builder.Session, [_sample.Lucja], Ct);
        var request = new IssuancePlanRequest(people, Ca, template, KeyFileSamples.AgentCandidate.Agent, KeyFileSamples.Root);
        var context = new IssuancePlanContext(snapshot, CaAgentRestrictions.None, expiredAt)
        {
            LocalNow = RunTime,
            AgentCandidates = await agents.ListAsync(snapshot.TrustMaterial, null, expiredAt, Ct),
        };

        var plan = await KeyFileIssuancePlanner.PlanAsync(_builder.Session, _store, request, context, null, Ct);
        var result = await _executor.ExecuteAsync(_builder.Session, plan, null, null, Ct);

        var issue = Assert.Single(plan.Objects[0].Changes[0].Issues, i => i.Code is KeyFileIssueCodes.AgentNotUsable or KeyFileIssueCodes.AgentNotFound);
        Assert.Equal(KeyFileIssueCodes.AgentNotUsable, issue.Code);
        Assert.Equal(IssueSeverity.Error, issue.Severity);
        Assert.Equal(["Expired"], issue.Arguments);
        Assert.NotEqual(ObjectResultStatus.Succeeded, result.Objects[0].Status);
        Assert.DoesNotContain(_ca.Calls, c => c.Operation == "Submit");
    }

    /// <summary>The outcome of an object's issuance step (kept so that its secrets are cleared after the test).</summary>
    private IssuanceOutcome Outcome(ObjectResult result)
    {
        var outcome = result.Changes[0].CertificateAuthority?.Issuance ?? throw new InvalidOperationException("The object has no issuance outcome.");
        _outcomes.Add(outcome);
        return outcome;
    }

    private sealed class ByteOrder : IComparer<byte[]>
    {
        public static ByteOrder Instance { get; } = new();

        public int Compare(byte[]? x, byte[]? y) => x.AsSpan().SequenceCompareTo(y);
    }

    private sealed class ByteEquality : IEqualityComparer<byte[]>
    {
        public static ByteEquality Instance { get; } = new();

        public bool Equals(byte[]? x, byte[]? y) => x.AsSpan().SequenceEqual(y);

        public int GetHashCode(byte[] obj) => obj.Length;
    }
}
