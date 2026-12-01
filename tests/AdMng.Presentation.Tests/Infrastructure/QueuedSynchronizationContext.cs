using System.Collections.Concurrent;

namespace AdMng.Presentation.Tests.Infrastructure;

/// <summary>
/// A UI thread the test pumps by hand: what a view model awaits under it comes back as a queued callback, as on the WPF
/// dispatcher, and runs only when the test says so. So a test can let a background call finish, act on the view model while
/// its continuation waits in the queue (the order in which a failed read and a notice already queued on the UI thread meet),
/// and then let the continuation run. Dispose it when the test ends (<c>using var</c>).
/// </summary>
internal sealed class QueuedSynchronizationContext : SynchronizationContext, IDisposable
{
    private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = [];
    private readonly Lock _gate = new();
    private bool _disposed;

    /// <remarks>
    /// After <see cref="Dispose"/> a callback is dropped: an await that comes back late must not throw on a pool thread
    /// (it would end the test host).
    /// </remarks>
    public override void Post(SendOrPostCallback d, object? state)
    {
        ArgumentNullException.ThrowIfNull(d);
        lock (_gate)
        {
            if (!_disposed)
            {
                _queue.Add((d, state));
            }
        }
    }

    public override void Send(SendOrPostCallback d, object? state)
    {
        ArgumentNullException.ThrowIfNull(d);
        d(state);
    }

    public override SynchronizationContext CreateCopy() => this;

    /// <summary>Starts work with this context current, so its awaits come back through the queue.</summary>
    public T Start<T>(Func<T> start)
    {
        ArgumentNullException.ThrowIfNull(start);
        var previous = Current;
        SetSynchronizationContext(this);
        try
        {
            return start();
        }
        finally
        {
            SetSynchronizationContext(previous);
        }
    }

    /// <summary>Waits until a callback is queued, without running it; false after <paramref name="limit"/>.</summary>
    public bool WaitForCallback(TimeSpan limit) => SpinWait.SpinUntil(() => _queue.Count > 0, limit);

    /// <summary>
    /// Runs the queued callbacks, with this context current, until <paramref name="task"/> completed; throws when nothing is
    /// queued for <paramref name="limit"/> while it has not.
    /// </summary>
    public void RunUntil(Task task, TimeSpan limit)
    {
        ArgumentNullException.ThrowIfNull(task);
        var previous = Current;
        SetSynchronizationContext(this);
        try
        {
            while (!task.IsCompleted)
            {
                if (!_queue.TryTake(out var item, limit))
                {
                    throw new TimeoutException("Nothing was queued while the task ran.");
                }

                item.Callback(item.State);
            }
        }
        finally
        {
            SetSynchronizationContext(previous);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        _queue.Dispose();
    }
}
