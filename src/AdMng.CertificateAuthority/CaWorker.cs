using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using AdMng.Core.Pki.Ca;

namespace AdMng.CertificateAuthority;

/// <summary>
/// The thread that owns the COM objects of one CA session (docs/dev/p-certificate-services.md 3.5, 3.7 rule 6): an STA thread on
/// Windows (MTA elsewhere, for the tests) with the COM message filter of <c>AdMng.Outlook</c> (<see cref="CaComRetryFilter"/>),
/// and the queue rules of <see cref="ICertificateAuthoritySession"/> – which differ from the Outlook worker's:
/// <list type="bullet">
/// <item>Calls run one at a time in the order they were queued.</item>
/// <item>The call time-out counts from the moment a call is queued. A call that times out <b>before it started</b> is removed and
/// never runs (<see cref="CaErrorKind.Timeout"/> with <see cref="CertificateAuthorityException.NotSent"/>); a call that times out
/// while it runs is reported at once without that flag – it may complete on the CA – and its late result is dropped.</item>
/// <item>A cancelled call ends at once with an <see cref="OperationCanceledException"/>: one that had not started never runs, one
/// in flight goes on (a DCOM call cannot be interrupted) and its late result is dropped.</item>
/// <item><see cref="DisposeAsync"/> removes the queued calls (they never run – unlike the Outlook worker, which lets them run – and
/// fail with an <see cref="ObjectDisposedException"/>), lets the thread release what it holds (<c>onExit</c>, on the thread that
/// created the objects) and waits for that at most the dispose bound; a thread stuck in a DCOM call is abandoned – the call ends
/// on its own, the thread then releases what it holds and runs nothing else (a background thread, it never keeps the process
/// alive).</item>
/// </list>
/// The timers and the dispose bound run on the given <see cref="TimeProvider"/> (tests advance a fake one).
/// </summary>
internal sealed class CaWorker : IAsyncDisposable
{
    private readonly Lock _gate = new();
    private readonly Queue<WorkItem> _queue = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly Thread _thread;
    private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TimeSpan _callTimeout;
    private readonly TimeSpan _disposeBound;
    private readonly TimeProvider _time;
    private readonly bool _useMessageFilter;
    private readonly Action? _onExit;
    private bool _closing;

    /// <param name="name">The thread name (diagnostics; never a CA name).</param>
    /// <param name="callTimeout">The time-out of every call, counted from queuing.</param>
    /// <param name="disposeBound">How long <see cref="DisposeAsync"/> waits for the thread to release what it holds.</param>
    /// <param name="time">The clock of the time-outs (null: the system clock).</param>
    /// <param name="useMessageFilter">Register the COM message filter (default: on Windows).</param>
    /// <param name="onExit">Runs on the thread when it ends (releases the session's COM objects); never throws out.</param>
    public CaWorker(string name, TimeSpan callTimeout, TimeSpan disposeBound, TimeProvider? time = null, bool? useMessageFilter = null, Action? onExit = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(callTimeout, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(disposeBound, TimeSpan.Zero);
        _callTimeout = callTimeout;
        _disposeBound = disposeBound;
        _time = time ?? TimeProvider.System;
        _useMessageFilter = useMessageFilter ?? OperatingSystem.IsWindows();
        _onExit = onExit;
        _thread = new Thread(Loop) { IsBackground = true, Name = name };
        if (OperatingSystem.IsWindows())
        {
            _thread.SetApartmentState(ApartmentState.STA);
        }

        _thread.Start();
    }

    /// <summary>The managed id of the worker thread.</summary>
    public int ThreadId => _thread.ManagedThreadId;

    /// <summary>The caller runs on the worker thread.</summary>
    public bool IsCurrentThread => Environment.CurrentManagedThreadId == _thread.ManagedThreadId;

    /// <summary>Whether <see cref="DisposeAsync"/> was called.</summary>
    public bool IsDisposed
    {
        get
        {
            lock (_gate)
            {
                return _closing;
            }
        }
    }

    /// <summary>Completes when the worker thread has ended (after <c>onExit</c>).</summary>
    public Task Completion => _ended.Task;

    /// <summary>Queues <paramref name="work"/> after the calls queued before it.</summary>
    /// <returns>
    /// The result; an <see cref="OperationCanceledException"/> when <paramref name="cancellationToken"/> is cancelled (at once,
    /// also while the call runs), a <see cref="CertificateAuthorityException"/> with <see cref="CaErrorKind.Timeout"/> after the
    /// call time-out (with <see cref="CertificateAuthorityException.NotSent"/> when it never started), an
    /// <see cref="ObjectDisposedException"/> when the worker was disposed before the call started, or what the work threw.
    /// </returns>
    /// <exception cref="InvalidOperationException">Called from a call on the worker (it would wait for itself).</exception>
    public Task<T> RunAsync<T>(Func<T> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        if (IsCurrentThread)
        {
            throw new InvalidOperationException("A CA call cannot wait for another call of the same session.");
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<T>(cancellationToken);
        }

        // Armed before it is queued: the time-out counts from here, and the worker never sees an item without its timer.
        var item = new WorkItem<T>(work);
        item.Arm(cancellationToken, _callTimeout, _time);
        lock (_gate)
        {
            if (!_closing)
            {
                _queue.Enqueue(item);
                _signal.Release();
                return item.Task;
            }
        }

        item.Remove();
        return item.Task;
    }

    /// <summary>
    /// Removes the queued calls (they never run), ends the thread after the call it runs, if any, and waits at most the dispose
    /// bound for it to release what it holds; a thread stuck in a call is abandoned. Never throws.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        WorkItem[] removed;
        lock (_gate)
        {
            if (_closing)
            {
                removed = [];
            }
            else
            {
                _closing = true;
                removed = [.. _queue];
                _queue.Clear();
            }
        }

        foreach (var item in removed)
        {
            item.Remove();
        }

        _signal.Release();
        if (IsCurrentThread)
        {
            return;
        }

        try
        {
            await _ended.Task.WaitAsync(_disposeBound, _time).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // A DCOM call hangs: the background thread releases its objects when the call returns and ends.
        }
    }

    public override string ToString() => nameof(CaWorker);

    private void Loop()
    {
        IDisposable? filter = null;
        try
        {
            if (_useMessageFilter && OperatingSystem.IsWindows())
            {
                try
                {
                    filter = CaMessageFilterRegistration.TryRegister();
                }
                catch (Exception)
                {
                    // Never a reason for the queue not to run: without the filter a busy server fails sooner.
                    filter = null;
                }
            }

            while (true)
            {
                _signal.Wait();
                WorkItem? item = null;
                lock (_gate)
                {
                    if (_closing)
                    {
                        break;
                    }

                    if (_queue.Count > 0)
                    {
                        item = _queue.Dequeue();
                    }
                }

                item?.Execute();
            }
        }
        finally
        {
            try
            {
                _onExit?.Invoke();
            }
            catch (Exception)
            {
                // Releasing never fails the thread's end.
            }

            filter?.Dispose();
            _ended.TrySetResult();
        }
    }

    private abstract class WorkItem
    {
        public abstract void Execute();

        public abstract void Remove();
    }

    private sealed class WorkItem<T>(Func<T> work) : WorkItem
    {
        private const int Queued = 0;
        private const int Running = 1;
        private const int Done = 2;

        private readonly TaskCompletionSource<T> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Lock _sync = new();
        private CancellationTokenRegistration _registration;
        private ITimer? _timer;
        private CancellationToken _cancellationToken;
        private int _state;

        public Task<T> Task => _completion.Task;

        /// <summary>Starts the time-out and the cancellation; called once, before the item is queued.</summary>
        public void Arm(CancellationToken cancellationToken, TimeSpan timeout, TimeProvider time)
        {
            _cancellationToken = cancellationToken;
            var registration = cancellationToken.CanBeCanceled
                ? cancellationToken.Register(static state => ((WorkItem<T>)state!).OnCancel(), this)
                : default;
            var timer = time.CreateTimer(static state => ((WorkItem<T>)state!).OnTimeout(), this, timeout, Timeout.InfiniteTimeSpan);
            lock (_sync)
            {
                _registration = registration;
                _timer = timer;
            }

            if (Volatile.Read(ref _state) == Done)
            {
                // A callback finished the item while it was being armed.
                Release();
            }
        }

        public override void Execute()
        {
            if (Interlocked.CompareExchange(ref _state, Running, Queued) != Queued)
            {
                return;
            }

            try
            {
                _completion.TrySetResult(work());
            }
            catch (Exception ex)
            {
                _completion.TrySetException(ex);
            }
            finally
            {
                Volatile.Write(ref _state, Done);
                Release();
            }
        }

        public override void Remove()
        {
            if (Interlocked.CompareExchange(ref _state, Done, Queued) == Queued)
            {
                _completion.TrySetException(new ObjectDisposedException(nameof(CaWorker)));
                Release();
            }
        }

        private void OnTimeout()
        {
            if (Interlocked.CompareExchange(ref _state, Done, Queued) == Queued)
            {
                // Never started: removed from the queue's work, and it never left the client.
                _completion.TrySetException(new CertificateAuthorityException(CaErrorKind.Timeout) { NotSent = true });
                Release();
            }
            else if (Volatile.Read(ref _state) == Running)
            {
                // In flight: reported now, the late result is dropped (the DCOM call may still complete on the CA).
                _completion.TrySetException(new CertificateAuthorityException(CaErrorKind.Timeout));
            }
        }

        private void OnCancel()
        {
            if (Interlocked.CompareExchange(ref _state, Done, Queued) == Queued)
            {
                _completion.TrySetCanceled(_cancellationToken);
                Release();
            }
            else if (Volatile.Read(ref _state) == Running)
            {
                _completion.TrySetCanceled(_cancellationToken);
            }
        }

        private void Release()
        {
            ITimer? timer;
            CancellationTokenRegistration registration;
            lock (_sync)
            {
                timer = _timer;
                registration = _registration;
                _timer = null;
                _registration = default;
            }

            timer?.Dispose();
            registration.Dispose();
        }
    }
}

/// <summary>
/// The retry rule of the CA worker's COM message filter (the pattern of <c>AdMng.Outlook</c>): a call the server rejects with
/// SERVERCALL_RETRYLATER is retried after 150 ms until 30 s have passed since it was made; then, and for any other rejection, it
/// is cancelled (it fails with <c>RPC_E_CALL_REJECTED</c>, classified as <see cref="CaErrorKind.Unreachable"/>). Pure.
/// </summary>
internal static class CaComRetryPolicy
{
    /// <summary>SERVERCALL_RETRYLATER.</summary>
    public const int ServerCallRetryLater = 2;

    public const int RetryDelayMilliseconds = 150;

    public const int GiveUpAfterMilliseconds = 30_000;

    /// <summary>The value of <c>IMessageFilter::RetryRejectedCall</c>: milliseconds to wait before retrying, or -1 (cancel).</summary>
    public static int RetryDelay(int rejectType, int elapsedMilliseconds) =>
        rejectType == ServerCallRetryLater && elapsedMilliseconds >= 0 && elapsedMilliseconds < GiveUpAfterMilliseconds
            ? RetryDelayMilliseconds
            : -1;
}

/// <summary>IMessageFilter of OLE (ole32), registered per STA thread with <c>CoRegisterMessageFilter</c>.</summary>
[ComImport]
[Guid("00000016-0000-0000-C000-000000000046")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ICaOleMessageFilter
{
    [PreserveSig]
    int HandleInComingCall(int callType, nint threadIdCaller, int tickCount, nint interfaceInfo);

    [PreserveSig]
    int RetryRejectedCall(nint threadIdCallee, int tickCount, int rejectType);

    [PreserveSig]
    int MessagePending(nint threadIdCallee, int tickCount, int pendingType);
}

/// <summary>The COM message filter of the CA worker thread (<see cref="CaComRetryPolicy"/>).</summary>
[SupportedOSPlatform("windows")]
[ComVisible(true)]
[ClassInterface(ClassInterfaceType.None)]
internal sealed class CaComRetryFilter : ICaOleMessageFilter
{
    private const int ServerCallIsHandled = 0;
    private const int PendingMsgWaitDefProcess = 2;

    public int HandleInComingCall(int callType, nint threadIdCaller, int tickCount, nint interfaceInfo) => ServerCallIsHandled;

    public int RetryRejectedCall(nint threadIdCallee, int tickCount, int rejectType) => CaComRetryPolicy.RetryDelay(rejectType, tickCount);

    public int MessagePending(nint threadIdCallee, int tickCount, int pendingType) => PendingMsgWaitDefProcess;
}

/// <summary>Registration of <see cref="CaComRetryFilter"/> on the calling STA thread; disposing restores the previous filter.</summary>
[SupportedOSPlatform("windows")]
internal sealed class CaMessageFilterRegistration : IDisposable
{
    private readonly nint _previous;
    private bool _active = true;

    private CaMessageFilterRegistration(nint previous)
    {
        _previous = previous;
    }

    /// <summary>Registers the filter; null when COM refuses it (not an STA thread) or it cannot be created.</summary>
    public static CaMessageFilterRegistration? TryRegister()
    {
        nint filter;
        try
        {
            filter = Marshal.GetComInterfaceForObject<CaComRetryFilter, ICaOleMessageFilter>(new CaComRetryFilter());
        }
        catch (Exception ex) when (ex is InvalidCastException or NotSupportedException or COMException or PlatformNotSupportedException)
        {
            return null;
        }

        try
        {
            // COM keeps its own reference to the new filter and hands over its reference to the previous one.
            return CaComNative.CoRegisterMessageFilter(filter, out var previous) >= 0 ? new CaMessageFilterRegistration(previous) : null;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
        finally
        {
            Marshal.Release(filter);
        }
    }

    public void Dispose()
    {
        if (!_active)
        {
            return;
        }

        _active = false;
        if (CaComNative.CoRegisterMessageFilter(_previous, out var ours) >= 0 && ours != 0)
        {
            Marshal.Release(ours);
        }

        if (_previous != 0)
        {
            Marshal.Release(_previous);
        }
    }
}

/// <summary>The native calls of the CA client (Windows only).</summary>
[SupportedOSPlatform("windows")]
internal static partial class CaComNative
{
    [LibraryImport("ole32.dll")]
    internal static partial int CoRegisterMessageFilter(nint newFilter, out nint oldFilter);
}

/// <summary>Release of late-bound objects: <see cref="Marshal.ReleaseComObject"/> only when it is a COM object.</summary>
internal static class CaComRelease
{
    /// <summary>Releases one reference of a COM object; CLR objects (the fakes of the tests) and null are ignored.</summary>
    public static void Release(object? value)
    {
        if (value is null || !OperatingSystem.IsWindows() || !Marshal.IsComObject(value))
        {
            return;
        }

        try
        {
            Marshal.ReleaseComObject(value);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidComObjectException)
        {
            // Already released.
        }
    }
}
