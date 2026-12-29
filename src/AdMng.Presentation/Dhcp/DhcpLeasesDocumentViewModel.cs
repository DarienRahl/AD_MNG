using System.ComponentModel;
using AdMng.Core.Computers.Remote;
using AdMng.Core.Dhcp;
using AdMng.Core.Directory;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Dhcp;

/// <summary>
/// Leases and reservations of one scope, or a search over every scope of one server (Track N, stage N4 first part,
/// docs/dev/n4-dhcp-read.md 5). The entries arrive one scope at a time and fill <see cref="Rows"/> as they do; scopes are read
/// by address, so the list stays ordered by the number of the addresses. A search keeps only what matches. Only active leases
/// (and every reservation) are read unless <see cref="AllStates"/>. Read on demand only, read-only (rule 5), in memory only
/// (rule 1). A connection change drops everything; the tab then waits for Refresh.
/// </summary>
public sealed partial class DhcpLeasesDocumentViewModel : DhcpDocumentBase
{
    private List<DhcpLeaseRowViewModel> _all = [];
    private int _reserved;
    private int _scopes;
    private int _scopesRead;
    private int _scopesFailed;

    public DhcpLeasesDocumentViewModel(DhcpServices services, DhcpLeasesRequest request)
        : base(services)
    {
        Request = request ?? throw new ArgumentNullException(nameof(request));
    }

    /// <summary>The scope or the search the tab shows.</summary>
    public DhcpLeasesRequest Request { get; private set; }

    /// <summary>The tab shows a search over all scopes (the scope column matters).</summary>
    public bool IsSearch => Request.IsSearch;

    public override string Title => Request.IsSearch
        ? Localizer.Format(L.Dhcp.SearchTitle, Request.HostName)
        : Localizer.Format(L.Dhcp.LeasesTitle, Request.ScopeId!, Request.HostName);

    public override string SelectionText => SelectedRow?.IPAddress ?? string.Empty;

    /// <summary>What the tab shows: the scope with its name, or what was searched for.</summary>
    public string Heading => Request.IsSearch
        ? Localizer.Format(L.Dhcp.SearchHeading, Request.SearchText)
        : Request.ScopeName is { Length: > 0 } name
            ? Localizer.Format(L.Dhcp.ScopeHeading, Localizer.Format(L.Dhcp.ScopeLabel, Request.ScopeId!, name))
            : Localizer.Format(L.Dhcp.ScopeHeading, Request.ScopeId!);

    /// <summary>The entries that pass the search text, by address.</summary>
    public BulkObservableCollection<DhcpLeaseRowViewModel> Rows { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionText))]
    public partial DhcpLeaseRowViewModel? SelectedRow { get; set; }

    /// <summary>Every lease state (offered, declined, expired…) instead of the active leases only; reads again.</summary>
    [ObservableProperty]
    public partial bool AllStates { get; set; }

    /// <summary>"Shown: 3 of 12" while the search text hides rows, else empty.</summary>
    [ObservableProperty]
    public partial string FilterText { get; private set; } = string.Empty;

    /// <summary>What the list says when it has no rows; <see cref="EmptyListState.None"/> while it has, is read or failed.</summary>
    public EmptyListState EmptyState
    {
        get
        {
            if (IsLoading || Error is not null || Rows.Count > 0)
            {
                return EmptyListState.None;
            }

            if (_all.Count > 0)
            {
                return new EmptyListState(Localizer[L.Dhcp.NoLeasesMatch], ObjectIcon.Query, new PageStatusAction(Localizer[L.Dhcp.ClearFilters], ClearFiltersCommand));
            }

            return IsComplete && _scopesFailed == 0
                ? new EmptyListState(
                    Localizer[Request.IsSearch ? L.Dhcp.NothingFound : L.Dhcp.NoLeases],
                    ObjectIcon.Server,
                    new PageStatusAction(RefreshLabel, RefreshCommand))
                : EmptyListState.None;
        }
    }

    /// <summary>Scopes a search could not read.</summary>
    protected override PageStatus? DocumentLastingState => _scopesFailed == 0
        ? null
        : PageStatus.Attention(
            Localizer.Format(L.Dhcp.ScopesFailed, Number(_scopesFailed)),
            new PageStatusLog(L.Dhcp.ScopesFailed, _scopesFailed));

    /// <summary>
    /// Another search on the same tab: drops what is shown, clears the filter (it belonged to the old results) and searches
    /// again, in the forest the window is connected to (the operator asked from a server of that forest). Nothing for a scope
    /// tab.
    /// </summary>
    public Task ApplyAsync(DhcpLeasesRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.IsSearch || !Request.IsSearch)
        {
            return Task.CompletedTask;
        }

        SearchText = string.Empty;
        Request = request;
        OnPropertyChanged(nameof(Request));
        OnPropertyChanged(nameof(Heading));
        return ReopenAsync();
    }

    // ---- Commands ------------------------------------------------------------------------------------------------------

    [RelayCommand]
    private void ClearFilters() => SearchText = string.Empty;

    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task ExportCsvAsync()
    {
        var rows = Rows.ToList();
        IReadOnlyList<string> headers =
        [
            .. new[]
            {
                L.Dhcp.ColumnScope, L.Dhcp.ColumnAddress, L.Dhcp.ColumnMac, L.Dhcp.ColumnHostName, L.Dhcp.ColumnReservationName,
                L.Dhcp.ColumnState, L.Dhcp.ColumnExpiry, L.Dhcp.ColumnReserved, L.Dhcp.ColumnDescription,
            }.Select(key => Localizer[key]),
        ];
        var subject = Request.IsSearch ? Request.HostName : Request.ScopeId!;
        return DhcpExport.ExportCsvAsync(
            Services,
            Localizer.Format(L.Dhcp.LeasesFileName, subject),
            headers,
            rows.Count,
            rows.Select(r => (IReadOnlyList<string>)
            [
                r.ScopeText, r.IPAddress, r.ClientId, r.HostName, r.ReservationName, r.StateText, r.ExpiryText, r.ReservedText, r.Description,
            ]));
    }

    private bool CanExport() => !IsLoading && Rows.Count > 0;

    // ---- Load ----------------------------------------------------------------------------------------------------------

    protected override bool ContactsServer => true;

    protected override async Task LoadCoreAsync(IDirectorySession session, int generation, CancellationToken cancellationToken)
    {
        var request = Request;
        var allStates = AllStates;
        var query = request.IsSearch ? DhcpLeaseQuery.Parse(request.SearchText) : null;
        var remote = await Services.ConnectAsync(request.HostName, session, cancellationToken).ConfigureAwait(true);
        try
        {
            await ReadAsync(remote, request, allStates, query, generation, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            await DhcpServices.CloseAsync(remote).ConfigureAwait(true);
        }
    }

    /// <summary>The scopes of the request, then their entries, one batch per scope.</summary>
    private async Task ReadAsync(
        IDhcpServerSession remote,
        DhcpLeasesRequest request,
        bool allStates,
        DhcpLeaseQuery? query,
        int generation,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<(string Id, string? Name)> scopes;
        if (request.IsSearch)
        {
            ReportStage(generation, L.Dhcp.StageScopes);
            var all = await Task.Run(() => remote.GetScopesAsync(cancellationToken), cancellationToken).ConfigureAwait(true);
            scopes = [.. all.OrderBy(scope => scope.ScopeId, DhcpAddresses.Comparer).Select(scope => (scope.ScopeId, scope.Name))];
        }
        else
        {
            scopes = [(request.ScopeId!, request.ScopeName)];
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (generation != Generation)
        {
            return;
        }

        _scopes = scopes.Count;
        var names = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, name) in scopes)
        {
            names.TryAdd(id, name);
        }

        var ids = scopes.Select(scope => scope.Id).ToList();
        await Task.Run(
            async () =>
            {
                await foreach (var batch in DhcpLeaseReader.ReadAsync(remote, ids, allStates, query, cancellationToken).ConfigureAwait(false))
                {
                    // A search skips a scope that fails; the tab of one scope has nothing to show without it.
                    if (!request.IsSearch && batch.Failure is { } failure)
                    {
                        throw new RemoteActionException(failure);
                    }

                    var rows = batch.Entries
                        .Select(entry => new DhcpLeaseRowViewModel(entry, names.GetValueOrDefault(entry.ScopeId), Localizer))
                        .ToList();
                    await Services.Dispatcher.InvokeAsync(
                        () =>
                        {
                            if (generation == Generation && !IsDisposed)
                            {
                                Add(rows, batch.Failure is not null, generation);
                            }
                        },
                        UiDispatchPriority.Background).ConfigureAwait(false);
                }
            },
            cancellationToken).ConfigureAwait(true);
    }

    protected override void DropData()
    {
        _all = [];
        _reserved = 0;
        _scopes = 0;
        _scopesRead = 0;
        _scopesFailed = 0;
        SelectedRow = null;
        Rows.ReplaceAll([]);
        FilterText = string.Empty;
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(EmptyState));
    }

    protected override void OnLoadEnded()
    {
        LoadedText = Summary();
        OnPropertyChanged(nameof(EmptyState));
    }

    protected override void RefreshCommands() => ExportCsvCommand.NotifyCanExecuteChanged();

    protected override void ApplyFilters()
    {
        var query = DhcpLeaseQuery.Parse(SearchText);
        var shown = query.IsEmpty ? _all : [.. _all.Where(row => query.Matches(row.Entry))];
        var keep = SelectedRow;
        Rows.ReplaceAll(shown);
        SelectedRow = keep is not null && shown.Contains(keep) ? keep : null;
        UpdateFilterText();
        OnPropertyChanged(nameof(EmptyState));
        ExportCsvCommand.NotifyCanExecuteChanged();
    }

    protected override void OnCultureChanged()
    {
        foreach (var row in _all)
        {
            row.RefreshTexts();
        }

        OnPropertyChanged(nameof(Heading));
        ApplyFilters();
        LoadedText = IsComplete || _all.Count > 0 ? Summary() : string.Empty;
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(IsLoading) or nameof(Error))
        {
            base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(EmptyState)));
        }
    }

    partial void OnAllStatesChanged(bool value)
    {
        // A tab that waits for Refresh after a connection change does not connect because a box was ticked.
        if (Generation > 0 && !IsConnectionChanged && !IsDisposed)
        {
            LoadAsync().Forget();
        }
    }

    private void Add(IReadOnlyList<DhcpLeaseRowViewModel> rows, bool failed, int generation)
    {
        _scopesRead++;
        if (failed)
        {
            _scopesFailed++;
        }

        var query = DhcpLeaseQuery.Parse(SearchText);
        _all.AddRange(rows);
        _reserved += rows.Count(row => row.IsReserved);
        Rows.AddRange(query.IsEmpty ? rows : rows.Where(row => query.Matches(row.Entry)));
        UpdateFilterText();
        OnPropertyChanged(nameof(EmptyState));
        ReportStage(generation, L.Dhcp.StageLeases, _scopesRead, _scopes, _all.Count);
    }

    private void UpdateFilterText() => FilterText = Rows.Count == _all.Count
        ? string.Empty
        : Localizer.Format(L.Dhcp.FilterShown, Number(Rows.Count), Number(_all.Count));

    /// <summary>Counts only; empty for a read that failed.</summary>
    private string Summary() => Error is not null
        ? string.Empty
        : Request.IsSearch
            ? Localizer.Format(L.Dhcp.SearchSummary, Number(_all.Count), Number(_scopesRead - _scopesFailed), Number(_scopes))
            : Localizer.Format(L.Dhcp.LeasesSummary, Number(_all.Count), Number(_reserved));
}
