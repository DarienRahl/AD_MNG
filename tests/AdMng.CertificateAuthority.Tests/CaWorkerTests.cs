using System.Collections.Concurrent;
using AdMng.Core.Pki.Ca;
using Microsoft.Extensions.Time.Testing;

namespace AdMng.CertificateAuthority.Tests;

/// <summary>The CA worker thread itself (docs/dev/p-certificate-services.md 3.7 rule 6): one thread, order, STA on Windows, the end.</summary>
public sealed class CaWorkerTests
{
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(10);

    private static CancellationToken Ct => CaHarness.Ct;

    [Fact]
    public async Task Calls_RunOnTheOneWorkerThread_InOrder_OneAtATime()
    {
        await using var worker = NewWorker(out _);
        var order = new ConcurrentQueue<int>();
        var threads = new ConcurrentBag<int>();
        var running = 0;
        var overlapped = false;

        var tasks = Enumerable.Range(0, 40).Select(index => worker.RunAsync(
            () =>
            {
                if (Interlocked.Increment(ref running) > 1)
                {
                    overlapped = true;
                }

                threads.Add(Environment.CurrentManagedThreadId);
                Thread.SpinWait(2000);
                order.Enqueue(index);
                Interlocked.Decrement(ref running);
                return index;
            },
            Ct)).ToList();

        Assert.Equal(Enumerable.Range(0, 40), await Task.WhenAll(tasks));
        Assert.Equal(Enumerable.Range(0, 40), order);
        Assert.False(overlapped);
        Assert.Equal(worker.ThreadId, Assert.Single(threads.Distinct()));
    }

    [Fact]
    public async Task TheThread_IsStaOnWindows_AndNoStaElsewhere()
    {
        await using var worker = NewWorker(out _);

        var apartment = await worker.RunAsync(() => Thread.CurrentThread.GetApartmentState(), Ct);

        Assert.Equal(OperatingSystem.IsWindows(), apartment == ApartmentState.STA);
    }

    [Fact]
    public async Task Exceptions_ReachTheCaller_AndTheWorkerGoesOn()
    {
        await using var worker = NewWorker(out _);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => worker.RunAsync<int>(() => throw new InvalidOperationException("x"), Ct));

        Assert.Equal("x", failure.Message);
        Assert.Equal(7, await worker.RunAsync(() => 7, Ct));
    }

    [Fact]
    public async Task ACallFromTheWorker_ThatWouldWaitForItself_IsRefused()
    {
        await using var worker = NewWorker(out _);

        var nested = await worker.RunAsync(
            () =>
            {
                try
                {
                    _ = worker.RunAsync(() => 1, CancellationToken.None);
                    return false;
                }
                catch (InvalidOperationException)
                {
                    return true;
                }
            },
            Ct);

        Assert.True(nested);
    }

    [Fact]
    public async Task AnAlreadyCancelledToken_NeverQueues()
    {
        await using var worker = NewWorker(out _);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var ran = false;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => worker.RunAsync(() => ran = true, cancellation.Token));

        await worker.RunAsync(() => 0, Ct);
        Assert.False(ran);
    }

    [Fact]
    public async Task Dispose_RunsTheExitOnTheThread_EndsIt_AndRefusesLaterCalls()
    {
        var exitThread = 0;
        var worker = new CaWorker("test", TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(5), new FakeTimeProvider(), useMessageFilter: false,
            onExit: () => exitThread = Environment.CurrentManagedThreadId);
        await worker.RunAsync(() => 0, Ct);

        await worker.DisposeAsync();
        await worker.Completion.WaitAsync(Bound, Ct);
        await worker.DisposeAsync();

        Assert.Equal(worker.ThreadId, exitThread);
        Assert.True(worker.IsDisposed);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => worker.RunAsync(() => 0, Ct));
    }

    [Fact]
    public async Task AnExitThatThrows_StillEndsTheThread()
    {
        var worker = new CaWorker("test", TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(5), new FakeTimeProvider(), useMessageFilter: false,
            onExit: () => throw new InvalidOperationException("release failed"));

        await worker.DisposeAsync();

        await worker.Completion.WaitAsync(Bound, Ct);
    }

    [Fact]
    public async Task WithTheRealClock_AQueuedCallBehindAHungOne_TimesOutNotSent()
    {
        using var gate = new ManualResetEventSlim();
        var worker = new CaWorker("test", TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(200), TimeProvider.System, useMessageFilter: false);
        var ran = false;
        try
        {
            var hung = worker.RunAsync(() => gate.Wait(TimeSpan.FromSeconds(30)), CancellationToken.None);
            var queued = worker.RunAsync(() => ran = true, CancellationToken.None);

            var inFlight = await Assert.ThrowsAsync<CertificateAuthorityException>(() => hung.WaitAsync(Bound, Ct));
            var notSent = await Assert.ThrowsAsync<CertificateAuthorityException>(() => queued.WaitAsync(Bound, Ct));

            Assert.False(inFlight.NotSent);
            Assert.True(notSent.NotSent);
            var started = DateTime.UtcNow;
            await worker.DisposeAsync();
            Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(5));
        }
        finally
        {
            gate.Set();
        }

        await worker.Completion.WaitAsync(Bound, Ct);
        Assert.False(ran);
    }

    [Fact]
    public async Task WithTheMessageFilter_CallsRun_AndTheWorkerEndsCleanly()
    {
        // On Windows the worker registers the COM message filter on its STA thread and restores the previous one at the end.
        var worker = new CaWorker("test", TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(5), new FakeTimeProvider(), useMessageFilter: true);

        Assert.Equal(42, await worker.RunAsync(() => 42, Ct));
        await worker.DisposeAsync();
        await worker.Completion.WaitAsync(Bound, Ct);
    }

    [Fact]
    public void TheRetryPolicy_RetriesABusyServer_ForThirtySeconds()
    {
        Assert.Equal(150, CaComRetryPolicy.RetryDelay(CaComRetryPolicy.ServerCallRetryLater, 0));
        Assert.Equal(150, CaComRetryPolicy.RetryDelay(CaComRetryPolicy.ServerCallRetryLater, 29_999));
        Assert.Equal(-1, CaComRetryPolicy.RetryDelay(CaComRetryPolicy.ServerCallRetryLater, 30_000));
        Assert.Equal(-1, CaComRetryPolicy.RetryDelay(1, 0));
        Assert.Equal(-1, CaComRetryPolicy.RetryDelay(CaComRetryPolicy.ServerCallRetryLater, -5));
    }

    [Fact]
    public void TheDocumentedBounds_AreFixed_AndTheCloseBoundIsBelowTheCallTimeOut()
    {
        Assert.Equal(TimeSpan.FromMinutes(2), CertificateAuthorityClient.CallTimeout);
        Assert.Equal(TimeSpan.FromSeconds(5), CertificateAuthorityClient.DisposeBound);
        Assert.True(CertificateAuthorityClient.DisposeBound < CertificateAuthorityClient.CallTimeout);
    }

    private static CaWorker NewWorker(out FakeTimeProvider time)
    {
        time = new FakeTimeProvider();
        return new CaWorker("test", TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(5), time, useMessageFilter: false);
    }
}
