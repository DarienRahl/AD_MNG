using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Core.Tests.Batch;

/// <summary>
/// The CA steps of <see cref="BatchExecutor"/> (docs/dev/p-certificate-services.md 3.5, 3.12) against
/// <see cref="FakeCertificateAuthority"/>, beyond the contract tests: the audit values of every action, failures of the CA and
/// of a connect, the mapping of every issuance outcome (pending and the deferred revocation, files not written, a submit
/// without an answer), the typed password copied and cleared, steps that lack data, and the sessions closed.
/// </summary>
public sealed class CertificateAuthorityExecutionTests
{
    private static readonly CaTarget Ca = KeyFileSamples.IssuingCa;

    private readonly ManualTimeProvider _time = new(PkiSamples.Now);
    private readonly InMemoryAuditLog _audit = new();
    private readonly FakeDirectoryBuilder _builder;

    public CertificateAuthorityExecutionTests()
    {
        _builder = new FakeDirectoryBuilder(timeProvider: _time);
        _builder.AddSampleCompany();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ObjectPlan Object(string dn, params PlannedChange[] changes) => new() { DistinguishedName = dn, DisplayName = dn, Changes = changes };

    private static PlannedChange Step(ChangeAction action, CertificateAuthorityChange ca, string? password = null) =>
        new() { Action = action, CertificateAuthority = ca, Password = password };

    private static ChangePlan Plan(params ObjectPlan[] objects) => new() { OneAtATime = true, Objects = objects };

    private static KeyFileIssuance Issuance(KeyFilePerson person) => new(
        person,
        Ca,
        new EoboTemplateRef("Podpis", PkiSamples.ForestOid + ".1.90", 100, 3),
        new EnrollmentAgentRef("7A01", EnrollmentAgentLocation.CurrentUser),
        KeyFileSamples.Root,
        new KeyFileLayout(person.SamAccountName, person.SamAccountName));

    private Task<BatchResult> RunAsync(ChangePlan plan, FakeCertificateAuthority? ca, ICertificateIssuer? issuer = null) =>
        new BatchExecutor(_audit, _time, caClient: ca, issuer: issuer).ExecuteAsync(_builder.Session, plan, null, null, Ct);

    [Fact]
    public async Task DenyAndUnrevoke_AreAuditedWithTheirOldAndNewValues()
    {
        var ca = new FakeCertificateAuthority(_time);
        var pending = ca[Ca].AddPending(CertificateInventorySamples.InPartition(0x5A10, 0), @"CONTOSO\jan.kowalski", "Podpis", PkiSamples.Now.AddDays(-1));
        var held = ca[Ca].AddIssued(CertificateInventorySamples.InPartition(0x5A11, 0), @"CONTOSO\jan.kowalski", "Podpis", PkiSamples.Now.AddDays(-1));
        var serial = held.Certificate!.SerialNumber;
        var first = await RunAsync(Plan(Object("CN=Jan", Step(ChangeAction.RevokeCertificate, new CertificateAuthorityChange
        {
            Ca = Ca,
            SerialNumber = serial,
            Reason = CaRevocationReason.CertificateHold,
            EffectiveAt = new DateTimeOffset(2026, 10, 14, 6, 0, 0, TimeSpan.Zero),
        }))), ca);

        var result = await RunAsync(Plan(
            Object("CN=Jan", Step(ChangeAction.DenyCertificateRequest, new CertificateAuthorityChange { Ca = Ca, RequestId = pending.RequestId, PlannedDisposition = CaRowDisposition.Pending })),
            Object("CN=Jan", Step(ChangeAction.UnrevokeCertificate, new CertificateAuthorityChange { Ca = Ca, SerialNumber = serial, TemplateCn = "Podpis" }))), ca);

        Assert.Equal(1, first.SucceededCount);
        Assert.Equal(2, result.SucceededCount);
        Assert.Equal(CaRowDisposition.Denied, pending.Disposition);
        Assert.Equal(CaRowDisposition.Issued, held.Disposition);
        var entries = _audit.Entries;
        Assert.Equal("Reason=CertificateHold; Effective=" + AuditLogExporter.FormatTimestamp(new DateTimeOffset(2026, 10, 14, 6, 0, 0, TimeSpan.Zero)), entries[0].NewValue);
        Assert.Equal(("RequestId=" + pending.RequestId + "; Disposition=Pending", "Disposition=Denied"), (entries[1].OldValue, entries[1].NewValue));
        Assert.Equal(("Serial=" + serial + "; Reason=CertificateHold", "Unrevoked", "Podpis"), (entries[2].OldValue, entries[2].NewValue, entries[2].Attribute));
        Assert.All(entries, e => Assert.True(e.Succeeded));
        Assert.Equal(CaSubmitDisposition.Denied, result.Objects[0].Changes[0].CertificateAuthority!.Disposition);
    }

    [Fact]
    public async Task AFailedCall_FailsItsStep_AndTheRunGoesOn()
    {
        var ca = new FakeCertificateAuthority(_time);
        ca[Ca].Roles = CaRoles.Read | CaRoles.Enroll;
        var issued = ca[Ca].AddIssued(CertificateInventorySamples.InPartition(0x5A12, 0), @"CONTOSO\jan.kowalski", "Podpis", PkiSamples.Now.AddDays(-1));

        var result = await RunAsync(Plan(
            Object("CN=Jan", Step(ChangeAction.RevokeCertificate, new CertificateAuthorityChange { Ca = Ca, SerialNumber = issued.Certificate!.SerialNumber })),
            Object("CN=Urząd", Step(ChangeAction.PublishCrl, new CertificateAuthorityChange { Ca = Ca, Crl = CaCrlPublish.Base }))), ca);

        var revoke = result.Objects[0].Changes.Single();
        Assert.False(revoke.Succeeded);
        Assert.Equal(CaErrorKind.NotOfficer, revoke.CertificateAuthority!.Error);
        Assert.Equal(CertificateAuthorityException.DefaultMessage(CaErrorKind.NotOfficer), revoke.ErrorMessage);
        Assert.Equal(CaStatusCodes.ToDirectoryErrorKind(CaErrorKind.NotOfficer), revoke.ErrorKind);
        Assert.Equal(CaErrorKind.AccessDenied, result.Objects[1].Changes.Single().CertificateAuthority!.Error);
        Assert.Equal(CaRowDisposition.Issued, issued.Disposition);
        Assert.All(_audit.Entries, e => Assert.False(e.Succeeded));
        Assert.Equal(2, _audit.Entries.Count);
        Assert.Equal(0, ca.OpenSessions);
    }

    [Fact]
    public async Task AFailedConnect_IsRememberedForTheRun()
    {
        var ca = new FakeCertificateAuthority(_time);
        ca.ConnectFailures[Ca] = CaErrorKind.Unreachable;

        var result = await RunAsync(Plan(
            Object("CN=Jan", Step(ChangeAction.DenyCertificateRequest, new CertificateAuthorityChange { Ca = Ca, RequestId = 1 })),
            Object("CN=Łucja", Step(ChangeAction.DenyCertificateRequest, new CertificateAuthorityChange { Ca = Ca, RequestId = 2 }))), ca);

        Assert.Single(ca.Calls, c => c.Operation == "Connect");
        Assert.All(result.Objects, o => Assert.Equal(CaErrorKind.Unreachable, o.Changes.Single().CertificateAuthority!.Error));
        Assert.Equal(0, ca.OpenSessions);
    }

    [Fact]
    public async Task StepsThatLackData_FailWithoutACall()
    {
        var ca = new FakeCertificateAuthority(_time);
        var issuer = new ScriptedIssuer();

        var result = await RunAsync(Plan(
            Object("CN=A", Step(ChangeAction.ApproveCertificateRequest, new CertificateAuthorityChange { Ca = Ca })),
            Object("CN=B", Step(ChangeAction.RevokeCertificate, new CertificateAuthorityChange { Ca = Ca })),
            Object("CN=C", Step(ChangeAction.IssueCertificate, new CertificateAuthorityChange { Ca = Ca })),
            Object("CN=D", Step(ChangeAction.IssueCertificate, new CertificateAuthorityChange { Ca = Ca, Issuance = Issuance(KeyFileSamples.Lucja) }, password: "krótkie")),
            Object("CN=E", new PlannedChange { Action = ChangeAction.PublishCrl })), ca, issuer);

        Assert.Equal(
            ["The CA step names no request.", "The CA step names no certificate.", "The issuance step has no specification.",
                "The typed key-file password is not acceptable.", "The CA step names no CA."],
            result.Objects.Select(o => o.Changes.Single().ErrorMessage));
        Assert.Empty(ca.Calls);
        Assert.Empty(issuer.Calls);
    }

    [Fact]
    public async Task AnIssuance_WithoutAnIssuer_IsNotSupported()
    {
        var ca = new FakeCertificateAuthority(_time);

        var result = await RunAsync(Plan(Object(KeyFileSamples.Lucja.DistinguishedName,
            Step(ChangeAction.IssueCertificate, new CertificateAuthorityChange { Ca = Ca, Issuance = Issuance(KeyFileSamples.Lucja) }))), ca);

        Assert.Equal(CaErrorKind.NotSupported, result.Objects[0].Changes.Single().CertificateAuthority!.Error);
        Assert.Empty(ca.Calls);
    }

    [Fact]
    public async Task AnIssuedCertificate_RunsTheRevocationOfThePreviousOne_AndAPendingOneDefersIt()
    {
        var ca = new FakeCertificateAuthority(_time);
        var previousLucja = ca[Ca].AddIssued(CertificateInventorySamples.InPartition(0x5A20, 0), @"CONTOSO\lucja.zolc", "Podpis", PkiSamples.Now.AddDays(-300));
        var previousJan = ca[Ca].AddIssued(CertificateInventorySamples.InPartition(0x5A21, 0), @"CONTOSO\jan.delacruz", "Podpis", PkiSamples.Now.AddDays(-300));
        var issuer = new ScriptedIssuer
        {
            Outcomes =
            {
                [KeyFileSamples.Lucja.DistinguishedName] = _ => new IssuanceOutcome(IssuanceStatus.Issued)
                {
                    Submit = new CaSubmitResult(CaSubmitDisposition.Issued, 31),
                    Certificate = AdMng.Core.Pki.CertificateSummary.Of(CertificateInventorySamples.InPartition(0x5A31, 0)),
                    Password = KeyFilePassword.FromTyped(PkiSamples.SamplePassword),
                },
                [KeyFileSamples.Jan.DistinguishedName] = _ => new IssuanceOutcome(IssuanceStatus.Pending)
                {
                    Submit = new CaSubmitResult(CaSubmitDisposition.UnderSubmission, 32),
                    Password = KeyFilePassword.FromTyped(PkiSamples.SamplePassword),
                },
            },
        };
        ObjectPlan Reissue(KeyFilePerson person, FakeCaRecord previous) => Object(person.DistinguishedName,
            Step(ChangeAction.IssueCertificate, new CertificateAuthorityChange { Ca = Ca, Issuance = Issuance(person) }),
            Step(ChangeAction.RevokeCertificate, new CertificateAuthorityChange
            {
                Ca = Ca,
                SerialNumber = previous.Certificate!.SerialNumber,
                Reason = CaRevocationReason.Superseded,
                AfterIssuance = true,
            }));

        var result = await RunAsync(Plan(Reissue(KeyFileSamples.Lucja, previousLucja), Reissue(KeyFileSamples.Jan, previousJan)), ca, issuer);

        Assert.Equal(ObjectResultStatus.Succeeded, result.Objects[0].Status);
        var issued = result.Objects[0].Changes[0].CertificateAuthority!;
        Assert.Equal((31, CaSubmitDisposition.Issued), (issued.RequestId!.Value, issued.Disposition!.Value));
        Assert.Equal(IssuanceStatus.Issued, issued.Issuance!.Status);
        Assert.Equal(CaRevocationReason.Superseded, previousLucja.RevokedReason);

        Assert.Equal(ObjectResultStatus.Succeeded, result.Objects[1].Status);
        Assert.True(result.Objects[1].Changes[1].CertificateAuthority!.Deferred);
        Assert.Equal(CaRowDisposition.Issued, previousJan.Disposition);
        Assert.DoesNotContain(ca.Calls, c => c.Operation == "Revoke" && c.Argument == previousJan.Certificate!.SerialNumber);

        // The issuances and Łucja's revocation are audited; the deferred step sent nothing and is not.
        Assert.Equal(["IssueCertificate", "RevokeCertificate", "IssueCertificate"], _audit.Entries.Select(e => e.Action));
        Assert.Equal("RequestId=31; Disposition=Issued; Serial=" + issued.SerialNumber, _audit.Entries[0].NewValue);
        Assert.Equal("Podpis", _audit.Entries[0].Attribute);
        Assert.DoesNotContain(_audit.Entries, e => (e.OldValue + e.NewValue).Contains(PkiSamples.SamplePassword, StringComparison.Ordinal));
    }

    [Fact]
    public async Task FilesNotWritten_AndASubmitWithoutAnAnswer_AreFailures_ThatKeepTheirOutcomes()
    {
        var ca = new FakeCertificateAuthority(_time);
        var previous = ca[Ca].AddIssued(CertificateInventorySamples.InPartition(0x5A22, 0), @"CONTOSO\lucja.zolc", "Podpis", PkiSamples.Now.AddDays(-300));
        var issuer = new ScriptedIssuer
        {
            Outcomes =
            {
                [KeyFileSamples.Lucja.DistinguishedName] = _ => new IssuanceOutcome(IssuanceStatus.FilesNotWritten)
                {
                    Submit = new CaSubmitResult(CaSubmitDisposition.Issued, 41),
                    HeldKey = KeyFileSamples.NewKey(),
                },
                [KeyFileSamples.Jan.DistinguishedName] = _ => new IssuanceOutcome(IssuanceStatus.Cancelled) { MayHaveIssued = true },
                [KeyFileSamples.Disabled.DistinguishedName] = _ => new IssuanceOutcome(IssuanceStatus.Failed) { Error = CaErrorKind.RestrictedOfficer, MayHaveIssued = false },
            },
        };

        var result = await RunAsync(Plan(
            Object(KeyFileSamples.Lucja.DistinguishedName,
                Step(ChangeAction.IssueCertificate, new CertificateAuthorityChange { Ca = Ca, Issuance = Issuance(KeyFileSamples.Lucja) }),
                Step(ChangeAction.RevokeCertificate, new CertificateAuthorityChange { Ca = Ca, SerialNumber = previous.Certificate!.SerialNumber, Reason = CaRevocationReason.Superseded, AfterIssuance = true })),
            Object(KeyFileSamples.Jan.DistinguishedName, Step(ChangeAction.IssueCertificate, new CertificateAuthorityChange { Ca = Ca, Issuance = Issuance(KeyFileSamples.Jan) })),
            Object(KeyFileSamples.Disabled.DistinguishedName, Step(ChangeAction.IssueCertificate, new CertificateAuthorityChange { Ca = Ca, Issuance = Issuance(KeyFileSamples.Disabled) }))),
            ca, issuer);

        var notWritten = result.Objects[0].Changes[0];
        Assert.False(notWritten.Succeeded);
        Assert.Equal(BatchExecutor.KeyFilesNotWrittenMessage, notWritten.ErrorMessage);
        Assert.NotNull(notWritten.CertificateAuthority!.Issuance!.HeldKey);
        Assert.Equal(41, notWritten.CertificateAuthority.RequestId);
        Assert.Equal(CaRowDisposition.Issued, previous.Disposition);

        var noAnswer = result.Objects[1].Changes.Single();
        Assert.Equal((false, DirectoryErrorKind.Cancelled, BatchExecutor.CertificateMayHaveBeenIssuedMessage), (noAnswer.Succeeded, noAnswer.ErrorKind!.Value, noAnswer.ErrorMessage));
        Assert.Equal(CaErrorKind.Cancelled, noAnswer.CertificateAuthority!.Error);

        var restricted = result.Objects[2].Changes.Single();
        Assert.Equal(CaErrorKind.RestrictedOfficer, restricted.CertificateAuthority!.Error);
        Assert.Equal(CertificateAuthorityException.DefaultMessage(CaErrorKind.RestrictedOfficer), restricted.ErrorMessage);
        notWritten.CertificateAuthority.Issuance.HeldKey!.Dispose();
    }

    [Fact]
    public async Task ATypedPassword_IsCopiedForTheCall_AndClearedAfterIt()
    {
        var ca = new FakeCertificateAuthority(_time);
        var issuer = new ScriptedIssuer();

        var result = await RunAsync(Plan(Object(KeyFileSamples.Lucja.DistinguishedName,
            Step(ChangeAction.IssueCertificate, new CertificateAuthorityChange { Ca = Ca, Issuance = Issuance(KeyFileSamples.Lucja) }, password: PkiSamples.SamplePassword))),
            ca, issuer);

        var call = Assert.Single(issuer.Calls);
        Assert.Equal(PkiSamples.SamplePassword, call.Revealed);
        Assert.True(call.Typed!.IsCleared);
        Assert.False(call.Token.CanBeCanceled);
        Assert.Equal(1, result.SucceededCount);
    }

    [Fact]
    public async Task AClientThatThrows_FailsTheStep_AndItsConnectIsRememberedForTheRun()
    {
        var client = new ThrowingClient();

        var result = await new BatchExecutor(_audit, _time, caClient: client).ExecuteAsync(_builder.Session, Plan(
            Object("CN=Jan", Step(ChangeAction.DenyCertificateRequest, new CertificateAuthorityChange { Ca = Ca, RequestId = 3 })),
            Object("CN=Łucja", Step(ChangeAction.DenyCertificateRequest, new CertificateAuthorityChange { Ca = Ca, RequestId = 4 }))), null, null, Ct);

        Assert.All(result.Objects, o => Assert.False(o.Changes.Single().Succeeded));
        Assert.All(result.Objects, o => Assert.Equal(CaErrorKind.CaError, o.Changes.Single().CertificateAuthority!.Error));
        Assert.Equal(1, client.Connects);
    }

    /// <summary>An issuer that answers per person with a scripted outcome (default: issued) and records each call.</summary>
    private sealed class ScriptedIssuer : ICertificateIssuer
    {
        private readonly List<(string? Revealed, KeyFilePassword? Typed, CancellationToken Token)> _calls = [];

        public Dictionary<string, Func<KeyFileIssuance, IssuanceOutcome>> Outcomes { get; } = new(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<(string? Revealed, KeyFilePassword? Typed, CancellationToken Token)> Calls => _calls;

        public Task<IssuanceOutcome> IssueAsync(ICertificateAuthoritySession ca, KeyFileIssuance issuance, KeyFilePassword? typedPassword, IProgress<IssuanceStage>? progress, CancellationToken cancellationToken)
        {
            _calls.Add((typedPassword?.Reveal(), typedPassword, cancellationToken));
            var outcome = Outcomes.TryGetValue(issuance.Person.DistinguishedName, out var scripted)
                ? scripted(issuance)
                : new IssuanceOutcome(IssuanceStatus.Issued) { Submit = new CaSubmitResult(CaSubmitDisposition.Issued, 1) };
            return Task.FromResult(outcome with { Issuance = issuance });
        }

        public Task<IssuanceOutcome> RetrieveAsync(ICertificateAuthoritySession ca, PendingIssuance pending, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IssuanceOutcome> WriteAgainAsync(IssuanceOutcome outcome, string rootFolder, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    /// <summary>A client whose connect throws (not a faulted task) an exception it did not translate (a late-binding cast error).</summary>
    private sealed class ThrowingClient : ICertificateAuthorityClient
    {
        public int Connects { get; private set; }

        public CaClientAvailability GetAvailability(IDirectorySession session) => new(CaClientState.Available);

        public Task<ICertificateAuthoritySession> ConnectAsync(CaTarget target, IDirectorySession session, CancellationToken cancellationToken)
        {
            Connects++;
            throw new InvalidCastException("Late binding returned another type.");
        }
    }
}
