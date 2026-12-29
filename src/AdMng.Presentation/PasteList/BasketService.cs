using AdMng.Core.Directory;
using AdMng.Core.PasteList;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Connection;
using AdMng.Presentation.Services;
using AdMng.Presentation.Session;

namespace AdMng.Presentation.PasteList;

/// <summary>What <see cref="BasketService.AddAsync"/> did: the objects read by DN and what the basket made of them.</summary>
/// <param name="Result">What the basket did with the objects found.</param>
/// <param name="Missing">DNs that gave no object (gone, another domain, not a DN).</param>
public readonly record struct BasketDnResult(BasketAddResult Result, int Missing);

/// <summary>The basket after its objects were read again; holds values, so <see cref="ToString"/> counts only.</summary>
/// <param name="Items">The items now in the basket, in the order added.</param>
/// <param name="Gone">Objects that left the basket because they no longer exist (or can no longer be read).</param>
public sealed record BasketRefreshOutcome(IReadOnlyList<BasketItem> Items, int Gone)
{
    public override string ToString() => $"BasketRefreshOutcome({Items.Count} items, {Gone} gone)";
}

/// <summary>
/// The basket of one connection window (docs/dev/p3-paste-list.md 6): the <see cref="ObjectBasket"/> with what keeps it
/// right. It follows the changes made in the window (a deleted object leaves it, a moved or renamed one gets its new DN,
/// also below a moved container) and the session: the basket is kept across <em>Change domain controller</em>
/// (<see cref="DomainControllerSwitch.IsSwitch"/>: same domain and identity) and cleared when the window disconnects or
/// gets another connection. Memory only (rule 1).
/// </summary>
/// <remarks>
/// Members are UI-thread members, like those of a view model; <see cref="Changed"/> is raised on the UI thread. The
/// service subscribes to window-wide events and unsubscribes in <see cref="Dispose"/> (the window's scope disposes it).
/// </remarks>
public sealed class BasketService : IDisposable
{
    private readonly ObjectBasket _basket = new();
    private readonly ISessionManager _sessions;
    private readonly IDirectoryChangeNotifier _changes;
    private readonly IUiDispatcher _dispatcher;

    // The session the content belongs to.
    private IDirectorySession? _session;

    // Counts the changes made in the window that touched the basket: a read that overlapped one is made again.
    private int _changeCount;
    private bool _disposed;

    public BasketService(ISessionManager sessions, IDirectoryChangeNotifier changes, IUiDispatcher dispatcher)
    {
        _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
        _changes = changes ?? throw new ArgumentNullException(nameof(changes));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _session = sessions.Current;
        _sessions.SessionChanged += OnSessionChanged;
        _changes.Changed += OnDirectoryChanged;
    }

    /// <summary>The items changed (added, removed, moved, read again or cleared).</summary>
    public event EventHandler? Changed;

    /// <summary>The items in the order added (a snapshot).</summary>
    public IReadOnlyList<BasketItem> Items => _basket.Items;

    public int Count => _basket.Count;

    public bool Contains(Guid id) => _basket.Contains(id);

    /// <summary>
    /// Adds objects (found list rows). An object already there keeps its place and takes the new data; other kinds than
    /// users, computers, groups and contacts are refused. Nothing is added while disconnected.
    /// </summary>
    public BasketAddResult Add(IEnumerable<BasketItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        ObjectDisposedException.ThrowIf(_disposed, this);
        FollowSession();
        if (_session is null)
        {
            return default;
        }

        var result = _basket.Add(items);
        if (result.Added > 0 || result.AlreadyThere > 0)
        {
            RaiseChanged();
        }

        return result;
    }

    /// <summary>
    /// Reads the objects by DN on the session's domain controller and adds them (for a selection of a list).
    /// </summary>
    /// <exception cref="InvalidOperationException">Not connected.</exception>
    /// <exception cref="SessionEndedException">The session ended or changed while the objects were read.</exception>
    /// <exception cref="DirectoryException">A search failed.</exception>
    public async Task<BasketDnResult> AddAsync(IEnumerable<string> distinguishedNames, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(distinguishedNames);
        ObjectDisposedException.ThrowIf(_disposed, this);
        var session = _sessions.RequireSession();
        var names = distinguishedNames.ToList();
        var read = await Task.Run(() => BasketReader.ReadByDnAsync(session, names, cancellationToken), cancellationToken).ConfigureAwait(false);
        var result = default(BasketAddResult);
        var ended = false;
        await _dispatcher.RunAsync(() =>
        {
            ended = _disposed || !ReferenceEquals(_sessions.Current, session);
            if (!ended)
            {
                result = Add(read.Items);
            }
        }).ConfigureAwait(false);
        return ended ? throw new SessionEndedException() : new BasketDnResult(result, read.Missing);
    }

    /// <summary>Removes the objects; returns how many were in the basket.</summary>
    public int Remove(IEnumerable<Guid> ids)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        FollowSession();
        var removed = _basket.Remove(ids);
        if (removed > 0)
        {
            RaiseChanged();
        }

        return removed;
    }

    public void Clear()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        FollowSession();
        if (_basket.Count > 0)
        {
            _basket.Clear();
            RaiseChanged();
        }
    }

    /// <summary>
    /// Reads the items again by <c>objectGUID</c> on the session's domain controller (before every hand-off): current DNs and
    /// data, and the objects that are gone leave the basket. A change made in the window while they are read makes the read
    /// happen once more, so that it does not bring an old DN back.
    /// </summary>
    /// <exception cref="InvalidOperationException">Not connected.</exception>
    /// <exception cref="SessionEndedException">The session ended or changed while the items were read.</exception>
    /// <exception cref="DirectoryException">A search failed; the basket is unchanged.</exception>
    public async Task<BasketRefreshOutcome> RefreshAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        FollowSession();
        var session = _sessions.RequireSession();
        var gone = 0;
        for (var attempt = 1; ; attempt++)
        {
            var items = _basket.Items;
            var seen = _changeCount;
            var read = await Task.Run(() => BasketReader.RefreshAsync(session, items, cancellationToken), cancellationToken).ConfigureAwait(false);
            var ended = false;
            var again = false;
            IReadOnlyList<BasketItem> current = [];
            await _dispatcher.RunAsync(() =>
            {
                ended = _disposed || !ReferenceEquals(_sessions.Current, session);
                again = !ended && attempt == 1 && seen != _changeCount;
                if (ended || again)
                {
                    return;
                }

                var before = _basket.Items;
                gone = _basket.Apply(read);
                current = _basket.Items;
                if (!before.SequenceEqual(current))
                {
                    RaiseChanged();
                }
            }).ConfigureAwait(false);
            if (ended)
            {
                throw new SessionEndedException();
            }

            if (!again)
            {
                return new BasketRefreshOutcome(current, gone);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _sessions.SessionChanged -= OnSessionChanged;
        _changes.Changed -= OnDirectoryChanged;
        _basket.Clear();
        Changed = null;
    }

    /// <summary>The size only; never a value.</summary>
    public override string ToString() => $"BasketService({Count} items)";

    private void OnSessionChanged(object? sender, EventArgs e) => _ = _dispatcher.RunAsync(() =>
    {
        if (!_disposed)
        {
            FollowSession();
        }
    });

    /// <summary>
    /// The basket belongs to one connection: a new session keeps it only when it is the same connection on another DC.
    /// Everything that changes the basket looks first, so that it does not matter when the event arrives.
    /// </summary>
    private void FollowSession()
    {
        var current = _sessions.Current;
        if (ReferenceEquals(current, _session))
        {
            return;
        }

        var keep = DomainControllerSwitch.IsSwitch(_session, current);
        _session = current;
        if (!keep && _basket.Count > 0)
        {
            _basket.Clear();
            RaiseChanged();
        }
    }

    private void OnDirectoryChanged(object? sender, DirectoryChangesEventArgs e) => _ = _dispatcher.RunAsync(() =>
    {
        if (_disposed || _basket.Count == 0)
        {
            return;
        }

        var changed = 0;
        foreach (var change in e.Changes)
        {
            changed += change.Kind switch
            {
                DirectoryChangeKind.Deleted => _basket.RemoveDn(change.DistinguishedName),
                DirectoryChangeKind.Moved when change.NewDistinguishedName is { } to => _basket.MoveDn(change.DistinguishedName, to),
                _ => 0,
            };
        }

        if (changed > 0)
        {
            _changeCount++;
            RaiseChanged();
        }
    });

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
