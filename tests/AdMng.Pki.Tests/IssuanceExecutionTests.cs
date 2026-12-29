using System.Security.Cryptography.X509Certificates;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Testing;
using AdMng.Testing.Pki;
using static AdMng.Pki.Tests.IssuanceTestKit;

namespace AdMng.Pki.Tests;

/// <summary>
/// The issuance plan through the batch executor with the real <see cref="CertificateIssuer"/> (docs/dev/p-certificate-services.md
/// 3.3, 3.12) against <see cref="FakeCertificateAuthority"/>, <see cref="FakeKeyFileStore"/> and
/// <see cref="FakeEnrollmentAgentStore"/>: a re-issue writes the new files over <c>.bak</c> names and then revokes the previous
/// certificate (<i>superseded</i>) with <see cref="KeyFileIssuance.Previous"/> set; a pending issuance defers that revocation
/// and holds the key; files not written leave the previous certificate valid; a typed password is never handed back nor
/// audited; Stop during a held submit finishes that person and starts no other.
/// </summary>
public sealed class IssuanceExecutionTests : IDisposable
{
    private readonly ManualTimeProvider _time = new(PkiSamples.Now);
    private readonly InMemoryAuditLog _audit = new();
    private readonly FakeCertificateAuthority _ca;
    private readonly FakeKeyFileStore _store;
    private readonly KeyFileWriter _writer;
    private readonly FakeDirectoryBuilder _builder;
    private readonly BatchExecutor _executor;
    private readonly List<IssuanceOutcome> _outcomes = [];

    public IssuanceExecutionTests()
    {
        _ca = new FakeCertificateAuthority(_time);
        _store = new FakeKeyFileStore(_time);
        _writer = new KeyFileWriter(_store);
        _builder = new FakeDirectoryBuilder(timeProvider: _time);
        _builder.AddSampleCompany();
        _executor = new BatchExecutor(_audit, _time, caClient: _ca, issuer: new CertificateIssuer(new FakeEnrollmentAgentStore(), _writer, _time));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeCaState CaState => _ca[Ca];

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
    public async Task AReissue_WritesTheNewFilesOverBakNames_ThenRevokesThePreviousCertificate()
    {
        var previous = Earlier(KeyFileSamples.Lucja, 0x6A01);
        var issuance = Issuance(KeyFileSamples.Lucja) with { Previous = new SupersededCertificate(Ca, previous.Serial) };

        var result = await _executor.ExecuteAsync(_builder.Session, Plan(Reissue(issuance)), null, null, Ct);

        var obj = Assert.Single(result.Objects);
        Assert.Equal(ObjectResultStatus.Succeeded, obj.Status);
        var outcome = Outcome(obj);
        Assert.Equal(IssuanceStatus.Issued, outcome.Status);
        Assert.Equal(issuance.Previous, outcome.Issuance?.Previous);
        Assert.Equal([Backup(KeyFileSamples.Lucja, ".pfx"), Backup(KeyFileSamples.Lucja, ".sig")], outcome.Files?.BackupFiles);
        Assert.Equal(outcome.CertificateDer, SigContainer.Read(_store.Content(Sig(KeyFileSamples.Lucja))).CertificateDer);
        using (var pfx = await _writer.ReadPfxAsync(Pfx(KeyFileSamples.Lucja), outcome.Password!, Ct))
        {
            Assert.Equal(PfxReadStatus.Ok, pfx.Status);
        }

        var revoke = obj.Changes[1];
        Assert.True(revoke.Succeeded);
        Assert.False(revoke.CertificateAuthority!.Deferred);
        Assert.Equal(CaRowDisposition.Revoked, previous.Record.Disposition);
        Assert.Equal(CaRevocationReason.Superseded, previous.Record.RevokedReason);
        Assert.Equal(CaRowDisposition.Issued, CaState.Records[^1].Disposition);
        Assert.Equal(["Submit", "Revoke"], _ca.Calls.Select(c => c.Operation).Where(o => o is "Submit" or "Revoke"));
        Assert.Equal(["IssueCertificate", "RevokeCertificate"], _audit.Entries.Select(e => e.Action));
        Assert.All(_audit.Entries, e => Assert.Equal(Ca.ConfigString, e.Server));
        Assert.Equal(0, _ca.OpenSessions);
    }

    [Fact]
    public async Task APendingReissue_DefersTheRevocation_AndHoldsTheKey()
    {
        CaState.TemplateDispositions[Template.Cn] = CaSubmitDisposition.UnderSubmission;
        var previous = Earlier(KeyFileSamples.Lucja, 0x6A01);
        var issuance = Issuance(KeyFileSamples.Lucja) with { Previous = new SupersededCertificate(Ca, previous.Serial) };

        var result = await _executor.ExecuteAsync(_builder.Session, Plan(Reissue(issuance)), null, null, Ct);

        var obj = Assert.Single(result.Objects);
        Assert.Equal(ObjectResultStatus.Succeeded, obj.Status);
        var outcome = Outcome(obj);
        Assert.Equal(IssuanceStatus.Pending, outcome.Status);
        Assert.NotNull(outcome.HeldKey);
        Assert.NotNull(outcome.SealingPassword);
        Assert.NotNull(outcome.Password);
        Assert.Equal(issuance.Previous, outcome.Issuance?.Previous);
        Assert.True(obj.Changes[1].CertificateAuthority!.Deferred);
        Assert.Equal(CaRowDisposition.Issued, previous.Record.Disposition);
        Assert.DoesNotContain(_ca.Calls, c => c.Operation == "Revoke");
        Assert.Equal(["IssueCertificate"], _audit.Entries.Select(e => e.Action));
        Assert.Equal(previous.Sig, _store.Content(Sig(KeyFileSamples.Lucja)));
    }

    [Fact]
    public async Task FilesNotWritten_LeaveThePreviousCertificateValid()
    {
        var previous = Earlier(KeyFileSamples.Lucja, 0x6A01);
        _store.LockedFiles.Add(Pfx(KeyFileSamples.Lucja));
        var issuance = Issuance(KeyFileSamples.Lucja) with { Previous = new SupersededCertificate(Ca, previous.Serial) };

        var result = await _executor.ExecuteAsync(_builder.Session, Plan(Reissue(issuance)), null, null, Ct);

        var obj = Assert.Single(result.Objects);
        var issue = obj.Changes[0];
        Assert.False(issue.Succeeded);
        Assert.Equal(BatchExecutor.KeyFilesNotWrittenMessage, issue.ErrorMessage);
        var outcome = Outcome(obj);
        Assert.Equal(IssuanceStatus.FilesNotWritten, outcome.Status);
        Assert.Equal(KeyFileErrorKind.Locked, outcome.Files?.Error);
        Assert.NotNull(outcome.HeldKey);
        Assert.Equal(issuance.Previous, outcome.Issuance?.Previous);
        Assert.Equal(CaRowDisposition.Issued, previous.Record.Disposition);
        Assert.DoesNotContain(_ca.Calls, c => c.Operation == "Revoke");
        Assert.Equal(previous.Sig, _store.Content(Sig(KeyFileSamples.Lucja)));
    }

    [Fact]
    public async Task AnIssuedCertificateThatDidNotComeBack_IsHeld_AndItsRollbackDeniesNothing()
    {
        // The CA issues, its answer carries no certificate and the one retrieve after it fails: the key is held for Odbierz.
        var previous = Earlier(KeyFileSamples.Lucja, 0x6A01);
        var issuance = Issuance(KeyFileSamples.Lucja) with { Previous = new SupersededCertificate(Ca, previous.Serial) };
        var client = new RecordingCaClient(_ca, session =>
        {
            session.WithholdCertificate = true;
            session.FailNextRetrieve = CaErrorKind.Unreachable;
        });
        var executor = new BatchExecutor(_audit, _time, caClient: client, issuer: new CertificateIssuer(new FakeEnrollmentAgentStore(), _writer, _time));

        var result = await executor.ExecuteAsync(_builder.Session, Plan(Reissue(issuance)), null, null, Ct);

        var obj = Assert.Single(result.Objects);
        Assert.Equal(ObjectResultStatus.Succeeded, obj.Status);
        var outcome = Outcome(obj);
        Assert.Equal(IssuanceStatus.Pending, outcome.Status);
        Assert.True(outcome.IssuedNotRetrieved);
        Assert.NotNull(outcome.HeldKey);
        Assert.Equal(CaSubmitDisposition.IssuedOutOfBand, obj.Changes[0].CertificateAuthority!.Disposition);
        Assert.True(obj.Changes[1].CertificateAuthority!.Deferred);
        var issued = CaState.Records[^1];
        Assert.Equal(CaRowDisposition.Issued, issued.Disposition);

        // The CA would refuse a denial of the issued request: the rollback plans none and says how the certificate is taken back.
        var rollback = new RollbackPlanner().CreateRollbackPlan(result);
        var undo = Assert.Single(rollback.Objects);
        Assert.Empty(undo.Changes);
        Assert.Contains(undo.Issues, i => i.Code == IssueCodes.NotReversible && i.Message.Contains("not fetched", StringComparison.Ordinal));
        var undone = await _executor.ExecuteAsync(_builder.Session, rollback, null, null, Ct);
        Assert.Equal(0, undone.FailedCount);
        Assert.DoesNotContain(_ca.Calls, c => c.Operation == "Deny");
        Assert.Equal(CaRowDisposition.Issued, issued.Disposition);
        Assert.Equal(CaRowDisposition.Issued, previous.Record.Disposition);
    }

    [Fact]
    public async Task AFailureBeforeTheSubmit_IsNotReportedAsACaError()
    {
        var withoutAgent = new FakeEnrollmentAgentStore(withSampleAgent: false);
        var withoutKey = new FakeEnrollmentAgentStore(withSampleAgent: false);
        withoutKey.Add(KeyFileSamples.AgentCandidate, X509CertificateLoader.LoadCertificate(KeyFileSamples.AgentCertificate.RawData));

        foreach (var (agents, failure) in new[] { (withoutAgent, IssuanceFailure.AgentNotFound), (withoutKey, IssuanceFailure.AgentKeyUnusable) })
        {
            var audit = new InMemoryAuditLog();
            var executor = new BatchExecutor(audit, _time, caClient: _ca, issuer: new CertificateIssuer(agents, _writer, _time));

            var result = await executor.ExecuteAsync(_builder.Session, Plan(Reissue(Issuance(KeyFileSamples.Lucja))), null, null, Ct);

            var step = Assert.Single(Assert.Single(result.Objects).Changes);
            Assert.False(step.Succeeded);
            Assert.Equal(BatchExecutor.IssuanceFailureMessage(failure), step.ErrorMessage);
            Assert.StartsWith("The request was not sent", step.ErrorMessage, StringComparison.Ordinal);
            Assert.Null(step.CertificateAuthority!.Error);
            Assert.Null(step.CertificateAuthority.Disposition);
            Assert.Equal((IssuanceStatus.Failed, failure), (step.CertificateAuthority.Issuance!.Status, step.CertificateAuthority.Issuance.Failure));
            var entry = Assert.Single(audit.Entries);
            Assert.Equal((false, BatchExecutor.IssuanceFailureMessage(failure), Ca.ConfigString), (entry.Succeeded, entry.Error, entry.Server));
        }

        Assert.DoesNotContain(_ca.Calls, c => c.Operation == "Submit");
        Assert.All(Enum.GetValues<IssuanceFailure>(), f => Assert.NotEqual(CertificateAuthorityException.DefaultMessage(CaErrorKind.CaError), BatchExecutor.IssuanceFailureMessage(f)));
    }

    [Fact]
    public async Task ATypedPassword_SealsTheFiles_AndIsNeitherHandedBackNorAudited()
    {
        var plan = Plan(Reissue(Issuance(KeyFileSamples.Jan), password: PkiSamples.SamplePassword));

        var result = await _executor.ExecuteAsync(_builder.Session, plan, null, null, Ct);

        var outcome = Outcome(Assert.Single(result.Objects));
        Assert.Equal(IssuanceStatus.Issued, outcome.Status);
        Assert.Null(outcome.Password);
        using var typed = KeyFilePassword.FromTyped(PkiSamples.SamplePassword);
        using (var pfx = await _writer.ReadPfxAsync(Pfx(KeyFileSamples.Jan), typed, Ct))
        {
            Assert.Equal(PfxReadStatus.Ok, pfx.Status);
        }

        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(Template.Cn, entry.Attribute);
        Assert.StartsWith("RequestId=", entry.NewValue, StringComparison.Ordinal);
        Assert.DoesNotContain(PkiSamples.SamplePassword, string.Join("|", entry.OldValue, entry.NewValue, entry.Error), StringComparison.Ordinal);
    }

    [Fact]
    public async Task StopDuringAHeldSubmit_FinishesThatPerson_AndStartsNoOther()
    {
        CaState.HoldNextSubmit = true;
        using var stop = new CancellationTokenSource();
        var plan = Plan(Reissue(Issuance(KeyFileSamples.Lucja)), Reissue(Issuance(KeyFileSamples.Jan)));

        var run = _executor.ExecuteAsync(_builder.Session, plan, null, null, stop.Token);
        await CaState.Held.Task.WaitAsync(Ct);
        await stop.CancelAsync();
        CaState.ReleaseHeldSubmit();
        var result = await run.WaitAsync(Ct);

        Assert.Equal(ObjectResultStatus.Succeeded, result.Objects[0].Status);
        var first = Outcome(result.Objects[0]);
        Assert.Equal(IssuanceStatus.Issued, first.Status);
        Assert.NotNull(first.Password);
        Assert.Equal([Pfx(KeyFileSamples.Lucja), Sig(KeyFileSamples.Lucja)], first.Files?.WrittenFiles);
        Assert.Equal(ObjectResultStatus.Cancelled, result.Objects[1].Status);
        Assert.Equal(1, result.FinishedAfterStopCount);
        Assert.Single(_ca.Calls, c => c.Operation == "Submit");
        Assert.DoesNotContain(_store.Files, f => f.StartsWith(Folder(KeyFileSamples.Jan), StringComparison.Ordinal));
        Assert.Equal(0, _ca.OpenSessions);
    }

    /// <summary>The outcome of an object's issuance step (kept so that its secrets are cleared after the test).</summary>
    private IssuanceOutcome Outcome(ObjectResult result)
    {
        var outcome = result.Changes[0].CertificateAuthority?.Issuance ?? throw new InvalidOperationException("The object has no issuance outcome.");
        _outcomes.Add(outcome);
        return outcome;
    }

    /// <summary>An earlier certificate of <paramref name="person"/>: issued by the fake CA (by the old scripts) and in the folder's <c>.sig</c> and <c>.pfx</c>.</summary>
    private (FakeCaRecord Record, string Serial, byte[] Sig) Earlier(KeyFilePerson person, long serial)
    {
        var (sig, certificate) = EarlierSig(person, serial);
        var record = CaState.AddIssued(certificate, person.RequesterName, Template.Oid, PkiSamples.Now.AddDays(-40));
        _store.AddFile(Pfx(person), [1, 2, 3]);
        _store.AddFile(Sig(person), sig);
        return (record, FakeCertificateAuthorityExtensions.SerialOf(certificate), sig);
    }

    private ChangePlan Plan(params ObjectPlan[] objects) => new()
    {
        OneAtATime = true,
        Server = _builder.Session.Info.Server,
        Objects = objects,
    };

    /// <summary>
    /// The object of one person as the planner builds it: the issuance, and – when <see cref="KeyFileIssuance.Previous"/> is set –
    /// the <i>superseded</i> revocation of the previous certificate after it.
    /// </summary>
    private static ObjectPlan Reissue(KeyFileIssuance issuance, string? password = null)
    {
        var changes = new List<PlannedChange>
        {
            new()
            {
                Action = ChangeAction.IssueCertificate,
                Password = password,
                CertificateAuthority = new CertificateAuthorityChange
                {
                    Ca = issuance.Ca,
                    Issuance = issuance,
                    TemplateCn = issuance.Template.Cn,
                    RequesterName = issuance.Person.RequesterName,
                },
            },
        };
        if (issuance.Previous is { } previous)
        {
            changes.Add(new PlannedChange
            {
                Action = ChangeAction.RevokeCertificate,
                CertificateAuthority = new CertificateAuthorityChange
                {
                    Ca = previous.Ca,
                    SerialNumber = previous.SerialNumber,
                    Reason = CaRevocationReason.Superseded,
                    AfterIssuance = true,
                    TemplateCn = issuance.Template.Cn,
                },
            });
        }

        return new ObjectPlan
        {
            DistinguishedName = issuance.Person.DistinguishedName,
            DisplayName = issuance.Person.DisplayName ?? issuance.Person.SamAccountName,
            Changes = changes,
        };
    }
}
