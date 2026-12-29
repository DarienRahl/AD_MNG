using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Testing;
using AdMng.Testing.Pki;
using static AdMng.Pki.Tests.IssuanceTestKit;

namespace AdMng.Pki.Tests;

/// <summary>
/// The issuer (docs/dev/p-certificate-services.md 3.3, 3.12) against <see cref="FakeCertificateAuthority"/>,
/// <see cref="FakeKeyFileStore"/> and <see cref="FakeEnrollmentAgentStore"/>: issued with its files; pending with the key held and
/// <i>Odbierz</i> sealed with the password fixed at the submit; denied, <c>0x80094009</c> and failed; cancelled and timed out with
/// and without <c>MayHaveIssued</c>; files not written and <i>Zapisz ponownie…</i>; re-issue with <c>.bak</c> names; and the
/// ownership of the secrets – fresh instances from <see cref="CertificateIssuer.IssueAsync"/>, nothing disposed or handed out by
/// <see cref="CertificateIssuer.RetrieveAsync"/> and <see cref="CertificateIssuer.WriteAgainAsync"/>.
/// </summary>
public sealed class CertificateIssuerTests : IAsyncLifetime
{
    private readonly ManualTimeProvider _time = new(PkiSamples.Now);
    private readonly FakeCertificateAuthority _ca;
    private readonly FakeKeyFileStore _store;
    private readonly KeyFileWriter _writer;
    private readonly FakeEnrollmentAgentStore _agents = new();
    private readonly CertificateIssuer _issuer;
    private readonly FakeDirectoryBuilder _builder;
    private readonly List<IssuanceOutcome> _outcomes = [];
    private RecordingCaSession _session = null!;

    public CertificateIssuerTests()
    {
        _ca = new FakeCertificateAuthority(_time);
        _store = new FakeKeyFileStore(_time);
        _writer = new KeyFileWriter(_store);
        _issuer = new CertificateIssuer(_agents, _writer, _time);
        _builder = new FakeDirectoryBuilder(timeProvider: _time);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeCaState CaState => _ca[Ca];

    public async ValueTask InitializeAsync() => _session = new RecordingCaSession(await _ca.ConnectAsync(Ca, _builder.Session, Ct));

    public async ValueTask DisposeAsync()
    {
        foreach (var outcome in _outcomes)
        {
            outcome.Password?.Clear();
            outcome.SealingPassword?.Clear();
            outcome.HeldKey?.Dispose();
        }

        await _session.DisposeAsync();
    }

    [Fact]
    public async Task Issue_SubmitsTheEoboCms_AndWritesBothFiles_WithAGeneratedPassword()
    {
        var progress = new StageLog();

        var outcome = await IssueAsync(Issuance(KeyFileSamples.Lucja), progress: progress);

        Assert.Equal(IssuanceStatus.Issued, outcome.Status);
        Assert.Null(outcome.Error);
        Assert.False(outcome.MayHaveIssued);
        Assert.NotNull(outcome.Password);
        Assert.True(outcome.Password.IsGenerated);
        Assert.Equal(KeyFilePassword.DefaultLength, outcome.Password.Reveal().Length);
        Assert.Null(outcome.SealingPassword);
        Assert.Null(outcome.HeldKey);
        Assert.Equal(PkiSamples.Now, outcome.SubmittedAt);
        Assert.Equal(CaSubmitDisposition.Issued, outcome.Submit?.Disposition);
        Assert.Equal(outcome.CertificateDer, outcome.Submit?.CertificateDer);
        Assert.Equal(FakeCertificateAuthorityExtensions.SerialOf(outcome.CertificateDer!), outcome.Certificate?.SerialNumber);
        Assert.Equal([Pfx(KeyFileSamples.Lucja), Sig(KeyFileSamples.Lucja)], outcome.Files?.WrittenFiles);
        Assert.Equal(
            [IssuanceStage.GeneratingKey, IssuanceStage.BuildingRequest, IssuanceStage.Signing, IssuanceStage.Submitting, IssuanceStage.Sealing, IssuanceStage.WritingFiles],
            progress.Stages);
        await AssertFilesOpenAsync(KeyFileSamples.Lucja, outcome.Password, outcome.CertificateDer!);

        // What went to the CA: CR_IN_PKCS7 with CertificateTemplate:<cn>, the CMS of 3.3 signed by the agent.
        var submitted = Assert.Single(_session.Submitted);
        Assert.Equal(CaRequestFormat.Pkcs7, submitted.Format);
        Assert.Equal([("CertificateTemplate", Template.Cn)], submitted.Attributes.Select(a => (a.Name, a.Value)));
        var cms = FakeCertificateAuthority.ParseCms(submitted.Request);
        Assert.NotNull(cms);
        Assert.Equal(@"CONTOSO\lucja.zolc", cms.RequesterName);
        Assert.Equal(KeyFileSamples.AgentCertificate.RawData, cms.SignerCertificate);
        var signed = new SignedCms();
        signed.Decode(submitted.Request);
        signed.CheckSignature(verifySignatureOnly: true);
        var record = Assert.Single(CaState.Records);
        Assert.Equal(@"CONTOSO\lucja.zolc", record.RequesterName);
        Assert.Equal(Template.Oid, record.Template);
        Assert.Equal(outcome.Certificate!.SerialNumber, record.Certificate?.SerialNumber);
    }

    [Fact]
    public async Task Issue_TheKeySizeOfTheIssuance_AndTheFilesOfTheRun()
    {
        var issuance = Issuance(KeyFileSamples.Jan) with
        {
            KeySize = 3072,
            PfxEncryption = KeyFilePfxEncryption.TripleDesSha1,
            SigForcePasswordChange = true,
            PasswordLength = 16,
        };

        var outcome = await IssueAsync(issuance);

        Assert.Equal(IssuanceStatus.Issued, outcome.Status);
        Assert.Equal(3072, outcome.Certificate?.KeySize);
        Assert.Equal(16, outcome.Password!.Reveal().Length);
        Assert.Equal(SigContainer.FlagForcePasswordChange, SigContainer.Read(_store.Content(Sig(KeyFileSamples.Jan))).Flag);
        using var pfx = await _writer.ReadPfxAsync(Pfx(KeyFileSamples.Jan), outcome.Password, Ct);
        Assert.Equal(KeyFilePfxEncryption.TripleDesSha1, pfx.Encryption);
    }

    [Fact]
    public async Task Issue_WithATypedPassword_NeverHandsItBack()
    {
        using var typed = KeyFilePassword.FromTyped(PkiSamples.SamplePassword);

        var outcome = await IssueAsync(Issuance(KeyFileSamples.Lucja), typed);

        Assert.Equal(IssuanceStatus.Issued, outcome.Status);
        Assert.Null(outcome.Password);
        Assert.Null(outcome.SealingPassword);
        Assert.False(typed.IsCleared);
        await AssertFilesOpenAsync(KeyFileSamples.Lucja, typed, outcome.CertificateDer!);
    }

    [Fact]
    public async Task Issue_OverEarlierFiles_RenamesThemToBak()
    {
        var (earlierSig, _) = EarlierSig(KeyFileSamples.Lucja, 0x6A01);
        _store.AddFile(Pfx(KeyFileSamples.Lucja), [1, 2, 3]);
        _store.AddFile(Sig(KeyFileSamples.Lucja), earlierSig);

        var outcome = await IssueAsync(Issuance(KeyFileSamples.Lucja));

        Assert.Equal(IssuanceStatus.Issued, outcome.Status);
        Assert.Equal([Backup(KeyFileSamples.Lucja, ".pfx"), Backup(KeyFileSamples.Lucja, ".sig")], outcome.Files?.BackupFiles);
        Assert.Equal([1, 2, 3], _store.Content(Backup(KeyFileSamples.Lucja, ".pfx")));
        Assert.Equal(earlierSig, _store.Content(Backup(KeyFileSamples.Lucja, ".sig")));
        await AssertFilesOpenAsync(KeyFileSamples.Lucja, outcome.Password!, outcome.CertificateDer!);
    }

    [Fact]
    public async Task Pending_HoldsTheKey_AndOdbierzSealsWithThePasswordFixedAtTheSubmit()
    {
        CaState.TemplateDispositions[Template.Cn] = CaSubmitDisposition.UnderSubmission;

        var outcome = await IssueAsync(Issuance(KeyFileSamples.Lucja));

        Assert.Equal(IssuanceStatus.Pending, outcome.Status);
        Assert.Equal(CaSubmitDisposition.UnderSubmission, outcome.Submit?.Disposition);
        Assert.NotNull(outcome.Password);
        Assert.NotNull(outcome.SealingPassword);
        Assert.NotNull(outcome.HeldKey);
        Assert.NotSame(outcome.Password, outcome.SealingPassword);
        Assert.Equal(outcome.Password.Reveal(), outcome.SealingPassword.Reveal());
        Assert.False(outcome.HeldKey.IsDisposed);
        Assert.Null(outcome.CertificateDer);
        Assert.Empty(_store.Files);

        // The row's password is shown and then cleared (Wyczyść hasła); the pending keeps its own sealing copy.
        var shown = outcome.Password.Reveal();
        outcome.Password.Clear();
        using var pending = new PendingIssuance(outcome.Issuance!, outcome.Submit!.RequestId, outcome.HeldKey, outcome.SealingPassword, outcome.SubmittedAt!.Value);

        var stillPending = await _issuer.RetrieveAsync(_session, pending, Ct);
        await _session.ApproveAsync(pending.RequestId, Ct);
        var retrieved = await _issuer.RetrieveAsync(_session, pending, Ct);

        Assert.Equal(IssuanceStatus.Pending, stillPending.Status);
        Assert.Null(stillPending.Error);
        Assert.Equal(IssuanceStatus.Issued, retrieved.Status);
        AssertNoSecrets(stillPending);
        AssertNoSecrets(retrieved);
        Assert.False(pending.Key.IsDisposed);
        Assert.False(pending.Password.IsCleared);
        Assert.Same(outcome.Issuance, retrieved.Issuance);
        Assert.Equal([Pfx(KeyFileSamples.Lucja), Sig(KeyFileSamples.Lucja)], retrieved.Files?.WrittenFiles);
        using var fixedAtSubmit = KeyFilePassword.FromTyped(shown);
        await AssertFilesOpenAsync(KeyFileSamples.Lucja, fixedAtSubmit, retrieved.CertificateDer!);
        using var key = SigContainer.Decrypt(_store.Content(Sig(KeyFileSamples.Lucja)), fixedAtSubmit);
        Assert.True(key!.Span.SequenceEqual(pending.Key.Pkcs8));
    }

    [Fact]
    public async Task Pending_WithATypedPassword_HoldsAClone()
    {
        CaState.DefaultDisposition = CaSubmitDisposition.UnderSubmission;
        var typed = KeyFilePassword.FromTyped(PkiSamples.SamplePassword);

        var outcome = await IssueAsync(Issuance(KeyFileSamples.Lucja), typed);
        typed.Clear();

        Assert.Equal(IssuanceStatus.Pending, outcome.Status);
        Assert.Null(outcome.Password);
        Assert.NotNull(outcome.SealingPassword);
        Assert.NotSame(typed, outcome.SealingPassword);
        Assert.False(outcome.SealingPassword.IsGenerated);
        Assert.Equal(PkiSamples.SamplePassword, outcome.SealingPassword.Reveal());
    }

    [Fact]
    public async Task Retrieve_DeniedFailedOrUnanswered_TellsTheCallerWhatToDoWithThePending()
    {
        CaState.DefaultDisposition = CaSubmitDisposition.UnderSubmission;
        var first = await IssueAsync(Issuance(KeyFileSamples.Lucja));
        using var pending = new PendingIssuance(first.Issuance!, first.Submit!.RequestId, first.HeldKey!, first.SealingPassword!, first.SubmittedAt!.Value);
        using var unknown = new PendingIssuance(first.Issuance!, 999, KeyFileSamples.NewKey(), first.SealingPassword!.Clone(), first.SubmittedAt!.Value);

        _session.FailNextRetrieve = CaErrorKind.Unreachable;
        var unreachable = await _issuer.RetrieveAsync(_session, pending, Ct);
        var cancelled = await _issuer.RetrieveAsync(_session, pending, new CancellationToken(canceled: true));
        var notFound = await _issuer.RetrieveAsync(_session, unknown, Ct);
        await _session.DenyAsync(pending.RequestId, Ct);
        var denied = await _issuer.RetrieveAsync(_session, pending, Ct);

        Assert.Equal(IssuanceStatus.Pending, unreachable.Status);
        Assert.Equal(CaErrorKind.Unreachable, unreachable.Error);
        Assert.Equal(IssuanceStatus.Pending, cancelled.Status);
        Assert.Equal(CaErrorKind.Cancelled, cancelled.Error);
        Assert.Equal(IssuanceStatus.Failed, notFound.Status);
        Assert.Equal(CaErrorKind.NotFound, notFound.Error);
        Assert.Equal(IssuanceStatus.Denied, denied.Status);
        Assert.Equal(CaErrorKind.DeniedByPolicy, denied.Error);
        Assert.All(new[] { unreachable, cancelled, notFound, denied }, AssertNoSecrets);
        Assert.False(pending.Key.IsDisposed);
        Assert.False(pending.Password.IsCleared);
        Assert.Empty(_store.Files);
    }

    [Fact]
    public async Task Denied_ClearsEverything()
    {
        CaState.DefaultDisposition = CaSubmitDisposition.Denied;

        var outcome = await IssueAsync(Issuance(KeyFileSamples.Lucja));

        Assert.Equal(IssuanceStatus.Denied, outcome.Status);
        Assert.Equal(CaErrorKind.DeniedByPolicy, outcome.Error);
        Assert.Equal("Denied by Policy Module", outcome.Submit?.DispositionMessage);
        AssertNoSecrets(outcome);
        Assert.Empty(_store.Files);
    }

    [Fact]
    public async Task TheAgentRestrictions_AreARestrictedOfficerDenial()
    {
        CaState.RestrictedRequesters.Add(@"CONTOSO\lucja.zolc");

        var outcome = await IssueAsync(Issuance(KeyFileSamples.Lucja));

        Assert.Equal(IssuanceStatus.Denied, outcome.Status);
        Assert.Equal(CaErrorKind.RestrictedOfficer, outcome.Error);
        Assert.Equal(CaStatusCodes.RestrictedOfficer, outcome.Submit?.StatusCode);
        AssertNoSecrets(outcome);
    }

    [Fact]
    public async Task AnErrorDisposition_IsAFailureOfItsKind()
    {
        CaState.TemplateDispositions[Template.Cn] = CaSubmitDisposition.Error;

        var outcome = await IssueAsync(Issuance(KeyFileSamples.Lucja));

        Assert.Equal(IssuanceStatus.Failed, outcome.Status);
        Assert.Equal(CaErrorKind.TemplateNotAvailable, outcome.Error);
        Assert.Null(outcome.Failure);
        AssertNoSecrets(outcome);
    }

    [Fact]
    public async Task ACancelledSubmit_MayHaveIssued_AndHoldsNothing()
    {
        CaState.HoldNextSubmit = true;
        CaState.ProcessHeldSubmit = true;
        using var cancellation = new CancellationTokenSource();

        var issue = _issuer.IssueAsync(_session, Issuance(KeyFileSamples.Lucja), null, null, cancellation.Token);
        await CaState.Held.Task.WaitAsync(Ct);
        await cancellation.CancelAsync();
        var outcome = Keep(await issue.WaitAsync(Ct));

        Assert.Equal(IssuanceStatus.Cancelled, outcome.Status);
        Assert.Equal(CaErrorKind.Cancelled, outcome.Error);
        Assert.True(outcome.MayHaveIssued);
        Assert.Equal(PkiSamples.Now, outcome.SubmittedAt);
        AssertNoSecrets(outcome);
        Assert.Empty(_store.Files);
        Assert.Equal(CaRowDisposition.Issued, Assert.Single(CaState.Records).Disposition);
    }

    [Fact]
    public async Task ACancellationBeforeTheSubmit_SendsNothing()
    {
        var outcome = Keep(await _issuer.IssueAsync(_session, Issuance(KeyFileSamples.Lucja), null, null, new CancellationToken(canceled: true)));

        Assert.Equal(IssuanceStatus.Cancelled, outcome.Status);
        Assert.False(outcome.MayHaveIssued);
        Assert.Null(outcome.SubmittedAt);
        AssertNoSecrets(outcome);
        Assert.Empty(_session.Submitted);
        Assert.DoesNotContain(_ca.Calls, c => c.Operation == "Submit");
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ATimeOut_MayHaveIssued_UnlessItWasNeverSent(bool notSent, bool mayHaveIssued)
    {
        CaState.FailNext = CaErrorKind.Timeout;
        CaState.FailNextNotSent = notSent;

        var outcome = await IssueAsync(Issuance(KeyFileSamples.Lucja));

        Assert.Equal(IssuanceStatus.Failed, outcome.Status);
        Assert.Equal(CaErrorKind.Timeout, outcome.Error);
        Assert.Equal(mayHaveIssued, outcome.MayHaveIssued);
        AssertNoSecrets(outcome);
        Assert.Empty(CaState.Records);
    }

    [Fact]
    public async Task AnUnreachableCa_IsAFailureWithoutMayHaveIssued()
    {
        CaState.FailNext = CaErrorKind.Unreachable;

        var outcome = await IssueAsync(Issuance(KeyFileSamples.Lucja));

        Assert.Equal(IssuanceStatus.Failed, outcome.Status);
        Assert.Equal(CaErrorKind.Unreachable, outcome.Error);
        Assert.False(outcome.MayHaveIssued);
        AssertNoSecrets(outcome);
    }

    [Fact]
    public async Task FilesNotWritten_HoldTheKey_AndZapiszPonownieWritesThemElsewhere()
    {
        _store.FailChange = operation => operation.StartsWith("Write ", StringComparison.Ordinal) ? KeyFileErrorKind.Io : null;

        var outcome = await IssueAsync(Issuance(KeyFileSamples.Lucja));

        Assert.Equal(IssuanceStatus.FilesNotWritten, outcome.Status);
        Assert.Equal(KeyFileErrorKind.Io, outcome.Files?.Error);
        Assert.NotNull(outcome.CertificateDer);
        Assert.NotNull(outcome.Password);
        Assert.NotNull(outcome.SealingPassword);
        Assert.NotNull(outcome.HeldKey);
        Assert.NotSame(outcome.Password, outcome.SealingPassword);
        Assert.Empty(_store.Files);

        var again = await _issuer.WriteAgainAsync(outcome, KeyFileSamples.Root, Ct);
        _store.FailChange = null;
        var elsewhere = Path.Combine(KeyFileSamples.Root, "inny-folder");
        var written = await _issuer.WriteAgainAsync(outcome, elsewhere, Ct);

        Assert.Equal(IssuanceStatus.FilesNotWritten, again.Status);
        Assert.Equal(IssuanceStatus.Issued, written.Status);
        AssertNoSecrets(again);
        AssertNoSecrets(written);
        Assert.False(outcome.HeldKey.IsDisposed);
        Assert.False(outcome.SealingPassword.IsCleared);
        Assert.False(outcome.Password.IsCleared);
        Assert.Equal(elsewhere, written.Issuance?.RootFolder);
        Assert.Equal(KeyFileSamples.Root, again.Issuance?.RootFolder);
        Assert.Equal(outcome.CertificateDer, written.CertificateDer);
        Assert.Equal([Pfx(KeyFileSamples.Lucja, elsewhere), Sig(KeyFileSamples.Lucja, elsewhere)], written.Files?.WrittenFiles);
        await AssertFilesOpenAsync(KeyFileSamples.Lucja, outcome.Password, outcome.CertificateDer, elsewhere);
    }

    [Fact]
    public async Task TheFolderOfAnotherPerson_IsFilesNotWritten_WithTheMismatch()
    {
        var (janSig, _) = EarlierSig(KeyFileSamples.Jan, 0x6B01);
        _store.AddFile(Sig(KeyFileSamples.Lucja), janSig);

        var outcome = await IssueAsync(Issuance(KeyFileSamples.Lucja));

        Assert.Equal(IssuanceStatus.FilesNotWritten, outcome.Status);
        Assert.Equal(KeyFileOwnerVerdict.Mismatch, outcome.Files?.OwnerMismatch?.Verdict);
        Assert.NotNull(outcome.HeldKey);
        Assert.Equal([Sig(KeyFileSamples.Lucja)], _store.Files);
    }

    [Fact]
    public async Task ZapiszPonownie_InAnotherRoot_DoesNotCarryTheOwnerConfirmation()
    {
        var elsewhere = Path.Combine(KeyFileSamples.Root, "inny-folder");
        _store.AddFile(Pfx(KeyFileSamples.Lucja, elsewhere), [7]);
        _store.FailChange = operation => operation.StartsWith("Write ", StringComparison.Ordinal) ? KeyFileErrorKind.Locked : null;
        var outcome = await IssueAsync(Issuance(KeyFileSamples.Lucja) with { OwnerConfirmed = true });
        _store.FailChange = null;

        var refused = await _issuer.WriteAgainAsync(outcome, elsewhere, Ct);
        var written = await _issuer.WriteAgainAsync(outcome, KeyFileSamples.Root, Ct);

        Assert.Equal(IssuanceStatus.FilesNotWritten, outcome.Status);
        Assert.Equal(KeyFileOwnerVerdict.NoProof, refused.Files?.OwnerMismatch?.Verdict);
        Assert.Equal(IssuanceStatus.Issued, written.Status);
    }

    [Fact]
    public async Task WriteAgain_RefusesAnOutcomeWithoutUnwrittenFiles()
    {
        var issued = await IssueAsync(Issuance(KeyFileSamples.Lucja));

        await Assert.ThrowsAsync<ArgumentException>(() => _issuer.WriteAgainAsync(issued, KeyFileSamples.Root, Ct));
    }

    [Fact]
    public async Task AnIssuedCertificateThatDidNotComeBack_IsRetrievedOnce_OrHeldAsPending()
    {
        _session.WithholdCertificate = true;

        var retrieved = await IssueAsync(Issuance(KeyFileSamples.Lucja));
        _session.FailNextRetrieve = CaErrorKind.Unreachable;
        var held = await IssueAsync(Issuance(KeyFileSamples.Jan));

        Assert.Equal(IssuanceStatus.Issued, retrieved.Status);
        Assert.Equal(CaSubmitDisposition.IssuedOutOfBand, retrieved.Submit?.Disposition);
        Assert.Equal([Pfx(KeyFileSamples.Lucja), Sig(KeyFileSamples.Lucja)], retrieved.Files?.WrittenFiles);
        Assert.Equal(IssuanceStatus.Pending, held.Status);
        Assert.NotNull(held.HeldKey);
        Assert.Single(_ca.Calls, c => c.Operation == "Retrieve");
    }

    [Fact]
    public async Task WithoutTheAgentCertificate_NothingIsSent()
    {
        var issuer = new CertificateIssuer(new FakeEnrollmentAgentStore(withSampleAgent: false), _writer, _time);

        var outcome = Keep(await issuer.IssueAsync(_session, Issuance(KeyFileSamples.Lucja), null, null, Ct));

        Assert.Equal(IssuanceStatus.Failed, outcome.Status);
        Assert.Equal(IssuanceFailure.AgentNotFound, outcome.Failure);
        Assert.Null(outcome.Error);
        AssertNoSecrets(outcome);
        Assert.Empty(_session.Submitted);
    }

    [Fact]
    public async Task AnAgentCertificateWithoutItsKey_CannotSign()
    {
        var agents = new FakeEnrollmentAgentStore(withSampleAgent: false);
        agents.Add(KeyFileSamples.AgentCandidate, X509CertificateLoader.LoadCertificate(KeyFileSamples.AgentCertificate.RawData));
        var issuer = new CertificateIssuer(agents, _writer, _time);

        var outcome = Keep(await issuer.IssueAsync(_session, Issuance(KeyFileSamples.Lucja), null, null, Ct));

        Assert.Equal(IssuanceFailure.AgentKeyUnusable, outcome.Failure);
        Assert.Empty(_session.Submitted);
    }

    [Fact]
    public async Task APersonWithoutTheDomainsNetBiosName_IsNotSent()
    {
        var outcome = await IssueAsync(Issuance(KeyFileSamples.Lucja with { NetBiosDomain = null }));

        Assert.Equal(IssuanceFailure.RequesterUnknown, outcome.Failure);
        Assert.Empty(_session.Submitted);
        Assert.Equal(0, _agents.OpenCount);
    }

    [Fact]
    public async Task TheSessionMustBeTheIssuancesCa()
    {
        var other = Issuance(KeyFileSamples.Lucja) with { Ca = new CaTarget("srv-ca09.contoso.test", "Inny urząd") };

        await Assert.ThrowsAsync<ArgumentException>(() => _issuer.IssueAsync(_session, other, null, null, Ct));
    }

    [Fact]
    public async Task TheOutcomes_AreFreshInstances_AndPrintNoPassword()
    {
        CaState.DefaultDisposition = CaSubmitDisposition.UnderSubmission;

        var first = await IssueAsync(Issuance(KeyFileSamples.Lucja));
        var second = await IssueAsync(Issuance(KeyFileSamples.Jan));

        Assert.NotSame(first.HeldKey, second.HeldKey);
        Assert.NotSame(first.SealingPassword, second.SealingPassword);
        Assert.NotEqual(first.Password!.Reveal(), second.Password!.Reveal());
        Assert.DoesNotContain(first.Password.Reveal(), first.ToString(), StringComparison.Ordinal);
        Assert.Equal("IssuanceOutcome(Pending, password shown True, sealing copy True, key held True)", first.ToString());
    }

    private async Task<IssuanceOutcome> IssueAsync(KeyFileIssuance issuance, KeyFilePassword? typed = null, IProgress<IssuanceStage>? progress = null) =>
        Keep(await _issuer.IssueAsync(_session, issuance, typed, progress, Ct));

    /// <summary>Remembers an outcome so that its secrets are cleared after the test.</summary>
    private IssuanceOutcome Keep(IssuanceOutcome outcome)
    {
        _outcomes.Add(outcome);
        return outcome;
    }

    private static void AssertNoSecrets(IssuanceOutcome outcome)
    {
        Assert.Null(outcome.Password);
        Assert.Null(outcome.SealingPassword);
        Assert.Null(outcome.HeldKey);
    }

    /// <summary>Both files of <paramref name="person"/> open with <paramref name="password"/> and hold the issued certificate.</summary>
    private async Task AssertFilesOpenAsync(KeyFilePerson person, KeyFilePassword password, byte[] certificateDer, string? root = null)
    {
        using var pfx = await _writer.ReadPfxAsync(Pfx(person, root), password, Ct);
        Assert.Equal(PfxReadStatus.Ok, pfx.Status);
        Assert.Equal(certificateDer, pfx.CertificateDer);
        Assert.Equal([PkiSamples.IssuingCaDer, PkiSamples.RootCaDer], pfx.Chain);
        var sig = _store.Content(Sig(person, root));
        Assert.Equal(certificateDer, SigContainer.Read(sig).CertificateDer);
        using var key = SigContainer.Decrypt(sig, password);
        Assert.NotNull(key);
        Assert.True(key.Span.SequenceEqual(pfx.Key!.Pkcs8));
    }
}
