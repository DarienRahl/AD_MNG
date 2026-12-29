using AdMng.CertificateAuthority.Tests.FakeCertSrv;
using AdMng.Core.Directory;
using AdMng.Core.Pki.Ca;

namespace AdMng.CertificateAuthority.Tests;

/// <summary>
/// The CA client against a CLR fake of certcli / certadm (docs/dev/p-certificate-services.md 3.5): availability, connect, roles,
/// submit and retrieve (MS-WCCE), approve, deny, revoke, unrevoke, CRL publication, the enrollment-agent restrictions (MS-CSRA),
/// the release of every object on the worker. Platform-neutral: runs on Linux and in the Windows unit test step.
/// </summary>
public sealed class CaSessionTests
{
    private static CancellationToken Ct => CaHarness.Ct;

    [Fact]
    public void Availability_FollowsTheWindowsLogon_AndTheTransport()
    {
        var harness = CaHarness.Create();

        var windows = harness.Client.GetAvailability(harness.SessionOf(AuthenticationMode.CurrentUser));
        var credentials = harness.Client.GetAvailability(harness.SessionOf(AuthenticationMode.Credentials));
        var simple = harness.Client.GetAvailability(harness.SessionOf(AuthenticationMode.SimpleBind));

        Assert.Equal(CaClientState.Available, windows.State);
        Assert.Equal(@"CONTOSO\jan.kowalski", windows.AccountName);
        // The fallback can use the Windows account only: the page says which account it would use.
        Assert.Equal(CaClientState.NeedsWindowsAccount, credentials.State);
        Assert.Equal(@"CONTOSO\jan.kowalski", credentials.AccountName);
        Assert.Equal(CaClientState.NoWindowsLogon, simple.State);
        Assert.Empty(harness.Server.Calls);

        var credentialTransport = CaHarness.Create(usesWindowCredentials: true);
        var typed = credentialTransport.Client.GetAvailability(credentialTransport.SessionOf(AuthenticationMode.Credentials));
        Assert.Equal(CaClientState.Available, typed.State);
        Assert.Equal(@"CONTOSO\anna.nowak", typed.AccountName);
        Assert.Equal("CaClientAvailability(Available)", typed.ToString());
    }

    [Fact]
    public void TheAppsClient_IsNotSupportedOffWindows_AndTouchesNoComToSayIt()
    {
        var client = new CertificateAuthorityClient();
        var availability = client.GetAvailability(new AdMng.Testing.FakeDirectorySession());

        Assert.Equal(OperatingSystem.IsWindows() ? CaClientState.Available : CaClientState.NotSupported, availability.State);
    }

    [Fact]
    public async Task Connect_NotAvailable_ThrowsNotSupported_WithoutAnyCall()
    {
        var harness = CaHarness.Create();

        var failure = await Assert.ThrowsAsync<CertificateAuthorityException>(
            () => harness.Client.ConnectAsync(CaHarness.Target, harness.SessionOf(AuthenticationMode.Credentials), Ct));

        Assert.Equal(CaErrorKind.NotSupported, failure.Kind);
        Assert.Empty(harness.Server.Calls);

        if (!OperatingSystem.IsWindows())
        {
            var offWindows = await Assert.ThrowsAsync<CertificateAuthorityException>(
                () => new CertificateAuthorityClient().ConnectAsync(CaHarness.Target, harness.Directory, Ct));
            Assert.Equal(CaErrorKind.NotSupported, offWindows.Kind);
        }
    }

    [Fact]
    public async Task Connect_OpensTheTransportOnTheWorker_AndAsksTheCaForItsType_CreatingNoAdminObjectYet()
    {
        var harness = CaHarness.Create();

        await using var session = await harness.ConnectAsync();

        Assert.Equal(["Transport.Open", "Create.Request", "Request.GetCAProperty"], harness.Server.Calls);
        Assert.All(harness.Server.Threads, thread => Assert.Equal(session.Worker.ThreadId, thread));
        Assert.NotEqual(Environment.CurrentManagedThreadId, session.Worker.ThreadId);
        Assert.Equal(CaHarness.Target, session.Target);
        Assert.Equal(0, harness.Server.Outstanding<FakeCertAdmin>());
    }

    [Fact]
    public async Task Connect_AnUnreachableCa_FailsClassified_AndReleasesWhatItCreated()
    {
        var harness = CaHarness.Create();
        harness.Server.Fail("Request.GetCAProperty", CaStatusCodes.RpcServerUnavailable);

        var failure = await Assert.ThrowsAsync<CertificateAuthorityException>(() => harness.ConnectAsync());

        Assert.Equal(CaErrorKind.Unreachable, failure.Kind);
        Assert.Equal(CaStatusCodes.RpcServerUnavailable, failure.StatusCode);
        Assert.Equal(CertificateAuthorityException.DefaultMessage(CaErrorKind.Unreachable), failure.Message);
        Assert.Null(failure.InnerException);
        Assert.Equal(0, harness.Server.Outstanding<FakeCertRequest>());
        Assert.True(Assert.Single(harness.Transport.Opened).Disposed);
    }

    [Fact]
    public async Task Connect_CancelledBeforehand_ThrowsOperationCanceled()
    {
        var harness = CaHarness.Create();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => harness.Client.ConnectAsync(CaHarness.Target, harness.Directory, cancellation.Token));

        Assert.Empty(harness.Server.Calls);
    }

    [Fact]
    public async Task GetMyRoles_MapsTheAccessBits_AndDropsUnknownOnes()
    {
        var harness = CaHarness.Create();
        harness.Server.Roles = 0x303 | 0x10000;
        await using var session = await harness.ConnectAsync();

        var roles = await session.GetMyRolesAsync(Ct);

        Assert.Equal(CaRoles.Administrator | CaRoles.Officer | CaRoles.Read | CaRoles.Enroll, roles);
        Assert.Equal(1, harness.Server.CountOf("Create.Admin"));
    }

    [Fact]
    public async Task Submit_SendsBase64WithTheFormat_AndTheAttributeLines_AndAnIssuedCertificateArrivesWhole()
    {
        var harness = CaHarness.Create();
        harness.Server.SubmitDisposition = 3;
        await using var session = await harness.ConnectAsync();
        byte[] request = [.. Enumerable.Range(0, 255).Select(i => (byte)(255 - i))];

        var result = await session.SubmitAsync(
            new CaSubmitRequest(request, CaRequestFormat.Pkcs7)
            {
                Attributes = [new CaRequestAttribute("CertificateTemplate", "PodpisDokumentów"), new CaRequestAttribute("ccm", "stacja-01.contoso.test")],
            },
            Ct);

        var (flags, sent, attributes) = Assert.Single(harness.Server.Submitted);
        Assert.Equal(0x1 | 0x300, flags);
        Assert.Equal(request, sent);
        Assert.Equal("CertificateTemplate:PodpisDokumentów\nccm:stacja-01.contoso.test", attributes);
        Assert.Equal(CaSubmitDisposition.Issued, result.Disposition);
        Assert.Equal(harness.Server.Records[0].RequestId, result.RequestId);
        Assert.Equal(harness.Server.IssuedDer, result.CertificateDer);
        Assert.Equal(0, result.StatusCode);
        Assert.Equal("Issued", result.DispositionMessage);
    }

    [Fact]
    public async Task Submit_Pending_IsTakenUnderSubmission_WithItsRequestId_AndNoCertificate()
    {
        var harness = CaHarness.Create();
        await using var session = await harness.ConnectAsync();

        var result = await session.SubmitAsync(new CaSubmitRequest([1, 2, 3], CaRequestFormat.Pkcs10), Ct);

        Assert.True(result.IsPending);
        Assert.Equal(1, result.RequestId);
        Assert.Null(result.CertificateDer);
        Assert.Equal("Taken Under Submission", result.DispositionMessage);
        Assert.DoesNotContain("Request.GetCertificate", harness.Server.Calls);
    }

    [Fact]
    public async Task Submit_DeniedForARestrictedAgent_IsAResult_WithTheCasStatus()
    {
        var harness = CaHarness.Create();
        harness.Server.SubmitDisposition = 2;
        harness.Server.SubmitStatus = CaStatusCodes.RestrictedOfficer;
        await using var session = await harness.ConnectAsync();

        var result = await session.SubmitAsync(new CaSubmitRequest([1, 2, 3], CaRequestFormat.Pkcs7), Ct);

        Assert.Equal(CaSubmitDisposition.Denied, result.Disposition);
        Assert.Equal(CaStatusCodes.RestrictedOfficer, result.StatusCode);
        Assert.Equal(CaErrorKind.RestrictedOfficer, CaErrors.Classify(result.StatusCode));
        Assert.Equal(1, result.RequestId);
    }

    [Theory]
    [InlineData(unchecked((int)0x80094012), CaSubmitDisposition.Denied)]
    [InlineData(unchecked((int)0x80094009), CaSubmitDisposition.Denied)]
    [InlineData(unchecked((int)0x8009480A), CaSubmitDisposition.Denied)]
    [InlineData(unchecked((int)0x80093100), CaSubmitDisposition.Error)]
    public async Task Submit_TheCaRefusingBeforeItRecords_IsAResultWithoutARequestId(int status, CaSubmitDisposition expected)
    {
        var harness = CaHarness.Create();
        await using var session = await harness.ConnectAsync();
        // An earlier request leaves its state in the request object: the refusal must not report its ID.
        await session.SubmitAsync(new CaSubmitRequest([1], CaRequestFormat.Pkcs10), Ct);
        harness.Server.Fail("Request.Submit", status);

        var result = await session.SubmitAsync(new CaSubmitRequest([1, 2, 3], CaRequestFormat.Pkcs7), Ct);

        Assert.Equal(expected, result.Disposition);
        Assert.Equal(status, result.StatusCode);
        Assert.Equal(0, result.RequestId);
        Assert.Null(result.DispositionMessage);
    }

    [Fact]
    public async Task Submit_ATransportFailure_IsAnException_NotAResult()
    {
        var harness = CaHarness.Create();
        await using var session = await harness.ConnectAsync();
        harness.Server.Fail("Request.Submit", CaStatusCodes.RpcServerUnavailable);

        var failure = await Assert.ThrowsAsync<CertificateAuthorityException>(
            () => session.SubmitAsync(new CaSubmitRequest([1, 2, 3], CaRequestFormat.Pkcs7), Ct));

        Assert.Equal(CaErrorKind.Unreachable, failure.Kind);
        Assert.False(failure.NotSent);
    }

    [Fact]
    public async Task Submit_AnAttributeThatWouldInjectAnother_IsRefusedBeforeItIsQueued()
    {
        var harness = CaHarness.Create();
        await using var session = await harness.ConnectAsync();
        var calls = harness.Server.Calls.Count;

        Assert.Throws<ArgumentException>(() => { _ = session.SubmitAsync(
            new CaSubmitRequest([1], CaRequestFormat.Pkcs7) { Attributes = [new CaRequestAttribute("CertificateTemplate", "A\nSAN:upn=x")] }, Ct); });
        Assert.Throws<ArgumentException>(() => { _ = session.SubmitAsync(new CaSubmitRequest([], CaRequestFormat.Pkcs7), Ct); });

        Assert.Equal(calls, harness.Server.Calls.Count);
    }

    [Fact]
    public async Task Submit_IssuedButTheCertificateDidNotComeBack_IsIssuedOutOfBand()
    {
        var harness = CaHarness.Create();
        harness.Server.SubmitDisposition = 3;
        harness.Server.CertificateUnavailable = true;
        await using var session = await harness.ConnectAsync();

        var result = await session.SubmitAsync(new CaSubmitRequest([1, 2, 3], CaRequestFormat.Pkcs10), Ct);

        Assert.Equal(CaSubmitDisposition.IssuedOutOfBand, result.Disposition);
        Assert.True(result.IsIssued);
        Assert.Null(result.CertificateDer);
    }

    [Fact]
    public async Task Retrieve_ByRequestId_AnswersTheCurrentDisposition()
    {
        var harness = CaHarness.Create();
        var pending = harness.Server.AddPending(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 14, 8, 0, 0));
        var issued = harness.Server.AddIssued(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 14, 8, 0, 0));
        await using var session = await harness.ConnectAsync();

        var first = await session.RetrieveAsync(pending.RequestId, Ct);
        var second = await session.RetrieveAsync(issued.RequestId, Ct);
        var missing = await Assert.ThrowsAsync<CertificateAuthorityException>(() => session.RetrieveAsync(99, Ct));

        Assert.Equal(CaSubmitDisposition.UnderSubmission, first.Disposition);
        Assert.Equal(pending.RequestId, first.RequestId);
        Assert.Equal(CaSubmitDisposition.Issued, second.Disposition);
        Assert.Equal(harness.Server.IssuedDer, second.CertificateDer);
        Assert.Equal(CaErrorKind.NotFound, missing.Kind);
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = session.RetrieveAsync(0, Ct); });
    }

    [Fact]
    public async Task Approve_Resubmits_ThenRetrievesTheIssuedCertificate()
    {
        var harness = CaHarness.Create();
        var pending = harness.Server.AddPending(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 14, 8, 0, 0));
        await using var session = await harness.ConnectAsync();

        var result = await session.ApproveAsync(pending.RequestId, Ct);

        Assert.Equal(CaSubmitDisposition.Issued, result.Disposition);
        Assert.Equal(pending.RequestId, result.RequestId);
        Assert.Equal(harness.Server.IssuedDer, result.CertificateDer);
        Assert.Equal(20, pending.Disposition);
        Assert.Contains("Admin.ResubmitRequest", harness.Server.Calls);
        Assert.Contains("Request.RetrievePending", harness.Server.Calls);
    }

    [Fact]
    public async Task Approve_WhenTheRetrieveFails_KeepsTheResubmissionsAnswer()
    {
        var harness = CaHarness.Create();
        var pending = harness.Server.AddPending(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 14, 8, 0, 0));
        await using var session = await harness.ConnectAsync();
        harness.Server.Fail("Request.RetrievePending", CaStatusCodes.AccessDenied);

        var result = await session.ApproveAsync(pending.RequestId, Ct);

        Assert.Equal(CaSubmitDisposition.Issued, result.Disposition);
        Assert.Equal(pending.RequestId, result.RequestId);
        Assert.Null(result.CertificateDer);
    }

    [Fact]
    public async Task Approve_ARequestThatIsNotPending_OrWithoutTheRole_FailsClassified()
    {
        var harness = CaHarness.Create();
        var issued = harness.Server.AddIssued(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 14, 8, 0, 0));
        var pending = harness.Server.AddPending(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 14, 8, 0, 0));
        await using var session = await harness.ConnectAsync();

        var notPending = await Assert.ThrowsAsync<CertificateAuthorityException>(() => session.ApproveAsync(issued.RequestId, Ct));
        harness.Server.Fail("Admin.ResubmitRequest", CaStatusCodes.AccessDenied);
        var notOfficer = await Assert.ThrowsAsync<CertificateAuthorityException>(() => session.ApproveAsync(pending.RequestId, Ct));

        Assert.Equal(CaErrorKind.CaError, notPending.Kind);
        Assert.Equal(CaStatusCodes.BadRequestStatus, notPending.StatusCode);
        Assert.Equal(CaErrorKind.NotOfficer, notOfficer.Kind);
    }

    [Fact]
    public async Task Deny_DeniesThePendingRequest_AndAnAccessDenialMeansNotAnOfficer()
    {
        var harness = CaHarness.Create();
        var first = harness.Server.AddPending(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 14, 8, 0, 0));
        var second = harness.Server.AddPending(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 14, 8, 0, 0));
        await using var session = await harness.ConnectAsync();

        await session.DenyAsync(first.RequestId, Ct);
        harness.Server.Fail("Admin.DenyRequest", CaStatusCodes.AccessDenied);
        var failure = await Assert.ThrowsAsync<CertificateAuthorityException>(() => session.DenyAsync(second.RequestId, Ct));

        Assert.Equal(31, first.Disposition);
        Assert.Equal(9, second.Disposition);
        Assert.Equal(CaErrorKind.NotOfficer, failure.Kind);
    }

    [Fact]
    public async Task Revoke_SendsTheSerialTheCasWay_TheReason_AndTheEffectiveTimeInUtc()
    {
        var harness = CaHarness.Create();
        var issued = harness.Server.AddIssued(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 14, 8, 0, 0));
        var other = harness.Server.AddIssued(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 14, 8, 0, 0));
        await using var session = await harness.ConnectAsync();
        var effective = new DateTimeOffset(2026, 12, 20, 13, 30, 0, TimeSpan.FromHours(1));

        // The window shows serials upper-case (as CertificateSummary does), sometimes with spaces.
        await session.RevokeAsync(issued.Serial!.ToUpperInvariant(), CaRevocationReason.Superseded, effective, Ct);
        await session.RevokeAsync(string.Join(' ', other.Serial!.ToUpperInvariant().Chunk(2).Select(pair => new string(pair))), CaRevocationReason.CertificateHold, null, Ct);

        Assert.Equal(2, harness.Server.Revocations.Count);
        Assert.Equal((issued.Serial!, 4, new DateTime(2026, 12, 20, 12, 30, 0)), harness.Server.Revocations[0]);
        Assert.Equal((other.Serial!, 6, new DateTime(1899, 12, 30)), harness.Server.Revocations[1]);
        Assert.Equal(21, issued.Disposition);
        Assert.Equal(4, issued.RevokedReason);
    }

    [Fact]
    public async Task Unrevoke_TakesAHoldBack_WithTheUnrevokeReason()
    {
        var harness = CaHarness.Create();
        var issued = harness.Server.AddIssued(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 14, 8, 0, 0));
        await using var session = await harness.ConnectAsync();

        await session.RevokeAsync(issued.Serial!, CaRevocationReason.CertificateHold, null, Ct);
        await session.UnrevokeAsync(issued.Serial!, Ct);
        var notOnHold = await Assert.ThrowsAsync<CertificateAuthorityException>(() => session.UnrevokeAsync(issued.Serial!, Ct));

        Assert.Equal(-1, harness.Server.Revocations[1].Reason);
        Assert.Equal(20, issued.Disposition);
        Assert.Equal(CaErrorKind.CaError, notOnHold.Kind);
    }

    [Fact]
    public async Task Revoke_ArgumentsTheCaCannotTake_AreRefusedBeforeTheyAreQueued()
    {
        var harness = CaHarness.Create();
        await using var session = await harness.ConnectAsync();
        var calls = harness.Server.Calls.Count;

        Assert.Throws<ArgumentException>(() => { _ = session.RevokeAsync("not hex", CaRevocationReason.Superseded, null, Ct); });
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = session.RevokeAsync("61aa", (CaRevocationReason)7, null, Ct); });
        Assert.Throws<ArgumentException>(() => { _ = session.UnrevokeAsync(" ", Ct); });
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = session.PublishCrlAsync(CaCrlPublish.None, Ct); });
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = session.PublishCrlAsync((CaCrlPublish)0x10, Ct); });

        Assert.Equal(calls, harness.Server.Calls.Count);
    }

    [Fact]
    public async Task Revoke_AnUnknownSerial_IsNotFound()
    {
        var harness = CaHarness.Create();
        await using var session = await harness.ConnectAsync();

        var failure = await Assert.ThrowsAsync<CertificateAuthorityException>(
            () => session.RevokeAsync("61DEADBEEF", CaRevocationReason.KeyCompromise, null, Ct));

        Assert.Equal(CaErrorKind.NotFound, failure.Kind);
    }

    [Fact]
    public async Task PublishCrl_SendsTheFlags_WithTheCasOwnPeriod_AndAnAccessDenialIsNotAnOfficerCase()
    {
        var harness = CaHarness.Create();
        await using var session = await harness.ConnectAsync();

        await session.PublishCrlAsync(CaCrlPublish.Base | CaCrlPublish.Delta, Ct);
        await session.PublishCrlAsync(CaCrlPublish.Delta, Ct);
        harness.Server.Fail("Admin.PublishCRLs", CaStatusCodes.AccessDenied);
        var failure = await Assert.ThrowsAsync<CertificateAuthorityException>(() => session.PublishCrlAsync(CaCrlPublish.Base, Ct));

        Assert.Equal([(new DateTime(1899, 12, 30), 3), (new DateTime(1899, 12, 30), 2)], harness.Server.Publications);
        Assert.Equal(CaErrorKind.AccessDenied, failure.Kind);
    }

    [Fact]
    public async Task Restrictions_NoEntry_IsNone_ADenial_IsNotReadable_AndEntriesAreParsed()
    {
        var harness = CaHarness.Create();
        await using var session = await harness.ConnectAsync();

        var none = await session.GetEnrollmentAgentRestrictionsAsync(Ct);
        harness.Server.Fail("Admin.GetConfigEntry", CaStatusCodes.AccessDenied);
        var notReadable = await session.GetEnrollmentAgentRestrictionsAsync(Ct);
        harness.Server.AgentRights = AgentRightsBytes.Descriptor(
            AgentRightsBytes.CallbackAce(true, "S-1-5-21-1-2-3-1201", ["S-1-5-21-1-2-3-1301"], "PodpisDokumentow"));
        var entries = await session.GetEnrollmentAgentRestrictionsAsync(Ct);
        harness.Server.AgentRights = new byte[] { 9, 9, 9 };
        var garbage = await session.GetEnrollmentAgentRestrictionsAsync(Ct);
        harness.Server.Fail("Admin.GetConfigEntry", unchecked((int)0x80070057));
        var unknownAnswer = await session.GetEnrollmentAgentRestrictionsAsync(Ct);
        harness.Server.Fail("Admin.GetConfigEntry", CaStatusCodes.RpcServerUnavailable);
        var failure = await Assert.ThrowsAsync<CertificateAuthorityException>(() => session.GetEnrollmentAgentRestrictionsAsync(Ct));

        Assert.Equal(CaAgentRestrictionState.None, none.State);
        Assert.Equal(CaAgentRestrictionState.NotReadable, notReadable.State);
        var entry = Assert.Single(entries.Entries);
        Assert.Equal(CaAgentRestrictionState.Entries, entries.State);
        Assert.Equal("S-1-5-21-1-2-3-1201", entry.AgentSid);
        Assert.Equal("PodpisDokumentow", entry.Template);
        Assert.Equal(["S-1-5-21-1-2-3-1301"], entry.TargetSids);
        Assert.Equal(CaAgentRestrictionState.NotReadable, garbage.State);
        Assert.Equal(CaAgentRestrictionState.NotReadable, unknownAnswer.State);
        Assert.Equal(CaErrorKind.Unreachable, failure.Kind);
    }

    [Theory]
    [InlineData(unchecked((int)0x80040154))]
    [InlineData(unchecked((int)0x800401F3))]
    [InlineData(unchecked((int)0x8007007E))]
    public async Task Restrictions_WithoutTheAdminObject_AreNotReadable_WhileRolesFail_AndRequestsKeepWorking(int missing)
    {
        // Without RSAT there is no certadm: the restrictions read is "nie sprawdzono" (3.3), not a failure of the run.
        var harness = CaHarness.Create();
        harness.Server.SubmitDisposition = 3;
        await using var session = await harness.ConnectAsync();
        harness.Server.Fail("Create.Admin", missing, times: 2);

        var restrictions = await session.GetEnrollmentAgentRestrictionsAsync(Ct);
        var roles = await Assert.ThrowsAsync<CertificateAuthorityException>(() => session.GetMyRolesAsync(Ct));
        var submitted = await session.SubmitAsync(new CaSubmitRequest([0x30, 0x03, 0x02, 0x01, 0x01], CaRequestFormat.Pkcs10), Ct);

        Assert.Equal(CaAgentRestrictionState.NotReadable, restrictions.State);
        Assert.Equal(CaErrorKind.NotSupported, roles.Kind);
        Assert.Equal(CaSubmitDisposition.Issued, submitted.Disposition);
        Assert.Equal(0, harness.Server.CountOf("Admin.GetConfigEntry"));
    }

    [Fact]
    public async Task Restrictions_AnUnreachableOrTimedOutCa_WhileCreatingTheAdminObject_StillFails()
    {
        var harness = CaHarness.Create();
        await using var session = await harness.ConnectAsync();
        harness.Server.Fail("Create.Admin", CaStatusCodes.RpcServerUnavailable);
        harness.Server.Fail("Create.Admin", unchecked((int)0x8001011F));

        var unreachable = await Assert.ThrowsAsync<CertificateAuthorityException>(() => session.GetEnrollmentAgentRestrictionsAsync(Ct));
        var timedOut = await Assert.ThrowsAsync<CertificateAuthorityException>(() => session.GetEnrollmentAgentRestrictionsAsync(Ct));

        Assert.Equal(CaErrorKind.Unreachable, unreachable.Kind);
        Assert.Equal(CaErrorKind.Timeout, timedOut.Kind);
    }

    [Fact]
    public async Task Dispose_ReleasesEveryObjectOnTheWorker_AndLaterCallsAreObjectDisposed()
    {
        var harness = CaHarness.Create();
        harness.Server.AddIssued(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 14, 8, 0, 0));
        var session = await harness.ConnectAsync();
        await session.GetMyRolesAsync(Ct);
        await foreach (var _ in session.ReadViewAsync(new CaViewQuery(CaView.Issued), Ct))
        {
        }

        await session.DisposeAsync();
        await session.Worker.Completion.WaitAsync(TimeSpan.FromSeconds(10), Ct);

        Assert.Equal(harness.Server.HandedOut.Count, harness.Server.Released.Count);
        Assert.All(harness.Server.ReleaseThreads, thread => Assert.Equal(session.Worker.ThreadId, thread));
        Assert.True(Assert.Single(harness.Transport.Opened).Disposed);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => session.GetMyRolesAsync(Ct));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
        {
            await foreach (var _ in session.ReadViewAsync(new CaViewQuery(null), Ct))
            {
            }
        });
        await session.DisposeAsync();
    }

    [Fact]
    public async Task TheTexts_AreValueFree()
    {
        await using var session = new CertificateAuthoritySession(
            CaHarness.Target, new FakeCaTransport(new FakeCertServer()), new CaClientOptions { UseMessageFilter = false });

        Assert.Equal("CertificateAuthoritySession", session.ToString());
        Assert.Equal("CertificateAuthorityClient", new CertificateAuthorityClient().ToString());
        var restriction = new CaRestriction(CaColumns.RequesterName, 1, @"CONTOSO\lucja.zolc").ToString();
        Assert.DoesNotContain("lucja", restriction, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("CONTOSO", restriction, StringComparison.Ordinal);
    }
}
