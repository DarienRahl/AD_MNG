using System.ComponentModel;
using System.Runtime.CompilerServices;
using AdMng.Core.Directory;
using AdMng.Core.DnsZones;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.GroupPolicy;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.DnsZones;

/// <summary>
/// The records of one DNS zone, or the results of a search over all zones (Track N, stage N1, docs/dev/n-dns-dhcp.md 5.2),
/// streamed in batches into <see cref="Rows"/>. The search text, address, type, stale only and deleted only filters narrow
/// what is shown; they read nothing. In memory only (rule 1): a new read, another search, a session change and closing the
/// tab drop everything. Records are changed only through the change plan (rule 5, <c>.Changes.cs</c>).
/// </summary>
public sealed partial class DnsRecordsDocumentViewModel : DnsDocumentBase
{
    private const int FirstBatchSize = 50;
    private static readonly TimeSpan FlushInterval = TimeSpan.FromMilliseconds(150);
    private static readonly IReadOnlyDictionary<string, string> NoOwners = new Dictionary<string, string>();

    private readonly HashSet<DnsRecordType> _types = [];
    private List<DnsRecordRowViewModel> _all = [];
    private DnsZone? _zone;
    private int _stale;
    private int _deleted;
    private int _zones;
    private int _zonesSearched;
    private int _zonesFailed;
    private int _partitionsMissed;
    private int _empty;
    private int _truncated;
    private DnsRecordType? _typeFilter;
    private bool _buildingTypes;

    public DnsRecordsDocumentViewModel(DnsZonesServices services, DnsRecordsRequest request)
        : base(services)
    {
        Request = request ?? throw new ArgumentNullException(nameof(request));
        RebuildTypeOptions();
    }

    /// <summary>The zone or the search the document shows.</summary>
    public DnsRecordsRequest Request { get; private set; }

    /// <summary>The document shows the results of a search (the zone column matters).</summary>
    public bool IsSearch => Request.IsSearch;

    public override string Title => Request.IsSearch
        ? Localizer[L.DnsZones.SearchTitle]
        : Localizer.Format(L.DnsZones.RecordsTitle, _zone?.Name ?? Request.ZoneName);

    public override string SelectionText => SelectedRow?.FullName ?? string.Empty;

    /// <summary>The records that pass the filters.</summary>
    public BulkObservableCollection<DnsRecordRowViewModel> Rows { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionText))]
    public partial DnsRecordRowViewModel? SelectedRow { get; set; }

    /// <summary>A whole address shows the records that point at it (also its PTR record); a part, addresses that contain it.</summary>
    [ObservableProperty]
    public partial string AddressText { get; set; } = string.Empty;

    /// <summary>"All types" and the types among the records read.</summary>
    public BulkObservableCollection<DnsRecordTypeOption> TypeOptions { get; } = [];

    [ObservableProperty]
    public partial DnsRecordTypeOption? SelectedType { get; set; }

    [ObservableProperty]
    public partial bool StaleOnly { get; set; }

    [ObservableProperty]
    public partial bool DeletedOnly { get; set; }

    /// <summary>"Shown: 3 of 12" while a filter hides records, else empty.</summary>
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
                return new EmptyListState(Localizer[L.DnsZones.NoRecordsMatch], ObjectIcon.Query, new PageStatusAction(Localizer[L.DnsZones.ClearFilters], ClearFiltersCommand));
            }

            return IsComplete
                ? new EmptyListState(
                    Localizer[Request.IsSearch ? L.DnsZones.NothingFound : L.DnsZones.NoRecords],
                    ObjectIcon.Domain,
                    new PageStatusAction(Localizer[L.DnsZones.RefreshCommand], RefreshCommand))
                : EmptyListState.None;
        }
    }

    /// <summary>Zones and partitions a search missed, names without readable records or read only in part.</summary>
    protected override PageStatus? DocumentLastingState
    {
        get
        {
            var sentences = new List<string>(4);
            if (_zonesFailed > 0)
            {
                sentences.Add(Localizer.Format(L.DnsZones.ZonesFailedNote, Number(_zonesFailed)));
            }

            if (_partitionsMissed > 0)
            {
                sentences.Add(Localizer.Format(L.DnsZones.PartitionsMissedNote, Number(_partitionsMissed)));
            }

            if (_truncated > 0)
            {
                sentences.Add(Localizer.Format(L.DnsZones.TruncatedNote, Number(_truncated)));
            }

            if (_empty > 0)
            {
                sentences.Add(Localizer.Format(L.DnsZones.EmptyNamesNote, Number(_empty)));
            }

            return sentences.Count == 0
                ? null
                : PageStatus.Attention(
                    string.Join(' ', sentences),
                    new PageStatusLog(L.DnsZones.ZonesFailedNote, _zonesFailed, _partitionsMissed, _truncated, _empty));
        }
    }

    /// <summary>
    /// Another search on the same tab: drops what is shown, clears the filters (they belonged to the old results) and
    /// searches again. Nothing for a zone tab.
    /// </summary>
    public Task ApplyAsync(DnsRecordsRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.IsSearch || !Request.IsSearch)
        {
            return Task.CompletedTask;
        }

        ClearFilters();
        Request = request;
        OnPropertyChanged(nameof(Request));
        OnPropertyChanged(nameof(Title));
        return LoadAsync();
    }

    [RelayCommand]
    private void ClearFilters()
    {
        SearchText = string.Empty;
        AddressText = string.Empty;
        StaleOnly = false;
        DeletedOnly = false;
        SelectedType = TypeOptions[0];
    }

    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task ExportCsvAsync()
    {
        var rows = Rows.ToList();
        IReadOnlyList<string> headers =
        [
            .. new[]
            {
                L.DnsZones.ColumnZone, L.DnsZones.ColumnRecordName, L.DnsZones.ColumnFullName, L.DnsZones.ColumnType, L.DnsZones.ColumnData,
                L.DnsZones.ColumnTtl, L.DnsZones.ColumnTimestamp, L.DnsZones.ColumnScavengeableFrom, L.DnsZones.ColumnState, L.DnsZones.ColumnOwner,
            }.Select(key => Localizer[key]),
        ];
        var subject = Request.IsSearch ? Services.Sessions.Current?.Info.DomainDnsName ?? string.Empty : _zone?.Name ?? Request.ZoneName;
        return DnsExport.ExportCsvAsync(
            Services,
            Localizer.Format(L.DnsZones.RecordsFileName, subject),
            headers,
            rows.Count,
            rows.Select(r => (IReadOnlyList<string>)
            [
                r.ZoneName, r.Name, r.FullName, r.TypeText, r.DataText,
                r.TtlText, r.TimestampText, r.ScavengeableFromText, r.StateText, r.OwnerText,
            ]));
    }

    private bool CanExport() => !IsLoading && Rows.Count > 0;

    // ---- Load ----------------------------------------------------------------------------------------------------------

    protected override async Task LoadCoreAsync(IDirectorySession session, int generation, CancellationToken cancellationToken)
    {
        var pageSize = Math.Clamp(Services.Settings.Current.PageSize, 1, 5000);
        var now = Services.Time.GetUtcNow();
        if (Request.IsSearch)
        {
            await SearchZonesAsync(session, generation, Request.Query, pageSize, now, cancellationToken).ConfigureAwait(true);
        }
        else
        {
            await ReadZoneAsync(session, generation, Request.ZoneDn, pageSize, now, cancellationToken).ConfigureAwait(true);
        }

        cancellationToken.ThrowIfCancellationRequested();
        await ResolveOwnersAsync(session, generation, cancellationToken).ConfigureAwait(true);
    }

    private async Task ReadZoneAsync(IDirectorySession session, int generation, string zoneDn, int pageSize, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ReportStage(generation, L.DnsZones.StageRecords, 0);
        var zone = await Task.Run(() => DnsZoneCatalogReader.ReadZoneAsync(session, zoneDn, cancellationToken), cancellationToken).ConfigureAwait(true)
            ?? throw new DirectoryException(DirectoryErrorKind.NoSuchObject, "The DNS zone was not found.");
        cancellationToken.ThrowIfCancellationRequested();
        if (generation != Generation)
        {
            return;
        }

        _zone = zone;
        OnPropertyChanged(nameof(Title));
        var counters = new DnsNodeCounters();
        var nodes = DnsNodeReader.ReadAsync(session, zone, null, pageSize, counters, cancellationToken);
        try
        {
            await StreamAndSortAsync(RowsAsync(zone, nodes, now, cancellationToken), generation, pageSize, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            if (generation == Generation)
            {
                _empty = counters.Empty;
                _truncated = counters.Truncated;
            }
        }
    }

    private async Task SearchZonesAsync(
        IDirectorySession session, int generation, DnsSearchQuery query, int pageSize, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ReportStage(generation, L.DnsZones.StageZones);
        var catalog = await Task.Run(() => DnsZoneCatalogReader.ReadAsync(session, pageSize, cancellationToken), cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        if (generation != Generation)
        {
            return;
        }

        // Forwarders have no records, a zone being deleted holds leftovers: neither is searched.
        var zones = catalog.Zones.Where(zone => zone.Kind is not (DnsZoneKind.ConditionalForwarder or DnsZoneKind.Deleted)).ToList();
        _zones = zones.Count;
        _partitionsMissed = catalog.DnsPartitionsNotRead;
        DnsSearchProgress? last = null;
        var onUi = Services.Dispatcher.CreateProgress<DnsSearchProgress>(p => OnSearchProgress(generation, p));
        var progress = new CallbackProgress(p =>
        {
            Volatile.Write(ref last, p);
            onUi.Report(p);
        });
        var hits = DnsZoneSearch.SearchAsync(session, zones, query, pageSize, progress, cancellationToken);
        try
        {
            await StreamAndSortAsync(RowsAsync(hits, now, cancellationToken), generation, pageSize, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            if (generation == Generation && Volatile.Read(ref last) is { } final)
            {
                _zonesSearched = final.ZonesSearched;
                _zonesFailed = final.ZonesFailed;
                _empty = final.EmptyNodes;
                _truncated = final.TruncatedNodes;
            }
        }
    }

    private void OnSearchProgress(int generation, DnsSearchProgress progress)
    {
        if (generation != Generation)
        {
            return;
        }

        _zonesSearched = progress.ZonesSearched;
        _zonesFailed = progress.ZonesFailed;
        ReportStage(generation, L.DnsZones.StageSearch, progress.ZonesSearched, progress.ZoneCount, progress.Hits);
    }

    private async IAsyncEnumerable<DnsRecordRowViewModel> RowsAsync(
        DnsZone zone, IAsyncEnumerable<DnsNode> nodes, DateTimeOffset now, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var node in nodes.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (node.Records.Count == 0)
            {
                yield return Row(zone, node, null, now);
                continue;
            }

            foreach (var record in node.Records)
            {
                yield return Row(zone, node, record, now);
            }
        }
    }

    private async IAsyncEnumerable<DnsRecordRowViewModel> RowsAsync(
        IAsyncEnumerable<DnsSearchHit> hits, DateTimeOffset now, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var hit in hits.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            yield return Row(hit.Zone, hit.Node, hit.Record, now);
        }
    }

    private DnsRecordRowViewModel Row(DnsZone zone, DnsNode node, DnsRecord? record, DateTimeOffset now) =>
        new(zone, node, record, Localizer, NoOwners, now);

    /// <summary>
    /// Reads <paramref name="rows"/> off the UI thread and hands them over in batches (the first one early, then one a page
    /// or every few frames); what was read stays when the read is stopped or fails. At the end the list is ordered.
    /// </summary>
    private async Task StreamAndSortAsync(IAsyncEnumerable<DnsRecordRowViewModel> rows, int generation, int pageSize, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Run(
                async () =>
                {
                    var time = Services.Time;
                    var buffer = new List<DnsRecordRowViewModel>(FirstBatchSize);
                    var limit = FirstBatchSize;
                    var lastFlush = time.GetTimestamp();
                    try
                    {
                        await foreach (var row in rows.WithCancellation(cancellationToken).ConfigureAwait(false))
                        {
                            buffer.Add(row);
                            if (buffer.Count >= limit || time.GetElapsedTime(lastFlush) >= FlushInterval)
                            {
                                await FlushAsync(buffer, generation).ConfigureAwait(false);
                                limit = Math.Max(pageSize, FirstBatchSize);
                                buffer = new List<DnsRecordRowViewModel>(limit);
                                lastFlush = time.GetTimestamp();
                            }
                        }
                    }
                    finally
                    {
                        await FlushAsync(buffer, generation).ConfigureAwait(false);
                    }
                },
                cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            await SortAsync(generation).ConfigureAwait(true);
        }
    }

    private Task FlushAsync(List<DnsRecordRowViewModel> batch, int generation) => batch.Count == 0
        ? Task.CompletedTask
        : Services.Dispatcher.InvokeAsync(
            () =>
            {
                if (generation == Generation && !IsDisposed)
                {
                    Add(batch, generation);
                }
            },
            UiDispatchPriority.Background);

    private void Add(List<DnsRecordRowViewModel> batch, int generation)
    {
        foreach (var row in batch)
        {
            _all.Add(row);
            if (row.IsStale)
            {
                _stale++;
            }

            if (row.IsDeleted)
            {
                _deleted++;
            }

            if (_types.Add(row.Type) && !TypeOptions.Any(option => option.Type == row.Type))
            {
                InsertTypeOption(row.Type);
            }
        }

        Rows.AddRange(batch.Where(Matches));
        UpdateFilterText();
        OnPropertyChanged(nameof(EmptyState));
        if (!Request.IsSearch)
        {
            ReportStage(generation, L.DnsZones.StageRecords, _all.Count);
        }
    }

    private async Task SortAsync(int generation)
    {
        if (generation != Generation || IsDisposed)
        {
            return;
        }

        var unsorted = _all;
        var sorted = await Task.Run(() => unsorted
            .OrderBy(r => r.ZoneName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.SortKey, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => DnsRecordTypes.Name(r.Type), StringComparer.Ordinal)
            .ThenBy(r => r.Record?.Data.Text, StringComparer.Ordinal)
            .ToList()).ConfigureAwait(true);
        if (generation != Generation || IsDisposed)
        {
            return;
        }

        _all = sorted;
        ApplyFilters();
    }

    private async Task ResolveOwnersAsync(IDirectorySession session, int generation, CancellationToken cancellationToken)
    {
        if (generation != Generation)
        {
            return;
        }

        var sids = _all.Select(row => row.OwnerSid).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (sids.Count == 0)
        {
            return;
        }

        ReportStage(generation, L.DnsZones.StageOwners, sids.Count);
        var owners = await Task.Run(() => TrusteeNames.ResolveAsync(session, sids, Localizer, cancellationToken), cancellationToken).ConfigureAwait(true);
        if (generation != Generation)
        {
            return;
        }

        foreach (var row in _all)
        {
            row.SetOwners(owners);
        }

        if (SearchText.Trim().Length > 0)
        {
            ApplyFilters();
        }
    }

    protected override void DropData()
    {
        _all = [];
        _zone = null;
        _stale = 0;
        _deleted = 0;
        _zones = 0;
        _zonesSearched = 0;
        _zonesFailed = 0;
        _partitionsMissed = 0;
        _empty = 0;
        _truncated = 0;
        _types.Clear();
        SelectedRow = null;
        Rows.ReplaceAll([]);
        FilterText = string.Empty;
        RebuildTypeOptions();
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(EmptyState));
    }

    protected override void OnLoadEnded()
    {
        LoadedText = Summary();
        OnPropertyChanged(nameof(EmptyState));
    }

    protected override void RefreshCommands()
    {
        ExportCsvCommand.NotifyCanExecuteChanged();
        RefreshChangeCommands();
    }

    protected override void ApplyFilters()
    {
        var shown = _all.Where(Matches).ToList();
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

        RebuildTypeOptions();
        ApplyFilters();
        LoadedText = IsLoading || (_all.Count == 0 && !IsComplete) ? string.Empty : Summary();
        RefreshChangeCommands();
    }

    partial void OnAddressTextChanged(string value) => ApplyFilters();

    partial void OnStaleOnlyChanged(bool value) => ApplyFilters();

    partial void OnDeletedOnlyChanged(bool value) => ApplyFilters();

    partial void OnSelectedTypeChanged(DnsRecordTypeOption? value)
    {
        // A list that rebuilds its options clears the selection of the view for a moment: that is no choice of the operator.
        if (_buildingTypes || value is null)
        {
            return;
        }

        _typeFilter = value.Type;
        ApplyFilters();
    }

    private bool Matches(DnsRecordRowViewModel row)
    {
        if ((StaleOnly && !row.IsStale) || (DeletedOnly && !row.IsDeleted) || (_typeFilter is { } type && row.Type != type))
        {
            return false;
        }

        if (!MatchesAddress(row, AddressText.Trim()))
        {
            return false;
        }

        var text = SearchText.Trim();
        return text.Length == 0
            || Has(row.FullName, text) || Has(row.DataText, text) || Has(row.TypeText, text) || Has(row.OwnerText, text);
    }

    private static bool Has(string value, string text) => value.Contains(text, StringComparison.OrdinalIgnoreCase);

    private static bool MatchesAddress(DnsRecordRowViewModel row, string typed)
    {
        if (typed.Length == 0)
        {
            return true;
        }

        if (DnsSearchQuery.TryParseAddress(typed, out var address))
        {
            return new DnsSearchQuery { Address = address }.Matches(row.Node, row.Record);
        }

        return row.Record?.Data is DnsAddressData data && Has(data.Address.ToString(), typed);
    }

    private void UpdateFilterText() => FilterText = Rows.Count == _all.Count
        ? string.Empty
        : Localizer.Format(L.DnsZones.FilterShown, Number(Rows.Count), Number(_all.Count));

    private string Number(int value) => value.ToString("N0", Localizer.Culture);

    private string Summary() => Request.IsSearch
        ? Localizer.Format(L.DnsZones.SearchSummary, Number(_all.Count), Number(_zonesSearched - _zonesFailed), Number(_zones))
        : Localizer.Format(L.DnsZones.RecordsSummary, Number(_all.Count), Number(_stale), Number(_deleted));

    private void RebuildTypeOptions()
    {
        _buildingTypes = true;
        try
        {
            var types = _typeFilter is { } chosen ? _types.Union([chosen]) : _types;
            TypeOptions.ReplaceAll(DnsRecordTypeOption.For(Localizer, types));
            SelectedType = TypeOptions.First(option => option.Type == _typeFilter);
        }
        finally
        {
            _buildingTypes = false;
        }
    }

    /// <summary>Adds a type in name order without resetting the list, so the view keeps its selection.</summary>
    private void InsertTypeOption(DnsRecordType type)
    {
        var option = DnsRecordTypeOption.Of(Localizer, type);
        var index = 1;
        while (index < TypeOptions.Count && StringComparer.OrdinalIgnoreCase.Compare(TypeOptions[index].Name, option.Name) < 0)
        {
            index++;
        }

        TypeOptions.InsertRange(index, [option]);
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(IsLoading) or nameof(Error))
        {
            base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(EmptyState)));
        }
    }

    private sealed class CallbackProgress(Action<DnsSearchProgress> report) : IProgress<DnsSearchProgress>
    {
        public void Report(DnsSearchProgress value) => report(value);
    }
}
