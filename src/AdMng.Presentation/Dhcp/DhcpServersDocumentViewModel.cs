using System.ComponentModel;
using AdMng.Core.Computers.Remote;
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
/// The DHCP servers authorised in Active Directory (Track N, stage N4 first part, docs/dev/n4-dhcp-read.md 5). Opening the
/// tab reads AD only and contacts no server. <b>Check servers</b> asks every server that can be opened for its scopes, at
/// most <see cref="MaxParallelChecks"/> at a time, and can be stopped; the findings of section 3 then cover what answered.
/// Read-only (rule 5), in memory only (rule 1).
/// </summary>
public sealed partial class DhcpServersDocumentViewModel : DhcpDocumentBase
{
    /// <summary>Servers asked at the same time.</summary>
    public const int MaxParallelChecks = 4;

    private DhcpServerList? _list;
    private List<DhcpServerRowViewModel> _all = [];

    /// <summary>The number of the running (or last) check: an older one that ends late changes nothing.</summary>
    private int _checkId;

    public DhcpServersDocumentViewModel(DhcpServices services)
        : base(services)
    {
    }

    public override string Title => Localizer[L.Dhcp.ServersTitle];

    public override string SelectionText => SelectedRow?.Name ?? string.Empty;

    /// <summary>The servers that pass the search text.</summary>
    public BulkObservableCollection<DhcpServerRowViewModel> Rows { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionText), nameof(OpenHintText))]
    [NotifyCanExecuteChangedFor(nameof(OpenServerCommand))]
    public partial DhcpServerRowViewModel? SelectedRow { get; set; }

    /// <summary>Why the selected server cannot be opened; empty when it can or nothing is selected.</summary>
    public string OpenHintText => SelectedRow?.CannotOpenText ?? string.Empty;

    /// <summary>Servers without a computer object, and for the servers asked: no answer and their scopes. Most severe first.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFindings))]
    public partial IReadOnlyList<DhcpFindingRowViewModel> Findings { get; private set; } = [];

    public bool HasFindings => Findings.Count > 0;

    /// <summary>What could not be told about the list.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotes))]
    public partial IReadOnlyList<string> Notes { get; private set; } = [];

    public bool HasNotes => Notes.Count > 0;

    /// <summary>"Shown: 3 of 12" while the search text hides rows, else empty.</summary>
    [ObservableProperty]
    public partial string FilterText { get; private set; } = string.Empty;

    /// <summary>A check of the servers runs.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CheckHintText))]
    public partial bool IsChecking { get; private set; }

    /// <summary>Says to press Check servers while no server has been asked; empty otherwise.</summary>
    public string CheckHintText => !IsChecking && IsComplete && _all.Any(row => row.CanOpen) && _all.All(row => row.Check == DhcpServerCheck.NotChecked)
        ? Localizer[L.Dhcp.CheckHint]
        : string.Empty;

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
                return new EmptyListState(Localizer[L.Dhcp.NoServersMatch], ObjectIcon.Query, new PageStatusAction(Localizer[L.Dhcp.ClearFilters], ClearFiltersCommand));
            }

            return IsComplete
                ? new EmptyListState(Localizer[L.Dhcp.NoServers], ObjectIcon.Server, new PageStatusAction(RefreshLabel, RefreshCommand))
                : EmptyListState.None;
        }
    }

    /// <summary>The list reads AD only: it reads again when the connection changes.</summary>
    protected override bool ReloadsOnSessionChange => true;

    // ---- Commands ------------------------------------------------------------------------------------------------------

    /// <summary>Asks for the tab of the server (the selected one without a parameter).</summary>
    [RelayCommand(CanExecute = nameof(CanOpenServer))]
    private void OpenServer(DhcpServerRowViewModel? row)
    {
        if ((row ?? SelectedRow) is { HostName: { } host })
        {
            Services.RequestDocument(new DhcpServerRequest(host));
        }
    }

    private bool CanOpenServer(DhcpServerRowViewModel? row) => HasSession && (row ?? SelectedRow)?.CanOpen == true;

    /// <summary>Asks every server that can be opened for its scopes.</summary>
    [RelayCommand(CanExecute = nameof(CanCheckServers))]
    private async Task CheckServersAsync()
    {
        if (!CanCheckServers() || Services.Sessions.Current is not { } session)
        {
            return;
        }

        var targets = _all.Where(row => row.CanOpen).ToList();
        var generation = Generation;
        var id = ++_checkId;
        foreach (var row in targets)
        {
            row.ResetCheck();
        }

        IsChecking = true;
        UpdateFindings();
        RefreshCommands();
        var total = targets.Count;
        var done = 0;
        var operation = Status.Begin(
            Localizer.Format(L.Dhcp.Checking, Number(total)), new PageStatusLog(L.Dhcp.Checking, total), PageProgress.Of(0, total));
        using var gate = new SemaphoreSlim(MaxParallelChecks);

        void ServerDone()
        {
            done++;
            operation.Report(
                Localizer.Format(L.Dhcp.CheckProgress, Number(done), Number(total)),
                PageProgress.Of(done, total),
                new PageStatusLog(L.Dhcp.CheckProgress, done, total));
            UpdateFindings();
        }

        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ContentToken, Services.Lifetime, operation.Token);
            await Task.WhenAll(targets.Select(row => CheckOneAsync(row, session, generation, gate, ServerDone, linked.Token))).ConfigureAwait(true);
            if (id == _checkId)
            {
                Complete(operation, targets);
            }
        }
        catch (OperationCanceledException)
        {
            if (id == _checkId && !IsDisposed)
            {
                var label = Localizer[L.Dhcp.CheckServersCommand];
                operation.CompleteAttention(
                    Localizer.Format(L.Dhcp.CheckStopped, Number(done), Number(total), label),
                    new PageStatusLog(L.Dhcp.CheckStopped, done, total),
                    new PageStatusAction(label, CheckServersCommand));
            }
        }
        finally
        {
            if (id == _checkId && !IsDisposed)
            {
                IsChecking = false;
                foreach (var row in targets.Where(row => row.Check == DhcpServerCheck.Checking))
                {
                    row.ResetCheck();
                }

                UpdateFindings();
                RefreshCommands();
                OnPropertyChanged(nameof(CheckHintText));
            }

            operation.Dispose();
        }
    }

    private bool CanCheckServers() => HasSession && !IsLoading && !IsChecking && _all.Any(row => row.CanOpen);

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
                L.Dhcp.ColumnServer, L.Dhcp.ColumnAddresses, L.Dhcp.ColumnComputer, L.Dhcp.ColumnListedIn, L.Dhcp.ColumnStatus,
                L.Dhcp.ColumnScopes, L.Dhcp.ColumnNearlyFull,
            }.Select(key => Localizer[key]),
        ];
        var domain = Services.Sessions.Current?.Info.DomainDnsName ?? string.Empty;
        return DhcpExport.ExportCsvAsync(
            Services,
            Localizer.Format(L.Dhcp.ServersFileName, domain),
            headers,
            rows.Count,
            rows.Select(r => (IReadOnlyList<string>)
            [
                r.Name, r.AddressesText, r.ComputerText, r.ListedInText, r.StatusText, r.ScopeCountText, r.NearlyFullText,
            ]));
    }

    private bool CanExport() => !IsLoading && Rows.Count > 0;

    // ---- Load ----------------------------------------------------------------------------------------------------------

    protected override async Task LoadCoreAsync(IDirectorySession session, int generation, CancellationToken cancellationToken)
    {
        ReportStage(generation, L.Dhcp.StageServers);
        var pageSize = Math.Clamp(Services.Settings.Current.PageSize, 1, 5000);
        IDirectorySession? catalog = null;
        Func<CancellationToken, Task<IDirectoryReader?>>? openCatalog = Services.Connector is not { } connector
            ? null
            : async token =>
            {
                catalog = await connector.ConnectGlobalCatalogAsync(session, token).ConfigureAwait(false);
                return ReadOnlyDirectoryReader.Of(catalog);
            };
        DhcpServerList list;
        try
        {
            list = await Task.Run(() => DhcpServerDirectoryReader.ReadAsync(session, openCatalog, pageSize, cancellationToken), cancellationToken)
                .ConfigureAwait(true);
        }
        finally
        {
            if (catalog is not null)
            {
                await DhcpServices.CloseAsync(catalog).ConfigureAwait(true);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (generation != Generation)
        {
            return;
        }

        _list = list;
        _all = [.. list.Servers.Select(server => new DhcpServerRowViewModel(server, Localizer))];
        Notes = NoteTexts();
        ApplyFilters();
        UpdateFindings();
    }

    protected override void OnDropping() => _checkId++;

    protected override void DropData()
    {
        IsChecking = false;
        _list = null;
        _all = [];
        SelectedRow = null;
        Rows.ReplaceAll([]);
        Findings = [];
        Notes = [];
        FilterText = string.Empty;
        OnPropertyChanged(nameof(EmptyState));
        OnPropertyChanged(nameof(CheckHintText));
    }

    protected override void OnLoadEnded()
    {
        LoadedText = Summary();
        OnPropertyChanged(nameof(EmptyState));
        OnPropertyChanged(nameof(CheckHintText));
    }

    protected override void RefreshCommands()
    {
        OpenServerCommand.NotifyCanExecuteChanged();
        CheckServersCommand.NotifyCanExecuteChanged();
        ExportCsvCommand.NotifyCanExecuteChanged();
    }

    protected override void ApplyFilters()
    {
        var text = SearchText.Trim();
        var shown = text.Length == 0 ? _all : [.. _all.Where(row => row.Matches(text))];
        var keep = SelectedRow;
        Rows.ReplaceAll(shown);
        SelectedRow = keep is not null && shown.Contains(keep) ? keep : null;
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

        Notes = NoteTexts();
        UpdateFindings();
        ApplyFilters();
        LoadedText = _list is null ? string.Empty : Summary();
        OnPropertyChanged(nameof(OpenHintText));
        OnPropertyChanged(nameof(CheckHintText));
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(IsLoading) or nameof(Error))
        {
            base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(EmptyState)));
        }
    }

    // ---- Check ---------------------------------------------------------------------------------------------------------

    private async Task CheckOneAsync(
        DhcpServerRowViewModel row, IDirectorySession session, int generation, SemaphoreSlim gate, Action done, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await OnUiAsync(generation, row.BeginCheck).ConfigureAwait(false);
            var scopes = 0;
            IReadOnlyList<DhcpFinding> findings = [];
            RemoteErrorKind? failure = null;
            try
            {
                (scopes, findings) = await Task.Run(() => ReadServerAsync(row.HostName!, session, cancellationToken), cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (RemoteActionException ex)
            {
                failure = ex.Kind;
            }
            catch (Exception ex) when (IsExpected(ex))
            {
                failure = RemoteErrorKind.Failed;
            }

            // Stopped: what a cancelled read said is dropped and the server counts as not checked.
            cancellationToken.ThrowIfCancellationRequested();
            await OnUiAsync(
                generation,
                () =>
                {
                    if (failure is { } kind)
                    {
                        row.Failed(kind);
                    }
                    else
                    {
                        row.Answered(scopes, findings);
                    }

                    done();
                }).ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<(int Scopes, IReadOnlyList<DhcpFinding> Findings)> ReadServerAsync(
        string hostName, IDirectorySession session, CancellationToken cancellationToken)
    {
        await using var remote = await Services.ConnectAsync(hostName, session, cancellationToken).ConfigureAwait(false);
        var scopes = await remote.GetScopesAsync(cancellationToken).ConfigureAwait(false);
        var statistics = await remote.GetScopeStatisticsAsync(cancellationToken).ConfigureAwait(false);
        return (scopes.Count, DhcpFindings.ForScopes(scopes, statistics));
    }

    private Task OnUiAsync(int generation, Action action) => Services.Dispatcher.InvokeAsync(() =>
    {
        if (generation == Generation && !IsDisposed)
        {
            action();
        }
    });

    private void Complete(OperationScope operation, IReadOnlyList<DhcpServerRowViewModel> targets)
    {
        var answered = targets.Count(row => row.Check == DhcpServerCheck.Answers);
        var silent = targets.Count(row => row.FailureKind is { } kind && DhcpFindings.IsNoAnswer(kind));
        var failed = targets.Count(row => row.Check == DhcpServerCheck.Failed) - silent;
        var message = Localizer.Format(L.Dhcp.CheckDone, Number(targets.Count), Number(answered), Number(silent), Number(failed));
        var log = new PageStatusLog(L.Dhcp.CheckDone, targets.Count, answered, silent, failed);
        if (silent + failed == 0)
        {
            operation.CompleteDone(message, log);
        }
        else
        {
            operation.CompleteAttention(message, log);
        }
    }

    // ---- Texts ---------------------------------------------------------------------------------------------------------

    private void UpdateFindings()
    {
        var findings = new List<DhcpFinding>();
        foreach (var row in _all)
        {
            if (DhcpFindings.ForServer(row.Server) is { } missing)
            {
                findings.Add(missing);
            }

            if (row.FailureKind is { } kind && DhcpFindings.ForFailure(row.Name, kind) is { } silent)
            {
                findings.Add(silent);
            }

            findings.AddRange(row.ScopeFindings);
        }

        Findings = DhcpFindingRowViewModel.Order(findings, Localizer);
    }

    private string Summary() => _list is null ? string.Empty : Localizer.Format(L.Dhcp.ServersSummary, Number(_all.Count));

    private IReadOnlyList<string> NoteTexts()
    {
        if (_list is not { } list)
        {
            return [];
        }

        var notes = new List<string>(4);
        if (list.IsContainerMissing)
        {
            notes.Add(Localizer[L.Dhcp.NoteContainerMissing]);
        }

        if (list.UnreadableValues > 0)
        {
            notes.Add(Localizer.Format(L.Dhcp.NoteUnreadable, Number(list.UnreadableValues)));
        }

        if (list.IsComputerLookupFailed)
        {
            notes.Add(Localizer[L.Dhcp.NoteComputerLookupFailed]);
        }

        if (list.IsCatalogUnavailable)
        {
            notes.Add(Localizer[L.Dhcp.NoteCatalogUnavailable]);
        }

        return notes;
    }
}
