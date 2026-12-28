using System.ComponentModel;
using System.Globalization;
using AdMng.Core.Directory;
using AdMng.Core.DnsZones;
using AdMng.Core.DnsZones.Review;
using AdMng.Core.Pki;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Pki;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.DnsZones;

/// <summary>An entry of the zone filter: a zone with findings, or all of them (null DN).</summary>
/// <param name="Dn">The zone, null for "All zones".</param>
/// <param name="Text">The zone name (or "All zones").</param>
public sealed record DnsReviewZoneOption(string? Dn, string Text)
{
    /// <summary>Whether it is a zone (never the name or DN).</summary>
    public override string ToString() => $"{nameof(DnsReviewZoneOption)}({(Dn is null ? "all" : "zone")})";
}

/// <summary>
/// The DNS security review of the zones kept in Active Directory (Track N, stage N1b, docs/dev/n1b-dns-security.md 4.2):
/// runs <see cref="DnsReviewReader"/> and <see cref="DnsReviewAnalyzer"/> on the window's DC off the UI thread, with progress
/// and Stop, and shows the findings most severe first, with summary chips per severity, a zone filter, a text search, the
/// notes about what was not checked and a sentence about what it covers. Read-only (rule 5): the recommendations say what to
/// do in the DNS or directory console; the only file is a CSV the operator asks for (rule 1). A new run, a session change or
/// closing the tab drops everything it read.
/// </summary>
public sealed partial class DnsReviewDocumentViewModel : DnsDocumentBase
{
    private Review? _review;
    private IReadOnlyList<DnsReviewRowViewModel> _all = [];
    private PkiFindingSeverity? _severity;
    private string? _zoneDn;
    private bool _building;

    public DnsReviewDocumentViewModel(DnsZonesServices services)
        : base(services)
    {
        ZoneOptions = [];
        Chips = [];
        Notes = [];
        BuildZoneOptions();
    }

    public override string Title => Localizer[L.DnsReview.Title];

    public override string SelectionText => SelectedRow?.ObjectText ?? string.Empty;

    /// <summary>The findings that pass the filters, most severe first.</summary>
    public BulkObservableCollection<DnsReviewRowViewModel> Rows { get; } = [];

    /// <summary>The finding whose details are shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionText), nameof(HasSelection), nameof(OpenText))]
    [NotifyCanExecuteChangedFor(nameof(ShowRecordsCommand), nameof(OpenAccountCommand), nameof(CopyCommand))]
    public partial DnsReviewRowViewModel? SelectedRow { get; set; }

    /// <summary>A finding is selected: its details are shown.</summary>
    public bool HasSelection => SelectedRow is not null;

    /// <summary>"Open group" for a selected group finding, else "Open account" (also without a selection).</summary>
    public string OpenText => SelectedRow?.OpenText ?? Localizer[L.DnsReview.OpenAccount];

    /// <summary>One chip per severity with its count; checking one shows that severity only.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PkiSeverityChipViewModel> Chips { get; private set; }

    /// <summary>The severity the list is narrowed to, null for all.</summary>
    public PkiFindingSeverity? SeverityFilter => _severity;

    /// <summary>"All zones" and the zones that have findings.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<DnsReviewZoneOption> ZoneOptions { get; private set; }

    [ObservableProperty]
    public partial DnsReviewZoneOption? SelectedZone { get; set; }

    /// <summary>What the run could not check, so it never counts as safe.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotes))]
    public partial IReadOnlyList<string> Notes { get; private set; }

    public bool HasNotes => Notes.Count > 0;

    /// <summary>What the review covers and what only the DNS server knows (always shown).</summary>
    public string ScopeNote => Localizer[L.DnsReview.ScopeNote];

    /// <summary>A run finished and its result is shown.</summary>
    public bool HasResult => _review is not null;

    /// <summary>The number of findings of the run (before the filters).</summary>
    public int TotalCount => _all.Count;

    /// <summary>"Shown: 3 of 12" while a filter hides findings, else empty.</summary>
    [ObservableProperty]
    public partial string FilterText { get; private set; } = string.Empty;

    /// <summary>A filter other than "everything" is set.</summary>
    public bool IsFiltered => _severity is not null || _zoneDn is not null || SearchText.Trim().Length > 0;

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
                return new EmptyListState(Localizer[L.DnsReview.NoMatches], ObjectIcon.Query, new PageStatusAction(Localizer[L.DnsZones.ClearFilters], ClearFiltersCommand));
            }

            if (!IsComplete || _review is not { } review)
            {
                return EmptyListState.None;
            }

            var message = Notes.Count > 0 ? L.DnsReview.NoFindingsWithNotes
                : review.Result.ZonesChecked == 0 ? L.DnsZones.NoZones
                : L.DnsReview.NoFindings;
            return new EmptyListState(Localizer[message], ObjectIcon.Domain, new PageStatusAction(Localizer[L.DnsReview.CheckAgain], RefreshCommand));
        }
    }

    protected override string ReadingKey => L.DnsReview.Checking;

    protected override string FailedKey => L.DnsReview.CheckFailed;

    protected override string StoppedKey => L.DnsReview.Stopped;

    protected override string RefreshLabel => Localizer[L.DnsReview.CheckAgain];

    /// <summary>The details of a finding as the <i>Copy</i> text.</summary>
    public string DetailsText(DnsReviewRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.DetailsText(DnsReviewRows.HeadingsFor(Localizer));
    }

    // ---- Commands ------------------------------------------------------------------------------------------------------

    /// <summary>Stops the running check; nothing is shown then.</summary>
    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop()
    {
        LoadOperation?.Cancel();
        StopCommand.NotifyCanExecuteChanged();
    }

    private bool CanStop() => IsLoading && LoadOperation is { IsCancelling: false };

    /// <summary>Asks for the records of the finding's zone (the selected finding's without a parameter).</summary>
    [RelayCommand(CanExecute = nameof(CanShowRecords))]
    private void ShowRecords(DnsReviewRowViewModel? row)
    {
        if ((row ?? SelectedRow) is { CanShowRecords: true, ZoneDn: { } dn } target)
        {
            Services.RequestDocument(DnsRecordsRequest.ForZone(dn, target.ZoneText));
        }
    }

    private bool CanShowRecords(DnsReviewRowViewModel? row) => (row ?? SelectedRow)?.CanShowRecords == true;

    /// <summary>
    /// The property sheet of a listed account or member; without a parameter the group of a group finding, else its first
    /// account of the domain.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanOpenAccount))]
    private Task OpenAccountAsync(DnsReviewAccountLine? account) =>
        Target(account) is { } dn ? Services.Ui.Dialogs.ShowPropertiesAsync(dn) : Task.CompletedTask;

    private bool CanOpenAccount(DnsReviewAccountLine? account) => HasSession && Target(account) is not null;

    private string? Target(DnsReviewAccountLine? account) => account is null ? SelectedRow?.OpenDn : account.Dn;

    /// <summary>The selected finding's details as text.</summary>
    [RelayCommand(CanExecute = nameof(CanCopy))]
    private void Copy()
    {
        if (SelectedRow is { } row && Services.Ui.Clipboard.SetText(DetailsText(row)))
        {
            Services.Ui.Notifications.Show(NotificationSeverity.Info, Localizer[L.DnsReview.Copied]);
        }
    }

    private bool CanCopy() => SelectedRow is not null;

    /// <summary>The severity chips, the zone and the search text back to everything.</summary>
    [RelayCommand]
    private void ClearFilters()
    {
        _severity = null;
        _zoneDn = null;
        _building = true;
        try
        {
            SelectedZone = ZoneOptions.Count > 0 ? ZoneOptions[0] : null;
            SearchText = string.Empty;
        }
        finally
        {
            _building = false;
        }

        foreach (var chip in Chips)
        {
            chip.Reflect(false);
        }

        OnPropertyChanged(nameof(SeverityFilter));
        ApplyFilters();
    }

    /// <summary>The findings the list shows (with the filters) to a CSV file the operator picks (rule 1).</summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task ExportCsvAsync()
    {
        var rows = Rows.ToList();
        IReadOnlyList<string> headers =
        [
            .. new[]
            {
                L.DnsReview.ColumnSeverity, L.DnsReview.ColumnCategory, L.DnsReview.ColumnZone, L.DnsReview.ColumnRecord,
                L.DnsReview.ColumnFinding, L.DnsReview.ColumnMessage, L.DnsReview.ColumnExplanation, L.DnsReview.ColumnRecommendation,
                L.DnsReview.ColumnAccounts, L.DnsReview.ColumnMembers, L.DnsReview.ColumnExamples, L.DnsReview.ColumnNotes,
                L.DnsReview.ColumnCode,
            }.Select(key => Localizer[key]),
        ];
        var domain = Services.Sessions.Current?.Info.DomainDnsName ?? string.Empty;
        return DnsExport.ExportCsvAsync(
            Services,
            Localizer.Format(L.DnsReview.FileName, domain),
            headers,
            rows.Count,
            rows.Select(r => (IReadOnlyList<string>)
            [
                r.SeverityText, r.CategoryText, r.ZoneText, r.RecordText, r.Title, r.Message, r.Explanation, r.Recommendation,
                Join(r.Principals.Select(p => p.Text), string.Empty), Join(r.Members.Select(m => m.Text), r.MoreMembersText),
                Join(r.Examples, r.MoreExamplesText), Join(r.NoteLines, string.Empty), r.Code,
            ]));

        static string Join(IEnumerable<string> items, string more) =>
            string.Join(" | ", more.Length == 0 ? items : items.Append(more));
    }

    private bool CanExport() => !IsLoading && Rows.Count > 0;

    // ---- Load ----------------------------------------------------------------------------------------------------------

    protected override async Task LoadCoreAsync(IDirectorySession session, int generation, CancellationToken cancellationToken)
    {
        var settings = Services.Settings.Current;
        var options = new DnsReviewOptions
        {
            PageSize = settings.PageSize,
            InactiveDays = settings.InactiveDays,
            LevelOverrides = settings.AccountReview.Privileges.OverrideMap(),
        }.Normalized();
        var now = Services.Time.GetUtcNow();
        var progress = Services.Dispatcher.CreateProgress<DnsReviewProgress>(p =>
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                OnProgress(generation, p);
            }
        });
        var review = await Task.Run(
            async () =>
            {
                var snapshot = await DnsReviewReader.ReadAsync(session, options, now, progress, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                var forwarders = snapshot.Zones
                    .Where(zone => zone.Kind == DnsZoneKind.ConditionalForwarder)
                    .Select(zone => zone.Dn)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                return new Review(DnsReviewAnalyzer.Analyze(snapshot), forwarders, options.ExampleLimit);
            },
            cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        if (generation != Generation)
        {
            return;
        }

        _review = review;
        Show();
    }

    protected override void DropData()
    {
        _review = null;
        _all = [];
        SelectedRow = null;
        Rows.ReplaceAll([]);
        Notes = [];
        Chips = [];
        BuildZoneOptions();
        FilterText = string.Empty;
        OnPropertyChanged(nameof(HasResult));
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(EmptyState));
    }

    protected override void OnLoadEnded()
    {
        LoadedText = Summary();
        OnPropertyChanged(nameof(EmptyState));
    }

    protected override void RefreshCommands()
    {
        StopCommand.NotifyCanExecuteChanged();
        ShowRecordsCommand.NotifyCanExecuteChanged();
        OpenAccountCommand.NotifyCanExecuteChanged();
        CopyCommand.NotifyCanExecuteChanged();
        ExportCsvCommand.NotifyCanExecuteChanged();
    }

    protected override void ApplyFilters()
    {
        var search = SearchText.Trim();
        // The invariant collation folds the Polish letters too (the Polish one keeps ś apart from s).
        var compare = CultureInfo.InvariantCulture.CompareInfo;
        bool Has(string text) => compare.IndexOf(text, search, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
        var shown = _all
            .Where(row => (_severity is null || row.Severity == _severity)
                && (_zoneDn is null || string.Equals(row.ZoneDn, _zoneDn, StringComparison.OrdinalIgnoreCase))
                && (search.Length == 0 || Has(row.SearchText)))
            .ToList();
        var keep = SelectedRow?.Key;
        Rows.ReplaceAll(shown);
        SelectedRow = keep is null ? null : shown.FirstOrDefault(row => string.Equals(row.Key, keep, StringComparison.Ordinal));
        FilterText = shown.Count == _all.Count
            ? string.Empty
            : Localizer.Format(L.DnsZones.FilterShown, Number(shown.Count), Number(_all.Count));
        OnPropertyChanged(nameof(IsFiltered));
        OnPropertyChanged(nameof(EmptyState));
        ExportCsvCommand.NotifyCanExecuteChanged();
    }

    protected override void OnCultureChanged()
    {
        OnPropertyChanged(nameof(ScopeNote));
        OnPropertyChanged(nameof(OpenText));
        if (_review is null)
        {
            BuildZoneOptions();
            LoadedText = string.Empty;
        }
        else
        {
            Show();
            LoadedText = Summary();
        }

        OnPropertyChanged(nameof(EmptyState));
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(IsLoading) or nameof(Error))
        {
            base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(EmptyState)));
        }
    }

    partial void OnSelectedZoneChanged(DnsReviewZoneOption? value)
    {
        if (!_building)
        {
            _zoneDn = value?.Dn;
            ApplyFilters();
        }
    }

    private void OnProgress(int generation, DnsReviewProgress progress)
    {
        switch (progress.Stage)
        {
            case DnsReviewStage.Zones:
                ReportStage(generation, L.DnsReview.StageZones);
                break;
            case DnsReviewStage.Principals:
                ReportStage(generation, L.DnsReview.StagePrincipals);
                break;
            case DnsReviewStage.Computers:
                ReportStage(generation, L.DnsReview.StageComputers);
                break;
            case DnsReviewStage.Records:
                ReportStage(generation, L.DnsReview.StageRecords, progress.ZonesDone, progress.ZoneCount, progress.RecordsRead);
                break;
            default:
                ReportStage(generation, L.DnsReview.StageGroups);
                break;
        }
    }

    /// <summary>Rows, notes, chips and zone filter of the run in the UI language (also again after a language switch).</summary>
    private void Show()
    {
        var review = _review!;
        var rows = new DnsReviewRows(Localizer, review.Result, review.ZonesWithoutRecords, review.ExampleLimit);
        _all = rows.Rows();
        Notes = rows.Notices();
        BuildZoneOptions();
        UpdateChips();
        ApplyFilters();
        OnPropertyChanged(nameof(HasResult));
        OnPropertyChanged(nameof(TotalCount));
    }

    private void UpdateChips() => Chips =
    [
        .. PkiFindingText.Severities.Select(severity =>
        {
            var count = _all.Count(row => row.Severity == severity);
            var chip = new PkiSeverityChipViewModel(severity, Localizer.Format(PkiTextKeys.ChipKey(severity), count), count, OnChipToggled);
            chip.Reflect(_severity == severity);
            return chip;
        }),
    ];

    /// <summary>A chip was checked (that severity only) or unchecked (every severity).</summary>
    private void OnChipToggled(PkiSeverityChipViewModel chip, bool selected)
    {
        _severity = selected ? chip.Severity : null;
        foreach (var other in Chips)
        {
            other.Reflect(_severity == other.Severity);
        }

        OnPropertyChanged(nameof(SeverityFilter));
        ApplyFilters();
    }

    /// <summary>
    /// "All zones" and the zones with findings by name (the DN is added when two have one name). The chosen zone is kept while
    /// it has findings; a run that is being read keeps the choice for when it ends.
    /// </summary>
    private void BuildZoneOptions()
    {
        var zones = _all
            .Where(row => row.ZoneDn is not null)
            .DistinctBy(row => row.ZoneDn, StringComparer.OrdinalIgnoreCase)
            .Select(row => (Dn: row.ZoneDn!, Name: row.ZoneText))
            .OrderBy(zone => zone.Name, StringComparer.Create(Localizer.Culture, ignoreCase: true))
            .ThenBy(zone => zone.Dn, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var repeated = zones.GroupBy(zone => zone.Name, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<DnsReviewZoneOption> options =
        [
            new DnsReviewZoneOption(null, Localizer[L.DnsReview.AllZones]),
            .. zones.Select(zone => new DnsReviewZoneOption(zone.Dn, repeated.Contains(zone.Name) ? $"{zone.Name} ({zone.Dn})" : zone.Name)),
        ];
        var chosen = options.FirstOrDefault(option => option.Dn is not null && string.Equals(option.Dn, _zoneDn, StringComparison.OrdinalIgnoreCase));
        _building = true;
        try
        {
            ZoneOptions = options;
            SelectedZone = chosen ?? options[0];
        }
        finally
        {
            _building = false;
        }

        if (chosen is null && _review is not null)
        {
            _zoneDn = null;
        }
    }

    private string Summary() => _review is not { } review
        ? string.Empty
        : Localizer.Format(L.DnsReview.Summary, Number(_all.Count), Number(review.Result.ZonesChecked), Number(review.Result.RecordsChecked));

    private string Number(long value) => value.ToString("N0", Localizer.Culture);

    /// <summary>One run as shown: its result and what the rows need besides (in memory only).</summary>
    private sealed record Review(DnsReviewResult Result, IReadOnlySet<string> ZonesWithoutRecords, int ExampleLimit)
    {
        /// <summary>Counts only.</summary>
        public override string ToString() => $"{nameof(Review)}({Result})";
    }
}
