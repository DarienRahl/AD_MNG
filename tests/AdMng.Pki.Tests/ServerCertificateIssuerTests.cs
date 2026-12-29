using System.Security.Cryptography.X509Certificates;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.Pki.Requests;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Pki.Tests;

/// <summary>
/// <see cref="ServerCertificateIssuer"/> (docs/dev/p2b-certificate-issuance.md 5, 6) against <see cref="FakeCertificateAuthority"/>
/// and <see cref="FakeKeyFileStore"/>: the <c>.pfx</c> read back with its chain, every ending of the CA, the write order and
/// <i>Zapisz ponownie…</i>, and one run from the planner through the executor.
/// </summary>
public sealed class ServerCertificateIssuerTests
{
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "admng-server-certificates");
    private static readonly string Pfx = Path.Combine(Folder, "www.pfx");

    private readonly ManualTimeProvider _time = new(PkiSamples.Now);
    private readonly FakeCertificateAuthority _ca;
    private readonly FakeKeyFileStore _store;
    private readonly ServerCertificateIssuer _issuer;

    public ServerCertificateIssuerTests()
    {
        _ca = new FakeCertificateAuthority(_time);
        _store = new FakeKeyFileStore(_time);
        _store.AddFolder(Folder);
        _issuer = new ServerCertificateIssuer(_store, _time);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeCaState CaState => _ca[KeyFileSamples.IssuingCa];

    private static CertificateRequestStep Step => new()
    {
        Kind = CertificateRequestKind.ServerKey,
        Ca = KeyFileSamples.IssuingCa,
        TemplateCn = "Serwer-WWW",
        Subject = new ServerSubject { Organization = "Kontoso" },
        Names = [new ServerName(ServerNameKind.Dns, "www.contoso.test"), new ServerName(ServerNameKind.IpAddress, "10.0.0.7")],
        PfxPath = Pfx,
        FriendlyName = "www.contoso.test",
        IssuerCandidates = [PkiSamples.RootCaDer, PkiSamples.IssuingCaDer],
        RunTime = new DateTimeOffset(2026, 10, 13, 14, 5, 9, TimeSpan.FromHours(2)),
    };

    private async Task<ICertificateAuthoritySession> ConnectAsync() =>
        await _ca.ConnectAsync(KeyFileSamples.IssuingCa, new FakeDirectorySession(), Ct);

    private async Task<ServerCertificateOutcome> IssueAsync(CertificateRequestStep step, ICertificateAuthoritySession? session = null, CancellationToken? token = null)
    {
        using var password = KeyFilePassword.FromTyped(PkiSamples.SamplePassword);
        return await _issuer.IssueAsync(session ?? await ConnectAsync(), step, password, token ?? Ct);
    }

    private static PfxContent Open(byte[] pfx)
    {
        using var password = KeyFilePassword.FromTyped(PkiSamples.SamplePassword);
        return KeyFilePkcs12.Read(pfx, password);
    }

    [Theory]
    [InlineData(KeyFilePfxEncryption.Aes256Sha256)]
    [InlineData(KeyFilePfxEncryption.TripleDesSha1)]
    public async Task AnIssuedCertificate_IsWrittenWithItsKeyAndChain(KeyFilePfxEncryption encryption)
    {
        var outcome = await IssueAsync(Step with { PfxEncryption = encryption });

        Assert.Equal(ServerCertificateStatus.Issued, outcome.Status);
        Assert.Equal([Pfx], outcome.File!.WrittenFiles);
        Assert.Null(outcome.SealedPfx);
        var record = Assert.Single(CaState.Records);
        Assert.Equal(record.CertificateDer, outcome.CertificateDer);
        Assert.Equal("Serwer-WWW", record.Template);
        Assert.True(CertificateRequestReader.Read(record.Request!).IsAccepted);
        using var content = Open(_store.Content(Pfx)!);
        Assert.Equal((PfxReadStatus.Ok, encryption), (content.Status, content.Encryption!.Value));
        Assert.Equal(outcome.CertificateDer, content.CertificateDer);
        Assert.Equal([PkiSamples.IssuingCaDer, PkiSamples.RootCaDer], content.Chain);
        Assert.Equal(2048, content.Key!.KeySize);
        Assert.Equal([Pfx], _store.Files);
    }

    [Fact]
    public async Task AnExistingFile_IsRenamedToBak()
    {
        _store.AddFile(Pfx, [1, 2, 3]);

        var outcome = await IssueAsync(Step);

        var backup = Path.Combine(Folder, "www.bak_20261013_140509.pfx");
        Assert.Equal([backup], outcome.File!.BackupFiles);
        Assert.Equal([1, 2, 3], _store.Content(backup)!);
        Assert.Equal(PfxReadStatus.Ok, Open(_store.Content(Pfx)!).Status);
    }

    [Fact]
    public async Task APendingOrDeniedRequest_WritesNothing()
    {
        CaState.DefaultDisposition = CaSubmitDisposition.UnderSubmission;
        var pending = await IssueAsync(Step);
        CaState.DefaultDisposition = CaSubmitDisposition.Denied;
        var denied = await IssueAsync(Step);

        Assert.Equal((ServerCertificateStatus.Pending, 1), (pending.Status, pending.Submit!.RequestId));
        Assert.Equal((ServerCertificateStatus.Denied, CaErrorKind.DeniedByPolicy), (denied.Status, denied.Error!.Value));
        Assert.Null(pending.SealedPfx);
        Assert.Empty(_store.Files);
    }

    [Fact]
    public async Task AFileThatCannotBeWritten_SendsNothing()
    {
        var missing = await IssueAsync(Step with { PfxPath = Path.Combine(Folder, "brak", "www.pfx") });
        var reserved = await IssueAsync(Step with { PfxPath = Path.Combine(Folder, "CON.pfx") });

        Assert.Equal((ServerCertificateFailure.FileNotWritable, KeyFileErrorKind.NotFound), (missing.Failure!.Value, missing.File!.Error!.Value));
        Assert.Equal((ServerCertificateFailure.FileNotWritable, KeyFileErrorKind.InvalidName), (reserved.Failure!.Value, reserved.File!.Error!.Value));
        Assert.DoesNotContain(_ca.Calls, c => c.Operation == "Submit");
    }

    [Fact]
    public async Task ASubmitWithoutAnAnswer_MayHaveIssued_UnlessItWasNeverSent()
    {
        CaState.FailNext = CaErrorKind.Timeout;
        var sent = await IssueAsync(Step);
        CaState.FailNext = CaErrorKind.Timeout;
        CaState.FailNextNotSent = true;
        var notSent = await IssueAsync(Step);
        CaState.FailNext = CaErrorKind.AccessDenied;
        var denied = await IssueAsync(Step);

        Assert.Equal((ServerCertificateStatus.Failed, true), (sent.Status, sent.MayHaveIssued));
        Assert.Equal((ServerCertificateStatus.Failed, false), (notSent.Status, notSent.MayHaveIssued));
        Assert.Equal((CaErrorKind.AccessDenied, false), (denied.Error!.Value, denied.MayHaveIssued));
        Assert.Empty(_store.Files);
    }

    [Fact]
    public async Task ACancellationBeforeTheSubmit_SendsNothing()
    {
        using var cancelled = new CancellationTokenSource();
        var session = await ConnectAsync();
        await cancelled.CancelAsync();

        var outcome = await IssueAsync(Step, session, cancelled.Token);

        Assert.Equal((ServerCertificateStatus.Cancelled, false), (outcome.Status, outcome.MayHaveIssued));
        Assert.DoesNotContain(_ca.Calls, c => c.Operation == "Submit");
    }

    [Fact]
    public async Task ACertificateOfAnotherKey_OrNone_IsAFailure()
    {
        var other = await IssueAsync(Step, new ReplacingSession(await ConnectAsync(), PkiSamples.DcLdapsDer()));
        var none = await IssueAsync(Step, new ReplacingSession(await ConnectAsync(), certificate: null));

        Assert.Equal(ServerCertificateFailure.CertificateUnusable, other.Failure);
        Assert.Equal(ServerCertificateFailure.CertificateNotRetrieved, none.Failure);
        Assert.NotNull(none.Submit);
        Assert.Empty(_store.Files);
    }

    [Fact]
    public async Task AFailedWrite_KeepsTheSealedBytes_ForSaveAgain()
    {
        _store.FailChange = operation => operation.StartsWith("Move ", StringComparison.Ordinal) ? KeyFileErrorKind.Locked : null;

        var outcome = await IssueAsync(Step);

        Assert.Equal((ServerCertificateStatus.FileNotWritten, KeyFileErrorKind.Locked), (outcome.Status, outcome.File!.Error!.Value));
        Assert.NotNull(outcome.SealedPfx);
        Assert.Equal(PfxReadStatus.Ok, Open(outcome.SealedPfx!).Status);
        Assert.Empty(_store.Files);
        Assert.DoesNotContain("www", outcome.ToString(), StringComparison.Ordinal);

        _store.FailChange = null;
        var again = Path.Combine(Folder, "drugi.pfx");
        var written = await _issuer.WriteAgainAsync(outcome, again, Ct);

        Assert.Equal(ServerCertificateStatus.Issued, written.Status);
        Assert.Null(written.SealedPfx);
        Assert.Equal(outcome.SealedPfx, _store.Content(again));
        var stillFailing = await _issuer.WriteAgainAsync(outcome, "drugi.pfx", Ct);
        Assert.Equal((ServerCertificateStatus.FileNotWritten, KeyFileErrorKind.InvalidName), (stillFailing.Status, stillFailing.File!.Error!.Value));
        Assert.NotNull(stillFailing.SealedPfx);
        await Assert.ThrowsAsync<ArgumentException>(() => _issuer.WriteAgainAsync(written, again, Ct));
    }

    [Fact]
    public async Task FromThePlanThroughTheExecutor_TheFileIsWritten_AndNothingHoldsThePassword()
    {
        var builder = new FakeDirectoryBuilder(timeProvider: _time);
        var company = builder.AddSampleCompany();
        builder.AddCertificateRequestSample(company);
        var snapshot = await PkiOverviewReader.ReadAsync(builder.Session, new PkiReadOptions { Time = _time }, null, Ct);
        var ca = CaTarget.Of(snapshot.EnterpriseCas.Single(c => c.Name == PkiSamples.IssuingCaName))!;
        var controllers = await PkiOverviewReader.ReadDomainControllersAsync(builder.Session, Ct);
        var plan = await CertificateRequestPlanner.PlanAsync(
            builder.Session,
            new CertificateRequestPlanRequest(CertificateRequestKind.ServerKey, ca, snapshot.Templates.Single(t => t.Cn == CertificateRequestTemplates.Server))
            {
                Names = [new ServerName(ServerNameKind.Dns, "www.contoso.test")],
                PfxPath = Pfx,
                PfxPassword = PkiSamples.SamplePassword,
            },
            new CertificateRequestPlanContext(CaRoles.Enroll, snapshot, ProtectedNames.Of(builder.Session.Info, controllers), PkiSamples.Now),
            _store,
            Ct);
        var audit = new InMemoryAuditLog();
        var executor = new BatchExecutor(audit, _time, caClient: _ca, serverIssuer: _issuer);

        var result = await executor.ExecuteAsync(builder.Session, plan.Plan, null, null, Ct);

        var change = Assert.Single(Assert.Single(result.Objects).Changes);
        Assert.True(change.Succeeded, change.ErrorMessage);
        using var content = Open(_store.Content(Pfx)!);
        Assert.Equal(change.CertificateAuthority!.CertificateDer, content.CertificateDer);
        using var certificate = X509CertificateLoader.LoadCertificate(content.CertificateDer!);
        Assert.Equal("CN=www.contoso.test", certificate.Subject);
        var entry = Assert.Single(audit.Entries);
        Assert.DoesNotContain(PkiSamples.SamplePassword, entry.NewValue + entry.OldValue + entry.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("contoso", entry.NewValue, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A session that answers an issued submit with another certificate, or with none at all.</summary>
    private sealed class ReplacingSession(ICertificateAuthoritySession inner, byte[]? certificate) : ICertificateAuthoritySession
    {
        public CaTarget Target => inner.Target;

        public Task<CaRoles> GetMyRolesAsync(CancellationToken cancellationToken) => inner.GetMyRolesAsync(cancellationToken);

        public async Task<CaSubmitResult> SubmitAsync(CaSubmitRequest request, CancellationToken cancellationToken) =>
            await inner.SubmitAsync(request, cancellationToken) with { CertificateDer = certificate };

        public Task<CaSubmitResult> RetrieveAsync(int requestId, CancellationToken cancellationToken) =>
            certificate is null ? throw new CertificateAuthorityException(CaErrorKind.Unreachable) : inner.RetrieveAsync(requestId, cancellationToken);

        public IAsyncEnumerable<IReadOnlyList<CaRow>> ReadViewAsync(CaViewQuery query, CancellationToken cancellationToken) => inner.ReadViewAsync(query, cancellationToken);

        public Task<CaAgentRestrictions> GetEnrollmentAgentRestrictionsAsync(CancellationToken cancellationToken) => inner.GetEnrollmentAgentRestrictionsAsync(cancellationToken);

        public Task<CaSubmitResult> ApproveAsync(int requestId, CancellationToken cancellationToken) => inner.ApproveAsync(requestId, cancellationToken);

        public Task DenyAsync(int requestId, CancellationToken cancellationToken) => inner.DenyAsync(requestId, cancellationToken);

        public Task RevokeAsync(string serialNumber, CaRevocationReason reason, DateTimeOffset? effectiveAt, CancellationToken cancellationToken) =>
            inner.RevokeAsync(serialNumber, reason, effectiveAt, cancellationToken);

        public Task UnrevokeAsync(string serialNumber, CancellationToken cancellationToken) => inner.UnrevokeAsync(serialNumber, cancellationToken);

        public Task PublishCrlAsync(CaCrlPublish kind, CancellationToken cancellationToken) => inner.PublishCrlAsync(kind, cancellationToken);

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
