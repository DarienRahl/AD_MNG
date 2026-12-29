using AdMng.Core.Pki.Ca;

namespace AdMng.CertificateAuthority.Tests;

/// <summary>
/// The queue rules of <see cref="ICertificateAuthoritySession"/> (docs/dev/p-certificate-services.md 3.12, 3.13 item B) through a
/// session whose fake CA hangs in a call: the time-out counts from queuing; a call that timed out or was cancelled before it
/// started never runs – also not while the session closes – and its time-out says <c>NotSent</c>; a call in flight is reported
/// at once and its late result dropped; closing returns within the bound and abandons the stuck worker, which then releases
/// what it holds and runs nothing else. The clock is a fake one: nothing times out until a test advances it.
/// </summary>
public sealed class CaQueueTests
{
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(10);

    private static CancellationToken Ct => CaHarness.Ct;

    [Fact]
    public async Task AHungCall_TimesOutInFlight_TheNextTimesOutNotSent_NeverReachesTheCa_AndClosingReturnsInTime()
    {
        var harness = CaHarness.Create();
        var pending = harness.Server.AddPending(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 14, 8, 0, 0));
        var session = await harness.ConnectAsync();
        var hang = harness.Server.Hang("Admin.GetMyRoles");

        var first = session.GetMyRolesAsync(CancellationToken.None);
        await hang.Entered.Task.WaitAsync(Bound, Ct);
        var second = session.DenyAsync(pending.RequestId, CancellationToken.None);
        Assert.False(first.IsCompleted);
        Assert.False(second.IsCompleted);

        harness.Time.Advance(CertificateAuthorityClient.CallTimeout - TimeSpan.FromSeconds(1));
        Assert.False(first.IsCompleted);
        Assert.False(second.IsCompleted);
        harness.Time.Advance(TimeSpan.FromSeconds(1));

        var inFlight = await Assert.ThrowsAsync<CertificateAuthorityException>(() => first.WaitAsync(Bound, Ct));
        var queued = await Assert.ThrowsAsync<CertificateAuthorityException>(() => second.WaitAsync(Bound, Ct));
        Assert.Equal(CaErrorKind.Timeout, inFlight.Kind);
        Assert.False(inFlight.NotSent);
        Assert.Equal(CaErrorKind.Timeout, queued.Kind);
        Assert.True(queued.NotSent);

        // Closing returns within its bound while the worker is still stuck in the call.
        var closing = session.DisposeAsync().AsTask();
        Assert.False(closing.IsCompleted);
        harness.Time.Advance(CertificateAuthorityClient.DisposeBound);
        await closing.WaitAsync(Bound, Ct);
        Assert.False(session.Worker.Completion.IsCompleted);

        // The call ends on its own; the worker releases what it holds and runs nothing else.
        hang.Release();
        await session.Worker.Completion.WaitAsync(Bound, Ct);
        Assert.DoesNotContain("Admin.DenyRequest", harness.Server.Calls);
        Assert.Equal(9, pending.Disposition);
        Assert.Equal(harness.Server.HandedOut.Count, harness.Server.Released.Count);
        Assert.All(harness.Server.ReleaseThreads, thread => Assert.Equal(session.Worker.ThreadId, thread));
    }

    [Fact]
    public async Task TheTimeOut_CountsFromQueuing_NotFromTheStart()
    {
        var harness = CaHarness.Create();
        var early = harness.Server.AddPending(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 14, 8, 0, 0));
        var late = harness.Server.AddPending(@"CONTOSO\anna.nowak", new DateTime(2026, 12, 14, 8, 0, 0));
        await using var session = await harness.ConnectAsync();
        var hang = harness.Server.Hang("Admin.GetMyRoles");

        var hung = session.GetMyRolesAsync(CancellationToken.None);
        await hang.Entered.Task.WaitAsync(Bound, Ct);
        var queuedEarly = session.DenyAsync(early.RequestId, CancellationToken.None);
        harness.Time.Advance(CertificateAuthorityClient.CallTimeout * 0.6);
        var queuedLate = session.DenyAsync(late.RequestId, CancellationToken.None);
        harness.Time.Advance(CertificateAuthorityClient.CallTimeout * 0.4);

        Assert.Equal(CaErrorKind.Timeout, (await Assert.ThrowsAsync<CertificateAuthorityException>(() => hung.WaitAsync(Bound, Ct))).Kind);
        Assert.True((await Assert.ThrowsAsync<CertificateAuthorityException>(() => queuedEarly.WaitAsync(Bound, Ct))).NotSent);
        Assert.False(queuedLate.IsCompleted);

        hang.Release();
        await queuedLate.WaitAsync(Bound, Ct);
        Assert.Equal(9, early.Disposition);
        Assert.Equal(31, late.Disposition);
        Assert.Equal(1, harness.Server.CountOf("Admin.DenyRequest"));
    }

    [Fact]
    public async Task Cancellation_OfAQueuedCall_NeverRunsIt_AndOfACallInFlight_EndsItAtOnce_DroppingItsLateResult()
    {
        var harness = CaHarness.Create();
        var approved = harness.Server.AddPending(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 14, 8, 0, 0));
        var denied = harness.Server.AddPending(@"CONTOSO\anna.nowak", new DateTime(2026, 12, 14, 8, 0, 0));
        await using var session = await harness.ConnectAsync();
        var hang = harness.Server.Hang("Admin.ResubmitRequest");
        using var inFlightCancellation = new CancellationTokenSource();
        using var queuedCancellation = new CancellationTokenSource();

        var inFlight = session.ApproveAsync(approved.RequestId, inFlightCancellation.Token);
        await hang.Entered.Task.WaitAsync(Bound, Ct);
        var queued = session.DenyAsync(denied.RequestId, queuedCancellation.Token);

        await queuedCancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued.WaitAsync(Bound, Ct));
        await inFlightCancellation.CancelAsync();
        // Reported while the CA still works on it (the fake still hangs).
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => inFlight.WaitAsync(Bound, Ct));

        hang.Release();
        var roles = await session.GetMyRolesAsync(Ct);

        Assert.Equal(CaRoles.Administrator | CaRoles.Officer | CaRoles.Read | CaRoles.Enroll, roles);
        // The cancelled approval reached the CA and was processed there (a cancelled call may have been); the queued denial never ran.
        Assert.Equal(20, approved.Disposition);
        Assert.Equal(9, denied.Disposition);
        Assert.DoesNotContain("Admin.DenyRequest", harness.Server.Calls);
    }

    [Fact]
    public async Task Closing_RemovesTheQueuedCalls_TheyNeverRun_EvenWhenTheWorkerIsFreeAgain()
    {
        var harness = CaHarness.Create();
        var pending = harness.Server.AddPending(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 14, 8, 0, 0));
        var session = await harness.ConnectAsync();
        var hang = harness.Server.Hang("Admin.GetMyRoles");

        var inFlight = session.GetMyRolesAsync(CancellationToken.None);
        await hang.Entered.Task.WaitAsync(Bound, Ct);
        var queued = session.DenyAsync(pending.RequestId, CancellationToken.None);
        var closing = session.DisposeAsync().AsTask();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => queued.WaitAsync(Bound, Ct));
        harness.Time.Advance(CertificateAuthorityClient.DisposeBound);
        await closing.WaitAsync(Bound, Ct);
        hang.Release();
        await session.Worker.Completion.WaitAsync(Bound, Ct);

        // The call in flight completed; nothing queued ran.
        Assert.Equal(CaRoles.Administrator | CaRoles.Officer | CaRoles.Read | CaRoles.Enroll, await inFlight.WaitAsync(Bound, Ct));
        Assert.DoesNotContain("Admin.DenyRequest", harness.Server.Calls);
        Assert.Equal(9, pending.Disposition);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => session.DenyAsync(pending.RequestId, Ct));
    }

    [Fact]
    public async Task ASubmitThatTimesOutInFlight_MayHaveIssued_AndItsLateAnswerIsDropped()
    {
        var harness = CaHarness.Create();
        harness.Server.SubmitDisposition = 3;
        await using var session = await harness.ConnectAsync();
        var hang = harness.Server.Hang("Request.Submit");

        var submit = session.SubmitAsync(new CaSubmitRequest([1, 2, 3], CaRequestFormat.Pkcs7), CancellationToken.None);
        await hang.Entered.Task.WaitAsync(Bound, Ct);
        harness.Time.Advance(CertificateAuthorityClient.CallTimeout);
        var failure = await Assert.ThrowsAsync<CertificateAuthorityException>(() => submit.WaitAsync(Bound, Ct));
        hang.Release();
        await session.GetMyRolesAsync(Ct);

        Assert.Equal(CaErrorKind.Timeout, failure.Kind);
        Assert.False(failure.NotSent);
        // The CA issued it after all: the issuer's "urząd mógł wystawić certyfikat" case.
        Assert.Equal(20, Assert.Single(harness.Server.Records).Disposition);
    }

    [Fact]
    public async Task Connect_IsBoundedByTheCallTimeOut_AndAWorkerThatHangsInItIsAbandoned()
    {
        var harness = CaHarness.Create();
        var hang = harness.Server.Hang("Request.GetCAProperty");

        var connect = harness.ConnectAsync();
        await hang.Entered.Task.WaitAsync(Bound, Ct);
        harness.Time.Advance(CertificateAuthorityClient.CallTimeout);
        // The failed connect closes its session: that waits for the dispose bound, then gives up on the stuck worker.
        await AdvanceUntilAsync(harness, connect, CertificateAuthorityClient.DisposeBound);

        var failure = await Assert.ThrowsAsync<CertificateAuthorityException>(() => connect.WaitAsync(Bound, Ct));
        Assert.Equal(CaErrorKind.Timeout, failure.Kind);
        hang.Release();
        await CaHarness.WaitUntilAsync(() => harness.Server.Released.Count == harness.Server.HandedOut.Count);
    }

    /// <summary>
    /// Advances the fake clock by <paramref name="step"/> until <paramref name="task"/> ends – for a timer armed by a continuation
    /// the test cannot wait for (bounded).
    /// </summary>
    private static async Task AdvanceUntilAsync(CaHarness harness, Task task, TimeSpan step)
    {
        for (var attempt = 0; attempt < 500 && !task.IsCompleted; attempt++)
        {
            await Task.Delay(10, Ct);
            harness.Time.Advance(step);
        }
    }
}
