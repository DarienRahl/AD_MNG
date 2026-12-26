using AdMng.Core.Directory;
using AdMng.Core.Pki.Ca;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// One CA session per CA and connection (docs/dev/p-certificate-services.md 3.4; scoped, closed with the scope): the sessions of
/// <see cref="ICertificateAuthorityClient"/> opened for the window's directory session (the client takes the window's credentials
/// from it – a change of DC or of identity needs new CA sessions). A connect in progress is shared by its callers (a caller's token
/// ends only that caller's wait); a connect that failed or was cancelled is forgotten, so the next call tries again. Closing a
/// session is bounded by the session's own <c>DisposeAsync</c> rule (3.14.1). Rule 4: DCOM/RPC only to the CA the operator works
/// with.
/// </summary>
public sealed class CaSessionCache : IAsyncDisposable, IDisposable
{
    private readonly ICertificateAuthorityClient? _client;
    private readonly Lock _gate = new();
    private readonly Dictionary<CaTarget, Entry> _entries = [];
    private CancellationTokenSource _cts = new();
    private bool _disposed;

    /// <param name="client">The App's CA client; null in hosts without one (every connect then fails with <see cref="CaErrorKind.NotSupported"/>).</param>
    public CaSessionCache(ICertificateAuthorityClient? client) => _client = client;

    /// <summary>The client of the cache, null in hosts without one.</summary>
    public ICertificateAuthorityClient? Client => _client;

    /// <summary>The number of open (or opening) sessions.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _entries.Count;
            }
        }
    }

    /// <summary>
    /// The session of <paramref name="ca"/> for <paramref name="directory"/> – the cached one, or a new one (a cached session of
    /// another directory session is closed first).
    /// </summary>
    /// <exception cref="CertificateAuthorityException">The connect failed (<see cref="CaErrorKind.NotSupported"/> without a client).</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> ended the wait (the connect goes on for other callers).</exception>
    public async Task<ICertificateAuthoritySession> GetAsync(CaTarget ca, IDirectorySession directory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ca);
        ArgumentNullException.ThrowIfNull(directory);
        if (_client is not { } client)
        {
            throw new CertificateAuthorityException(CaErrorKind.NotSupported);
        }

        Entry entry;
        Entry? stale = null;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_entries.TryGetValue(ca, out var cached) || !ReferenceEquals(cached.Directory, directory) || cached.Connect.IsFaulted || cached.Connect.IsCanceled)
            {
                stale = cached;
                var token = _cts.Token;
                cached = new Entry(directory, Task.Run(() => client.ConnectAsync(ca, directory, token), token));
                _entries[ca] = cached;
            }

            entry = cached;
        }

        if (stale is not null)
        {
            Close(stale);
        }

        try
        {
            return await entry.Connect.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || entry.Connect.IsCompleted)
        {
            // A failed connect is not remembered: the next call tries again.
            lock (_gate)
            {
                if (_entries.TryGetValue(ca, out var current) && ReferenceEquals(current, entry))
                {
                    _entries.Remove(ca);
                }
            }

            throw;
        }
    }

    /// <summary>Closes every session (F5, another DC, reconnect, disconnect); the next call connects again.</summary>
    public void CloseAll()
    {
        List<Entry> closing;
        lock (_gate)
        {
            closing = [.. _entries.Values];
            _entries.Clear();
            _cts.Cancel();
            _cts.Dispose();
            _cts = new CancellationTokenSource();
        }

        foreach (var entry in closing)
        {
            Close(entry);
        }
    }

    public async ValueTask DisposeAsync()
    {
        List<Entry> closing;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            closing = [.. _entries.Values];
            _entries.Clear();
            _cts.Cancel();
            _cts.Dispose();
        }

        foreach (var entry in closing)
        {
            await CloseAsync(entry).ConfigureAwait(false);
        }
    }

    public void Dispose()
    {
        List<Entry> closing;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            closing = [.. _entries.Values];
            _entries.Clear();
            _cts.Cancel();
            _cts.Dispose();
        }

        foreach (var entry in closing)
        {
            Close(entry);
        }
    }

    /// <summary>Counts only.</summary>
    public override string ToString() => $"{nameof(CaSessionCache)}({Count} sessions)";

    private static void Close(Entry entry) => _ = CloseAsync(entry);

    private static async Task CloseAsync(Entry entry)
    {
        try
        {
            var session = await entry.Connect.ConfigureAwait(false);
            await session.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A connect that failed has nothing to close; a close that fails leaves nothing the window could act on.
        }
    }

    private sealed class Entry(IDirectorySession directory, Task<ICertificateAuthoritySession> connect)
    {
        public IDirectorySession Directory { get; } = directory;

        public Task<ICertificateAuthoritySession> Connect { get; } = connect;
    }
}
