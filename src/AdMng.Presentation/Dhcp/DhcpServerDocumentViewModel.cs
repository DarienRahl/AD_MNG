using System.ComponentModel;
using AdMng.Core.Dhcp;
using AdMng.Core.Directory;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Dhcp;

/// <summary>
/// One DHCP server (Track N, stage N4 first part, docs/dev/n4-dhcp-read.md 5): its IPv4 scopes with utilisation and findings,
/// the server options and the effective options of the selected scope (read when the scope is selected), and the way to its
/// leases. The session to the server stays open while the tab holds its data and is closed when the tab drops it. Read-only
/// (rule 5), in memory only (rule 1). A connection change drops everything; the tab then waits for Refresh.
/// </summary>
public sealed partial class DhcpServerDocumentViewModel : DhcpDocumentBase
{
    private readonly SerialCancellation _optionReads = new();
    private readonly Dictionary<string, IReadOnlyList<DhcpOptionValue>> _scopeOptions = new(StringComparer.OrdinalIgnoreCase);

    private DhcpServerLink? _link;
    private List<DhcpScopeRowViewModel> _all = [];
    private IReadOnlyList<DhcpOptionValue> _serverOptions = [];
    private IReadOnlyList<DhcpFinding> _findings = [];
    private Exception? _optionsFailure;

    public DhcpServerDocumentViewModel(DhcpServices services, DhcpServerRequest request)
        : base(services)
    {
        Request = request ?? throw new ArgumentNullException(nameof(request));
        ScopeOptionsText = string.Empty;
    }

    /// <summary>The server the tab shows.</summary>
    public DhcpServerRequest Request { get; }

    public override string Title => Localizer.Format(L.Dhcp.ServerTitle, Request.HostName);

    public override string SelectionText => SelectedScope?.ScopeId ?? string.Empty;

    /// <summary>The scopes that pass the search text, by address.</summary>
    public BulkObservableCollection<DhcpScopeRowViewModel> Rows { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionText))]
    [NotifyCanExecuteChangedFor(nameof(ShowLeasesCommand))]
    public partial DhcpScopeRowViewModel? SelectedScope { get; set; }

    /// <summary>The values set on the server, the main ones first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<DhcpOptionRowViewModel> ServerOptions { get; private set; } = [];

    /// <summary>What a client of the selected scope gets: the server's values replaced by the scope's.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<DhcpOptionRowViewModel> ScopeOptions { get; private set; } = [];

    /// <summary>Instead of the options of the selected scope: "select a scope", "reading…" or why not; empty when shown.</summary>
    [ObservableProperty]
    public partial string ScopeOptionsText { get; private set; }

    /// <summary>The options of the selected scope are being read.</summary>
    [ObservableProperty]
    public partial bool IsReadingOptions { get; private set; }

    /// <summary>Full, nearly full and disabled scopes, most severe first.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFindings))]
    public partial IReadOnlyList<DhcpFindingRowViewModel> Findings { get; private set; } = [];

    public bool HasFindings => Findings.Count > 0;

    /// <summary>"Shown: 3 of 12" while the search text hides rows, else empty.</summary>
    [ObservableProperty]
    public partial string FilterText { get; private set; } = string.Empty;

    /// <summary>A host name, IP address or MAC address to look up in every scope.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SearchLeasesCommand))]
    public partial string LeaseSearchText { get; set; } = string.Empty;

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
                return new EmptyListState(Localizer[L.Dhcp.NoScopesMatch], ObjectIcon.Query, new PageStatusAction(Localizer[L.Dhcp.ClearFilters], ClearFiltersCommand));
            }

            return IsComplete
                ? new EmptyListState(Localizer[L.Dhcp.NoScopes], ObjectIcon.Server, new PageStatusAction(RefreshLabel, RefreshCommand))
                : EmptyListState.None;
        }
    }

    // ---- Commands ------------------------------------------------------------------------------------------------------

    /// <summary>Asks for the leases of the scope (the selected one without a parameter).</summary>
    [RelayCommand(CanExecute = nameof(CanShowLeases))]
    private void ShowLeases(DhcpScopeRowViewModel? row)
    {
        if ((row ?? SelectedScope) is { } scope)
        {
            Services.RequestDocument(DhcpLeasesRequest.ForScope(Request.HostName, scope.ScopeId, scope.Scope.Name));
        }
    }

    private bool CanShowLeases(DhcpScopeRowViewModel? row) => HasSession && (row ?? SelectedScope) is not null;

    /// <summary>Looks what was typed up in the leases and reservations of every scope, in a tab of its own.</summary>
    [RelayCommand(CanExecute = nameof(CanSearchLeases))]
    private void SearchLeases()
    {
        if (!string.IsNullOrWhiteSpace(LeaseSearchText))
        {
            Services.RequestDocument(DhcpLeasesRequest.ForSearch(Request.HostName, LeaseSearchText));
        }
    }

    private bool CanSearchLeases() => HasSession && !IsConnectionChanged && !IsOtherForest && !string.IsNullOrWhiteSpace(LeaseSearchText);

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
                L.Dhcp.ColumnScope, L.Dhcp.ColumnName, L.Dhcp.ColumnDescription, L.Dhcp.ColumnSubnetMask, L.Dhcp.ColumnRange,
                L.Dhcp.ColumnSuperscope, L.Dhcp.ColumnState, L.Dhcp.ColumnLeaseDuration, L.Dhcp.ColumnUtilisation, L.Dhcp.ColumnInUse,
                L.Dhcp.ColumnFree, L.Dhcp.ColumnReserved, L.Dhcp.ColumnPending, L.Dhcp.ColumnFinding,
            }.Select(key => Localizer[key]),
        ];
        return DhcpExport.ExportCsvAsync(
            Services,
            Localizer.Format(L.Dhcp.ScopesFileName, Request.HostName),
            headers,
            rows.Count,
            rows.Select(r => (IReadOnlyList<string>)
            [
                r.ScopeId, r.Name, r.Description, r.SubnetMask, r.RangeText, r.SuperscopeText, r.StateText, r.LeaseDurationText,
                r.UtilisationText, r.InUseText, r.FreeText, r.ReservedText, r.PendingText, r.FindingText,
            ]));
    }

    private bool CanExport() => !IsLoading && Rows.Count > 0;

    // ---- Load ----------------------------------------------------------------------------------------------------------

    protected override bool ContactsServer => true;

    protected override async Task LoadCoreAsync(IDirectorySession session, int generation, CancellationToken cancellationToken)
    {
        ReportStage(generation, L.Dhcp.StageScopes);
        var link = new DhcpServerLink(await Services.ConnectAsync(Request.HostName, session, cancellationToken).ConfigureAwait(true));
        var kept = false;
        try
        {
            var read = await Task.Run(
                () => link.RunAsync(
                    async (remote, token) =>
                    {
                        var scopes = await remote.GetScopesAsync(token).ConfigureAwait(false);
                        var statistics = await remote.GetScopeStatisticsAsync(token).ConfigureAwait(false);
                        var options = await remote.GetOptionsAsync(null, token).ConfigureAwait(false);
                        return (Scopes: scopes, Statistics: statistics, Options: options);
                    },
                    cancellationToken),
                cancellationToken).ConfigureAwait(true);
            cancellationToken.ThrowIfCancellationRequested();
            if (generation != Generation)
            {
                return;
            }

            _link = link;
            kept = true;
            var byScope = new Dictionary<string, DhcpScopeStatistics>(StringComparer.OrdinalIgnoreCase);
            foreach (var each in read.Statistics)
            {
                byScope.TryAdd(each.ScopeId, each);
            }

            _all =
            [
                .. read.Scopes
                    .OrderBy(scope => scope.ScopeId, DhcpAddresses.Comparer)
                    .Select(scope => new DhcpScopeRowViewModel(scope, byScope.GetValueOrDefault(scope.ScopeId), Localizer)),
            ];
            _findings = DhcpFindings.ForScopes(read.Scopes, read.Statistics);
            _serverOptions = DhcpOptions.Order(read.Options);
            ShowServerOptions();
            Findings = DhcpFindingRowViewModel.Order(_findings, Localizer);
            ScopeOptionsText = _all.Count > 0 ? Localizer[L.Dhcp.ScopeOptionsNone] : string.Empty;
            ApplyFilters();
        }
        finally
        {
            if (!kept)
            {
                await DhcpServices.CloseAsync(link).ConfigureAwait(true);
            }
        }
    }

    protected override void OnDropping() => _optionReads.Cancel();

    protected override void DropData()
    {
        if (_link is { } link)
        {
            _link = null;
            DhcpServices.CloseAsync(link).Forget();
        }

        _scopeOptions.Clear();
        _all = [];
        _serverOptions = [];
        _findings = [];
        _optionsFailure = null;
        SelectedScope = null;
        Rows.ReplaceAll([]);
        ServerOptions = [];
        ScopeOptions = [];
        ScopeOptionsText = string.Empty;
        IsReadingOptions = false;
        Findings = [];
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
        ShowLeasesCommand.NotifyCanExecuteChanged();
        SearchLeasesCommand.NotifyCanExecuteChanged();
        ExportCsvCommand.NotifyCanExecuteChanged();
    }

    protected override void ApplyFilters()
    {
        var text = SearchText.Trim();
        var shown = text.Length == 0 ? _all : [.. _all.Where(row => row.Matches(text))];
        var keep = SelectedScope;
        Rows.ReplaceAll(shown);
        SelectedScope = keep is not null && shown.Contains(keep) ? keep : null;
        FilterText = shown.Count == _all.Count ? string.Empty : Localizer.Format(L.Dhcp.FilterShown, Number(shown.Count), Number(_all.Count));
        OnPropertyChanged(nameof(EmptyState));
        ExportCsvCommand.NotifyCanExecuteChanged();
    }

    protected override void OnCultureChanged()
    {
        foreach (var row in _all)
        {
            row.RefreshTexts();
        }

        ShowServerOptions();
        Findings = DhcpFindingRowViewModel.Order(_findings, Localizer);
        RefreshScopeOptionsTexts();
        ApplyFilters();
        LoadedText = IsComplete ? Summary() : string.Empty;
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(IsLoading) or nameof(Error))
        {
            base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(EmptyState)));
        }
    }

    partial void OnSelectedScopeChanged(DhcpScopeRowViewModel? value) => ReadScopeOptionsAsync(value).Forget();

    // ---- Options -------------------------------------------------------------------------------------------------------

    /// <summary>The effective options of the scope, read once per scope while the tab holds its data; never throws.</summary>
    private async Task ReadScopeOptionsAsync(DhcpScopeRowViewModel? row)
    {
        var token = _optionReads.Next();
        var generation = Generation;
        _optionsFailure = null;
        ScopeOptions = [];
        IsReadingOptions = false;
        if (row is null || _link is not { } link)
        {
            ScopeOptionsText = _all.Count > 0 ? Localizer[L.Dhcp.ScopeOptionsNone] : string.Empty;
            return;
        }

        if (_scopeOptions.TryGetValue(row.ScopeId, out var cached))
        {
            ShowScopeOptions(cached);
            return;
        }

        IsReadingOptions = true;
        ScopeOptionsText = Localizer[L.Dhcp.ScopeOptionsReading];
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, ContentToken, Services.Lifetime);
            var values = await Task.Run(
                () => link.RunAsync((remote, cancel) => remote.GetOptionsAsync(row.ScopeId, cancel), linked.Token), linked.Token)
                .ConfigureAwait(true);
            if (token.IsCancellationRequested || generation != Generation)
            {
                return;
            }

            _scopeOptions[row.ScopeId] = values;
            ShowScopeOptions(values);
        }
        catch (OperationCanceledException)
        {
            // Another scope was selected, or the tab dropped its data.
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            if (!token.IsCancellationRequested && generation == Generation)
            {
                _optionsFailure = ex;
                RefreshScopeOptionsTexts();
            }
        }
        finally
        {
            if (!token.IsCancellationRequested && generation == Generation)
            {
                IsReadingOptions = false;
            }
        }
    }

    private void ShowScopeOptions(IReadOnlyList<DhcpOptionValue> scope)
    {
        ScopeOptions = [.. DhcpOptions.Effective(_serverOptions, scope).Select(o => new DhcpOptionRowViewModel(o.Option, o.Origin, Localizer))];
        ScopeOptionsText = string.Empty;
    }

    private void ShowServerOptions() =>
        ServerOptions = [.. _serverOptions.Select(o => new DhcpOptionRowViewModel(o, DhcpOptionOrigin.Server, Localizer))];

    /// <summary>The options of the selected scope, or what stands in their place, in the UI language.</summary>
    private void RefreshScopeOptionsTexts()
    {
        if (_optionsFailure is { } failure)
        {
            ScopeOptionsText = Localizer.Format(L.Dhcp.ScopeOptionsFailed, Translate(failure));
        }
        else if (IsReadingOptions)
        {
            ScopeOptionsText = Localizer[L.Dhcp.ScopeOptionsReading];
        }
        else if (SelectedScope is { } row && _scopeOptions.TryGetValue(row.ScopeId, out var cached))
        {
            ShowScopeOptions(cached);
        }
        else
        {
            ScopeOptionsText = _all.Count > 0 ? Localizer[L.Dhcp.ScopeOptionsNone] : string.Empty;
        }
    }

    private string Summary() => _link is null
        ? string.Empty
        : Localizer.Format(
            L.Dhcp.ScopesSummary,
            Number(_all.Count),
            Number(_findings.Count(f => f.Kind == DhcpFindingKind.ScopeFull)),
            Number(_findings.Count(f => f.Kind == DhcpFindingKind.ScopeNearlyFull)),
            Number(_findings.Count(f => f.Kind == DhcpFindingKind.ScopeDisabled)));
}
