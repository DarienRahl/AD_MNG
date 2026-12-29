using AdMng.Core.Dhcp;

namespace AdMng.Presentation.Dhcp;

/// <summary>
/// The open session of one server tab. Its reads run one at a time, and closing it waits for the read that runs (which the
/// caller has cancelled by then), so a session is never closed under a read.
/// </summary>
internal sealed class DhcpServerLink(IDhcpServerSession session) : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _closed;

    /// <summary>Runs <paramref name="read"/> on the session.</summary>
    /// <exception cref="ObjectDisposedException">The session was closed.</exception>
    public async Task<T> RunAsync<T>(Func<IDhcpServerSession, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            return await read(session, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!_closed)
            {
                _closed = true;
                await session.DisposeAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
    }
}
