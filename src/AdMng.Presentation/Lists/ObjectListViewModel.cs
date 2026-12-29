using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Session;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Views;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SortKey = AdMng.Core.Directory.SortKey;

namespace AdMng.Presentation.Lists;

/// <summary>
/// A document showing directory objects: container contents, search results, saved/built-in views and Find
/// results. Results stream in page by page (one dispatcher call per batch), a new load cancels the previous one,
/// and edits refresh only the affected rows. Public members are UI-thread members.
/// </summary>
/// <remarks>
/// The list says what it is doing in its own status line (<see cref="Status"/>; track V, stage V2): the summary of what
/// is loaded, a running load as an operation that can be stopped, a stopped load as "attention" with Refresh, a failed
/// one as "error" with Retry. A load is the operation of the page: its cancellation token is the operation's.
/// </remarks>
public sealed partial class ObjectListViewModel : ObservableObject, IShellDocument, IHasPageStatus
{
    /// <summary>Rows of the first batch - small so the first objects appear almost immediately.</summary>
    internal const int FirstBatchSize = 50;

    private static readonly TimeSpan FlushInterval = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan LiveUpdateDelay = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan LayoutSaveDelay = TimeSpan.FromSeconds(1);
    private const int BackgroundSortThreshold = 2000;
    private const int RefreshParallelism = 4;

    /// <summary>
    /// Modified objects that are in scope but not listed (they may match the filter now, e.g. a newly disabled
    /// account in "Disabled users") are re-read up to this number per change batch; larger batches show them on F5.
    /// </summary>
    private const int MaxUnlistedRefresh = 100;

    private readonly ObjectListServices _services;
    private readonly Func<IDirectorySession?> _session;
    private readonly List<ObjectRowViewModel> _allRows = [];
    private readonly Dictionary<string, ObjectRowViewModel> _rowsByDn = new(StringComparer.Ordinal);
    private readonly NavigationHistory<ListLocation> _history = new();
    private readonly Debouncer _layoutSaver;
    private readonly Debouncer _liveRefresh;
    private readonly HashSet<string> _liveChanged = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _liveGate = new();
    private readonly CancellationTokenSource _lifetime = new();
    private int _generation;

    // Incremented whenever rows are added to or removed from _allRows: a background sort of a snapshot is stale when
    // it changed meanwhile (a rename removes one row and adds another - the count alone stays the same).
    private int _rowsVersion;

    // The days the Inactive and Expiring chips' titles (and an active chip's query) were built with (N5).
    private QuickFilterDays _days;
    private RowContext? _rowContext;
    private DirectorySearch? _lastSearch;
    private SortKey? _serverSort;
    private string? _localSortAttribute;
    private bool _localSortDescending;
    private string? _pendingSelectionKey;
    private IList? _selectedItems;
    private IAsyncDisposable? _watch;
    private bool _disposed;
    private bool _settingChips;
    private string _nothingLoadedText = string.Empty;

    // The columns shown are the operator's own, stored for the location's layout key (read from the settings or saved by this
    // list): when the settings no longer hold them - "Restore default columns" of the settings window (N13) - the list shows
    // the default columns again.
    private bool _columnsFromLayout;

    // The first read of what is shown (V2b-5b): placeholder rows stand in for the rows until it has delivered rows or ended,
    // and never for a reload of a list that was shown already. A read that failed or was stopped before its first row showed
    // nothing: the next read of the same location is still its first.
    private bool _firstRead;

    // The rows on screen - or their absence - are the result of a read of the shown location that ended well: only then is an
    // empty list "empty" (a read that is running, stopped or failed says so in the status line).
    private bool _readComplete;

    // Rows.Count == 0 as of the last notification (the empty state follows the transitions only).
    private bool _rowsEmpty = true;

    // Saved filters (README U4) of the last search: their client checks (constructed attributes), null when none.
    private Filters.SavedFilterPlan? _clientPlan;

    // The saved filters the chips were built from, in their stored form (serialized, in stored order).
    private (string Id, string Json)[] _savedFilterSnapshot = [];

    /// <param name="services">Shared list services.</param>
    /// <param name="session">
    /// The session the list reads from; null = the current session. A window passes the session it was opened in
    /// (null once it ended), so its list never reads with the identity of a newer session.
    /// </param>
    public ObjectListViewModel(ObjectListServices services, Func<IDirectorySession?>? session = null)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _session = session ?? (() => services.Sessions.Current);
        _layoutSaver = new Debouncer(services.Time, LayoutSaveDelay);
        _liveRefresh = new Debouncer(services.Time, LiveUpdateDelay);
        _days = QuickFilterDays.From(services.Settings.Current);
        Status = new PageStatusHolder(services.Localizer, services.Dispatcher, services.StatusLog);
        foreach (var kind in Enum.GetValues<QuickFilterKind>())
        {
            var chip = new FilterChipViewModel(kind, ChipTitle(kind));
            chip.PropertyChanged += OnChipChanged;
            FilterChips.Add(chip);
        }

        RefreshSavedFilterChips();

        Columns.CollectionChanged += (_, _) => OnPropertyChanged(nameof(VisibleColumns));
        Items.CollectionChanged += OnItemsChanged;
        services.Changes.Changed += OnDirectoryChanged;
        services.Localizer.CultureChanged += OnCultureChanged;
        services.Settings.Changed += OnSettingsChanged;
    }

    /// <summary>Raised after the location changed (navigation, back/forward/up).</summary>
    public event EventHandler? Navigated;

    /// <summary>Raised when the selection changed (either <see cref="SelectedItem"/> or <see cref="SelectedItems"/>).</summary>
    public event EventHandler? SelectionChanged;

    /// <summary>Asks the view to scroll a row into view (after "locate" / navigation to an object).</summary>
    public event EventHandler<ObjectRowViewModel>? ScrollIntoViewRequested;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(Icon))]
    public partial ListLocation? Location { get; private set; }

    public string Title => Location?.Title ?? string.Empty;

    public ObjectIcon Icon => Location?.Icon ?? ObjectIcon.Folder;

    public ObservableCollection<ColumnViewModel> Columns { get; } = [];

    public IEnumerable<ColumnViewModel> VisibleColumns => Columns.Where(c => c.IsVisible);

    /// <summary>Rows shown (loaded rows matching the quick filter, in the current sort order).</summary>
    public BulkObservableCollection<ObjectRowViewModel> Items { get; } = [];

    /// <summary>Server side filter chips (AND-combined, re-query on toggle).</summary>
    public ObservableCollection<FilterChipViewModel> FilterChips { get; } = [];

    /// <summary>
    /// The operator's saved filters (README U4) as chips next to <see cref="FilterChips"/>: AND-combined with the location's
    /// filter on the server; conditions on constructed attributes are checked on the client.
    /// </summary>
    public ObservableCollection<Filters.SavedFilterChipViewModel> SavedFilterChips { get; } = [];

    /// <summary>Client side filter over loaded rows (name, display name, logon name, description; case/diacritics insensitive).</summary>
    [ObservableProperty]
    public partial string QuickFilterText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFullyLoaded), nameof(StatusText), nameof(QuickFilterStatus))]
    [NotifyCanExecuteChangedFor(nameof(CancelLoadCommand))]
    public partial bool IsLoading { get; private set; }

    /// <summary>Rows received from the server (before the quick filter).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(QuickFilterStatus))]
    public partial int LoadedCount { get; private set; }

    /// <summary>Duration of the last completed (or stopped) load.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial TimeSpan? Elapsed { get; private set; }

    /// <summary>When the data was read ("as of 14:35:02") - lists are live snapshots, never cached.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial DateTimeOffset? LoadedAt { get; private set; }

    /// <summary>Localized error of the last load.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFullyLoaded), nameof(StatusText))]
    public partial string? Error { get; private set; }

    /// <summary>True when the last load was stopped before all results arrived.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFullyLoaded), nameof(StatusText))]
    public partial bool Partial { get; private set; }

    [ObservableProperty]
    public partial ObjectRowViewModel? SelectedItem { get; set; }

    /// <summary>True when every result of the current location is loaded (local sorting is exact).</summary>
    public bool IsFullyLoaded => !IsLoading && !Partial && Error is null && Location is not null && !IsVirtual;

    /// <summary>
    /// The first read of the shown location is running and has delivered no row yet (V2b-5b): the view shows placeholder
    /// rows instead of blank space. A reload of a location that was shown already never does - its rows come back at
    /// once - and neither does a read that failed.
    /// </summary>
    public bool ShowsSkeleton => IsLoading && _firstRead && Error is null && Rows.Count == 0;

    /// <summary>
    /// What the list says when it has no rows (V2b-5b): "no objects here" with Refresh, or "no object matches the filter"
    /// with "Clear the filter" when a filter hides everything. <see cref="EmptyListState.None"/> while the list has rows,
    /// is read, was stopped or could not be read - those are said by the status line.
    /// </summary>
    public EmptyListState EmptyState
    {
        get
        {
            if (!_readComplete || IsLoading || Partial || Error is not null || Rows.Count > 0)
            {
                return EmptyListState.None;
            }

            var l = _services.Localizer;
            return HasActiveFilter
                ? new EmptyListState(l[L.List.EmptyFiltered], ObjectIcon.Query, new PageStatusAction(l[L.List.ClearFilter], ClearFiltersCommand))
                : new EmptyListState(l[L.List.Empty], Icon, new PageStatusAction(l[L.Commands.Refresh], RefreshCommand));
        }
    }

    /// <summary>
    /// What the list shows is narrowed: a chip (quick or saved filter) is on - a filter of the server - or the quick filter's
    /// text hides rows. On a very large location the text filters on the server, so it counts as soon as it is there; on
    /// any other list it counts only when it hides rows that were read (a text over an empty container hides nothing).
    /// </summary>
    public bool HasActiveFilter =>
        FilterChips.Any(c => c.IsActive)
        || SavedFilterChips.Any(c => c.IsActive)
        || (!string.IsNullOrWhiteSpace(QuickFilterText) && (_virtualLocation || Items.Count < _allRows.Count));

    /// <summary>Number of loaded rows (before the quick filter).</summary>
    public int TotalCount => _allRows.Count;

    /// <summary>All loaded rows in the current order (before the quick filter).</summary>
    public IReadOnlyList<ObjectRowViewModel> AllRows => _allRows;

    /// <summary>
    /// The status of the page for its status line: the summary of what is loaded (<see cref="LoadedSummary"/> and the
    /// selection), a running load, a stopped load, an error.
    /// </summary>
    public PageStatusHolder Status { get; }

    /// <summary>
    /// What the status line says before anything was loaded (the Find window: what to do); empty by default.
    /// </summary>
    public string NothingLoadedText
    {
        get => _nothingLoadedText;
        set
        {
            _nothingLoadedText = value ?? string.Empty;
            UpdateIdleStatus();
        }
    }

    /// <summary>
    /// The state of the list in one sentence: "428 objects · 0.17 s · as of 14:35:02", "Loading… 1500 objects", errors.
    /// The page shows it in its status line (<see cref="Status"/>), in more words; this text is what tab hosts without
    /// a status line show.
    /// </summary>
    public string StatusText
    {
        get
        {
            if (Error is not null)
            {
                return Error;
            }

            return IsLoading ? _services.Localizer.Format(L.List.Loading, LoadedCount) : LoadedSummary();
        }
    }

    /// <summary>"Filtering 1200 loaded objects…" while loading, "12 of 428 objects match" when filtered.</summary>
    public string QuickFilterStatus
    {
        get
        {
            if (string.IsNullOrWhiteSpace(QuickFilterText))
            {
                return string.Empty;
            }

            if (IsVirtual)
            {
                return _services.Localizer.Format(L.ListVirtual.FilterMatches, LoadedCount);
            }

            return IsLoading
                ? _services.Localizer.Format(L.List.FilteringLoaded, LoadedCount)
                : _services.Localizer.Format(L.List.FilterMatches, Items.Count, _allRows.Count);
        }
    }

    /// <summary>"3 selected" (empty without selection).</summary>
    public string SelectionText
    {
        get
        {
            var count = Selection.Count;
            return count == 0 ? string.Empty : _services.Localizer.Format(L.List.Selected, count);
        }
    }

    /// <summary>
    /// The view's multi-selection (e.g. <c>DataGrid.SelectedItems</c>). If the list implements
    /// <see cref="INotifyCollectionChanged"/>, changes are tracked automatically.
    /// </summary>
    public IList? SelectedItems
    {
        get => _selectedItems;
        set
        {
            if (ReferenceEquals(_selectedItems, value))
            {
                return;
            }

            if (_selectedItems is INotifyCollectionChanged oldObservable)
            {
                oldObservable.CollectionChanged -= OnSelectedItemsChanged;
            }

            _selectedItems = value;
            if (_selectedItems is INotifyCollectionChanged newObservable)
            {
                newObservable.CollectionChanged += OnSelectedItemsChanged;
            }

            OnPropertyChanged();
            RaiseSelectionChanged();
        }
    }

    /// <summary>Snapshot of the selected rows (multi-selection, else <see cref="SelectedItem"/>).</summary>
    public IReadOnlyList<ObjectRowViewModel> Selection
    {
        get
        {
            // Placeholders of a virtual list ("Loading…") are never acted on.
            if (_selectedItems is { Count: > 0 })
            {
                return [.. _selectedItems.OfType<ObjectRowViewModel>().Where(r => !r.IsPlaceholder)];
            }

            return SelectedItem is null or { IsPlaceholder: true } ? [] : [SelectedItem];
        }
    }

    /// <summary>Active server sort (column header click while not fully loaded), null for local sorting.</summary>
    public SortKey? ServerSort => _serverSort;

    /// <summary>The last executed search (for Save as view, diagnostics and tests).</summary>
    public DirectorySearch? LastSearch => _lastSearch;

    /// <summary>The task of the running/last load (tests and "await refresh" scenarios).</summary>
    internal Task CurrentLoad { get; private set; } = Task.CompletedTask;

    /// <summary>Navigates to a location (pushes history) and loads it.</summary>
    /// <param name="location">What to show.</param>
    /// <param name="selectDn">Object to select as soon as it is loaded ("locate"), optional.</param>
    public Task NavigateAsync(ListLocation location, string? selectDn = null)
    {
        ArgumentNullException.ThrowIfNull(location);
        _history.Navigate(location);
        if (selectDn is not null)
        {
            _pendingSelectionKey = DnKey.For(selectDn);
            _locateRequest = (_pendingSelectionKey, selectDn);
        }

        return ShowLocationAsync(location);
    }

    /// <summary>
    /// Shows a new definition of the current location (e.g. the edited saved view) in its place: loads it without a
    /// new history entry, so Back does not return to the outdated definition.
    /// </summary>
    public Task ReplaceLocationAsync(ListLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        _history.ReplaceCurrent(location);
        return ShowLocationAsync(location);
    }

    /// <summary>Selects the row with this DN as soon as it is loaded (navigation to an object).</summary>
    public void SelectAfterLoad(string distinguishedName)
    {
        ArgumentNullException.ThrowIfNull(distinguishedName);
        var key = DnKey.For(distinguishedName);
        if (_rowsByDn.TryGetValue(key, out var row))
        {
            Select(row);
            return;
        }

        _pendingSelectionKey = key;
        _locateRequest = (key, distinguishedName);
        if (IsVirtual && !IsLoading)
        {
            SelectPendingVirtualAsync().Forget();
        }
    }

    /// <summary>Reloads the location from the directory (cancels a running load).</summary>
    /// <remarks>
    /// Navigation commands allow concurrent executions: their task completes only when the whole list is loaded, and a
    /// new navigation must be possible meanwhile (it cancels the running load) - otherwise F5, Back or a column click
    /// would stay disabled until a 50 000 object container finished streaming.
    /// </remarks>
    [RelayCommand(AllowConcurrentExecutions = true)]
    public Task RefreshAsync() => LoadAsync();

    /// <summary>Loads the current location (cancels a running load). Completes when the load ended.</summary>
    public Task LoadAsync()
    {
        CurrentLoad = LoadCoreAsync();
        return CurrentLoad;
    }

    /// <summary>
    /// Re-reads only the given objects (base scope with the list filter) and replaces, adds or removes their rows.
    /// Used after edits and for live updates - never reloads the whole list.
    /// </summary>
    public async Task RefreshObjectsAsync(IEnumerable<string> distinguishedNames, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(distinguishedNames);
        if (IsVirtual)
        {
            // Rows of a virtual list are positions in the server's sort order: re-read the shown pages and the count.
            await RefreshVirtualAsync().ConfigureAwait(true);
            return;
        }

        var session = _session();
        var search = _lastSearch;
        var location = Location;
        var context = _rowContext;
        if (session is null || search is null || location is null || context is null)
        {
            return;
        }

        var dns = distinguishedNames.DistinctBy(DnKey.For).ToList();
        if (dns.Count == 0)
        {
            return;
        }

        var generation = _generation;
        var results = await Task.Run(() => ReadObjectsAsync(session, search, location, dns, cancellationToken), cancellationToken)
            .ConfigureAwait(true);
        await _services.Dispatcher.RunAsync(() =>
        {
            if (generation == _generation)
            {
                ApplyRefreshedObjects(results, context, location.PostFilter);
            }
        }).ConfigureAwait(true);
    }

    /// <summary>Sorts by a column: locally when everything is loaded, otherwise re-queries with server side sort.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    public async Task SortAsync(ColumnViewModel? column)
    {
        if (column is null)
        {
            return;
        }

        var descending = column.SortDirection == SortDirection.Ascending;
        if (IsVirtual && !ColumnSets.IsServerSortable(column.Attribute))
        {
            // A virtual list is sorted by the server only (Type and Location are computed by the client).
            return;
        }

        SetSortIndicator(column.Attribute, descending);
        if (!IsFullyLoaded && ColumnSets.IsServerSortable(column.Attribute) && Location is not null)
        {
            _serverSort = new SortKey(column.Attribute, descending);
            _localSortAttribute = null;
            await LoadAsync().ConfigureAwait(true);
            return;
        }

        _localSortAttribute = column.Attribute;
        _localSortDescending = descending;
        await ApplyLocalSortAsync().ConfigureAwait(true);
    }

    /// <summary>
    /// Stops the running load; already loaded rows stay (status "stopped after N objects"). The status line says
    /// "Stopping…" at once, until the load noticed.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsLoading))]
    public void CancelLoad() => Status.Operation?.Cancel();

    [RelayCommand]
    private void ClearQuickFilter() => QuickFilterText = string.Empty;

    /// <summary>
    /// The action of the empty list: the quick filter's text and every chip off, and one read when a filter of the server
    /// was on - a chip, or the text of a very large location - because the rows have to be read again. One read, at once:
    /// the text's own delayed read of a large location (it waits for the typing to pause) is dropped.
    /// </summary>
    [RelayCommand]
    private void ClearFilters()
    {
        var changed = _virtualLocation && !string.IsNullOrWhiteSpace(QuickFilterText);
        QuickFilterText = string.Empty;
        _serverFilter?.Cancel();
        _settingChips = true;
        try
        {
            foreach (var chip in FilterChips.Where(c => c.IsActive))
            {
                chip.IsActive = false;
                changed = true;
            }

            foreach (var chip in SavedFilterChips.Where(c => c.IsActive))
            {
                chip.IsActive = false;
                changed = true;
            }
        }
        finally
        {
            _settingChips = false;
        }

        if (changed && Location is not null && !_disposed)
        {
            LoadAsync().Forget();
        }
    }

    [RelayCommand(CanExecute = nameof(CanGoBack), AllowConcurrentExecutions = true)]
    private Task GoBackAsync() => _history.GoBack() is { } previous ? ShowLocationAsync(previous) : Task.CompletedTask;

    private bool CanGoBack() => _history.CanGoBack;

    [RelayCommand(CanExecute = nameof(CanGoForward), AllowConcurrentExecutions = true)]
    private Task GoForwardAsync() => _history.GoForward() is { } next ? ShowLocationAsync(next) : Task.CompletedTask;

    private bool CanGoForward() => _history.CanGoForward;

    [RelayCommand(CanExecute = nameof(CanGoUp), AllowConcurrentExecutions = true)]
    private Task GoUpAsync() => UpLocation() is { } up ? NavigateAsync(up) : Task.CompletedTask;

    private bool CanGoUp() => UpLocation() is not null;

    /// <summary>Column chooser pre-filled with the current columns and all schema attributes of users, computers, groups and contacts.</summary>
    public ColumnChooserViewModel CreateColumnChooser() =>
        new(_services.Localizer, _session()?.Schema, [.. Columns.Select(c => c.Attribute)], Location?.DefaultColumns ?? ColumnSets.Container);

    /// <summary>Applies a column selection, persists it for the location's layout key and reloads when new attributes are needed.</summary>
    public async Task ApplyColumnsAsync(IReadOnlyList<string> attributes)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        if (attributes.Count == 0)
        {
            return;
        }

        var previous = Columns.ToDictionary(c => c.Attribute, StringComparer.OrdinalIgnoreCase);
        var requested = _lastSearch?.Attributes ?? [];
        var needsReload = attributes.Any(a => !ColumnSets.IsPseudo(a) && !requested.Contains(a, StringComparer.OrdinalIgnoreCase));
        ReplaceColumns(attributes.Select(a => (a, previous.TryGetValue(a, out var c) ? c.Width : 0d)));
        if (_localSortAttribute is not null)
        {
            SetSortIndicator(_localSortAttribute, _localSortDescending);
        }
        else if (_serverSort is not null)
        {
            SetSortIndicator(_serverSort.Attribute, _serverSort.Descending);
        }

        await SaveLayoutAsync().ConfigureAwait(true);
        if (needsReload)
        {
            await LoadAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Snapshot for CSV export: visible columns and the rows currently shown (after the quick filter).</summary>
    public ListExportSnapshot CreateExportSnapshot() =>
        new([.. VisibleColumns.Select(c => (c.Attribute, c.Header))], [.. Items]);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Status.Operation?.Dispose();
        _layoutSaver.Cancel();
        _liveRefresh.Cancel();
        _lifetime.Cancel();
        _services.Changes.Changed -= OnDirectoryChanged;
        _services.Localizer.CultureChanged -= OnCultureChanged;
        foreach (var chip in FilterChips)
        {
            chip.PropertyChanged -= OnChipChanged;
        }

        foreach (var chip in SavedFilterChips)
        {
            chip.PropertyChanged -= OnChipChanged;
        }

        foreach (var column in Columns)
        {
            column.PropertyChanged -= OnColumnChanged;
        }

        _services.Settings.Changed -= OnSettingsChanged;
        _serverFilter?.Cancel();
        DisposeVirtual();
        SelectedItems = null;
        StopWatchingAsync().Forget();
    }

    partial void OnQuickFilterTextChanged(string value)
    {
        ApplyLocalView();
        OnPropertyChanged(nameof(QuickFilterStatus));
        if (_virtualLocation && !_disposed)
        {
            // Rows of a very large container are not all loaded: the text filters on the server.
            ScheduleServerFilter();
        }
    }

    partial void OnSelectedItemChanged(ObjectRowViewModel? value) => RaiseSelectionChanged();

    private async Task ShowLocationAsync(ListLocation location)
    {
        // A history entry from before a language switch: show its title in the current language.
        var localized = location.Relocalize(_services.Localizer);
        if (!ReferenceEquals(localized, location))
        {
            _history.ReplaceCurrent(localized);
            location = localized;
        }

        var previousKey = Location?.ColumnLayoutKey;

        // The first read of a location that is not the one shown: placeholder rows until its rows arrive (V2b-5b). The
        // location shown is still read for the first time when none of its reads has shown it yet (failed, stopped early).
        if (!SameSource(Location, location))
        {
            _firstRead = true;
        }

        _readComplete = false;
        Location = location;
        if (!string.Equals(previousKey, location.ColumnLayoutKey, StringComparison.Ordinal) || Columns.Count == 0)
        {
            BuildColumns(location);
        }

        _serverSort = location.Sort;
        _localSortAttribute = null;
        SetSortIndicator(location.Sort?.Attribute, location.Sort?.Descending ?? false);
        SetChipsSilently(location.QuickFilters, location.SavedFilters);
        _virtualLocation = false;
        _virtualRefusedSort = null;
        _serverFilter?.Cancel();
        QuickFilterText = string.Empty;
        NotifyNavigationCommands();
        Navigated?.Invoke(this, EventArgs.Empty);
        await LoadAsync().ConfigureAwait(true);
    }

    private async Task LoadCoreAsync()
    {
        var location = Location;
        if (location is null)
        {
            return;
        }

        // The load is the operation of the page: the status line says "working" from here on, a newer load replaces
        // this one (its token is cancelled), and however this method is left the page does not stay in "working". A
        // disposed list (its window closed, the session of its window ended) says nothing any more: whoever shows the
        // line then decides what it says.
        using var scope = _disposed ? null : Status.Begin(ReadingText(0), new PageStatusLog(L.ListStatus.Reading));
        var token = scope?.Token ?? CancellationToken.None;
        var generation = ++_generation;

        // The previous search/context describe the previous location: a row refresh started before this load
        // publishes its own search must not insert objects of the old location under the new generation.
        _lastSearch = null;
        _rowContext = null;
        await StopWatchingAsync().ConfigureAwait(true);
        if (generation != _generation || token.IsCancellationRequested)
        {
            // Disposing the old watch yields: a newer load (or Dispose) started meanwhile and owns rows, status,
            // search and watch now - touching them here would empty its list or watch the wrong container.
            return;
        }

        DisposeVirtual();
        ClearRows();
        Error = null;
        Partial = false;
        _readComplete = false;
        IsLoading = true;
        OnPropertyChanged(nameof(TotalCount));
        var started = _services.Time.GetTimestamp();

        var session = _session();
        if (session is null)
        {
            Error = _services.Localizer[L.Errors.NotConnected];
            IsLoading = false;
            scope?.Complete(ReadFailedStatus(Error, ResultCode.None));
            return;
        }

        try
        {
            var policy = await _services.Sessions.GetDomainPolicyAsync(token).ConfigureAwait(true);

            // WaitAsync returns an already read (cached) policy even for a cancelled token: a superseded load must not
            // publish its row context and search over the newer load's.
            token.ThrowIfCancellationRequested();
            var context = new RowContext(_services.Localizer, _services.Sessions.Formatter, policy, _services.Time.GetUtcNow());
            _rowContext = context;
            var search = BuildSearch(location, session.Info.DefaultNamingContext, policy.DomainSid);
            _lastSearch = search;

            // Very large containers: a location known to be large goes to the virtual list (VLV) right away; any other
            // container listing streams and asks for a virtual list once it reaches the threshold.
            var canVirtualize = CanVirtualize(location, session);
            var virtualSearch = canVirtualize ? VirtualSearch(search) : null;
            var isVirtual = virtualSearch is not null && _virtualLocation && !IsVirtualRefused(virtualSearch)
                && await TryShowVirtualAsync(session, virtualSearch, context, generation, token).ConfigureAwait(true);
            Func<Task<bool>>? onLarge = virtualSearch is not null && !IsVirtualRefused(virtualSearch)
                ? () => ProbeVirtualAsync(session, virtualSearch, context, generation, token)
                : null;
            try
            {
                if (!isVirtual)
                {
                    isVirtual = await StreamAsync(session, search, location.PostFilter, context, generation, token, onLarge).ConfigureAwait(true);
                }
            }
            catch (DirectoryException ex) when (search.Sort is not null
                && ex.Kind is DirectoryErrorKind.UnsupportedControl or DirectoryErrorKind.UnwillingToPerform)
            {
                // The DC cannot sort this result (no sort control or sort table limit): load unsorted, sort locally.
                _localSortAttribute = search.Sort.Attribute;
                _localSortDescending = search.Sort.Descending;
                _serverSort = null;
                search = search with { Sort = null };
                _lastSearch = search;
                ClearRows();
                isVirtual = await StreamAsync(session, search, location.PostFilter, context, generation, token, onLarge).ConfigureAwait(true);
            }

            if (generation != _generation)
            {
                return;
            }

            LoadedAt = _services.Time.GetLocalNow();
            Elapsed = _services.Time.GetElapsedTime(started);
            _readComplete = true;
            IsLoading = false;

            // The result of a load is the list itself: the operation ends without a message and the status line shows
            // the summary again. (Not Dispose: the token stays as it is for the steps below.)
            scope?.Complete(null);
            if (_localSortAttribute is not null && !isVirtual)
            {
                await ApplyLocalSortAsync().ConfigureAwait(true);
            }

            await StartWatchingAsync(session, location, search.BaseDn, generation).ConfigureAwait(true);
            if (isVirtual && generation == _generation)
            {
                await SelectPendingVirtualAsync().ConfigureAwait(true);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (generation == _generation)
            {
                Partial = true;
                LoadedAt = _services.Time.GetLocalNow();
                Elapsed = _services.Time.GetElapsedTime(started);

                // Ignored when the page took the operation off already (a newer load, the window closed, the container
                // was deleted): only a load the operator stopped says so.
                scope?.Complete(StoppedStatus());
            }
        }
        catch (Exception ex)
        {
            if (generation == _generation)
            {
                Error = _services.Errors.Translate(ex);
                scope?.Complete(ReadFailedStatus(Error, ResultCode.Of(ex)));
            }
        }
        finally
        {
            if (generation == _generation)
            {
                // Shown: read to the end, or its rows are on screen. A read that failed or was stopped before a row arrived
                // showed nothing, so Retry or Refresh is still the first read - placeholder rows, not a blank list.
                if (_readComplete || Rows.Count > 0)
                {
                    _firstRead = false;
                }

                IsLoading = false;
                OnPropertyChanged(nameof(QuickFilterStatus));
                RaiseEmptiness();
            }
        }
    }

    private DirectorySearch BuildSearch(ListLocation location, string defaultNamingContext, string? domainSid)
    {
        var settings = _services.Settings.Current;
        var filter = location.Filter;
        if (location.Kind == ListLocationKind.Container && !settings.ShowAdvancedFeatures)
        {
            filter = LdapFilter.And(filter, LdapFilter.Not(LdapFilter.Equal(Attr.ShowInAdvancedViewOnly, "TRUE")));
        }

        var chips = FilterChips.Where(c => c.IsActive).Select(c => c.Kind).ToList();
        if (chips.Count > 0)
        {
            filter = QuickFilters.Combine(filter, chips, _services.Time.GetUtcNow(), QuickFilterDays.From(settings), domainSid);
        }

        _clientPlan = null;
        var saved = SavedFilterChips.Where(c => c.IsActive).Select(c => settings.SavedFilters.FirstOrDefault(f => f.Id == c.Id)).OfType<Filters.SavedFilter>().ToList();
        if (saved.Count > 0)
        {
            try
            {
                var context = new Core.Filters.FilterContext { Now = _services.Time.GetUtcNow(), DefaultNamingContext = defaultNamingContext, Schema = _session()?.Schema };
                var plan = Filters.SavedFilterPlan.Create(saved.Select(f => f.Definition), context);
                if (plan.ServerFilter is { } server)
                {
                    filter = LdapFilter.And(filter, server);
                }

                _clientPlan = plan.NeedsClientCheck ? plan : null;
            }
            catch (Core.Filters.FilterDefinitionException)
            {
                // A hand-edited settings file: the invalid filter is ignored (the editor never saves one).
            }
        }

        if (ServerTextFilter() is { } text)
        {
            filter = LdapFilter.And(filter, text);
        }

        var attributes = ColumnSets.BaseAttributes
            .Concat(Columns.Where(c => c.IsVisible).Select(c => c.Attribute))
            .Concat(_serverSort is null ? [] : [_serverSort.Attribute])
            .Concat(_clientPlan?.Attributes ?? [])
            .Where(a => !ColumnSets.IsPseudo(a))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new DirectorySearch
        {
            BaseDn = ResolveBaseDn(location.BaseDn, defaultNamingContext),
            Scope = location.Scope,
            Filter = filter,
            Attributes = attributes,
            PageSize = settings.PageSize,
            Sort = _serverSort,
        };
    }

    private static string ResolveBaseDn(string baseDn, string defaultNamingContext) =>
        baseDn.Replace(SavedView.DomainPlaceholder, defaultNamingContext, StringComparison.OrdinalIgnoreCase);

    private bool ChipsRequireLockedPostFilter => FilterChips.Any(c => c.IsActive && c.Kind == QuickFilterKind.Locked);

    /// <summary>The object passes the client checks of the active saved filters.</summary>
    private static bool PassesClientPlan(Filters.SavedFilterPlan? plan, DirectoryObject obj) => plan is null || plan.Matches(obj);

    /// <summary>Streams the search into the rows (background thread, one dispatcher call per batch).</summary>
    /// <param name="session">Session of the load.</param>
    /// <param name="search">The search to stream.</param>
    /// <param name="postFilter">Client side refinement of the location.</param>
    /// <param name="context">Formatting context of the rows.</param>
    /// <param name="generation">The load's generation (stale batches are dropped).</param>
    /// <param name="token">Cancels the load.</param>
    /// <param name="onLarge">
    /// Called once when <see cref="VirtualThreshold"/> objects were read (on the background thread, with the stream
    /// paused): true stops the stream - the list switched to the virtual mode.
    /// </param>
    /// <returns>True when <paramref name="onLarge"/> took over.</returns>
    private Task<bool> StreamAsync(
        IDirectorySession session,
        DirectorySearch search,
        ListPostFilter postFilter,
        RowContext context,
        int generation,
        CancellationToken token,
        Func<Task<bool>>? onLarge = null)
    {
        var lockedOnly = postFilter == ListPostFilter.LockedOnly || ChipsRequireLockedPostFilter;
        var clientPlan = _clientPlan;
        var time = _services.Time;
        var largeAt = VirtualThreshold;
        return Task.Run(
            async () =>
            {
                var threshold = FirstBatchSize;
                var buffer = new List<ObjectRowViewModel>(threshold);
                var lastFlush = time.GetTimestamp();
                var read = 0;
                await foreach (var obj in session.SearchAsync(search, token).WithCancellation(token).ConfigureAwait(false))
                {
                    if (++read == largeAt && onLarge is not null)
                    {
                        if (await onLarge().ConfigureAwait(false))
                        {
                            return true;
                        }

                        onLarge = null;
                    }

                    if (!PassesClientPlan(clientPlan, obj))
                    {
                        continue;
                    }

                    var row = new ObjectRowViewModel(obj, context);
                    if (lockedOnly && row.LockState == LockState.NotLocked)
                    {
                        continue;
                    }

                    buffer.Add(row);
                    if (buffer.Count >= threshold || time.GetElapsedTime(lastFlush) >= FlushInterval)
                    {
                        await FlushAsync(buffer, generation).ConfigureAwait(false);
                        threshold = Math.Max(search.PageSize, FirstBatchSize);
                        buffer = new List<ObjectRowViewModel>(threshold);
                        lastFlush = time.GetTimestamp();
                    }
                }

                if (buffer.Count > 0)
                {
                    await FlushAsync(buffer, generation).ConfigureAwait(false);
                }

                return false;
            },
            token);
    }

    private Task FlushAsync(List<ObjectRowViewModel> rows, int generation) => _services.Dispatcher.InvokeAsync(() =>
    {
        if (generation == _generation)
        {
            AppendRows(rows);
        }
    });

    private void AppendRows(List<ObjectRowViewModel> rows)
    {
        var added = new List<ObjectRowViewModel>(rows.Count);
        foreach (var row in rows)
        {
            if (_rowsByDn.TryAdd(row.Key, row))
            {
                _allRows.Add(row);
                added.Add(row);
            }
        }

        if (added.Count > 0)
        {
            _rowsVersion++;
        }

        var filter = TextFolding.Fold(QuickFilterText);
        Items.AddRange(filter.Length == 0 ? added : added.Where(r => r.SearchKey.Contains(filter, StringComparison.Ordinal)));
        LoadedCount = _allRows.Count;
        OnPropertyChanged(nameof(TotalCount));
        TrySelectPending(added);
    }

    private void ClearRows()
    {
        _rowsVersion++;
        _allRows.Clear();
        _rowsByDn.Clear();
        Items.ReplaceAll([]);
        LoadedCount = 0;
    }

    private void ApplyLocalView()
    {
        var filter = TextFolding.Fold(QuickFilterText);
        Items.ReplaceAll(filter.Length == 0 ? _allRows : _allRows.Where(r => r.SearchKey.Contains(filter, StringComparison.Ordinal)));
        OnPropertyChanged(nameof(QuickFilterStatus));
    }

    /// <summary>Runs a sort of large lists off the UI thread (a test seam: tests hold it while the rows change).</summary>
    internal Func<Func<IReadOnlyList<ObjectRowViewModel>>, Task<IReadOnlyList<ObjectRowViewModel>>> BackgroundSort { get; set; } =
        sort => Task.Run(sort);

    private async Task ApplyLocalSortAsync()
    {
        while (_localSortAttribute is { } attribute && _allRows.Count >= 2)
        {
            var descending = _localSortDescending;
            var culture = _services.Localizer.Culture;
            var schema = _session()?.Schema;
            var snapshot = _allRows.ToArray();
            var generation = _generation;
            var version = _rowsVersion;
            var sorted = snapshot.Length >= BackgroundSortThreshold
                ? await BackgroundSort(() => RowSorting.Sort(snapshot, attribute, descending, culture, schema)).ConfigureAwait(true)
                : RowSorting.Sort(snapshot, attribute, descending, culture, schema);
            var rowsChanged = false;
            await _services.Dispatcher.RunAsync(() =>
            {
                if (generation != _generation
                    || !string.Equals(attribute, _localSortAttribute, StringComparison.OrdinalIgnoreCase)
                    || descending != _localSortDescending)
                {
                    // A new load or another column click: that one sorts its own rows.
                    return;
                }

                if (version != _rowsVersion || !Equals(culture, _services.Localizer.Culture))
                {
                    // Rows were added or removed while the snapshot was sorted (live update, rename, delete): applying
                    // it would bring back removed rows and drop new ones - sort the current rows again. The same after
                    // a language switch: a snapshot sorted with the previous collation must not finish last (live
                    // updates insert rows by binary search into this order).
                    rowsChanged = true;
                    return;
                }

                _allRows.Clear();
                _allRows.AddRange(sorted);
                ApplyLocalView();
            }).ConfigureAwait(true);
            if (!rowsChanged)
            {
                return;
            }
        }
    }

    private void SetSortIndicator(string? attribute, bool descending)
    {
        foreach (var column in Columns)
        {
            column.SortDirection = string.Equals(column.Attribute, attribute, StringComparison.OrdinalIgnoreCase)
                ? (descending ? SortDirection.Descending : SortDirection.Ascending)
                : SortDirection.None;
        }
    }

    private static async Task<List<(string Dn, DirectoryObject? Object)>> ReadObjectsAsync(
        IDirectorySession session,
        DirectorySearch listSearch,
        ListLocation location,
        IReadOnlyList<string> dns,
        CancellationToken cancellationToken)
    {
        var results = new (string Dn, DirectoryObject? Object)[dns.Count];
        await Parallel.ForEachAsync(
            Enumerable.Range(0, dns.Count),
            new ParallelOptions { MaxDegreeOfParallelism = RefreshParallelism, CancellationToken = cancellationToken },
            async (i, ct) =>
            {
                var dn = dns[i];
                DirectoryObject? found = null;
                if (IsInScope(dn, listSearch.BaseDn, location.Scope))
                {
                    var single = listSearch with { BaseDn = dn, Scope = SearchScope.Base, SizeLimit = 1, Sort = null };
                    try
                    {
                        await foreach (var obj in session.SearchAsync(single, ct).ConfigureAwait(false))
                        {
                            found = obj;
                            break;
                        }
                    }
                    catch (DirectoryException ex) when (ex.Kind == DirectoryErrorKind.NoSuchObject)
                    {
                        found = null;
                    }
                }

                results[i] = (dn, found);
            }).ConfigureAwait(false);
        return [.. results];
    }

    private void ApplyRefreshedObjects(List<(string Dn, DirectoryObject? Object)> results, RowContext context, ListPostFilter postFilter)
    {
        var lockedOnly = postFilter == ListPostFilter.LockedOnly || ChipsRequireLockedPostFilter;
        var selected = Selection.ToHashSet();
        var selectionAffected = false;
        var removed = new HashSet<ObjectRowViewModel>();
        var updated = new HashSet<ObjectRowViewModel>();
        var added = new List<ObjectRowViewModel>();
        foreach (var (dn, obj) in results)
        {
            var key = DnKey.For(dn);
            _rowsByDn.TryGetValue(key, out var existing);
            var keep = obj is not null;
            ObjectRowViewModel? candidate = null;
            selectionAffected |= existing is not null && selected.Contains(existing);
            if (obj is not null)
            {
                if (existing is not null)
                {
                    existing.Update(obj);
                    candidate = existing;
                }
                else
                {
                    candidate = new ObjectRowViewModel(obj, context);
                }

                keep = (!lockedOnly || candidate.LockState != LockState.NotLocked) && PassesClientPlan(_clientPlan, obj);
            }

            if (!keep)
            {
                if (existing is not null)
                {
                    _rowsByDn.Remove(key);
                    removed.Add(existing);
                    ForgetSelected(existing);
                }

                continue;
            }

            if (existing is null && candidate is not null)
            {
                _rowsByDn[key] = candidate;
                added.Add(candidate);
            }
            else if (existing is not null)
            {
                updated.Add(existing);
            }
        }

        var structureChanged = removed.Count > 0 || added.Count > 0;
        var reordered = false;
        if (_localSortAttribute is { } sortAttribute && (structureChanged || updated.Count > 0))
        {
            reordered = MergeIntoSortedRows(sortAttribute, removed, updated, added);
        }
        else if (structureChanged)
        {
            if (removed.Count > 0)
            {
                _allRows.RemoveAll(removed.Contains);
            }

            _allRows.AddRange(added);
        }

        if (structureChanged || reordered)
        {
            _rowsVersion++;
            ApplyLocalView();
        }

        if (structureChanged)
        {
            LoadedCount = _allRows.Count;
            OnPropertyChanged(nameof(TotalCount));
            TrySelectPending(_allRows);
        }

        if (selectionAffected)
        {
            // A selected row changed state (disabled, unlocked, renamed...) or vanished: selection dependent commands
            // (Enable/Disable/Unlock...) and the details pane must re-evaluate.
            RaiseSelectionChanged();
        }
    }

    /// <summary>
    /// Applies removed, updated and new rows to the locally sorted <see cref="_allRows"/> without sorting all of them on
    /// the UI thread (a live update in a 50 000 row list must not freeze it): one pass drops removed rows and takes out
    /// updated ones, then updated and new rows are put back by binary search. The result is exactly what a stable sort
    /// of the changed list gives: equal keys keep their previous order, new rows follow the existing ones.
    /// </summary>
    /// <returns>True when the order of the rows changed (beyond removing rows and appending new ones).</returns>
    private bool MergeIntoSortedRows(
        string attribute,
        HashSet<ObjectRowViewModel> removed,
        HashSet<ObjectRowViewModel> updated,
        List<ObjectRowViewModel> added)
    {
        var comparer = RowSorting.CreateComparer(attribute, _localSortDescending, _services.Localizer.Culture, _session()?.Schema);
        var remaining = new List<ObjectRowViewModel>(_allRows.Count);
        var remainingOrigins = new List<int>(_allRows.Count);
        var inserts = new List<(ObjectRowViewModel Row, int Origin)>(updated.Count + added.Count);
        for (var i = 0; i < _allRows.Count; i++)
        {
            var row = _allRows[i];
            if (removed.Contains(row))
            {
                continue;
            }

            if (updated.Contains(row))
            {
                inserts.Add((row, i));
            }
            else
            {
                remaining.Add(row);
                remainingOrigins.Add(i);
            }
        }

        var origin = _allRows.Count;
        foreach (var row in added)
        {
            inserts.Add((row, origin++));
        }

        // Total order (key, previous position): the inserts in result order, and each one's place among the others.
        int Compare(ObjectRowViewModel row, int rowOrigin, ObjectRowViewModel other, int otherOrigin) =>
            comparer.Compare(row, other) is var byKey and not 0 ? byKey : rowOrigin.CompareTo(otherOrigin);

        inserts.Sort((a, b) => Compare(a.Row, a.Origin, b.Row, b.Origin));
        var result = new List<ObjectRowViewModel>(remaining.Count + inserts.Count);
        var next = 0;
        foreach (var (row, rowOrigin) in inserts)
        {
            // First remaining row after this one (the inserts are ordered, so the search starts where the previous ended).
            int low = next, high = remaining.Count;
            while (low < high)
            {
                var middle = low + ((high - low) / 2);
                if (Compare(remaining[middle], remainingOrigins[middle], row, rowOrigin) > 0)
                {
                    high = middle;
                }
                else
                {
                    low = middle + 1;
                }
            }

            result.AddRange(remaining.GetRange(next, low - next));
            result.Add(row);
            next = low;
        }

        result.AddRange(remaining.GetRange(next, remaining.Count - next));
        var reordered = false;
        if (removed.Count == 0 && added.Count == 0)
        {
            for (var i = 0; i < result.Count && !reordered; i++)
            {
                reordered = !ReferenceEquals(result[i], _allRows[i]);
            }
        }

        _allRows.Clear();
        _allRows.AddRange(result);
        return reordered;
    }

    /// <summary>Drops a removed row from <see cref="SelectedItem"/> (the view's multi-selection follows the Items reset).</summary>
    private void ForgetSelected(ObjectRowViewModel row)
    {
        if (ReferenceEquals(SelectedItem, row))
        {
            SelectedItem = null;
        }
    }

    private static bool IsInScope(string dn, string baseDn, SearchScope scope)
    {
        if (!DistinguishedName.TryParse(dn, out var target) || !DistinguishedName.TryParse(baseDn, out var root))
        {
            return false;
        }

        return scope switch
        {
            SearchScope.Base => target.Equals(root),
            SearchScope.OneLevel => target.Parent is { } parent && parent.Equals(root),
            _ => target.Equals(root) || target.IsDescendantOf(root),
        };
    }

    private void OnDirectoryChanged(object? sender, DirectoryChangesEventArgs e) =>
        _ = _services.Dispatcher.RunAsync(() => _ = HandleChangesAsync(e.Changes));

    /// <summary>Applies changes made by this application: removes deleted/moved-out rows, re-reads modified/new ones.</summary>
    internal async Task HandleChangesAsync(IReadOnlyList<DirectoryChange> changes)
    {
        var location = Location;
        var search = _lastSearch;
        if (location is null || search is null || _disposed)
        {
            return;
        }

        if (await HandleLocationChangeAsync(changes, location, search.BaseDn).ConfigureAwait(true))
        {
            return;
        }

        if (IsVirtual)
        {
            await HandleVirtualChangesAsync(changes, search.BaseDn).ConfigureAwait(true);
            return;
        }

        var refresh = new List<string>();
        var removed = false;
        var unlisted = 0;
        foreach (var change in changes)
        {
            // One change is published for the root of a moved/renamed/deleted subtree: rows listed below that root (a
            // subtree view like "Disabled users" listing users of a moved OU) changed their DN or are gone.
            if (change.Kind is not (DirectoryChangeKind.Deleted or DirectoryChangeKind.Moved)
                || !(change.ObjectKind == ObjectKind.Unknown || change.ObjectKind.IsContainer())
                || !DistinguishedName.TryParse(change.DistinguishedName, out var root)
                || RowKeysBelow(root) is not { Count: > 0 } below)
            {
                continue;
            }

            if (change.Kind == DirectoryChangeKind.Moved)
            {
                if (DistinguishedName.TryParse(change.CurrentDistinguishedName, out var target))
                {
                    await ReloadAfterMoveAsync(root, target).ConfigureAwait(true);
                    return;
                }

                continue;
            }

            removed |= RemoveRows(below);
        }

        foreach (var change in changes)
        {
            var oldKey = DnKey.For(change.DistinguishedName);
            switch (change.Kind)
            {
                case DirectoryChangeKind.Deleted:
                    removed |= RemoveRow(oldKey);
                    break;
                case DirectoryChangeKind.Moved:
                    var wasSelected = _rowsByDn.TryGetValue(oldKey, out var movedRow) && ReferenceEquals(SelectedItem, movedRow);
                    removed |= RemoveRow(oldKey);
                    if (IsInScope(change.CurrentDistinguishedName, search.BaseDn, location.Scope))
                    {
                        refresh.Add(change.CurrentDistinguishedName);
                        if (wasSelected)
                        {
                            // Renamed in place (F2): keep the object selected under its new DN.
                            _pendingSelectionKey = DnKey.For(change.CurrentDistinguishedName);
                        }
                    }

                    break;
                case DirectoryChangeKind.Created:
                    if (IsInScope(change.DistinguishedName, search.BaseDn, location.Scope))
                    {
                        refresh.Add(change.DistinguishedName);
                    }

                    break;
                default:
                    if (_rowsByDn.ContainsKey(oldKey))
                    {
                        refresh.Add(change.DistinguishedName);
                    }
                    else if (unlisted < MaxUnlistedRefresh && IsInScope(change.DistinguishedName, search.BaseDn, location.Scope))
                    {
                        // Not listed, but it may match the filter now (the base read applies the list filter).
                        refresh.Add(change.DistinguishedName);
                        unlisted++;
                    }

                    break;
            }
        }

        if (removed)
        {
            LoadedCount = _allRows.Count;
            OnPropertyChanged(nameof(TotalCount));
            ApplyLocalView();
        }

        if (refresh.Count > 0)
        {
            try
            {
                await RefreshObjectsAsync(refresh).ConfigureAwait(true);
            }
            catch (Exception ex) when (ex is DirectoryException or OperationCanceledException)
            {
                // The rows stay as they were; the next refresh (F5) shows the current state.
            }
        }
    }

    /// <summary>
    /// The listed container (search base) itself or a container above it was deleted, moved or renamed - one change
    /// is published for the root of a subtree: a deleted base shows the "no longer exists" state, a moved one is shown
    /// at its new DN (old prefix replaced by the new one) with the same chips, sort and columns.
    /// </summary>
    /// <param name="changes">The published changes.</param>
    /// <param name="location">The shown location.</param>
    /// <param name="baseDn">Resolved base DN of the last search (saved views may hold a domain placeholder).</param>
    private async Task<bool> HandleLocationChangeAsync(IReadOnlyList<DirectoryChange> changes, ListLocation location, string baseDn)
    {
        if (!DistinguishedName.TryParse(baseDn, out var current))
        {
            return false;
        }

        foreach (var change in changes)
        {
            if (change.Kind is not (DirectoryChangeKind.Deleted or DirectoryChangeKind.Moved)
                || !DistinguishedName.TryParse(change.DistinguishedName, out var changed)
                || !(current.Equals(changed) || current.IsDescendantOf(changed)))
            {
                continue;
            }

            if (change.Kind == DirectoryChangeKind.Deleted)
            {
                Status.Operation?.Dispose();
                ClearRows();
                Error = _services.Localizer[L.List.LocationDeleted];
                Status.Show(PageStatus.Attention(
                    $"{Error} {_services.Localizer[L.ListStatus.GoneNext]}",
                    new PageStatusLog(L.List.LocationDeleted),
                    canClose: false));
                return true;
            }

            if (!DistinguishedName.TryParse(change.CurrentDistinguishedName, out var target))
            {
                continue;
            }

            var rebased = Rebase(current, changed, target).ToString();

            // A renamed container gets its new name as title; otherwise only the base DN changes.
            var moved = location.Kind == ListLocationKind.Container && current.Equals(changed)
                ? location with { BaseDn = rebased, Title = ListLocation.ForContainer(rebased).Title }
                : location with { BaseDn = rebased };
            _history.ReplaceCurrent(moved);
            Location = moved;
            NotifyNavigationCommands();
            Navigated?.Invoke(this, EventArgs.Empty);
            await ReloadAfterMoveAsync(changed, target).ConfigureAwait(true);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Reloads the list after <paramref name="oldDn"/> moved to <paramref name="newDn"/>; the selected object (the moved
    /// container itself, e.g. renamed with F2 in a subtree list, or an object below it) stays selected.
    /// </summary>
    private Task ReloadAfterMoveAsync(DistinguishedName oldDn, DistinguishedName newDn)
    {
        if (SelectedItem is { } selected && DistinguishedName.TryParse(selected.Dn, out var dn) && (dn.Equals(oldDn) || dn.IsDescendantOf(oldDn)))
        {
            _pendingSelectionKey = DnKey.For(Rebase(dn, oldDn, newDn).ToString());
        }

        return LoadAsync();
    }

    /// <summary><paramref name="dn"/> (equal to or below <paramref name="oldAncestor"/>) with that prefix replaced by <paramref name="newAncestor"/>.</summary>
    private static DistinguishedName Rebase(DistinguishedName dn, DistinguishedName oldAncestor, DistinguishedName newAncestor)
    {
        var result = newAncestor;
        for (var i = dn.Rdns.Count - oldAncestor.Rdns.Count - 1; i >= 0; i--)
        {
            result = result.Child(dn.Rdns[i].Type, dn.Rdns[i].Value);
        }

        return result;
    }

    /// <summary>Keys of the listed rows strictly below <paramref name="root"/>.</summary>
    private List<string> RowKeysBelow(DistinguishedName root)
    {
        var suffix = "," + DnKey.For(root.ToString());
        var below = new List<string>();
        foreach (var key in _rowsByDn.Keys)
        {
            // The suffix test is cheap; parsing confirms it (an escaped comma in a name could fake the suffix).
            if (key.EndsWith(suffix, StringComparison.Ordinal) && DistinguishedName.TryParse(key, out var dn) && dn.IsDescendantOf(root))
            {
                below.Add(key);
            }
        }

        return below;
    }

    private bool RemoveRow(string key)
    {
        if (!_rowsByDn.Remove(key, out var row))
        {
            return false;
        }

        _rowsVersion++;
        _allRows.Remove(row);
        ForgetSelected(row);
        return true;
    }

    /// <summary>
    /// Removes the rows with these keys in one pass over the list: a deleted OU can take thousands of rows of a large
    /// subtree view, and removing them one by one would scan the list once per row on the UI thread.
    /// </summary>
    private bool RemoveRows(IReadOnlyCollection<string> keys)
    {
        var gone = new HashSet<ObjectRowViewModel>();
        foreach (var key in keys)
        {
            if (_rowsByDn.Remove(key, out var row))
            {
                gone.Add(row);
            }
        }

        if (gone.Count == 0)
        {
            return false;
        }

        _rowsVersion++;
        _allRows.RemoveAll(gone.Contains);
        if (SelectedItem is { } selected && gone.Contains(selected))
        {
            SelectedItem = null;
        }

        return true;
    }

    /// <param name="session">Session of the load.</param>
    /// <param name="location">The loaded location.</param>
    /// <param name="baseDn">Resolved base of the load's own search (never the shared last search: a newer load may have replaced it).</param>
    /// <param name="generation">The load's generation; a stale watch is disposed right away.</param>
    private async Task StartWatchingAsync(IDirectorySession session, ListLocation location, string baseDn, int generation)
    {
        if (location.Kind != ListLocationKind.Container || !_services.Settings.Current.LiveUpdates || _disposed || generation != _generation)
        {
            return;
        }

        try
        {
            var watch = await Task.Run(() => session.WatchAsync(baseDn, OnServerChange, CancellationToken.None)).ConfigureAwait(true);
            if (generation == _generation && !_disposed)
            {
                _watch = watch;
            }
            else if (watch is not null)
            {
                await Task.Run(() => watch.DisposeAsync().AsTask()).ConfigureAwait(true);
            }
        }
        catch (Exception ex) when (ex is DirectoryException or NotSupportedException or InvalidOperationException)
        {
            // Live updates are optional; the list stays a snapshot ("as of" time in the status bar).
        }
    }

    private async Task StopWatchingAsync()
    {
        var watch = Interlocked.Exchange(ref _watch, null);
        if (watch is null)
        {
            return;
        }

        try
        {
            await Task.Run(() => watch.DisposeAsync().AsTask()).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is DirectoryException or ObjectDisposedException or InvalidOperationException)
        {
            // Ignored: the subscription is gone either way.
        }
    }

    /// <summary>Change notification from the DC (background thread): debounce and refresh the reported objects.</summary>
    private void OnServerChange(string distinguishedName)
    {
        lock (_liveGate)
        {
            _liveChanged.Add(distinguishedName);
        }

        _ = _services.Dispatcher.RunAsync(() => _ = _liveRefresh.RunAsync(async _ =>
        {
            string[] pending;
            lock (_liveGate)
            {
                pending = [.. _liveChanged];
                _liveChanged.Clear();
            }

            try
            {
                // Not the debouncer's token: a newer notification cancels only the pending delay, never a refresh that
                // already took its DNs out of the queue (those changes would be lost until F5).
                await RefreshObjectsAsync(pending, _lifetime.Token).ConfigureAwait(true);
            }
            catch (Exception ex) when (ex is DirectoryException or OperationCanceledException)
            {
                // Best effort.
            }
        }));
    }

    private void TrySelectPending(IEnumerable<ObjectRowViewModel> candidates)
    {
        if (_pendingSelectionKey is null)
        {
            return;
        }

        var match = candidates.FirstOrDefault(r => r.Key == _pendingSelectionKey);
        if (match is not null)
        {
            _pendingSelectionKey = null;
            Select(match);
        }
    }

    private void Select(ObjectRowViewModel row)
    {
        SelectedItem = row;
        ScrollIntoViewRequested?.Invoke(this, row);
    }

    private ListLocation? UpLocation()
    {
        var location = Location;
        var session = _session();
        if (location?.UpDn is not { } up || session is null)
        {
            return null;
        }

        var resolved = ResolveBaseDn(up, session.Info.DefaultNamingContext);
        if (!DistinguishedName.TryParse(resolved, out var upDn)
            || !DistinguishedName.TryParse(session.Info.DefaultNamingContext, out var domain)
            || !(upDn.Equals(domain) || upDn.IsDescendantOf(domain)))
        {
            return null;
        }

        return upDn.Equals(domain)
            ? ListLocation.ForContainer(resolved, session.Info.DomainDnsName, ObjectIcon.Domain)
            : ListLocation.ForContainer(resolved);
    }

    private void NotifyNavigationCommands()
    {
        GoBackCommand.NotifyCanExecuteChanged();
        GoForwardCommand.NotifyCanExecuteChanged();
        GoUpCommand.NotifyCanExecuteChanged();
    }

    private void BuildColumns(ListLocation location)
    {
        var settings = _services.Settings.Current;
        _columnsFromLayout = settings.ColumnLayouts.TryGetValue(location.ColumnLayoutKey, out var layout) && layout.Count > 0;
        IEnumerable<(string Attribute, double Width)> columns = _columnsFromLayout
            ? layout!.Select(e => (e.Attribute, e.Width))
            : location.DefaultColumns.Select(a => (a, 0d));
        ReplaceColumns(columns);
    }

    /// <summary>
    /// The operator's own columns of the shown location are no longer in the settings (N13: "Restore default columns", saved
    /// in the settings window): the default columns again, read anew when they need attributes the last read did not ask for.
    /// A layout save still waiting for its delay (a width changed a moment before) is dropped: it would store the columns
    /// again as the operator's own.
    /// </summary>
    private void RestoreDefaultColumnsWhenForgotten()
    {
        if (!_columnsFromLayout || Location is not { } location
            || (_services.Settings.Current.ColumnLayouts.TryGetValue(location.ColumnLayoutKey, out var layout) && layout.Count > 0))
        {
            return;
        }

        _layoutSaver.Cancel();
        var requested = _lastSearch?.Attributes ?? [];
        BuildColumns(location);
        if (_localSortAttribute is not null)
        {
            SetSortIndicator(_localSortAttribute, _localSortDescending);
        }
        else if (_serverSort is not null)
        {
            SetSortIndicator(_serverSort.Attribute, _serverSort.Descending);
        }

        if (Columns.Any(c => !ColumnSets.IsPseudo(c.Attribute) && !requested.Contains(c.Attribute, StringComparer.OrdinalIgnoreCase)))
        {
            LoadAsync().Forget();
        }
    }

    private void ReplaceColumns(IEnumerable<(string Attribute, double Width)> columns)
    {
        foreach (var column in Columns)
        {
            column.PropertyChanged -= OnColumnChanged;
        }

        Columns.Clear();
        foreach (var (attribute, width) in columns.DistinctBy(c => c.Attribute, StringComparer.OrdinalIgnoreCase))
        {
            var column = new ColumnViewModel(attribute, HeaderFor(attribute), width);
            column.PropertyChanged += OnColumnChanged;
            Columns.Add(column);
        }

        OnPropertyChanged(nameof(VisibleColumns));
    }

    /// <summary>Localized column header for an attribute or pseudo column.</summary>
    public string HeaderFor(string attribute)
    {
        var l = _services.Localizer;
        if (string.Equals(attribute, ColumnSets.TypeColumn, StringComparison.OrdinalIgnoreCase))
        {
            return l[L.Columns.Type];
        }

        if (string.Equals(attribute, ColumnSets.LocationColumn, StringComparison.OrdinalIgnoreCase))
        {
            return l[L.Columns.Location];
        }

        return string.Equals(attribute, Attr.Name, StringComparison.OrdinalIgnoreCase)
            ? l[L.Columns.Name]
            : l.AttributeName(attribute, _session()?.Schema);
    }

    private void OnColumnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ColumnViewModel.Width) or nameof(ColumnViewModel.IsVisible))
        {
            if (e.PropertyName == nameof(ColumnViewModel.IsVisible))
            {
                OnPropertyChanged(nameof(VisibleColumns));

                // Only visible columns are requested: a column shown again needs its attribute from the DC.
                if (sender is ColumnViewModel { IsVisible: true } column && !ColumnSets.IsPseudo(column.Attribute)
                    && _lastSearch is { } search && !search.Attributes.Contains(column.Attribute, StringComparer.OrdinalIgnoreCase))
                {
                    LoadAsync().Forget();
                }
            }

            _layoutSaver.RunAsync(_ => SaveLayoutAsync()).Forget();
        }
    }

    private Task SaveLayoutAsync()
    {
        var key = Location?.ColumnLayoutKey;
        if (key is null)
        {
            return Task.CompletedTask;
        }

        var entries = Columns.Where(c => c.IsVisible).Select(c => new ColumnLayoutEntry(c.Attribute, c.Width)).ToList();
        _columnsFromLayout = true;
        return _services.Settings.UpdateAsync(s => s.ColumnLayouts[key] = entries);
    }

    private void OnChipChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FilterChipViewModel.IsActive) && Location is not null && !_settingChips)
        {
            LoadAsync().Forget();
        }
    }

    private void SetChipsSilently(IReadOnlyList<QuickFilterKind> active, IReadOnlyList<string>? savedFilters = null)
    {
        _settingChips = true;
        try
        {
            foreach (var chip in FilterChips)
            {
                chip.IsActive = active.Contains(chip.Kind);
            }

            foreach (var chip in SavedFilterChips)
            {
                chip.IsActive = savedFilters?.Contains(chip.Id, StringComparer.Ordinal) == true;
            }
        }
        finally
        {
            _settingChips = false;
        }
    }

    private string ChipTitle(QuickFilterKind kind) => kind switch
    {
        QuickFilterKind.Inactive => _services.Localizer.Format(DisplayNames.ChipKey(kind), _services.Settings.Current.InactiveDays),
        QuickFilterKind.Expiring => _services.Localizer.Format(DisplayNames.ChipKey(kind), _services.Settings.Current.ExpiringDays),
        _ => _services.Localizer[DisplayNames.ChipKey(kind)],
    };

    /// <summary>
    /// The chips of the saved filters (sorted by name). Returns true when an active filter changed or disappeared: the
    /// rows were read with the previous definition.
    /// </summary>
    /// <remarks>
    /// Filters are compared in their stored (serialized) form, as <see cref="Filters.FilterLibrary"/> does: a definition
    /// holds lists that compare by reference, and every settings write of any connection window deserializes new ones
    /// (copy-on-write settings), so a column width or recent container written anywhere must neither rebuild the chips
    /// nor read a list with an active chip again.
    /// </remarks>
    private bool RefreshSavedFilterChips()
    {
        Filters.SavedFilter[] filters = [.. _services.Settings.Current.SavedFilters];
        (string Id, string Json)[] snapshot = [.. filters.Select(f => (f.Id, JsonSerializer.Serialize(f, JsonSettingsStore.SerializerOptions)))];
        if (snapshot.SequenceEqual(_savedFilterSnapshot))
        {
            return false;
        }

        var previous = StoredForms(_savedFilterSnapshot);
        var current = StoredForms(snapshot);
        var active = SavedFilterChips.Where(c => c.IsActive).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        _savedFilterSnapshot = snapshot;
        foreach (var chip in SavedFilterChips)
        {
            chip.PropertyChanged -= OnChipChanged;
        }

        SavedFilterChips.Clear();
        _settingChips = true;
        try
        {
            foreach (var filter in filters.OrderBy(f => f.Name, StringComparer.Create(_services.Localizer.Culture, ignoreCase: true)))
            {
                var chip = new Filters.SavedFilterChipViewModel(filter.Id, filter.Name, filter.Description) { IsActive = active.Contains(filter.Id) };
                chip.PropertyChanged += OnChipChanged;
                SavedFilterChips.Add(chip);
            }
        }
        finally
        {
            _settingChips = false;
        }

        return active.Any(id => !previous.TryGetValue(id, out var old) || !current.TryGetValue(id, out var now)
            || !string.Equals(old, now, StringComparison.Ordinal));

        static Dictionary<string, string> StoredForms((string Id, string Json)[] filters) =>
            filters.DistinctBy(f => f.Id, StringComparer.Ordinal).ToDictionary(f => f.Id, f => f.Json, StringComparer.Ordinal);
    }

    private void OnSettingsChanged(object? sender, EventArgs e) => _ = _services.Dispatcher.RunAsync(() =>
    {
        if (!_disposed && RefreshSavedFilterChips() && Location is not null)
        {
            LoadAsync().Forget();
        }

        if (!_disposed)
        {
            RestoreDefaultColumnsWhenForgotten();
        }

        var days = QuickFilterDays.From(_services.Settings.Current);
        if (_disposed || days == _days)
        {
            // Most settings changes (column widths, recent containers...) do not concern the chips.
            return;
        }

        var previous = _days;
        _days = days;
        var reload = false;
        foreach (var (kind, changed) in new[]
        {
            (QuickFilterKind.Inactive, days.Inactive != previous.Inactive),
            (QuickFilterKind.Expiring, days.Expiring != previous.Expiring),
        })
        {
            if (changed)
            {
                var chip = FilterChips.Single(c => c.Kind == kind);
                chip.Title = ChipTitle(kind);
                reload |= chip.IsActive;
            }
        }

        if (reload && Location is not null)
        {
            // The rows were read with the previous threshold: the chip's title and the list must agree.
            LoadAsync().Forget();
        }
    });

    private void OnCultureChanged(object? sender, EventArgs e)
    {
        foreach (var column in Columns)
        {
            column.Header = HeaderFor(column.Attribute);
        }

        foreach (var chip in FilterChips)
        {
            chip.Title = ChipTitle(chip.Kind);
        }

        if (_rowContext is { } context)
        {
            var updated = new RowContext(_services.Localizer, _services.Sessions.Formatter, context.Policy, context.Now);
            _rowContext = updated;
            var virtualRows = _virtualRows is { } rows ? rows.LoadedRows.Concat(rows.Placeholders).Concat(rows.ReleasedRows) : [];
            foreach (var row in _allRows.Concat(virtualRows))
            {
                row.Reformat(updated);
            }
        }

        // Built-in views, search and Find results: tab header and address text in the new language.
        if (Location is { } location && location.Relocalize(_services.Localizer) is var localized && !ReferenceEquals(localized, location))
        {
            _history.ReplaceCurrent(localized);
            Location = localized;
        }

        // Collation and the localized Type/Location texts changed: keep a local sort exact (live updates insert rows
        // by binary search into the sorted list).
        if (_localSortAttribute is not null && !IsLoading)
        {
            ApplyLocalSortAsync().Forget();
        }

        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(QuickFilterStatus));
        OnPropertyChanged(nameof(SelectionText));
        OnPropertyChanged(nameof(EmptyState));
    }

    private void OnSelectedItemsChanged(object? sender, NotifyCollectionChangedEventArgs e) => RaiseSelectionChanged();

    // ---- Status line (track V, stage V2) ---------------------------------------------------------------------------

    /// <summary>
    /// Every change of what <see cref="StatusText"/> or <see cref="SelectionText"/> say is a change of the summary in
    /// the status line; rows that arrive while a load runs are its progress.
    /// </summary>
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        switch (e.PropertyName)
        {
            case nameof(StatusText) or nameof(SelectionText):
                UpdateIdleStatus();
                break;
            case nameof(LoadedCount) when IsLoading:
                Status.Operation?.Report(ReadingText(LoadedCount), log: new PageStatusLog(L.ListStatus.Reading, LoadedCount));
                break;
            // TotalCount: the rows read change while those shown stay empty (a live update brings or takes a row the text
            // hides), and whether the text hides anything - the sentence and its action - changes with them.
            case nameof(IsLoading) or nameof(Error) or nameof(Partial) or nameof(Rows) or nameof(Location) or nameof(QuickFilterText)
                or nameof(TotalCount):
                RaiseEmptiness();
                break;
        }
    }

    // ---- Empty list and placeholder rows (stage V2b-5b) -------------------------------------------------------------

    /// <summary>The list has no rows now, or has some again: what it says instead of rows changes.</summary>
    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        var empty = Rows.Count == 0;
        if (empty != _rowsEmpty)
        {
            _rowsEmpty = empty;
            RaiseEmptiness();
        }
    }

    private void RaiseEmptiness()
    {
        OnPropertyChanged(nameof(ShowsSkeleton));
        OnPropertyChanged(nameof(EmptyState));
    }

    /// <summary>The same list: the same kind of location with the same base, scope, filter, view and search text.</summary>
    private static bool SameSource(ListLocation? shown, ListLocation next) =>
        shown is not null
        && shown.Kind == next.Kind
        && shown.Scope == next.Scope
        && string.Equals(shown.BaseDn, next.BaseDn, StringComparison.OrdinalIgnoreCase)
        && string.Equals(shown.Filter, next.Filter, StringComparison.Ordinal)
        && string.Equals(shown.ViewId, next.ViewId, StringComparison.Ordinal)
        && string.Equals(shown.SearchText, next.SearchText, StringComparison.Ordinal);

    /// <summary>
    /// What is loaded, in one sentence: "428 objects · 0.17 s · as of 14:35:02", the virtual list summary, "Stopped – 150
    /// objects loaded (incomplete list)"; empty before the first load.
    /// </summary>
    private string LoadedSummary()
    {
        var l = _services.Localizer;
        if (Partial)
        {
            return l.Format(L.List.Partial, LoadedCount);
        }

        if (LoadedAt is null)
        {
            return string.Empty;
        }

        if (IsVirtual)
        {
            return VirtualStatusText();
        }

        var seconds = (Elapsed ?? TimeSpan.Zero).TotalSeconds.ToString("0.00", l.Culture);
        return l.Format(L.List.LoadSummary, LoadedCount, seconds, LoadedAt.Value.ToString("T", l.Culture));
    }

    /// <summary>The summary of the status line: what is loaded and how many rows are selected.</summary>
    private void UpdateIdleStatus()
    {
        if (_disposed)
        {
            return;
        }

        var loaded = Error is null ? LoadedSummary() : string.Empty;
        if (loaded.Length == 0 && Error is null && LoadedAt is null)
        {
            loaded = _nothingLoadedText;
        }

        var selected = SelectionText;
        Status.SetIdle(loaded.Length == 0 || selected.Length == 0 ? loaded + selected : $"{loaded} · {selected}");
    }

    /// <summary>"Reading “Kraków”…", then "Reading “Kraków”: 1 500 objects so far…".</summary>
    private string ReadingText(int count)
    {
        var l = _services.Localizer;
        return count <= 0
            ? l.Format(L.ListStatus.Reading, Title)
            : l.Format(L.ListStatus.ReadingCount, Title, PageStatusText.Objects(l, count));
    }

    /// <summary>The operator stopped the load: what is there, and that Refresh reads the whole list.</summary>
    private PageStatus StoppedStatus()
    {
        var l = _services.Localizer;
        return PageStatus.Attention(
            l.Format(L.ListStatus.Stopped, Title, PageStatusText.Objects(l, LoadedCount)),
            new PageStatusLog(L.ListStatus.Stopped, LoadedCount),
            new PageStatusAction(l[L.Commands.Refresh], RefreshCommand));
    }

    /// <summary>
    /// The list could not be read: what was tried, why it failed, what to do, with Retry. It stays until the next load:
    /// it is the only explanation of the empty list.
    /// </summary>
    private PageStatus ReadFailedStatus(string reason, ResultCode code)
    {
        var l = _services.Localizer;
        return PageStatus.Error(
            PageStatusText.Failure(l.Format(L.ListStatus.ReadFailed, Title), reason, l[L.ListStatus.ReadFailedNext], code),
            new PageStatusLog(L.ListStatus.ReadFailed).WithCode(code),
            new PageStatusAction(l[L.Common.Retry], RefreshCommand),
            canClose: false);
    }

    private void RaiseSelectionChanged()
    {
        OnPropertyChanged(nameof(Selection));
        OnPropertyChanged(nameof(SelectionText));
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>Columns and rows to export (rows are formatted off the UI thread with <see cref="ObjectRowViewModel.FormatUncached"/>).</summary>
public sealed record ListExportSnapshot(IReadOnlyList<(string Attribute, string Header)> Columns, IReadOnlyList<ObjectRowViewModel> Rows)
{
    /// <summary>Formats all cells (call on a background thread for large lists).</summary>
    public IEnumerable<IReadOnlyList<string>> FormatRows() =>
        Rows.Select(r => (IReadOnlyList<string>)[.. Columns.Select(c => r.FormatUncached(c.Attribute))]);

    /// <summary>
    /// Columns whose values are secrets (passwords, LAPS... and the confidential attributes of <paramref name="schema"/>):
    /// they are exported only after the operator confirmed it.
    /// </summary>
    public IReadOnlyList<(string Attribute, string Header)> SecretColumns(ISchemaCatalog? schema) =>
        [.. Columns.Where(c => SecretAttributes.IsSecret(c.Attribute, schema))];

    /// <summary>The same rows without the given columns.</summary>
    public ListExportSnapshot WithoutColumns(IEnumerable<string> attributes)
    {
        var excluded = new HashSet<string>(attributes, StringComparer.OrdinalIgnoreCase);
        return this with { Columns = [.. Columns.Where(c => !excluded.Contains(c.Attribute))] };
    }

    /// <summary>Default export file name from a list title (invalid file name characters removed).</summary>
    public static string SuggestFileName(string title, DateTimeOffset now)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['/', '\\', ':', '*', '?', '"', '<', '>', '|']).ToHashSet();
        var clean = new string([.. (title ?? string.Empty).Select(c => invalid.Contains(c) ? '_' : c)]).Trim();
        return $"{(clean.Length == 0 ? "export" : clean)}_{now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture)}.csv";
    }
}
