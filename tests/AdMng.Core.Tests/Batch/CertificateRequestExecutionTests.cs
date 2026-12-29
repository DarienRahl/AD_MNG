using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.Pki.Requests;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Core.Tests.Batch;

/// <summary>
/// The <see cref="ChangeAction.SubmitCertificateRequest"/> step of <see cref="BatchExecutor"/> and its rollback
/// (docs/dev/p2b-certificate-issuance.md 6) against <see cref="FakeCertificateAuthority"/> and a scripted server issuer.
/// </summary>
public sealed class CertificateRequestExecutionTests
{
    private const string Template = "Serwer-WWW";
    private const string CaDn = "CN=Kontoso Wystawiający CA,CN=Enrollment Services," + PkiSamples.PublicKeyServicesDn;

    private static readonly CaTarget Ca = KeyFileSamples.IssuingCa;
    private static readonly byte[] Pkcs10 = RequestSamples.Web("www.contoso.test");

    private readonly ManualTimeProvider _time = new(PkiSamples.Now);
    private readonly InMemoryAuditLog _audit = new();
    private readonly FakeDirectoryBuilder _builder;
    private readonly FakeCertificateAuthority _ca;

    public CertificateRequestExecutionTests()
    {
        _builder = new FakeDirectoryBuilder(timeProvider: _time);
        _builder.AddSampleCompany();
        _ca = new FakeCertificateAuthority(_time);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static CertificateRequestStep FileStep => new()
    {
        Kind = CertificateRequestKind.FromFile,
        Ca = Ca,
        TemplateCn = Template,
        Pkcs10 = Pkcs10,
    };

    private static CertificateRequestStep ServerStep => new()
    {
        Kind = CertificateRequestKind.ServerKey,
        Ca = Ca,
        TemplateCn = Template,
        Names = [new ServerName(ServerNameKind.Dns, "www.contoso.test")],
        PfxPath = Path.Combine(Path.GetTempPath(), "www.pfx"),
    };

    private static ChangePlan Plan(CertificateRequestStep request, string? password = null) => new()
    {
        OneAtATime = true,
        Objects =
        [
            new ObjectPlan
            {
                DistinguishedName = CaDn,
                DisplayName = "www.contoso.test",
                Changes =
                [
                    new PlannedChange
                    {
                        Action = ChangeAction.SubmitCertificateRequest,
                        Password = password,
                        CertificateAuthority = new CertificateAuthorityChange { Ca = request.Ca, TemplateCn = request.TemplateCn, Request = request },
                    },
                ],
            },
        ],
    };

    private Task<BatchResult> RunAsync(ChangePlan plan, ICertificateAuthorityClient? client = null, IServerCertificateIssuer? issuer = null) =>
        new BatchExecutor(_audit, _time, caClient: client ?? _ca, serverIssuer: issuer).ExecuteAsync(_builder.Session, plan, null, null, Ct);

    private static ChangeResult Change(BatchResult result) => Assert.Single(Assert.Single(result.Objects).Changes);

    [Fact]
    public async Task AFileRequest_IsSubmittedWithItsTemplate_Audited_AndRolledBackByRevocation()
    {
        var result = await RunAsync(Plan(FileStep));

        var change = Change(result);
        Assert.True(change.Succeeded, change.ErrorMessage);
        var outcome = change.CertificateAuthority!;
        Assert.Equal((1, CaSubmitDisposition.Issued), (outcome.RequestId!.Value, outcome.Disposition!.Value));
        var record = Assert.Single(_ca[Ca].Records);
        Assert.Equal(Pkcs10, record.Request);
        Assert.Equal(Template, record.Template);
        Assert.Equal(record.CertificateDer, outcome.CertificateDer);
        Assert.Equal(CertificateSummary.Of(record.CertificateDer!)!.SerialNumber, outcome.SerialNumber);

        var entry = Assert.Single(_audit.Entries);
        Assert.Equal((Ca.ConfigString, CaDn, "SubmitCertificateRequest", Template), (entry.Server, entry.DistinguishedName, entry.Action, entry.Attribute));
        Assert.Equal($"RequestId=1; Disposition=Issued; Serial={outcome.SerialNumber}", entry.NewValue);
        Assert.DoesNotContain("www", entry.NewValue, StringComparison.Ordinal);

        var rollback = new RollbackPlanner().CreateRollbackPlan(result);
        var undo = Assert.Single(Assert.Single(rollback.Objects).Changes);
        Assert.Equal((ChangeAction.RevokeCertificate, outcome.SerialNumber, CaRevocationReason.Unspecified),
            (undo.Action, undo.CertificateAuthority!.SerialNumber, undo.CertificateAuthority.Reason!.Value));
        Assert.Contains(rollback.Objects[0].Issues, i => i.Code == IssueCodes.NotReversible);
    }

    [Fact]
    public async Task AnIssuedAnswerWithoutTheCertificate_IsRetrievedOnce()
    {
        var client = new WithholdingClient(_ca);

        var change = Change(await RunAsync(Plan(FileStep), client));

        Assert.True(change.Succeeded);
        Assert.Equal(_ca[Ca].Records.Single().CertificateDer, change.CertificateAuthority!.CertificateDer);
        Assert.Single(_ca.Calls, c => c.Operation == "Retrieve");
    }

    [Fact]
    public async Task APendingFileRequest_IsASuccess_AndRolledBackByDenial()
    {
        _ca[Ca].DefaultDisposition = CaSubmitDisposition.UnderSubmission;

        var result = await RunAsync(Plan(FileStep));

        var change = Change(result);
        Assert.True(change.Succeeded);
        Assert.Equal((CaSubmitDisposition.UnderSubmission, "Taken Under Submission"),
            (change.CertificateAuthority!.Disposition!.Value, change.CertificateAuthority.DispositionMessage));
        Assert.Null(change.CertificateAuthority.CertificateDer);
        var undo = Assert.Single(Assert.Single(new RollbackPlanner().CreateRollbackPlan(result).Objects).Changes);
        Assert.Equal((ChangeAction.DenyCertificateRequest, 1), (undo.Action, undo.CertificateAuthority!.RequestId!.Value));
    }

    [Theory]
    [InlineData(CaSubmitDisposition.Denied, CaErrorKind.DeniedByPolicy)]
    [InlineData(CaSubmitDisposition.Error, CaErrorKind.TemplateNotAvailable)]
    public async Task ARefusedRequest_Fails_WithTheCasReason(CaSubmitDisposition disposition, CaErrorKind kind)
    {
        _ca[Ca].DefaultDisposition = disposition;

        var result = await RunAsync(Plan(FileStep));

        var change = Change(result);
        Assert.False(change.Succeeded);
        Assert.Equal((kind, CertificateAuthorityException.DefaultMessage(kind)), (change.CertificateAuthority!.Error!.Value, change.ErrorMessage));
        Assert.NotNull(change.CertificateAuthority.DispositionMessage);
        Assert.Empty(new RollbackPlanner().CreateRollbackPlan(result).Objects);
    }

    [Fact]
    public async Task ASubmitWithoutAnAnswer_SaysTheCaMayHaveIssued_UnlessItWasNeverSent()
    {
        _ca[Ca].FailNext = CaErrorKind.Timeout;
        var sent = Change(await RunAsync(Plan(FileStep)));
        _ca[Ca].FailNext = CaErrorKind.Timeout;
        _ca[Ca].FailNextNotSent = true;
        var notSent = Change(await RunAsync(Plan(FileStep)));

        Assert.Equal((false, DirectoryErrorKind.Timeout, BatchExecutor.CertificateMayHaveBeenIssuedMessage),
            (sent.Succeeded, sent.ErrorKind!.Value, sent.ErrorMessage));
        Assert.Equal(CertificateAuthorityException.DefaultMessage(CaErrorKind.Timeout), notSent.ErrorMessage);
    }

    [Fact]
    public async Task StepsThatLackData_FailWithoutACall()
    {
        var otherCa = new CaTarget("srv-ca01.contoso.test", PkiSamples.RootCaName);
        var server = ServerStep;
        var plans = new (ChangePlan Plan, string Message)[]
        {
            (Plan(FileStep with { Pkcs10 = null }), "The request step holds no request."),
            (Plan(server), "The typed .pfx password is not acceptable."),
            (Plan(server, "krótkie"), "The typed .pfx password is not acceptable."),
            (Plan(server with { PfxPath = null }, PkiSamples.SamplePassword), "The request step names no .pfx file."),
            (Missing(Plan(FileStep), c => c with { Request = null }), "The request step has no specification."),
            (Missing(Plan(FileStep), c => c with { Ca = otherCa }), "The request step names two certification authorities."),
        };

        foreach (var (plan, message) in plans)
        {
            var change = Change(await RunAsync(plan, issuer: new ScriptedIssuer(new ServerCertificateOutcome(ServerCertificateStatus.Issued))));
            Assert.Equal((false, message), (change.Succeeded, change.ErrorMessage));
        }

        Assert.Empty(_ca.Calls);
        var noIssuer = Change(await RunAsync(Plan(ServerStep, PkiSamples.SamplePassword)));
        Assert.Equal(CaErrorKind.NotSupported, noIssuer.CertificateAuthority!.Error);

        static ChangePlan Missing(ChangePlan plan, Func<CertificateAuthorityChange, CertificateAuthorityChange> change)
        {
            var obj = plan.Objects[0];
            var step = obj.Changes[0];
            return plan with { Objects = [obj with { Changes = [step with { CertificateAuthority = change(step.CertificateAuthority!) }] }] };
        }
    }

    public static TheoryData<string> ServerFailures => new("pending", "not-written", "may-have-issued", "denied", "no-file", "cancelled");

    [Theory]
    [MemberData(nameof(ServerFailures))]
    public async Task AServerCertificateThatLeftNoFile_IsAFailure(string what)
    {
        var (outcome, message) = what switch
        {
            "pending" => (new ServerCertificateOutcome(ServerCertificateStatus.Pending) { Submit = new CaSubmitResult(CaSubmitDisposition.UnderSubmission, 5) },
                BatchExecutor.ServerRequestPendingMessage),
            "not-written" => (new ServerCertificateOutcome(ServerCertificateStatus.FileNotWritten) { SealedPfx = [1] }, BatchExecutor.PfxNotWrittenMessage),
            "may-have-issued" => (new ServerCertificateOutcome(ServerCertificateStatus.Failed) { Error = CaErrorKind.Timeout, MayHaveIssued = true },
                BatchExecutor.CertificateMayHaveBeenIssuedMessage),
            "denied" => (new ServerCertificateOutcome(ServerCertificateStatus.Denied) { Error = CaErrorKind.DeniedByPolicy },
                CertificateAuthorityException.DefaultMessage(CaErrorKind.DeniedByPolicy)),
            "cancelled" => (new ServerCertificateOutcome(ServerCertificateStatus.Cancelled) { Error = CaErrorKind.Cancelled, MayHaveIssued = true },
                BatchExecutor.CertificateMayHaveBeenIssuedMessage),
            _ => (new ServerCertificateOutcome(ServerCertificateStatus.Failed) { Failure = ServerCertificateFailure.FileNotWritable },
                BatchExecutor.ServerCertificateFailureMessage(ServerCertificateFailure.FileNotWritable)),
        };

        var issuer = new ScriptedIssuer(outcome);
        var result = await RunAsync(Plan(ServerStep, PkiSamples.SamplePassword), issuer: issuer);

        var change = Change(result);
        Assert.Equal((false, message), (change.Succeeded, change.ErrorMessage));
        Assert.Same(outcome, change.CertificateAuthority!.ServerCertificate);
        Assert.Empty(new RollbackPlanner().CreateRollbackPlan(result).Objects);
        Assert.DoesNotContain(_audit.Entries, e => (e.NewValue + e.OldValue + e.Error).Contains(PkiSamples.SamplePassword, StringComparison.Ordinal));
        Assert.True(issuer.Password!.IsCleared);
        Assert.Equal(PkiSamples.SamplePassword, issuer.Revealed);
    }

    [Fact]
    public async Task AnIssuedServerCertificate_IsASuccess_AndRevokedByTheRollback()
    {
        var der = CertificateInventorySamples.InPartition(0x5A40, 0);
        var issuer = new ScriptedIssuer(new ServerCertificateOutcome(ServerCertificateStatus.Issued)
        {
            Submit = new CaSubmitResult(CaSubmitDisposition.Issued, 9),
            CertificateDer = der,
            Certificate = CertificateSummary.Of(der),
        });

        var result = await RunAsync(Plan(ServerStep, PkiSamples.SamplePassword), issuer: issuer);

        var change = Change(result);
        Assert.True(change.Succeeded);
        Assert.Equal(der, change.CertificateAuthority!.CertificateDer);
        Assert.Equal($"RequestId=9; Disposition=Issued; Serial={CertificateSummary.Of(der)!.SerialNumber}", _audit.Entries.Single().NewValue);
        var undo = Assert.Single(Assert.Single(new RollbackPlanner().CreateRollbackPlan(result).Objects).Changes);
        Assert.Equal(ChangeAction.RevokeCertificate, undo.Action);
    }

    private sealed class ScriptedIssuer(ServerCertificateOutcome outcome) : IServerCertificateIssuer
    {
        public KeyFilePassword? Password { get; private set; }

        public string? Revealed { get; private set; }

        public Task<ServerCertificateOutcome> IssueAsync(ICertificateAuthoritySession ca, CertificateRequestStep step, KeyFilePassword password, CancellationToken cancellationToken)
        {
            Password = password;
            Revealed = password.Reveal();
            return Task.FromResult(outcome);
        }

        public Task<ServerCertificateOutcome> WriteAgainAsync(ServerCertificateOutcome outcome, string path, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    /// <summary>A client whose sessions answer an issued submit without its certificate.</summary>
    private sealed class WithholdingClient(ICertificateAuthorityClient inner) : ICertificateAuthorityClient
    {
        public CaClientAvailability GetAvailability(IDirectorySession session) => inner.GetAvailability(session);

        public async Task<ICertificateAuthoritySession> ConnectAsync(CaTarget target, IDirectorySession session, CancellationToken cancellationToken) =>
            new WithholdingSession(await inner.ConnectAsync(target, session, cancellationToken));
    }

    private sealed class WithholdingSession(ICertificateAuthoritySession inner) : ICertificateAuthoritySession
    {
        public CaTarget Target => inner.Target;

        public Task<CaRoles> GetMyRolesAsync(CancellationToken cancellationToken) => inner.GetMyRolesAsync(cancellationToken);

        public async Task<CaSubmitResult> SubmitAsync(CaSubmitRequest request, CancellationToken cancellationToken) =>
            await inner.SubmitAsync(request, cancellationToken) with { Disposition = CaSubmitDisposition.IssuedOutOfBand, CertificateDer = null };

        public Task<CaSubmitResult> RetrieveAsync(int requestId, CancellationToken cancellationToken) => inner.RetrieveAsync(requestId, cancellationToken);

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
