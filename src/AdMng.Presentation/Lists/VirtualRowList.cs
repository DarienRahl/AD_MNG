using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Presentation.Services;

namespace AdMng.Presentation.Lists;

/// <summary>
/// The rows of a very large container as a data-virtualized list: <see cref="Count"/> is the server's content count of a
/// server sorted virtual list view (VLV) and rows are read page by page when the view asks for them. The indexer returns
/// the cached row or a per-index placeholder ("Loading…") and queues the page; loaded rows replace their placeholders
/// (one Replace notification each), a changed count raises Reset. At most <see cref="MaxPendingPages"/> pages wait (the
/// newest first, so a full enumeration cannot queue the whole directory) and <see cref="MaxCachedPages"/> pages stay
/// cached (least recently shown evicted) - memory stays bounded and nothing is written anywhere (CLAUDE.md rule 1).
/// </summary>
/// <remarks>
/// <para>
/// Members are meant for the UI thread (notifications are raised on the thread that applies a page - the UI thread
/// through <see cref="IUiDispatcher"/>); the state is locked anyway, so tests can drive it from any thread. The server
/// context id of the last response is sent with the next request (AD keeps the sorted result set); a request that fails
/// while it carries the context is sent once more without it (the server may have dropped it: Samba keeps a few per
/// connection, AD ignores one it does not know) - through the same fetch delegate, so the same session and DC. A content
/// count estimate is never sent, so the server does not rescale the offsets asked. Refreshes start without the context so
/// that the server sorts the current content again.
/// </para>
/// <para>
/// The numbers of a VLV answer - where the window starts (targetPosition) and how many entries the list has
/// (contentCount) - are the server's estimates (MS-ADTS 3.1.1.3.4.1.17; ADSI: "All of the numeric values in a VLV search
/// are approximations"). Samba answers exactly; Active Directory need not. A list starts out taking them as exact, as
/// before: a read whose count differs means the container changed, every cached page is dropped and the view gets a
/// Reset. Once the DC shows that it estimates (<see cref="ServerEstimates"/>), the list stops trusting the numbers. The
/// evidence: a window that reports another position than the offset asked, or holds another number of entries than an
/// exact DC returns there (<see cref="WindowsShowEstimates"/> - the next list of the session starts estimating); counts
/// that go back to one the list held, more than <see cref="MaxCountChanges"/> count changes between refreshes, or a
/// refresh whose windows disagree on the count or whose last window, asked again, answers another count (these only for
/// this list: objects added and removed meanwhile explain such counts too, so a DC that answers exactly may - rarely -
/// be taken for one that estimates until the list is read again). Estimating, a window is the server's answer to the
/// offset asked and is stored there whatever position it reports, and the count stays (no Reset) unless a read shows
/// where the list ends: a window with fewer entries than asked ends it (one that starts on a row the list holds before
/// the offset - AD's last entry for an offset past the end - is placed by that row), a full window that reaches the
/// count extends it to the server's estimate or one row past the window, so the next page shows the end. Such a Reset
/// keeps every cached row at its index (<see cref="ResetKeptPositions"/>). Content changes are then found by
/// <see cref="RefreshAsync"/>, which compares the objects it re-reads by DN. A seek finds the entry the server positioned
/// on by its DN around the estimated position. A DC that positions windows approximately may show a row twice, or not
/// at all, where two full windows meet: positions in such a list are approximate, the objects are not.
/// </para>
/// </remarks>
public sealed class VirtualRowList : IList, IReadOnlyList<ObjectRowViewModel>, INotifyCollectionChanged, INotifyPropertyChanged, IDisposable
{
    public const int DefaultPageSize = 200;
    public const int DefaultMaxCachedPages = 12;

    /// <summary>Pages waiting to be read at most; older wishes are dropped (they are asked again when shown again).</summary>
    public const int MaxPendingPages = 4;

    /// <summary>Most recently shown pages re-read by <see cref="RefreshAsync"/>.</summary>
    public const int RefreshPages = 3;

    /// <summary>Pages <see cref="FindPrefixAsync"/> walks back from the seek target at most.</summary>
    public const int MaxSeekBackPages = 5;

    /// <summary>
    /// Count changes a list that trusts the DC's numbers takes from page reads and seeks between two refreshes; the next
    /// one shows a DC whose counts are estimates (<see cref="ServerEstimates"/>).
    /// </summary>
    public const int MaxCountChanges = 3;

    private readonly Func<VirtualListRequest, CancellationToken, Task<VirtualListPage>> _fetch;
    private readonly Func<DirectoryObject, ObjectRowViewModel> _createRow;
    private readonly Func<ObjectRowViewModel> _createPlaceholder;
    private readonly IUiDispatcher _dispatcher;
    private readonly Lock _gate = new();
    private readonly Dictionary<int, ObjectRowViewModel[]> _pages = [];
    private readonly LinkedList<int> _recent = new();
    private readonly Dictionary<int, LinkedListNode<int>> _recentNodes = [];
    private readonly Dictionary<string, int> _indexByKey = new(StringComparer.Ordinal);
    private readonly Dictionary<int, ObjectRowViewModel> _placeholders = [];
    private readonly Dictionary<ObjectRowViewModel, int> _placeholderIndexes = new(ReferenceEqualityComparer.Instance);
    private readonly List<int> _wanted = [];

    // Pages the view asked for most recently (loaded or not), newest last: what a refresh re-reads.
    private readonly List<int> _shown = [];
    private readonly CancellationTokenSource _lifetime = new();

    // Rows of dropped pages (refresh, count change): reused by DN so that a row keeps its identity (WPF selection).
    private Dictionary<string, ObjectRowViewModel> _reuse = new(StringComparer.Ordinal);

    // Rows of pages that left the cache (or of an older reuse set), by DN, as long as something else still holds them -
    // the view's selection: a page read again gives them back instead of new rows, so a selected row keeps its identity
    // (the list control shows it selected again). Weak: the cache bound is not lifted.
    private readonly Dictionary<string, WeakReference<ObjectRowViewModel>> _released = new(StringComparer.Ordinal);

    // The index each row had when it was last stored (rows only, weak): orders a selection whose rows' pages left the cache.
    private readonly ConditionalWeakTable<ObjectRowViewModel, StrongBox<int>> _lastIndex = new();
    // Counts the list held since it was read or refreshed (a list that trusts the DC): one that comes back is an estimate.
    private readonly HashSet<int> _heldCounts = [];
    private byte[]? _contextId;
    private int _count;
    private int _countChanges;
    private bool _estimates;

    // A window itself showed that the DC estimates (a position or a number of entries an exact DC never answers) - not
    // only counts, which a content change can explain too: the next list of the session starts estimating.
    private bool _windowEvidence;

    // An estimating DC's list: the count is where a window showed that the list ends (not only the server's estimate).
    private bool _endKnown;

    // The last Reset only took a new count at the end (AdoptCount): every cached row kept its index.
    private bool _resetKeptPositions;
    private int _generation;
    private Task _pump = Task.CompletedTask;
    private bool _pumping;
    private bool _disposed;

    /// <param name="first">The first window (offset 0, <paramref name="pageSize"/> rows asked) the caller read to decide on the virtual mode.</param>
    /// <param name="pageSize">Rows per page (the first window should have this size).</param>
    /// <param name="fetch">Reads one window (called off the UI thread by the caller's delegate) - always through one session, so one DC.</param>
    /// <param name="createRow">Row of a directory object (formatting context of the list).</param>
    /// <param name="createPlaceholder">A new "Loading…" row.</param>
    /// <param name="dispatcher">Applies loaded pages on the UI thread.</param>
    /// <param name="maxCachedPages">Pages kept in memory.</param>
    /// <param name="serverEstimates">The DC is known to estimate its VLV numbers (an earlier list of the same session showed it).</param>
    public VirtualRowList(
        VirtualListPage first,
        int pageSize,
        Func<VirtualListRequest, CancellationToken, Task<VirtualListPage>> fetch,
        Func<DirectoryObject, ObjectRowViewModel> createRow,
        Func<ObjectRowViewModel> createPlaceholder,
        IUiDispatcher dispatcher,
        int maxCachedPages = DefaultMaxCachedPages,
        bool serverEstimates = false)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxCachedPages, 2);
        _fetch = fetch ?? throw new ArgumentNullException(nameof(fetch));
        _createRow = createRow ?? throw new ArgumentNullException(nameof(createRow));
        _createPlaceholder = createPlaceholder ?? throw new ArgumentNullException(nameof(createPlaceholder));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        PageSize = pageSize;
        MaxCachedPages = maxCachedPages;
        _count = Math.Max(0, first.TotalCount);
        _contextId = first.ContextId;
        _estimates = _windowEvidence = serverEstimates;
        NoteEstimates(0, first);
        if (_estimates)
        {
            _count = ObservedCount([(0, first)], _count, out _endKnown);
        }

        _heldCounts.Add(_count);
        if ((_estimates || first.Offset == 0) && first.Items.Count > 0)
        {
            StorePage(0, first.Items);
        }
    }

    public event NotifyCollectionChangedEventHandler? CollectionChanged;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>A page could not be read (raised on the UI thread); the rows stay placeholders until a refresh.</summary>
    public event EventHandler<Exception>? FetchFailed;

    /// <summary>Raised after a Reset (refresh, count change) - the owner restores its selection by DN.</summary>
    public event EventHandler? Reloaded;

    /// <summary>
    /// Raised after the Replace notifications of a page that arrived (all handlers have seen them): the owner selects
    /// the rows of placeholders that were selected - a list control unselects an item a Replace swaps out.
    /// </summary>
    public event EventHandler? PlaceholdersReplaced;

    public int PageSize { get; }

    public int MaxCachedPages { get; }

    /// <summary>
    /// Placeholders handed out at most: beyond it, those of pages that are neither among the recently shown nor the
    /// pending pages are forgotten (a fast drag of the scroll thumb over a slow DC realizes rows of pages that are never
    /// read). The view no longer shows them; asked again, the index gets a new placeholder.
    /// </summary>
    public int MaxPlaceholders => Math.Max(MaxCachedPages, MaxPendingPages + RefreshPages + 1) * PageSize;

    /// <summary>Number of objects in the list (the server's content count).</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _count;
            }
        }
    }

    /// <summary>
    /// True once the DC showed that its VLV numbers are estimates (see the remarks): positions and counts it reports are
    /// no longer taken as evidence of a content change. It stays true for the list's lifetime.
    /// </summary>
    public bool ServerEstimates
    {
        get
        {
            lock (_gate)
            {
                return _estimates;
            }
        }
    }

    /// <summary>
    /// True when a window itself showed that the DC estimates - it reported another position than the offset asked, or
    /// held another number of entries than an exact DC returns there - or the list was created knowing it. Counts that go
    /// back and forth (<see cref="ServerEstimates"/> alone) are no such evidence: objects added and removed meanwhile
    /// explain them too. The owner lets the next list of the session start estimating only on this evidence.
    /// </summary>
    public bool WindowsShowEstimates
    {
        get
        {
            lock (_gate)
            {
                return _windowEvidence;
            }
        }
    }

    /// <summary>
    /// Changes when a refresh starts or the list is disposed: a read of an older generation is dropped (the locate tells
    /// a seek a refresh superseded from one that found nothing).
    /// </summary>
    internal int Generation
    {
        get
        {
            lock (_gate)
            {
                return _generation;
            }
        }
    }

    /// <summary>
    /// True after a Reset that only took a new count at the end of the list (an estimating DC's window showed where it
    /// ends), until the next Reset: every cached row kept its index, so a selection its handlers restore needs no
    /// scrolling.
    /// </summary>
    internal bool ResetKeptPositions
    {
        get
        {
            lock (_gate)
            {
                return _resetKeptPositions;
            }
        }
    }

    /// <summary>Pages currently held in memory.</summary>
    public int CachedPageCount
    {
        get
        {
            lock (_gate)
            {
                return _pages.Count;
            }
        }
    }

    /// <summary>The placeholders currently handed out (the view may show them): relocalized on a language switch.</summary>
    internal IReadOnlyList<ObjectRowViewModel> Placeholders
    {
        get
        {
            lock (_gate)
            {
                return [.. _placeholders.Values];
            }
        }
    }

    /// <summary>
    /// Rows that left the cache but are given back by DN when their page is read again (kept for reuse after a refresh,
    /// or still held elsewhere - the view's selection): relocalized on a language switch like the loaded rows.
    /// </summary>
    internal IReadOnlyList<ObjectRowViewModel> ReleasedRows
    {
        get
        {
            lock (_gate)
            {
                return [.. _reuse.Values, .. _released.Values.Select(r => r.TryGetTarget(out var row) ? row : null).OfType<ObjectRowViewModel>()];
            }
        }
    }

    /// <summary>Placeholders currently handed out (tests: bounded memory).</summary>
    internal int PlaceholderCount
    {
        get
        {
            lock (_gate)
            {
                return _placeholders.Count;
            }
        }
    }

    /// <summary>Pages waiting to be read.</summary>
    internal IReadOnlyList<int> PendingPages
    {
        get
        {
            lock (_gate)
            {
                return [.. _wanted];
            }
        }
    }

    /// <summary>Completes when no queued page is being read any more.</summary>
    public Task Idle
    {
        get
        {
            lock (_gate)
            {
                return _pump;
            }
        }
    }

    bool IList.IsReadOnly => true;

    bool IList.IsFixedSize => false;

    bool ICollection.IsSynchronized => false;

    object ICollection.SyncRoot { get; } = new();

    /// <summary>The row at <paramref name="index"/>: loaded, or a placeholder while its page is read.</summary>
    public ObjectRowViewModel this[int index]
    {
        get
        {
            lock (_gate)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(index);
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _count);
                var page = index / PageSize;
                Shown(page);
                if (_pages.TryGetValue(page, out var rows) && index - (page * PageSize) < rows.Length)
                {
                    Touch(page);
                    return rows[index - (page * PageSize)];
                }

                if (!_placeholders.TryGetValue(index, out var placeholder))
                {
                    if (_placeholders.Count >= MaxPlaceholders)
                    {
                        ForgetPlaceholders(page);
                    }

                    placeholder = _createPlaceholder();
                    _placeholders[index] = placeholder;
                    _placeholderIndexes[placeholder] = index;
                }

                Want(page);
                return placeholder;
            }
        }
    }

    object? IList.this[int index]
    {
        get => this[index];
        set => throw new NotSupportedException();
    }

    /// <summary>The loaded row at <paramref name="index"/> without reading anything (null when not loaded).</summary>
    public ObjectRowViewModel? GetLoaded(int index)
    {
        lock (_gate)
        {
            if (index < 0 || index >= _count)
            {
                return null;
            }

            var page = index / PageSize;
            return _pages.TryGetValue(page, out var rows) && index - (page * PageSize) < rows.Length ? rows[index - (page * PageSize)] : null;
        }
    }

    /// <summary>Index of a loaded row by its DN, or -1.</summary>
    public int IndexOfDn(string distinguishedName)
    {
        ArgumentNullException.ThrowIfNull(distinguishedName);
        lock (_gate)
        {
            return _indexByKey.TryGetValue(DnKey.For(distinguishedName), out var index) ? index : -1;
        }
    }

    /// <summary>All loaded rows (selection restore, tests).</summary>
    public IReadOnlyList<ObjectRowViewModel> LoadedRows
    {
        get
        {
            lock (_gate)
            {
                return [.. _pages.OrderBy(p => p.Key).SelectMany(p => p.Value)];
            }
        }
    }

    public int IndexOf(object? value)
    {
        if (value is not ObjectRowViewModel row)
        {
            return -1;
        }

        lock (_gate)
        {
            if (_placeholderIndexes.TryGetValue(row, out var placeholderIndex))
            {
                return placeholderIndex;
            }

            // Only the very row object held at that index: WPF compares the items it gets back.
            return _indexByKey.TryGetValue(row.Key, out var index) && ReferenceEquals(GetLoaded(index), row) ? index : -1;
        }
    }

    public bool Contains(object? value) => IndexOf(value) >= 0;

    /// <summary>
    /// Position of <paramref name="row"/> for ordering a selection in the list's order, without reading anything: its
    /// index while it is shown, else the index of the row loaded for its DN, else the index it had when its page was last
    /// read (a page that left the cache; after the content changed it may be a few rows off). -1 for a row this list
    /// never held.
    /// </summary>
    public int PositionOf(ObjectRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var index = IndexOf(row);
        if (index >= 0 || row.IsPlaceholder)
        {
            return index;
        }

        lock (_gate)
        {
            if (_indexByKey.TryGetValue(row.Key, out var loaded))
            {
                return loaded;
            }
        }

        return _lastIndex.TryGetValue(row, out var last) ? last.Value : -1;
    }

    /// <summary>
    /// Enumerates the rows without reading anything: loaded rows and fresh placeholders (an enumeration - UI Automation,
    /// LINQ - must not page through the whole directory).
    /// </summary>
    public IEnumerator<ObjectRowViewModel> GetEnumerator()
    {
        for (var i = 0; i < Count; i++)
        {
            yield return Peek(i) ?? _createPlaceholder();
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public void CopyTo(Array array, int index)
    {
        ArgumentNullException.ThrowIfNull(array);
        foreach (var row in this)
        {
            array.SetValue(row, index++);
        }
    }

    int IList.Add(object? value) => throw new NotSupportedException();

    void IList.Clear() => throw new NotSupportedException();

    void IList.Insert(int index, object? value) => throw new NotSupportedException();

    void IList.Remove(object? value) => throw new NotSupportedException();

    void IList.RemoveAt(int index) => throw new NotSupportedException();

    /// <summary>Reads the page holding <paramref name="index"/> now (locate, type-to-find); no-op when loaded.</summary>
    public Task EnsureLoadedAsync(int index) => EnsureLoadedAsync(index, throwOnFailure: false);

    /// <summary>
    /// Reads the page holding <paramref name="index"/> now; no-op when loaded. With <paramref name="throwOnFailure"/>, a
    /// page that cannot be read throws its <see cref="DirectoryException"/> (the locate tells a read error from an object
    /// that is not there); otherwise its rows stay placeholders silently.
    /// </summary>
    internal async Task EnsureLoadedAsync(int index, bool throwOnFailure)
    {
        int page, generation;
        lock (_gate)
        {
            if (_disposed || index < 0 || index >= _count)
            {
                return;
            }

            page = index / PageSize;
            if (_pages.ContainsKey(page))
            {
                Touch(page);
                return;
            }

            generation = _generation;
        }

        if (await LoadPageAsync(page, generation, reportFailure: false).ConfigureAwait(true) is DirectoryException failure && throwOnFailure)
        {
            ExceptionDispatchInfo.Throw(failure);
        }
    }

    /// <summary>
    /// Positions on the first row whose sort value is at or after <paramref name="value"/> in the list order (the VLV
    /// assertion value) and loads its page. Returns its index, or null when no row follows the value.
    /// </summary>
    /// <remarks>
    /// The index is where the entry the server positioned on is loaded, found by its DN: on its reported position, else -
    /// the position is the server's estimate - on the page after or before it (at most three page reads). Not found there,
    /// the reported position is returned. Null also when a refresh started or the list was disposed meanwhile
    /// (<see cref="Generation"/> changed); a seek or page read that fails throws its <see cref="DirectoryException"/>.
    /// </remarks>
    public async Task<int?> SeekAsync(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        byte[]? context;
        int generation;
        lock (_gate)
        {
            if (_disposed)
            {
                return null;
            }

            context = _contextId;
            generation = _generation;
        }

        var result = await FetchAsync(new VirtualListRequest { SeekValue = value, Count = 1, ContextId = context }).ConfigureAwait(true);
        var changed = false;
        int target;
        lock (_gate)
        {
            if (generation != _generation || _disposed)
            {
                return null;
            }

            _contextId = result.ContextId ?? _contextId;
            if (!_estimates && result.TotalCount != _count && !CountIsEstimate(result.TotalCount))
            {
                changed = true;
                DropAll(result.TotalCount);
            }

            // An exact DC answers past the end when no entry follows; an estimating DC's position is only a hint.
            if (result.Items.Count == 0 || _count == 0 || (!_estimates && (result.Offset < 0 || result.Offset >= _count)))
            {
                target = -1;
            }
            else
            {
                target = Math.Clamp(result.Offset, 0, _count - 1);
            }
        }

        if (changed)
        {
            await RaiseReloadedAsync().ConfigureAwait(true);
        }

        if (target < 0)
        {
            return null;
        }

        var key = DnKey.For(result.Items[0].DistinguishedName);
        var page = target / PageSize;
        foreach (var candidate in new[] { page, page + 1, page - 1 })
        {
            if (IndexOfKey(key) is var found and >= 0)
            {
                return found;
            }

            var start = candidate * PageSize;
            if (candidate < 0 || start >= Count)
            {
                continue;
            }

            await EnsureLoadedAsync(start, throwOnFailure: true).ConfigureAwait(true);
            if (GetLoaded(start) is null)
            {
                // Nothing stored there: the list was refreshed or disposed meanwhile, or the window held nothing there.
                break;
            }
        }

        if (IndexOfKey(key) is var index and >= 0)
        {
            return index;
        }

        // Not among the pages around the estimate (a DC that positions windows approximately may skip it): the estimate.
        var count = Count;
        return count == 0 ? null : Math.Min(target, count - 1);
    }

    /// <summary>
    /// Type-to-find: the index of the first row (in the list order) whose sort value starts with <paramref name="prefix"/>,
    /// or null. Seeks with the prefix, then walks back over the rows just before the target that still start with it:
    /// in a descending list they sort above the prefix ("mark" before "m"), and some servers place values that continue
    /// with a non-ASCII letter below the prefix (Samba: "Kowalska Żaneta" &lt; "Kowalska"). At most
    /// <see cref="MaxSeekBackPages"/> pages are walked.
    /// </summary>
    /// <param name="prefix">Typed text.</param>
    /// <param name="valueOf">Sort value of a loaded row.</param>
    public async Task<int?> FindPrefixAsync(string prefix, Func<ObjectRowViewModel, string?> valueOf)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(valueOf);
        var text = prefix.Trim();
        if (text.Length == 0)
        {
            return null;
        }

        bool Matches(ObjectRowViewModel? row) =>
            row is { IsPlaceholder: false } && valueOf(row) is { } value
            && System.Globalization.CultureInfo.InvariantCulture.CompareInfo.IsPrefix(value, text, System.Globalization.CompareOptions.IgnoreCase);

        var target = await SeekAsync(text).ConfigureAwait(true);
        var start = target ?? Count;
        var found = target is { } t && Matches(GetLoaded(t)) ? t : (int?)null;
        for (var i = start - 1; i >= 0 && i >= start - (MaxSeekBackPages * PageSize); i--)
        {
            await EnsureLoadedAsync(i).ConfigureAwait(true);
            if (_disposed || !Matches(GetLoaded(i)))
            {
                break;
            }

            found = i;
        }

        return found;
    }

    /// <summary>
    /// Re-reads the most recently shown pages and the count (live updates, own changes) without the old server context.
    /// When the count and the objects at the re-read positions are unchanged (an attribute changed - the common live
    /// update), the rows are updated in place and the view gets no Reset: a Reset regenerates every row container and
    /// takes the keyboard focus out of the list; the other cached pages are forgotten and read again when shown.
    /// Otherwise rows keep their identity by DN (updated in place) and the view gets one Reset followed by
    /// <see cref="Reloaded"/>. A list that trusts the DC asks the last window once more when only the count differs (the
    /// re-read windows hold the objects the list holds): an exact DC answers the same count again - objects were added or
    /// removed past the shown rows -, a DC whose counts are estimates need not (<see cref="ServerEstimates"/>).
    /// </summary>
    public async Task RefreshAsync()
    {
        int[] pages;
        int generation;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            generation = ++_generation;
            pages = [.. _shown.Order()];
            if (pages.Length == 0)
            {
                pages = [0];
            }

            _wanted.Clear();
        }

        var results = new List<(int Page, VirtualListPage Result)>(pages.Length);
        byte[]? context = null;
        var countsDiffer = false;
        try
        {
            foreach (var page in pages)
            {
                var result = await FetchAsync(new VirtualListRequest { Offset = page * PageSize, Count = PageSize, ContextId = context }).ConfigureAwait(true);
                context = result.ContextId ?? context;
                results.Add((page, result));
            }

            // The windows of one refresh are read one after the other in one server context: counts that differ among
            // them are estimates. A count that differs only from the list's is asked once more (see the summary).
            var (lastPage, last) = results[^1];
            countsDiffer = results.Any(r => r.Result.TotalCount != last.TotalCount);
            bool verify;
            lock (_gate)
            {
                verify = !countsDiffer && !_estimates && generation == _generation && last.TotalCount != _count && SameObjects(results, last.TotalCount);
            }

            if (verify)
            {
                var again = await FetchAsync(new VirtualListRequest { Offset = lastPage * PageSize, Count = PageSize, ContextId = context }).ConfigureAwait(true);
                context = again.ContextId ?? context;
                countsDiffer = again.TotalCount != last.TotalCount;
            }
        }
        catch
        {
            // The reads of the previous generation were dropped when the refresh started: rows still waiting for them
            // would stay "Loading…" without a Reset - they are asked for again.
            lock (_gate)
            {
                if (generation == _generation)
                {
                    WantPlaceholderPages();
                }
            }

            throw;
        }

        var reset = false;
        await _dispatcher.RunAsync(() =>
        {
            lock (_gate)
            {
                if (generation != _generation || _disposed)
                {
                    return;
                }

                _contextId = context ?? _contextId;
                foreach (var (page, result) in results)
                {
                    NoteEstimates(page * PageSize, result);
                }

                _estimates |= countsDiffer;

                // An exact DC's count is the count. An estimating DC's is not evidence of a change: the list keeps its
                // count unless the windows show where the list ends, or - when the objects moved - takes the new estimate.
                var aligned = results.Select(r => (r.Page, Result: Aligned(r.Page, r.Result))).ToList();
                var ended = false;
                var total = _estimates ? ObservedCount(results, _count, out ended) : results[^1].Result.TotalCount;
                if (_estimates && !SameObjects(aligned, total))
                {
                    _endKnown = false;
                    total = ObservedCount(results, results[^1].Result.TotalCount, out ended);
                }

                if (_estimates)
                {
                    _endKnown = ended || (_endKnown && total == _count);
                }

                _heldCounts.Clear();
                _heldCounts.Add(total);
                _countChanges = 0;
                if (CanUpdateInPlace(aligned, total))
                {
                    // Cached pages that were not re-read may be stale (a rename elsewhere moved rows there): the view no
                    // longer shows them (see MaxPlaceholders), so they are read again when shown - rows reused by DN.
                    DropPages(_pages.Keys.Except(aligned.Select(r => r.Page)).ToList());
                    foreach (var (page, result) in aligned)
                    {
                        if (_pages.TryGetValue(page, out var rows))
                        {
                            for (var i = 0; i < rows.Length; i++)
                            {
                                rows[i].Update(result.Items[i]);
                            }

                            Touch(page);
                        }
                        else if (result.Items.Count > 0 && page * PageSize < _count)
                        {
                            StoreAndReplacePlaceholders(page, result.Items);
                        }
                    }

                    WantPlaceholderPages();
                    return;
                }

                DropAll(total);
                foreach (var (page, result) in aligned)
                {
                    // An exact DC answers a window past the end (the list shrank) elsewhere; an estimating DC's window is
                    // the answer to the offset asked (the count already ends the list before a window past its end).
                    var start = page * PageSize;
                    if (start < _count && result.Items.Count > 0 && (_estimates || (result.Offset == start && result.TotalCount == _count)))
                    {
                        StorePage(page, result.Items);
                    }
                }

                RaiseReset();
                reset = true;
            }
        }).ConfigureAwait(true);
        if (reset)
        {
            Reloaded?.Invoke(this, EventArgs.Empty);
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
            _generation++;
            _wanted.Clear();
        }

        _lifetime.Cancel();
    }

    /// <summary>The loaded row or the handed-out placeholder at <paramref name="index"/>, without queueing anything.</summary>
    private ObjectRowViewModel? Peek(int index)
    {
        lock (_gate)
        {
            return GetLoaded(index) ?? (_placeholders.TryGetValue(index, out var placeholder) ? placeholder : null);
        }
    }

    private void Shown(int page)
    {
        if (_shown.Count > 0 && _shown[^1] == page)
        {
            return;
        }

        _shown.Remove(page);
        _shown.Add(page);
        if (_shown.Count > RefreshPages)
        {
            _shown.RemoveAt(0);
        }
    }

    /// <summary>
    /// Forgets the placeholders of pages that are neither <paramref name="current"/>, recently shown nor pending (see
    /// <see cref="MaxPlaceholders"/>); at most (1 + shown + pending) pages of placeholders remain.
    /// </summary>
    private void ForgetPlaceholders(int current)
    {
        var stale = _placeholders
            .Where(p => p.Key / PageSize is var page && page != current && !_shown.Contains(page) && !_wanted.Contains(page))
            .ToList();
        foreach (var (index, placeholder) in stale)
        {
            _placeholders.Remove(index);
            _placeholderIndexes.Remove(placeholder);
        }
    }

    private void Touch(int page)
    {
        if (_recentNodes.TryGetValue(page, out var node))
        {
            if (!ReferenceEquals(_recent.First, node))
            {
                _recent.Remove(node);
                _recent.AddFirst(node);
            }
        }
        else
        {
            _recentNodes[page] = _recent.AddFirst(page);
        }
    }

    private void Want(int page)
    {
        if (_disposed)
        {
            return;
        }

        _wanted.Remove(page);
        _wanted.Add(page);
        if (_wanted.Count > MaxPendingPages)
        {
            _wanted.RemoveAt(0);
        }

        if (!_pumping)
        {
            _pumping = true;
            _pump = PumpAsync();
        }
    }

    private async Task PumpAsync()
    {
        // Leave the indexer (and the WPF layout pass that called it) before the first request.
        await Task.Yield();
        try
        {
            while (true)
            {
                int page, generation;
                lock (_gate)
                {
                    if (_disposed || _wanted.Count == 0)
                    {
                        _pumping = false;
                        return;
                    }

                    page = _wanted[^1];
                    _wanted.RemoveAt(_wanted.Count - 1);
                    if (_pages.ContainsKey(page))
                    {
                        continue;
                    }

                    generation = _generation;
                }

                await LoadPageAsync(page, generation, reportFailure: true).ConfigureAwait(true);
            }
        }
        catch
        {
            lock (_gate)
            {
                _pumping = false;
            }

            throw;
        }
    }

    /// <summary>Reads one page and applies it on the UI thread; returns the failure when it could not be read.</summary>
    private async Task<Exception?> LoadPageAsync(int page, int generation, bool reportFailure)
    {
        byte[]? context;
        lock (_gate)
        {
            context = _contextId;
        }

        VirtualListPage result;
        try
        {
            result = await FetchAsync(new VirtualListRequest { Offset = page * PageSize, Count = PageSize, ContextId = context }).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception ex) when (ex is DirectoryException or ObjectDisposedException or InvalidOperationException)
        {
            if (reportFailure && !_lifetime.IsCancellationRequested)
            {
                await _dispatcher.RunAsync(() => FetchFailed?.Invoke(this, ex)).ConfigureAwait(true);
            }

            return ex;
        }

        var reloaded = false;
        await _dispatcher.RunAsync(() =>
        {
            lock (_gate)
            {
                if (generation != _generation || _disposed)
                {
                    return;
                }

                _contextId = result.ContextId ?? _contextId;
                reloaded = ApplyPage(page, result);
            }
        }).ConfigureAwait(true);
        if (reloaded)
        {
            Reloaded?.Invoke(this, EventArgs.Empty);
        }

        return null;
    }

    /// <summary>
    /// One request through the list's fetch delegate (its session, so its DC). A request that fails while it carries the
    /// server context is sent once more without it: the server may have dropped the context (Samba keeps a few per
    /// connection and answers unavailableCriticalExtension for an older one; AD ignores a context it does not know).
    /// </summary>
    private async Task<VirtualListPage> FetchAsync(VirtualListRequest request)
    {
        try
        {
            return await _fetch(request, _lifetime.Token).ConfigureAwait(true);
        }
        catch (DirectoryException) when (request.ContextId is not null && !_lifetime.IsCancellationRequested)
        {
            return await _fetch(request with { ContextId = null }, _lifetime.Token).ConfigureAwait(true);
        }
    }

    /// <summary>Takes the window read for <paramref name="page"/> (UI thread, locked); true when the view got a Reset.</summary>
    private bool ApplyPage(int page, VirtualListPage result)
    {
        var start = page * PageSize;
        NoteEstimates(start, result);
        if (!_estimates && result.TotalCount != _count && !CountIsEstimate(result.TotalCount))
        {
            // The container changed on the server meanwhile: every cached position may be off.
            DropAll(result.TotalCount);
            if (result.Offset == start && result.Items.Count > 0)
            {
                StorePage(page, result.Items);
            }

            RaiseReset();
            return true;
        }

        if (!_estimates)
        {
            // An exact DC answers a window past the end (the list shrank meanwhile) elsewhere: nothing to store.
            if (result.Offset == start && !_pages.ContainsKey(page))
            {
                StoreAndReplacePlaceholders(page, result.Items);
            }

            return false;
        }

        // The DC estimates: the window is its answer to the offset asked, whatever position it reports; the count moves
        // only where the window shows the end of the list.
        var aligned = Aligned(page, result);
        var count = ObservedCount([(page, result)], _count, out var ended);
        _endKnown = ended || (_endKnown && count == _count);
        if (count != _count)
        {
            AdoptCount(count);
            if (start < _count && aligned.Items.Count > 0 && !_pages.ContainsKey(page))
            {
                StorePage(page, aligned.Items);
                ForgetPlaceholdersOf(page);
            }

            DropDuplicateTail();
            RaiseReset(keptPositions: true);
            return true;
        }

        if (start < _count && aligned.Items.Count > 0 && !_pages.ContainsKey(page))
        {
            StoreAndReplacePlaceholders(page, aligned.Items);
            if (DropDuplicateTail())
            {
                RaiseReset(keptPositions: true);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Evidence in a window itself that the DC estimates (<see cref="WindowsShowEstimates"/>): an exact DC starts a window
    /// asked at <paramref name="start"/> within its list right there and fills it up to the page size or to its count. A
    /// window that reports another position, or holds another number of entries, comes from a DC that estimates. Past the
    /// end of the list an exact DC answers elsewhere too, so such a window shows nothing.
    /// </summary>
    private void NoteEstimates(int start, VirtualListPage result)
    {
        if (!_windowEvidence && start < result.TotalCount
            && (result.Offset != start || result.Items.Count != Math.Min(PageSize, result.TotalCount - start)))
        {
            _estimates = _windowEvidence = true;
        }
    }

    /// <summary>
    /// A list that trusts the DC: is a count that differs from the list's an estimate rather than a content change? Yes
    /// when it is one the list held since it was read or refreshed (counts that go back and forth), or after
    /// <see cref="MaxCountChanges"/> changes - the list then takes the DC as estimating (<see cref="ServerEstimates"/>,
    /// not <see cref="WindowsShowEstimates"/>: objects added and removed meanwhile explain such counts too).
    /// </summary>
    private bool CountIsEstimate(int count)
    {
        if (_heldCounts.Contains(count) || _countChanges >= MaxCountChanges)
        {
            _estimates = true;
            return true;
        }

        _countChanges++;
        _heldCounts.Add(count);
        return false;
    }

    /// <summary>
    /// The count of an estimating DC's list after reading <paramref name="windows"/> (pages, ascending; their entries as
    /// the server answered). A window with fewer entries than asked ends the list (<paramref name="ended"/>): after its
    /// entries - counted from the row the list already holds when the window starts on one before the offset asked (see
    /// <see cref="CachedStartOf"/>) -, or, when it reports a position before the offset asked and the list holds none of
    /// its entries, where its reported entries end; never before the rows cached before it. A full window past
    /// <paramref name="current"/> extends the list to the server's estimate when that is larger. A full window that
    /// reaches or passes <paramref name="current"/> while the server's estimate ends before it - the estimate is too low -
    /// extends the list one row past the window, whose page is read when shown and shows where the list ends (an estimate
    /// lower than the real count does not hide the rest); not when a window already showed that the list ends at
    /// <paramref name="current"/>. Otherwise the count stays.
    /// </summary>
    private int ObservedCount(IEnumerable<(int Page, VirtualListPage Result)> windows, int current, out bool ended)
    {
        int? end = null;
        var atLeast = 0;
        var estimate = 0;
        foreach (var (page, result) in windows)
        {
            var start = page * PageSize;
            var items = result.Items.Count;
            if (items >= PageSize)
            {
                atLeast = Math.Max(atLeast, start + items);
                estimate = Math.Max(estimate, result.TotalCount);
            }
            else if (end is null)
            {
                end = CachedStartOf(start, result) is >= 0 and var from
                    ? Math.Max(LoadedEndBefore(page), from + items)
                    : items > 0 && result.Offset + items > start
                        ? start + items
                        : Math.Max(LoadedEndBefore(page), Math.Min(start, items == 0 ? start : result.Offset + items));
            }
        }

        ended = end is not null;
        if (end is { } last)
        {
            return Math.Max(last, atLeast);
        }

        if (atLeast == 0 || atLeast < current || (atLeast == current && (_endKnown || estimate >= atLeast)))
        {
            return current;
        }

        // The windows reach the count: the server's estimate when it promises more, else one row past them when even the
        // server's estimate ends before rows it returned (it is too low: the next page shows where the list ends).
        return estimate > atLeast ? estimate : estimate == atLeast ? atLeast : atLeast + 1;
    }

    /// <summary>
    /// Where a short window of an estimating DC really starts when its first entry is a row the list holds before
    /// <paramref name="start"/>, the offset asked: AD answers its last entry for an offset past the end, and a DC that
    /// positions approximately may start the window early. -1 otherwise (a full window is not placed by DN: see the
    /// remarks of the class).
    /// </summary>
    private int CachedStartOf(int start, VirtualListPage result) =>
        _estimates && result.Items.Count is > 0 and var items && items < PageSize
        && _indexByKey.TryGetValue(DnKey.For(result.Items[0].DistinguishedName), out var index) && index < start && GetLoaded(index) is not null
            ? index
            : -1;

    /// <summary>
    /// The window as the rows from the offset asked: without the entries of a short window that the list holds before
    /// the offset (see <see cref="CachedStartOf"/>); otherwise as answered.
    /// </summary>
    private VirtualListPage Aligned(int page, VirtualListPage result)
    {
        var start = page * PageSize;
        return CachedStartOf(start, result) is >= 0 and var from ? result with { Items = [.. result.Items.Skip(start - from)] } : result;
    }

    /// <summary>
    /// An estimating DC's list whose last row stands alone on the page past the others - AD's last entry for an offset
    /// past the end, read before the page that holds it: once that page is stored with the same row, the list ends
    /// before the lone one (it would be shown twice). True when the count changed (the caller raises the Reset).
    /// </summary>
    private bool DropDuplicateTail()
    {
        var last = _count - 1;
        if (last <= 0 || last % PageSize != 0 || !_pages.TryGetValue(last / PageSize, out var tail) || tail.Length != 1
            || !_indexByKey.TryGetValue(tail[0].Key, out var index) || index >= last || GetLoaded(index) is not { } held
            || !string.Equals(held.Key, tail[0].Key, StringComparison.Ordinal))
        {
            return false;
        }

        AdoptCount(last);
        _endKnown = true;
        return true;
    }

    /// <summary>The index after the last cached row of the pages before <paramref name="page"/> (0 when none is cached).</summary>
    private int LoadedEndBefore(int page) =>
        _pages.Where(p => p.Key < page).Select(p => (p.Key * PageSize) + p.Value.Length).DefaultIfEmpty(0).Max();

    /// <summary>
    /// Takes a count an estimating DC's windows showed: cached rows, placeholders and wishes past it are forgotten (a
    /// page that reaches past it is cut), the others stay - the view reads them from the cache after the Reset.
    /// </summary>
    private void AdoptCount(int count)
    {
        _count = Math.Max(0, count);
        foreach (var (page, rows) in _pages.Where(p => (p.Key * PageSize) + p.Value.Length > _count).ToList())
        {
            var keep = Math.Max(0, _count - (page * PageSize));
            if (keep == 0)
            {
                DropPages([page]);
                continue;
            }

            _pages[page] = rows[..keep];
            var start = page * PageSize;
            for (var i = keep; i < rows.Length; i++)
            {
                if (_indexByKey.TryGetValue(rows[i].Key, out var index) && index == start + i)
                {
                    _indexByKey.Remove(rows[i].Key);
                }
            }

            Release(rows[keep..]);
        }

        foreach (var index in _placeholders.Keys.Where(i => i >= _count).ToList())
        {
            _placeholderIndexes.Remove(_placeholders[index]);
            _placeholders.Remove(index);
        }

        _wanted.RemoveAll(p => p * PageSize >= _count);
        _shown.RemoveAll(p => p * PageSize >= _count);
    }

    /// <summary>Forgets the placeholders of a page that was stored without Replace notifications (a Reset follows).</summary>
    private void ForgetPlaceholdersOf(int page)
    {
        var start = page * PageSize;
        foreach (var index in _placeholders.Keys.Where(i => i >= start && i < start + PageSize).ToList())
        {
            _placeholderIndexes.Remove(_placeholders[index]);
            _placeholders.Remove(index);
        }
    }

    /// <summary>Index of a loaded row by its DN key, or -1.</summary>
    private int IndexOfKey(string key)
    {
        lock (_gate)
        {
            return _indexByKey.TryGetValue(key, out var index) && GetLoaded(index) is not null ? index : -1;
        }
    }

    /// <summary>Stores a page that was not cached and replaces its handed-out placeholders (one Replace each).</summary>
    private void StoreAndReplacePlaceholders(int page, IReadOnlyList<DirectoryObject> items)
    {
        var start = page * PageSize;
        var rows = StorePage(page, items);
        var replaced = false;
        for (var i = 0; i < rows.Length; i++)
        {
            if (_placeholders.Remove(start + i, out var placeholder))
            {
                _placeholderIndexes.Remove(placeholder);
                CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace, rows[i], placeholder, start + i));
                replaced = true;
            }
        }

        if (replaced)
        {
            PlaceholdersReplaced?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// True when a refresh changed no position: the same count, every cached page among the re-read ones holding the same
    /// objects in the same order (only attribute values may differ) and - for a DC that answers exactly - every re-read
    /// window where it was asked for with the same count (an estimating DC's numbers are no evidence of a change).
    /// </summary>
    private bool CanUpdateInPlace(List<(int Page, VirtualListPage Result)> results, int total)
    {
        if (total != _count)
        {
            return false;
        }

        if (!_estimates && results.Any(r => r.Result.TotalCount != total || r.Result.Offset != r.Page * PageSize))
        {
            return false;
        }

        return SameObjects(results, total);
    }

    /// <summary>True when every cached page among the re-read ones holds the objects of its window, in order.</summary>
    private bool SameObjects(List<(int Page, VirtualListPage Result)> results, int total)
    {
        foreach (var (page, result) in results)
        {
            if (!_pages.TryGetValue(page, out var rows))
            {
                continue;
            }

            var start = page * PageSize;
            if (rows.Length != Math.Min(result.Items.Count, Math.Max(0, total - start)))
            {
                return false;
            }

            for (var i = 0; i < rows.Length; i++)
            {
                if (!string.Equals(rows[i].Key, DnKey.For(result.Items[i].DistinguishedName), StringComparison.Ordinal))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Queues the pages whose placeholders are handed out but which are not cached (nothing reads them otherwise).</summary>
    private void WantPlaceholderPages()
    {
        foreach (var page in _placeholders.Keys.Select(i => i / PageSize).Distinct().Where(p => !_pages.ContainsKey(p)).Order().ToList())
        {
            Want(page);
        }
    }

    private ObjectRowViewModel[] StorePage(int page, IReadOnlyList<DirectoryObject> items)
    {
        var start = page * PageSize;
        var length = Math.Min(items.Count, Math.Max(0, _count - start));
        var rows = new ObjectRowViewModel[length];
        for (var i = 0; i < length; i++)
        {
            var obj = items[i];
            var key = DnKey.For(obj.DistinguishedName);
            if (_reuse.Remove(key, out var existing) || TakeReleased(key, out existing))
            {
                existing.Update(obj);
                rows[i] = existing;
            }
            else
            {
                rows[i] = _createRow(obj);
            }

            _indexByKey[rows[i].Key] = start + i;
            _lastIndex.AddOrUpdate(rows[i], new StrongBox<int>(start + i));
        }

        _pages[page] = rows;
        Touch(page);
        Evict(page);
        return rows;
    }

    /// <summary>Drops the least recently shown pages beyond <see cref="MaxCachedPages"/> (never <paramref name="keep"/>).</summary>
    private void Evict(int keep)
    {
        while (_pages.Count > MaxCachedPages && _recent.Last is { } last)
        {
            var page = last.Value;
            _recent.RemoveLast();
            _recentNodes.Remove(page);
            if (page == keep)
            {
                _recentNodes[page] = _recent.AddFirst(page);
                continue;
            }

            if (_pages.Remove(page, out var rows))
            {
                var start = page * PageSize;
                for (var i = 0; i < rows.Length; i++)
                {
                    if (_indexByKey.TryGetValue(rows[i].Key, out var index) && index == start + i)
                    {
                        _indexByKey.Remove(rows[i].Key);
                    }
                }

                Release(rows);
            }
        }
    }

    /// <summary>Remembers rows that leave the cache, weakly (see <see cref="_released"/>).</summary>
    private void Release(IEnumerable<ObjectRowViewModel> rows)
    {
        foreach (var row in rows)
        {
            _released[row.Key] = new WeakReference<ObjectRowViewModel>(row);
        }

        // Entries of rows nobody holds any more are dropped once there are more than the cache could show.
        if (_released.Count > 2 * MaxCachedPages * PageSize)
        {
            foreach (var key in _released.Where(e => !e.Value.TryGetTarget(out _)).Select(e => e.Key).ToList())
            {
                _released.Remove(key);
            }
        }
    }

    private bool TakeReleased(string key, out ObjectRowViewModel row)
    {
        if (_released.Remove(key, out var weak) && weak.TryGetTarget(out var target))
        {
            row = target;
            return true;
        }

        row = null!;
        return false;
    }

    /// <summary>Forgets some cached pages without a notification (their rows stay reusable by DN).</summary>
    private void DropPages(IReadOnlyList<int> pages)
    {
        if (pages.Count == 0)
        {
            return;
        }

        var reuse = new Dictionary<string, ObjectRowViewModel>(StringComparer.Ordinal);
        foreach (var page in pages)
        {
            if (!_pages.Remove(page, out var rows))
            {
                continue;
            }

            if (_recentNodes.Remove(page, out var node))
            {
                _recent.Remove(node);
            }

            var start = page * PageSize;
            for (var i = 0; i < rows.Length; i++)
            {
                reuse[rows[i].Key] = rows[i];
                if (_indexByKey.TryGetValue(rows[i].Key, out var index) && index == start + i)
                {
                    _indexByKey.Remove(rows[i].Key);
                }
            }
        }

        Release(_reuse.Values.Where(r => !reuse.ContainsKey(r.Key)));
        _reuse = reuse;
    }

    /// <summary>Forgets every cached page and placeholder (their rows stay reusable by DN) and takes the new count.</summary>
    private void DropAll(int count)
    {
        var reuse = new Dictionary<string, ObjectRowViewModel>(StringComparer.Ordinal);
        foreach (var row in _pages.Values.SelectMany(r => r))
        {
            reuse[row.Key] = row;
        }

        Release(_reuse.Values.Where(r => !reuse.ContainsKey(r.Key)));
        _reuse = reuse;
        _pages.Clear();
        _recent.Clear();
        _recentNodes.Clear();
        _indexByKey.Clear();
        _placeholders.Clear();
        _placeholderIndexes.Clear();
        _wanted.Clear();
        _count = Math.Max(0, count);
    }

    /// <param name="keptPositions">Only the count at the end changed: every cached row kept its index (<see cref="ResetKeptPositions"/>).</param>
    private void RaiseReset(bool keptPositions = false)
    {
        _resetKeptPositions = keptPositions;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Count)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }

    private Task RaiseReloadedAsync() => _dispatcher.RunAsync(() =>
    {
        lock (_gate)
        {
            RaiseReset();
        }

        Reloaded?.Invoke(this, EventArgs.Empty);
    });
}
