using System.Collections;
using System.ComponentModel;
using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using SortKey = AdMng.Core.Directory.SortKey;

namespace AdMng.Presentation.Lists;

/// <summary>
/// Virtual mode of very large containers (docs/dev/phase1-navigation.md): a container listing whose streamed rows reach
/// <see cref="VirtualThreshold"/> switches to a server sorted virtual list (VLV, <see cref="VirtualRowList"/>) when the
/// DC serves one; otherwise it keeps streaming. The location is then remembered as large, so reloads (F5, sort, chips,
/// columns, quick filter on the server) use VLV right away until the operator navigates elsewhere.
/// </summary>
public sealed partial class ObjectListViewModel
{
    /// <summary>Streamed rows of a container at which the list asks the DC for a virtual list.</summary>
    internal const int DefaultVirtualThreshold = 5000;

    private static readonly TimeSpan ServerFilterDelay = TimeSpan.FromMilliseconds(400);

    // Multi-selections up to this size get the rows of their replaced placeholders (the view's selection is a list:
    // a range selection over a whole huge container is not searched once per arriving row).
    private const int MaxReselectedPlaceholders = 1000;

    private VirtualRowList? _virtualRows;

    // The session the virtual list reads its pages through (one DC per session).
    private IDirectorySession? _virtualSession;

    // A session whose DC showed in a window that its VLV numbers are estimates: the next virtual list of it knows from the
    // start (VirtualRowList.WindowsShowEstimates; counts alone do not mark the session).
    private IDirectorySession? _estimatingSession;

    // The locate the operator asked for (SelectAfterLoad, NavigateAsync with a DN): its key (the very string of
    // _pendingSelectionKey) and DN. When the virtual list cannot find it, the status line says so.
    private (string Key, string Dn)? _locateRequest;
    private Debouncer? _serverFilter;
    private List<string>? _virtualSelection;

    // Type-to-find requests: only the newest one selects (an older, shorter prefix may be answered last).
    private int _findRequest;

    // Selected placeholders whose page arrived (Replace): their rows are selected once all handlers saw the Replace.
    private List<(ObjectRowViewModel Placeholder, ObjectRowViewModel Row)>? _replacedSelection;

    // The shown location is large: loads use VLV. Reset when another location is shown.
    private bool _virtualLocation;

    // Sort attribute the DC refused a virtual list for (this location): such loads stream.
    private string? _virtualRefusedSort;

    /// <summary>Streamed rows at which a container switches to the virtual mode (5000; tests lower it).</summary>
    public int VirtualThreshold { get; set; } = DefaultVirtualThreshold;

    /// <summary>Rows per VLV request.</summary>
    public int VirtualPageSize { get; set; } = VirtualRowList.DefaultPageSize;

    /// <summary>Pages a virtual list keeps in memory.</summary>
    public int VirtualMaxCachedPages { get; set; } = VirtualRowList.DefaultMaxCachedPages;

    /// <summary>True while the list shows a very large container as a server sorted virtual list (VLV).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Rows), nameof(StatusText), nameof(IsFullyLoaded), nameof(QuickFilterStatus))]
    public partial bool IsVirtual { get; private set; }

    /// <summary>
    /// What the view shows: <see cref="Items"/>, or the data-virtualized <see cref="VirtualRows"/> in the virtual mode.
    /// Both raise collection and <c>Count</c> notifications.
    /// </summary>
    public IList Rows => (IList?)_virtualRows ?? Items;

    /// <summary>The virtual list of the virtual mode (null otherwise).</summary>
    public VirtualRowList? VirtualRows => _virtualRows;

    /// <summary>
    /// Type-to-find of the virtual mode: positions on the first row whose value of the sort column starts with
    /// <paramref name="prefix"/> (VLV seek, like a phone book) and selects it. False when nothing matches or the list is
    /// not virtual (the view's own text search covers loaded lists). A newer call supersedes a running one: the older one
    /// then returns false without selecting (typed characters arrive faster than the DC answers).
    /// </summary>
    public async Task<bool> FindByPrefixAsync(string prefix)
    {
        var request = ++_findRequest;
        if (_virtualRows is not { } rows || string.IsNullOrWhiteSpace(prefix) || _lastSearch?.Sort is not { } sort)
        {
            return false;
        }

        int? index;
        try
        {
            // The sort column like a phone book: the server seeks, the rows before the target are checked too.
            index = await rows.FindPrefixAsync(prefix, row => SortValue(row, sort.Attribute)).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is DirectoryException or OperationCanceledException or ObjectDisposedException)
        {
            return false;
        }

        if (request != _findRequest || !ReferenceEquals(rows, _virtualRows) || index is not { } match || rows.GetLoaded(match) is not { } row)
        {
            return false;
        }

        SelectVirtual(row);
        return true;
    }

    private static string? SortValue(ObjectRowViewModel row, string attribute) => SortValue(row.Object, attribute);

    private static string? SortValue(DirectoryObject obj, string attribute) =>
        string.Equals(attribute, Attr.Name, StringComparison.OrdinalIgnoreCase) ? obj.Name : obj.GetString(attribute);

    /// <summary>The object's value of the sort column is <paramref name="value"/> (as the server compares: ignoring case).</summary>
    private static bool SameSortValue(DirectoryObject obj, string attribute, string value) =>
        SortValue(obj, attribute) is { } own && CultureInfo.InvariantCulture.CompareInfo.Compare(own, value, CompareOptions.IgnoreCase) == 0;

    /// <summary>The location may become a virtual list: a one-level container listing without client-side post filter.</summary>
    private bool CanVirtualize(ListLocation location, IDirectorySession session) =>
        location.Kind == ListLocationKind.Container
        && location.Scope == SearchScope.OneLevel
        && location.PostFilter == ListPostFilter.None
        && !ChipsRequireLockedPostFilter
        && _clientPlan is null
        && (session.Info.SupportedControls.Count == 0 || session.Info.Supports(LdapControls.VirtualListView));

    /// <summary>The search of a virtual list: the list's search with the server sort (current sort column, else name).</summary>
    private DirectorySearch VirtualSearch(DirectorySearch search)
    {
        var sort = _serverSort
            ?? (_localSortAttribute is { } local && ColumnSets.IsServerSortable(local) ? new SortKey(local, _localSortDescending) : null)
            ?? new SortKey(Attr.Name);
        return search with
        {
            Sort = sort,
            SizeLimit = 0,
            Attributes = [.. search.Attributes.Append(sort.Attribute).Distinct(StringComparer.OrdinalIgnoreCase)],
        };
    }

    private bool IsVirtualRefused(DirectorySearch search) =>
        _virtualRefusedSort is { } refused && string.Equals(refused, search.Sort?.Attribute, StringComparison.OrdinalIgnoreCase);

    /// <summary>The quick filter of a large location runs on the server (rows that are not loaded cannot be filtered).</summary>
    private string? ServerTextFilter()
    {
        var text = QuickFilterText.Trim();
        return !_virtualLocation || text.Length == 0
            ? null
            : LdapFilter.Or(
                LdapFilter.Contains(Attr.Name, text),
                LdapFilter.Contains(Attr.DisplayName, text),
                LdapFilter.Contains(Attr.SamAccountName, text),
                LdapFilter.Contains(Attr.Description, text));
    }

    /// <summary>
    /// Loads a known large location as a virtual list directly (no streaming). False when the DC refused it (the caller
    /// streams); the refusal is remembered for this sort.
    /// </summary>
    private async Task<bool> TryShowVirtualAsync(IDirectorySession session, DirectorySearch search, RowContext context, int generation, CancellationToken token)
    {
        VirtualListPage first;
        try
        {
            first = await Task.Run(
                () => session.GetVirtualListPageAsync(search, new VirtualListRequest { Count = VirtualPageSize }, token),
                token).ConfigureAwait(true);
        }
        catch (DirectoryException)
        {
            _virtualRefusedSort = search.Sort?.Attribute;
            return false;
        }

        if (generation != _generation || token.IsCancellationRequested)
        {
            return false;
        }

        ShowVirtual(session, search, first, context);
        return true;
    }

    /// <summary>
    /// Called by the stream (background thread) when a container reached <see cref="VirtualThreshold"/>: asks the DC for
    /// the first window of the virtual list and switches to it. False keeps the stream going.
    /// </summary>
    private async Task<bool> ProbeVirtualAsync(IDirectorySession session, DirectorySearch search, RowContext context, int generation, CancellationToken token)
    {
        VirtualListPage first;
        try
        {
            first = await session.GetVirtualListPageAsync(search, new VirtualListRequest { Count = VirtualPageSize }, token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DirectoryException or NotSupportedException)
        {
            await _services.Dispatcher.InvokeAsync(() =>
            {
                if (generation == _generation)
                {
                    _virtualRefusedSort = search.Sort?.Attribute;
                }
            }).ConfigureAwait(false);
            return false;
        }

        var switched = false;
        await _services.Dispatcher.InvokeAsync(() =>
        {
            if (generation == _generation && !token.IsCancellationRequested)
            {
                ShowVirtual(session, search, first, context);
                switched = true;
            }
        }).ConfigureAwait(false);
        return switched;
    }

    /// <summary>Switches the list to the virtual mode (UI thread): the streamed rows are dropped.</summary>
    private void ShowVirtual(IDirectorySession session, DirectorySearch search, VirtualListPage first, RowContext context)
    {
        var selected = _pendingSelectionKey ?? (SelectedItem is { IsPlaceholder: false } row ? row.Key : null);
        DisposeVirtual();
        ClearRows();
        _virtualLocation = true;
        _serverSort = search.Sort;
        _localSortAttribute = null;
        SetSortIndicator(search.Sort?.Attribute, search.Sort?.Descending ?? false);
        _lastSearch = search;
        var rows = new VirtualRowList(
            first,
            VirtualPageSize,
            (request, ct) => Task.Run(() => session.GetVirtualListPageAsync(search, request, ct), ct),
            obj => new ObjectRowViewModel(obj, _rowContext ?? context),
            () => ObjectRowViewModel.CreatePlaceholder(_rowContext ?? context),
            _services.Dispatcher,
            VirtualMaxCachedPages,
            serverEstimates: ReferenceEquals(_estimatingSession, session),
            sortValue: search.Sort is { } sort ? obj => SortValue(obj, sort.Attribute) : null);
        rows.PropertyChanged += OnVirtualRowsPropertyChanged;
        rows.CollectionChanged += OnVirtualRowsCollectionChanged;
        rows.FetchFailed += OnVirtualFetchFailed;
        rows.Reloaded += OnVirtualReloaded;
        rows.PlaceholdersReplaced += OnVirtualPlaceholdersReplaced;
        _virtualRows = rows;
        _virtualSession = session;
        IsVirtual = true;
        LoadedCount = rows.Count;
        OnPropertyChanged(nameof(TotalCount));
        _pendingSelectionKey = selected;
    }

    /// <summary>Leaves the virtual mode (a new load, disposal).</summary>
    private void DisposeVirtual()
    {
        if (_virtualRows is not { } rows)
        {
            return;
        }

        if (rows.WindowsShowEstimates)
        {
            _estimatingSession = _virtualSession;
        }

        rows.PropertyChanged -= OnVirtualRowsPropertyChanged;
        rows.CollectionChanged -= OnVirtualRowsCollectionChanged;
        rows.FetchFailed -= OnVirtualFetchFailed;
        rows.Reloaded -= OnVirtualReloaded;
        rows.PlaceholdersReplaced -= OnVirtualPlaceholdersReplaced;
        rows.Dispose();
        _virtualRows = null;
        _virtualSession = null;
        _virtualSelection = null;
        _replacedSelection = null;
        IsVirtual = false;
    }

    /// <summary>
    /// Re-reads the shown pages and the count of the virtual list (live updates, own changes), then selects the pending
    /// object - also one whose locate this refresh superseded, and also when the refresh failed.
    /// </summary>
    private async Task RefreshVirtualAsync()
    {
        if (_virtualRows is not { } rows)
        {
            return;
        }

        var refreshed = true;
        try
        {
            await rows.RefreshAsync().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is DirectoryException or OperationCanceledException or ObjectDisposedException)
        {
            // The rows stay as they were; F5 shows the current state.
            refreshed = false;
        }

        if (!ReferenceEquals(rows, _virtualRows))
        {
            return;
        }

        if (refreshed)
        {
            LoadedAt = _services.Time.GetLocalNow();
        }

        await SelectPendingVirtualAsync().ConfigureAwait(true);
    }

    /// <summary>Changes made by this application in a virtual list: one refresh of the shown pages when any concerns it.</summary>
    private async Task HandleVirtualChangesAsync(IReadOnlyList<DirectoryChange> changes, string baseDn)
    {
        var affected = false;
        foreach (var change in changes)
        {
            var listed = IsInScope(change.DistinguishedName, baseDn, SearchScope.OneLevel);
            var movedIn = change.Kind == DirectoryChangeKind.Moved && IsInScope(change.CurrentDistinguishedName, baseDn, SearchScope.OneLevel);
            affected |= listed || movedIn;
            if (change.Kind == DirectoryChangeKind.Moved && movedIn && SelectedItem is { IsPlaceholder: false } selected
                && selected.Key == DnKey.For(change.DistinguishedName))
            {
                // Renamed in place (F2): keep the object selected under its new DN (its position changed with the name).
                _pendingSelectionKey = DnKey.For(change.CurrentDistinguishedName);
            }
        }

        if (affected)
        {
            await RefreshVirtualAsync().ConfigureAwait(true);
        }
    }

    /// <summary>
    /// Selects the pending object (locate, new object, renamed selection) in the virtual list. One attempt: an object that
    /// cannot be found (deleted, moved out) is not sought again on every later refresh - each attempt costs a seek and a
    /// few page reads. When the operator asked for the object (<see cref="SelectAfterLoad"/>, a navigation to an object)
    /// and it is not found, the status line says so; a read that failed shows the read error instead (as a page that
    /// cannot be read does). A locate a refresh superseded (it started while the seek or a page read was on its way) stays
    /// pending: the refresh selects it when it ends (<see cref="RefreshVirtualAsync"/>).
    /// </summary>
    /// <param name="scroll">Scroll the object into view (false: a selection restored after a Reset that kept every position).</param>
    private async Task SelectPendingVirtualAsync(bool scroll = true)
    {
        if (_pendingSelectionKey is not { } key || _virtualRows is not { } rows)
        {
            return;
        }

        var asked = _locateRequest is { } request && ReferenceEquals(request.Key, key) ? request.Dn : null;
        var (outcome, failure) = await LocateVirtualAsync(rows, key, scroll).ConfigureAwait(true);
        if (!ReferenceEquals(rows, _virtualRows) || outcome == VirtualLocate.Superseded)
        {
            return;
        }

        if (ReferenceEquals(_pendingSelectionKey, key))
        {
            _pendingSelectionKey = null;
        }

        var found = outcome == VirtualLocate.Found;
        if (found && Status.Current.Log.Key is L.ListStatus.NotFoundInList or L.ListStatus.NotLocatedInList)
        {
            // Another attempt for the same object (the selection restored after a Reset) found it after all.
            Status.Clear();
        }

        if (failure is not null)
        {
            OnVirtualFetchFailed(rows, failure);
        }

        if (asked is null || _locateRequest is not { } current || !ReferenceEquals(current.Key, key))
        {
            return;
        }

        _locateRequest = null;
        if (outcome is VirtualLocate.NotFound or VirtualLocate.NotSearched && SelectedItem?.Key != key && ReferenceEquals(_virtualSession, _session()))
        {
            ShowNotFoundInList(asked, searched: outcome == VirtualLocate.NotFound);
        }
    }

    /// <summary>
    /// Finds an object in the virtual list by DN: loaded rows first, else a seek on its sort value (the RDN value for
    /// <c>name</c>, otherwise read from the DC). The seek loads the row it positioned on and looks for it around the
    /// DC's estimate of its position; the object is that row, one of the rows after it (equal sort values) or just before
    /// it (a server whose comparison differs from the seek's case), so the seek's page and its neighbours are searched by
    /// DN - and, while the last row read still has the object's value (a run of equal values: a department, a
    /// description), up to <see cref="VirtualRowList.MaxSeekBackPages"/> pages after them. On a DC whose numbers are
    /// estimates (<see cref="VirtualRowList.ServerEstimates"/>) an object that is on none of them - it lies where two
    /// windows of a DC that positions them approximately meet - is placed by one window anchored on it
    /// (<see cref="VirtualRowList.AnchorAsync"/>). The object is not in the list (<see cref="VirtualLocate.NotFound"/>)
    /// only when the search covered every row that shares its value: no row follows the value, or the rows read go on
    /// past the value's run or reach the end of the list (on an estimating DC the anchored window's rows - the pages read
    /// by offset may skip rows anywhere). An object without a value in the sort column, or deeper in a run than the
    /// search reads, is
    /// <see cref="VirtualLocate.NotSearched"/>. At most the seek and a few page reads, never one request per row; a page
    /// that cannot be read ends the search (<see cref="VirtualLocate.Failed"/> with its error), and so does a refresh that
    /// starts meanwhile (<see cref="VirtualLocate.Superseded"/>: it drops the reads of the older generation).
    /// </summary>
    private async Task<(VirtualLocate Outcome, DirectoryException? Failure)> LocateVirtualAsync(VirtualRowList rows, string key, bool scroll)
    {
        if (LoadedRow(rows, key) is { } known)
        {
            SelectVirtual(known, scroll);
            return (VirtualLocate.Found, null);
        }

        if (_lastSearch?.Sort is not { } sort || _session() is not { } session || !DistinguishedName.TryParse(key, out var dn) || dn.IsRoot)
        {
            return (VirtualLocate.NotFound, null);
        }

        var generation = rows.Generation;
        var outcome = VirtualLocate.NotFound;
        try
        {
            string? value;
            if (string.Equals(sort.Attribute, Attr.Name, StringComparison.OrdinalIgnoreCase))
            {
                value = dn.Name;
            }
            else if (await Task.Run(() => session.GetAsync(key, [sort.Attribute], CancellationToken.None)).ConfigureAwait(true) is { } read)
            {
                value = read.GetString(sort.Attribute);
            }
            else
            {
                // The object is gone: not in the list either.
                return (rows.Generation != generation ? VirtualLocate.Superseded : VirtualLocate.NotFound, null);
            }

            if (string.IsNullOrEmpty(value))
            {
                // No value in the sort column: nothing to seek (where the server sorts such objects is its own choice).
                return (rows.Generation != generation ? VirtualLocate.Superseded : VirtualLocate.NotSearched, null);
            }

            bool SameValue(ObjectRowViewModel? row) => row is { IsPlaceholder: false } && SameSortValue(row.Object, sort.Attribute, value);

            // After the page was read: its last row still has the value and more rows follow (the run may go on).
            bool RunGoesOnAfter(int read) =>
                (read + 1) * rows.PageSize < rows.Count
                && (rows.GetLoaded(((read + 1) * rows.PageSize) - 1) is not { } last || SameValue(last));

            if (await rows.SeekAsync(value).ConfigureAwait(true) is { } target)
            {
                var page = target / rows.PageSize;
                var searched = true;
                var goesOn = false;
                foreach (var next in new[] { page, page + 1, page - 1 })
                {
                    if (!ReferenceEquals(rows, _virtualRows))
                    {
                        return (VirtualLocate.NotFound, null);
                    }

                    if (LoadedRow(rows, key) is { } row)
                    {
                        SelectVirtual(row, scroll);
                        return (VirtualLocate.Found, null);
                    }

                    var start = next * rows.PageSize;
                    if (next < 0 || start >= rows.Count)
                    {
                        continue;
                    }

                    await rows.EnsureLoadedAsync(start, throwOnFailure: true).ConfigureAwait(true);
                    if (rows.GetLoaded(start) is null)
                    {
                        searched = false;
                        break;
                    }

                    goesOn = next == page + 1 ? RunGoesOnAfter(next) : goesOn;
                }

                if (ReferenceEquals(rows, _virtualRows) && LoadedRow(rows, key) is { } match)
                {
                    SelectVirtual(match, scroll);
                    return (VirtualLocate.Found, null);
                }

                // Equal sort values: the object may lie further into the run of rows that share its value - the pages
                // after are read while the last row read still has it (a bounded number). The run ends where a row with
                // another value follows, or at the end of the list.
                for (var (walked, furthest) = (0, page + 1); searched && goesOn && walked < VirtualRowList.MaxSeekBackPages; walked++)
                {
                    furthest++;
                    await rows.EnsureLoadedAsync(furthest * rows.PageSize, throwOnFailure: true).ConfigureAwait(true);
                    if (!ReferenceEquals(rows, _virtualRows))
                    {
                        return (VirtualLocate.NotFound, null);
                    }

                    if (LoadedRow(rows, key) is { } row)
                    {
                        SelectVirtual(row, scroll);
                        return (VirtualLocate.Found, null);
                    }

                    goesOn = RunGoesOnAfter(furthest);
                }

                if (searched && goesOn)
                {
                    outcome = VirtualLocate.NotSearched;
                }

                // A DC that positions offset windows approximately may leave the object between two pages: one window
                // anchored on it puts it where the server reports it (an exact DC's pages hold every object). Its answer
                // holds the value's run from its first entry on, a page of it: the object is not in the list only when
                // the run ends within it (or the list does) - the pages read by offset may skip rows anywhere.
                if (ReferenceEquals(rows, _virtualRows) && rows.Generation == generation && rows.ServerEstimates)
                {
                    var (anchored, answer) = await rows.AnchorAsync(value, key).ConfigureAwait(true);
                    if (anchored is { } index && ReferenceEquals(rows, _virtualRows) && rows.GetLoaded(index) is { } placed
                        && string.Equals(placed.Key, key, StringComparison.Ordinal))
                    {
                        SelectVirtual(placed, scroll);
                        return (VirtualLocate.Found, null);
                    }

                    var run = answer.Select((entry, i) => (Entry: entry, Index: i)).FirstOrDefault(e => SameSortValue(e.Entry, sort.Attribute, value));
                    outcome = run.Entry is null || answer.Count - run.Index < rows.PageSize || !SameSortValue(answer[^1], sort.Attribute, value)
                        ? VirtualLocate.NotFound
                        : VirtualLocate.NotSearched;
                }
            }
        }
        catch (DirectoryException ex)
        {
            return (VirtualLocate.Failed, ex);
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
            // The list or its session went away meanwhile: nothing to report.
            return (VirtualLocate.Failed, null);
        }

        return (rows.Generation != generation ? VirtualLocate.Superseded : outcome, null);
    }

    private static ObjectRowViewModel? LoadedRow(VirtualRowList rows, string key) =>
        rows.IndexOfDn(key) is >= 0 and var index ? rows.GetLoaded(index) : null;

    /// <summary>
    /// The object the operator asked for is not in the virtual list (as far as the DC's windows show), or - not
    /// <paramref name="searched"/> - the locate could not search every row it might be (no value in the sort column, or a
    /// long run of equal values): the status line says so without claiming that the object is not there.
    /// </summary>
    private void ShowNotFoundInList(string distinguishedName, bool searched = true)
    {
        if (_disposed)
        {
            return;
        }

        var l = _services.Localizer;
        var name = DistinguishedName.TryParse(distinguishedName, out var dn) ? dn.Name : distinguishedName;
        if (!searched)
        {
            Status.Show(PageStatus.Attention(
                l.Format(L.ListStatus.NotLocatedInList, name, Title, HeaderFor(_lastSearch?.Sort?.Attribute ?? Attr.Name)),
                new PageStatusLog(L.ListStatus.NotLocatedInList)));
            return;
        }

        Status.Show(PageStatus.Attention(
            l.Format(L.ListStatus.NotFoundInList, name, Title),
            new PageStatusLog(L.ListStatus.NotFoundInList),
            new PageStatusAction(l[L.Commands.Refresh], RefreshCommand)));
    }

    private void SelectVirtual(ObjectRowViewModel row, bool scroll = true)
    {
        SelectedItem = row;
        if (scroll)
        {
            ScrollIntoViewRequested?.Invoke(this, row);
        }
    }

    private string VirtualStatusText()
    {
        var l = _services.Localizer;
        var sort = _lastSearch?.Sort?.Attribute ?? Attr.Name;
        var time = LoadedAt?.ToString("T", l.Culture) ?? string.Empty;
        return l.Format(L.ListVirtual.Summary, LoadedCount.ToString("N0", l.Culture), HeaderFor(sort), time);
    }

    /// <summary>
    /// The read of the quick filter text on a large location: waits for the typing to pause, then loads (tests await it);
    /// completes at once when a newer text or the location's own read superseded it.
    /// </summary>
    internal Task ServerFilterRun { get; private set; } = Task.CompletedTask;

    /// <summary>The quick filter text changed on a large location: reload with the text as a server filter (debounced).</summary>
    private void ScheduleServerFilter()
    {
        _serverFilter ??= new Debouncer(_services.Time, ServerFilterDelay);
        ServerFilterRun = _serverFilter.RunAsync(_ => LoadAsync());
        ServerFilterRun.Forget();
    }

    private void OnVirtualRowsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is VirtualRowList rows && ReferenceEquals(rows, _virtualRows) && e.PropertyName == nameof(VirtualRowList.Count))
        {
            LoadedCount = rows.Count;
            OnPropertyChanged(nameof(QuickFilterStatus));
        }
    }

    private void OnVirtualRowsCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        if (!ReferenceEquals(sender, _virtualRows))
        {
            return;
        }

        // A Reset may drop the view's selection: remember it (by DN) to restore it after the reload.
        if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset)
        {
            _virtualSelection ??= [.. SelectionKeys()];
        }

        // A selected placeholder is swapped out (End / PageDown onto rows not read yet): the list control unselects it,
        // its row is selected instead once every handler has seen the Replace (this handler runs before the view's).
        else if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Replace
            && e.OldItems is [ObjectRowViewModel { IsPlaceholder: true } placeholder]
            && e.NewItems is [ObjectRowViewModel row]
            && (ReferenceEquals(SelectedItem, placeholder) || _selectedItems is { Count: <= MaxReselectedPlaceholders } selected && selected.Contains(placeholder)))
        {
            (_replacedSelection ??= []).Add((placeholder, row));
        }
    }

    /// <summary>Selects the rows of the selected placeholders a page just replaced (see <see cref="OnVirtualRowsCollectionChanged"/>).</summary>
    private void OnVirtualPlaceholdersReplaced(object? sender, EventArgs e)
    {
        if (!ReferenceEquals(sender, _virtualRows) || _replacedSelection is not { Count: > 0 } replaced)
        {
            return;
        }

        _replacedSelection = null;
        if (SelectedItem is null || replaced.Any(r => ReferenceEquals(r.Placeholder, SelectedItem)))
        {
            // Nothing else is selected any more (or no view unselected it): the arrived row is the selected item.
            SelectedItem = replaced.FirstOrDefault(r => ReferenceEquals(r.Placeholder, SelectedItem)).Row ?? replaced[0].Row;
        }

        if (_selectedItems is { IsReadOnly: false, IsFixedSize: false } items)
        {
            foreach (var (placeholder, row) in replaced)
            {
                items.Remove(placeholder);
                if (!items.Contains(row))
                {
                    items.Add(row);
                }
            }
        }
    }

    private IEnumerable<string> SelectionKeys()
    {
        var keys = Selection.Select(r => r.Key).ToList();
        if (SelectedItem is { IsPlaceholder: false } selected && !keys.Contains(selected.Key))
        {
            keys.Insert(0, selected.Key);
        }

        return keys;
    }

    private void OnVirtualFetchFailed(object? sender, Exception e)
    {
        // A page of a session that was replaced meanwhile ("Change domain controller", disconnect) fails because that
        // session is closed: the list is about to reload from the current one, so there is nothing to report.
        if (ReferenceEquals(sender, _virtualRows) && ReferenceEquals(_virtualSession, _session()))
        {
            Error = _services.Errors.Translate(e);
            if (!_disposed)
            {
                Status.Show(ReadFailedStatus(Error, ResultCode.Of(e)));
            }
        }
    }

    /// <summary>After a Reset: the selected rows (by DN) are selected again; one that is not shown any more is located.</summary>
    private void OnVirtualReloaded(object? sender, EventArgs e)
    {
        if (!ReferenceEquals(sender, _virtualRows) || _virtualRows is not { } rows)
        {
            return;
        }

        var keys = _virtualSelection ?? [];
        _virtualSelection = null;
        if (keys.Count == 0)
        {
            return;
        }

        var restored = keys.Select(k => rows.IndexOfDn(k) is >= 0 and var i ? rows.GetLoaded(i) : null).OfType<ObjectRowViewModel>().ToList();
        if (restored.Count == 0)
        {
            // The selected object is not among the re-read rows (renamed away, scrolled far): find it by its sort value.
            // A Reset that only ended the list elsewhere kept every row where it was: the view is not scrolled back to it.
            var restoring = _pendingSelectionKey is null;
            _pendingSelectionKey ??= keys[0];
            if (!IsLoading)
            {
                SelectPendingVirtualAsync(scroll: !(restoring && rows.ResetKeptPositions)).Forget();
            }

            return;
        }

        if (SelectedItem is null || SelectedItem.IsPlaceholder || !restored.Contains(SelectedItem))
        {
            SelectedItem = restored[0];
        }

        if (_selectedItems is { IsReadOnly: false, IsFixedSize: false } items)
        {
            foreach (var row in restored.Where(r => !items.Contains(r)))
            {
                items.Add(row);
            }
        }
    }

    /// <summary>How a locate in the virtual list ended.</summary>
    private enum VirtualLocate
    {
        /// <summary>Selected.</summary>
        Found,

        /// <summary>Not in the list as far as the DC's windows show (or the list went away).</summary>
        NotFound,

        /// <summary>
        /// Not found among the rows the search reads, which do not cover every row it could be: the object has no value in
        /// the sort column, or shares it with more rows than the search reads.
        /// </summary>
        NotSearched,

        /// <summary>A refresh started meanwhile and dropped the reads: the refresh locates it again when it ends.</summary>
        Superseded,

        /// <summary>A read failed - its error is reported like a page that cannot be read - or the list's session went away.</summary>
        Failed,
    }
}
