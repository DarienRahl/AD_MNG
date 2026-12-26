using System.ComponentModel;
using AdMng.Core.Directory;
using AdMng.Core.DnsZones;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.GroupPolicy;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.DnsZones;

/// <summary>
/// The DNS zones kept in Active Directory (Track N, stage N1, docs/dev/n-dns-dhcp.md 5.2): the zones of every partition the
/// window's domain controller holds, with their type, updates, aging, forwarders and owner, and a note for each partition it
/// does not hold or the account may not read. The search text narrows the list; a record search across all zones is asked
/// for here and shown by a records document. Read-only (rule 5), in memory only (rule 1).
/// </summary>
public sealed partial class DnsZonesDocumentViewModel : DnsDocumentBase
{
    private static readonly IReadOnlyDictionary<string, string> NoOwners = new Dictionary<string, string>();

    private DnsZoneCatalog? _catalog;
    private List<DnsZoneRowViewModel> _all = [];
    private string _server = string.Empty;

    public DnsZonesDocumentViewModel(DnsZonesServices services)
        : base(services)
    {
        RecordTypeOptions = DnsRecordTypeOption.For(Localizer, SearchableTypes);
        SelectedRecordType = RecordTypeOptions[0];
    }

    public override string Title => Localizer[L.DnsZones.ZonesTitle];

    public override string SelectionText => SelectedRow?.Name ?? string.Empty;

    /// <summary>The zones that pass the search text.</summary>
    public BulkObservableCollection<DnsZoneRowViewModel> Rows { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionText))]
    [NotifyCanExecuteChangedFor(nameof(OpenZoneCommand))]
    public partial DnsZoneRowViewModel? SelectedRow { get; set; }

    /// <summary>The partitions the list cannot show, with the domain controllers that hold them.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<DnsPartitionNote> PartitionNotes { get; private set; } = [];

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
                return new EmptyListState(Localizer[L.DnsZones.NoZonesMatch], ObjectIcon.Query, new PageStatusAction(Localizer[L.DnsZones.ClearFilters], ClearFiltersCommand));
            }

            return IsComplete
                ? new EmptyListState(Localizer[L.DnsZones.NoZones], ObjectIcon.Domain, new PageStatusAction(Localizer[L.DnsZones.RefreshCommand], RefreshCommand))
                : EmptyListState.None;
        }
    }

    // ---- Search across zones -------------------------------------------------------------------------------------------

    /// <summary>Part of a record name to search every zone for.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SearchHintText))]
    [NotifyCanExecuteChangedFor(nameof(SearchRecordsCommand))]
    public partial string RecordNameText { get; set; } = string.Empty;

    /// <summary>An IPv4 or IPv6 address to search every zone for.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SearchHintText))]
    [NotifyCanExecuteChangedFor(nameof(SearchRecordsCommand))]
    public partial string RecordAddressText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<DnsRecordTypeOption> RecordTypeOptions { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SearchHintText))]
    [NotifyCanExecuteChangedFor(nameof(SearchRecordsCommand))]
    public partial DnsRecordTypeOption? SelectedRecordType { get; set; }

    /// <summary>Why the search cannot start: nothing to look for, or an incomplete address; empty when it can.</summary>
    public string SearchHintText
    {
        get
        {
            if (RecordAddressText.Trim().Length > 0 && !DnsSearchQuery.TryParseAddress(RecordAddressText, out _))
            {
                return Localizer[L.DnsZones.SearchInvalidAddress];
            }

            return Query() is null ? Localizer[L.DnsZones.SearchNeedsCriteria] : string.Empty;
        }
    }

    private static IEnumerable<DnsRecordType> SearchableTypes =>
        Enum.GetValues<DnsRecordType>().Where(type => type != DnsRecordType.Unreadable);

    /// <summary>Asks for a records document with what was typed (name, address, type).</summary>
    [RelayCommand(CanExecute = nameof(CanSearchRecords))]
    private void SearchRecords()
    {
        if (Query() is { } query)
        {
            Services.RequestDocument(DnsRecordsRequest.ForSearch(query));
        }
    }

    private bool CanSearchRecords() => HasSession && Query() is not null;

    private DnsSearchQuery? Query()
    {
        System.Net.IPAddress? address = null;
        if (RecordAddressText.Trim().Length > 0)
        {
            if (!DnsSearchQuery.TryParseAddress(RecordAddressText, out var parsed))
            {
                return null;
            }

            address = parsed;
        }

        var query = new DnsSearchQuery { Text = RecordNameText, Address = address, Type = SelectedRecordType?.Type };
        return query.IsEmpty ? null : query;
    }

    // ---- Commands ------------------------------------------------------------------------------------------------------

    /// <summary>Asks for the records of the zone (the selected one without a parameter).</summary>
    [RelayCommand(CanExecute = nameof(CanOpenZone))]
    private void OpenZone(DnsZoneRowViewModel? row)
    {
        if ((row ?? SelectedRow) is { CanOpen: true } zone)
        {
            Services.RequestDocument(DnsRecordsRequest.ForZone(zone.Dn, zone.Name));
        }
    }

    private bool CanOpenZone(DnsZoneRowViewModel? row) => (row ?? SelectedRow)?.CanOpen == true;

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
                L.DnsZones.ColumnName, L.DnsZones.ColumnKind, L.DnsZones.ColumnPartition, L.DnsZones.ColumnUpdates, L.DnsZones.ColumnAging,
                L.DnsZones.ColumnScavengeableAfter, L.DnsZones.ColumnScavengingServers, L.DnsZones.ColumnForwarders, L.DnsZones.ColumnOwner, L.DnsZones.ColumnDn,
            }.Select(key => Localizer[key]),
        ];
        var domain = Services.Sessions.Current?.Info.DomainDnsName ?? string.Empty;
        return DnsExport.ExportCsvAsync(
            Services,
            Localizer.Format(L.DnsZones.ZonesFileName, domain),
            headers,
            rows.Count,
            rows.Select(r => (IReadOnlyList<string>)
            [
                r.Name, r.KindText, r.PartitionText, r.UpdatesText, r.AgingText,
                r.ScavengeableAfterText, r.ScavengingServersText, r.ForwardersText, r.OwnerText, r.Dn,
            ]));
    }

    private bool CanExport() => !IsLoading && Rows.Count > 0;

    // ---- Load ----------------------------------------------------------------------------------------------------------

    protected override async Task LoadCoreAsync(IDirectorySession session, int generation, CancellationToken cancellationToken)
    {
        ReportStage(generation, L.DnsZones.StageZones);
        var pageSize = Math.Clamp(Services.Settings.Current.PageSize, 1, 5000);
        var catalog = await Task.Run(() => DnsZoneCatalogReader.ReadAsync(session, pageSize, cancellationToken), cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        if (generation != Generation)
        {
            return;
        }

        _catalog = catalog;
        _server = session.Info.Server;
        _all = [.. catalog.Zones.Select(zone => new DnsZoneRowViewModel(zone, Localizer, NoOwners))];
        PartitionNotes = Notes();
        ApplyFilters();

        var sids = catalog.Zones.Select(zone => zone.OwnerSid).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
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

        ApplyFilters();
    }

    protected override void DropData()
    {
        _catalog = null;
        _all = [];
        _server = string.Empty;
        SelectedRow = null;
        Rows.ReplaceAll([]);
        PartitionNotes = [];
        FilterText = string.Empty;
        OnPropertyChanged(nameof(EmptyState));
    }

    protected override void OnLoadEnded()
    {
        LoadedText = Summary();
        OnPropertyChanged(nameof(EmptyState));
    }

    protected override void RefreshCommands()
    {
        OpenZoneCommand.NotifyCanExecuteChanged();
        SearchRecordsCommand.NotifyCanExecuteChanged();
        ExportCsvCommand.NotifyCanExecuteChanged();
    }

    protected override void ApplyFilters()
    {
        var text = SearchText.Trim();
        var shown = text.Length == 0 ? _all : [.. _all.Where(row => Contains(row, text))];
        var keep = SelectedRow;
        Rows.ReplaceAll(shown);
        SelectedRow = keep is not null && shown.Contains(keep) ? keep : null;
        FilterText = shown.Count == _all.Count
            ? string.Empty
            : Localizer.Format(L.DnsZones.FilterShown, shown.Count.ToString("N0", Localizer.Culture), _all.Count.ToString("N0", Localizer.Culture));
        OnPropertyChanged(nameof(EmptyState));
        ExportCsvCommand.NotifyCanExecuteChanged();
    }

    protected override void OnCultureChanged()
    {
        foreach (var row in _all)
        {
            row.RefreshTexts();
        }

        var type = SelectedRecordType?.Type;
        RecordTypeOptions = DnsRecordTypeOption.For(Localizer, SearchableTypes);
        SelectedRecordType = RecordTypeOptions.First(option => option.Type == type);
        PartitionNotes = Notes();
        ApplyFilters();
        LoadedText = _catalog is null ? string.Empty : Summary();
        OnPropertyChanged(nameof(SearchHintText));
    }

    private static bool Contains(DnsZoneRowViewModel row, string text) =>
        Has(row.Name, text) || Has(row.KindText, text) || Has(row.PartitionText, text)
        || Has(row.ForwardersText, text) || Has(row.OwnerText, text);

    private static bool Has(string value, string text) => value.Contains(text, StringComparison.OrdinalIgnoreCase);

    private string Summary()
    {
        if (_catalog is null)
        {
            return string.Empty;
        }

        var zones = _all.Count.ToString("N0", Localizer.Culture);
        var missing = _catalog.DnsPartitionsNotRead;
        return missing == 0
            ? Localizer.Format(L.DnsZones.ZonesSummary, zones)
            : Localizer.Format(L.DnsZones.ZonesSummaryMissing, zones, missing.ToString("N0", Localizer.Culture));
    }

    private IReadOnlyList<DnsPartitionNote> Notes() => _catalog is null
        ? []
        :
        [
            .. _catalog.Partitions
                .Where(partition => partition.Status != DnsPartitionStatus.Read)
                .Select(partition => new DnsPartitionNote(partition.Status, NoteText(partition))),
        ];

    private string NoteText(DnsPartition partition)
    {
        var name = DnsDisplay.Partition(Localizer, partition);
        var note = partition.Status == DnsPartitionStatus.AccessDenied
            ? Localizer.Format(L.DnsZones.PartitionDenied, name)
            : partition.ReplicaServers.Count > 0
                ? Localizer.Format(L.DnsZones.PartitionNotHeld, name, _server, string.Join(", ", partition.ReplicaServers))
                : Localizer.Format(L.DnsZones.PartitionNotHeldNoReplica, name, _server);
        return partition.IsKnownDns ? note : $"{note} {Localizer[L.DnsZones.PartitionMayHaveZones]}";
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(IsLoading) or nameof(Error))
        {
            base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(EmptyState)));
        }
    }
}
