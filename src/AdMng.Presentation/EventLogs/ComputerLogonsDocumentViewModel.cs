using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.EventLogs;
using AdMng.Core.EventLogs.Analysis;
using AdMng.Core.Model;
using AdMng.Presentation.Computers;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Shell;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.EventLogs;

/// <summary>
/// "Logowania na komputerze – &lt;nazwa&gt;" (track E2, design note e2-computer-logons.md): one tab per computer per
/// connection window. Reads the computer through the window's DC, then two logs of that computer in two passes – first
/// <c>Security</c>, then the Remote Desktop session manager's, which is not asked for when the computer was not reached –
/// so that each log has its own coverage and error. Small unfiltered probes then say what the computer audits. Read only
/// (no change plan); everything stays in memory while the tab is open (rule 1), the only file is a CSV the operator asks
/// for. Stop keeps what was read and says it is partial, and an empty list is never stated as "nobody logged on".
/// </summary>
public sealed partial class ComputerLogonsDocumentViewModel : EventLogDocumentBase, ISearchableDocument
{
    /// <summary>Restarts named in the note, at most (the newest).</summary>
    private const int RestartsNamed = 5;

    private static readonly string[] ComputerAttributes = [Attr.ObjectClass, Attr.Name, Attr.DnsHostName];

    private readonly SerialCancellation _rowBuild = new();
    private readonly SerialCancellation _filter = new();

    private string _name;
    private bool _loaded;

    /// <summary>The number of the current run: an older one never shows anything.</summary>
    private int _run;

    /// <summary>The number of the current pass: progress reports of an older one are dropped.</summary>
    private int _pass;

    private LogonsResult? _result;
    private IReadOnlyList<ComputerSessionRow> _allSessions = [];

    public ComputerLogonsDocumentViewModel(EventLogServices services, string computerDn, string? name)
        : base(services)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(computerDn);
        ComputerDn = computerDn;
        _name = !string.IsNullOrWhiteSpace(name)
            ? name
            : Core.Ldap.DistinguishedName.TryParse(computerDn, out var dn) && !dn.IsRoot ? dn.Name : computerDn;
        TimePresetOptions = PresetOptions();
        SelectedTimePreset = TimePresetOptions.First(o => o.Value == EventLogTimePreset.Last7Days);
        LoadedText = IsSupported ? Localizer[L.EventLogsComputerLogons.NeverRun] : string.Empty;
    }

    /// <summary>The computer.</summary>
    public string ComputerDn { get; }

    public override string Title => Localizer.Format(L.EventLogsComputerLogons.Title, _name);

    public override ObjectIcon Icon => _loaded ? ObjectIcon.Computer : ObjectIcon.Query;

    // ---- Window and filters -----------------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial IReadOnlyList<Option<EventLogTimePreset>> TimePresetOptions { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomTime))]
    public partial Option<EventLogTimePreset> SelectedTimePreset { get; set; } = new(EventLogTimePreset.Last7Days, string.Empty);

    public bool IsCustomTime => SelectedTimePreset.Value == EventLogTimePreset.Custom;

    /// <summary>"Własny": the start in local time.</summary>
    [ObservableProperty]
    public partial DateTime? CustomFrom { get; set; }

    /// <summary>"Własny": the last day in local time, included (null: now).</summary>
    [ObservableProperty]
    public partial DateTime? CustomTo { get; set; }

    /// <summary>Only the sessions without a logged logoff.</summary>
    [ObservableProperty]
    public partial bool OnlyWithoutLogoff { get; set; }

    /// <summary>Ctrl+F: filters the sessions shown (no new read).</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    public event EventHandler? SearchFocusRequested;

    public void FocusSearch() => SearchFocusRequested?.Invoke(this, EventArgs.Empty);

    // ---- Result -----------------------------------------------------------------------------------------------------------

    /// <summary>A read is shown (also a partial one).</summary>
    public bool HasResult => _result is not null;

    /// <summary>"Przedział: … – …".</summary>
    [ObservableProperty]
    public partial string WindowText { get; private set; } = string.Empty;

    /// <summary>The sessions that pass the filters, newest first.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCsvCommand))]
    public partial IReadOnlyList<ComputerSessionRow> Sessions { get; private set; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenAccountCommand))]
    public partial ComputerSessionRow? SelectedSession { get; set; }

    /// <summary>Why the list is empty (never "nobody logged on"), empty when it is not.</summary>
    [ObservableProperty]
    public partial string SessionsNote { get; private set; } = string.Empty;

    /// <summary>What the read cannot show and what has to be audited.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotes))]
    public partial IReadOnlyList<AnalysisNoteRow> Notes { get; private set; } = [];

    public bool HasNotes => Notes.Count > 0;

    /// <summary>4624 and 4634: seen, probably not audited, or unknown.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<AuditEvidenceRow> AuditRows { get; private set; } = [];

    /// <summary>
    /// The rare lock and reconnect events: seen or cannot tell. Empty before a run and when the Security log was not read and
    /// none of them was seen.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRareEventRows))]
    public partial IReadOnlyList<SubcategoryEvidenceRow> RareEventRows { get; private set; } = [];

    public bool HasRareEventRows => RareEventRows.Count > 0;

    /// <summary>The Group Policy link of the audit evidence is offered.</summary>
    public bool CanUseGroupPolicy => Services.GroupPolicy is not null;

    /// <summary>"Zdalne akcje" is offered (the window has the K1 windows).</summary>
    public bool CanOpenRemoteActions => Services.Ui.Dialogs is IComputerDialogs;

    // ---- Run --------------------------------------------------------------------------------------------------------------

    /// <summary>F5: reads again.</summary>
    public override Task RefreshAsync() => RunAsync();

    /// <summary>"Sprawdź": the computer, its two logs, the audit evidence.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    public Task RunAsync() => RunExclusiveAsync(ReadAsync, new RunText(L.EventLogsComputerLogons.Running, L.EventLogsComputerLogons.Failed, _name));

    private bool CanRun() => IsSupported && HasSession && !IsLoading;

    private async Task ReadAsync(IDirectorySession session, CancellationToken token)
    {
        var run = ++_run;
        ReportStage(L.EventLogsComputerLogons.StageObject);
        var found = await Task.Run(() => session.GetAsync(ComputerDn, ComputerAttributes, token), token).ConfigureAwait(true);
        EnsureCurrent(run, token);
        if (found is null)
        {
            ShowUnavailable(L.EventLogsComputerLogons.ComputerNotFound);
            return;
        }

        if (found.Kind != ObjectKind.Computer)
        {
            ShowUnavailable(L.EventLogsComputerLogons.NotComputer);
            return;
        }

        _name = found.Name;
        _loaded = true;
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Icon));

        // The reader needs the full DNS name (Kerberos, no IP address).
        var host = found.GetString(Attr.DnsHostName)?.Trim().TrimEnd('.');
        if (!EventHostNames.IsHostName(host) || !host!.Contains('.', StringComparison.Ordinal))
        {
            ShowUnavailable(L.EventLogsComputerLogons.NoDnsName);
            return;
        }

        if (WindowOf(Services.Ui.Time.GetUtcNow()) is not { } window)
        {
            ShowUnavailable(L.EventLogs.InvalidRange);
            return;
        }

        var (from, to) = window;

        // Stopped before any log was read: what an earlier run showed stays.
        token.ThrowIfCancellationRequested();
        ResetHosts([(host, Localizer[L.EventLogsComputerLogons.SecurityLogRow]), (host, Localizer[L.EventLogsComputerLogons.RemoteDesktopLogRow])]);
        var securityRow = Hosts[0];
        var remoteDesktopRow = Hosts[1];

        // Pass 1: the Security log.
        var security = await RunPassAsync(session, securityRow, ComputerLogons.SecurityQueries(from, to), from, L.EventLogsComputerLogons.StageSecurity, token)
            .ConfigureAwait(true);
        EnsureCurrent(run, token);
        var securityState = security.Hosts[0];

        // Pass 2: the Remote Desktop log, unless the computer was not reached at all.
        var skipped = securityState.Error is EventLogAccessError.Unreachable or EventLogAccessError.RpcUnavailable or EventLogAccessError.NotSupported;
        EventLogRunResult? remoteDesktop = null;
        if (skipped)
        {
            ShowRow(remoteDesktopRow, securityState with { Records = 0, Coverage = null }, from);
        }
        else if (token.IsCancellationRequested)
        {
            ShowRow(remoteDesktopRow, new EventLogHostProgress(host, EventLogHostState.Cancelled, 0), from);
        }
        else
        {
            remoteDesktop = await RunPassAsync(session, remoteDesktopRow, ComputerLogons.RemoteDesktopQueries(from, to), from,
                L.EventLogsComputerLogons.StageRemoteDesktop, token).ConfigureAwait(true);
            EnsureCurrent(run, token);
        }

        var remoteState = remoteDesktop?.Hosts[0];
        var netBios = NetBiosDomainOf(session.Info);
        var dnsDomain = session.Info.DomainDnsName;
        var report = await Task.Run(() => ComputerLogons.Analyze(security.Records, remoteDesktop?.Records ?? [], netBios, dnsDomain), CancellationToken.None)
            .ConfigureAwait(true);
        EnsureCurrent(run, token);
        var securityRead = securityState.State == EventLogHostState.Done;
        var remoteRead = remoteState?.State == EventLogHostState.Done;
        var result = new LogonsResult(host, from, to)
        {
            Report = report,
            SecurityRead = securityRead,
            RemoteDesktopRead = remoteRead,
            RemoteDesktopSkipped = skipped,
            SecurityUncovered = securityRead && securityState.Coverage?.Covers(from, to) != true,
            RemoteDesktopUncovered = remoteRead && remoteState!.Coverage?.Covers(from, to) != true,
            RecordsKept = security.Records.Count + (remoteDesktop?.Records.Count ?? 0),
            RecordsTotal = security.Total + (remoteDesktop?.Total ?? 0),
        };

        // Step 3: what the computer audits (the probe records are of anybody – they stay out of the sessions).
        if (!token.IsCancellationRequested)
        {
            ReportStage(L.EventLogsComputerLogons.StageEvidence);
        }

        result = await ReadEvidenceAsync(session, result, security, run, token).ConfigureAwait(true);
        result = result with { Stopped = token.IsCancellationRequested };
        await ShowAsync(result).ConfigureAwait(true);
        EnsureCurrent(run, token);
        if (result.Stopped)
        {
            MarkPartial(result.RecordsTotal);
        }
    }

    private async Task<LogonsResult> ReadEvidenceAsync(IDirectorySession session, LogonsResult result, EventLogRunResult security, int run,
        CancellationToken token)
    {
        var (host, from, to) = (result.Host, result.From, result.To);
        IReadOnlyList<string> completed = result.SecurityRead ? [host] : [];
        var probes = AuditEvidence.Probes(ComputerLogons.Requirements, security.Records, security.Coverage, from, to, completed);
        var rare = result.SecurityRead ? ComputerLogons.OtherLogonProbe(host, security.Records, from, to) : null;
        List<EventLogQuery> queries = [.. probes.SelectMany(p => p.Queries), .. rare?.Queries ?? []];
        EventLogRunResult? probed = null;
        if (queries.Count > 0 && !token.IsCancellationRequested)
        {
            probed = await Task.Run(() => Services.CreateRunner().RunAsync(session, [new EventLogTarget(host, queries)], null, token), CancellationToken.None)
                .ConfigureAwait(true);
            EnsureCurrent(run, token);
        }

        var answered = probed?.Hosts[0].State == EventLogHostState.Done;
        IReadOnlyList<EventLogRecord> records = [.. security.Records, .. probed?.Records ?? []];
        var rareEvidence = ComputerLogons.OtherLogonEvidence(host, records);
        return result with
        {
            AuditEvidence = AuditEvidence.Evaluate(ComputerLogons.Requirements, records, security.Coverage, from, to,
                answered ? [.. probes.Select(p => p.Completed)] : [], [host]),
            // "No event, so it cannot be told" is only true of a log that was read.
            RareEvidence = result.SecurityRead || rareEvidence.Seen ? [rareEvidence] : [],
        };
    }

    /// <summary>A run or the window it belongs to was given up (not stopped by the operator): nothing of it is shown.</summary>
    private void EnsureCurrent(int run, CancellationToken token)
    {
        if (run != _run || IsDisposed || (token.IsCancellationRequested && !CancelRequested))
        {
            throw new OperationCanceledException(token);
        }
    }

    /// <summary>
    /// Reads one log of the computer into <paramref name="row"/>. The two rows have the same host, so the reports go to the
    /// row, never to "the host".
    /// </summary>
    private async Task<EventLogRunResult> RunPassAsync(IDirectorySession session, EventLogHostRow row, IReadOnlyList<EventLogQuery> queries,
        DateTimeOffset from, string stageKey, CancellationToken token)
    {
        var pass = ++_pass;
        var progress = Dispatcher.CreateProgress<EventLogHostProgress>(report =>
        {
            if (pass == _pass && !IsDisposed)
            {
                ShowRow(row, report, from);
                ReportSources(stageKey);
            }
        });
        ReportSources(stageKey);
        var result = await Task.Run(
            () => Services.CreateRunner().RunAsync(session, [new EventLogTarget(row.Host, queries)], progress, token), CancellationToken.None)
            .ConfigureAwait(true);
        if (pass == _pass && !IsDisposed)
        {
            // The final state of the source (the progress reports may still be queued).
            _pass++;
            ShowRow(row, result.Hosts[0], from);
        }

        return result;
    }

    private void ShowRow(EventLogHostRow row, EventLogHostProgress report, DateTimeOffset from)
    {
        row.Update(report, from, Services.Ui.Time.GetUtcNow());
        OnPropertyChanged(nameof(HasHostProblems));
    }

    private (DateTimeOffset From, DateTimeOffset To)? WindowOf(DateTimeOffset now)
    {
        if (EventLogTimeWindows.Of(SelectedTimePreset.Value, now) is { } window)
        {
            return window;
        }

        // "Do" is a date: its whole day is read (up to now); "Od" = "Do" is that one day.
        var to = CustomTo is { } t ? EventLogTimeWindows.CustomEnd(t, Zone, now) : now;
        var from = CustomFrom is { } f ? EventLogTimeWindows.FromLocal(f, Zone) : to.AddDays(-7);
        return from >= to ? null : (from, to);
    }

    /// <summary>The NetBIOS name of the window's domain (the first label of the DNS name when it is not known).</summary>
    private static string NetBiosDomainOf(SessionInfo info) =>
        string.IsNullOrWhiteSpace(info.DomainNetBiosName) ? info.DomainDnsName.Split('.')[0] : info.DomainNetBiosName;

    // ---- Showing ----------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Builds the rows of <paramref name="result"/> off the UI thread and shows them; a newer build wins, and nothing is
    /// shown once a newer run has started.
    /// </summary>
    private async Task ShowAsync(LogonsResult result)
    {
        _result = result;
        var run = _run;
        var token = _rowBuild.Next();
        var localizer = Localizer;
        var zone = Zone;
        var rows = await Task.Run(() => result.Report.Sessions.Select(s => new ComputerSessionRow(s, localizer, zone)).ToList(), CancellationToken.None)
            .ConfigureAwait(true);
        if (run != _run || !_rowBuild.IsCurrent(token) || IsDisposed)
        {
            return;
        }

        _allSessions = rows;
        await ApplyFilterAsync().ConfigureAwait(true);
        if (run == _run)
        {
            ShowTexts();
        }
    }

    /// <summary>The window, notes, evidence, summary and empty-list text of what is shown (also after a language change).</summary>
    private void ShowTexts()
    {
        if (_result is not { } result)
        {
            return;
        }

        var zone = Zone;
        WindowText = Localizer.Format(L.EventLogsLockout.Window, EventLogText.Moment(Localizer, result.From, zone), EventLogText.Moment(Localizer, result.To, zone));
        AuditRows = [.. result.AuditEvidence.Select(e => new AuditEvidenceRow(e, Localizer))];
        RareEventRows = [.. result.RareEvidence.Select(e => new SubcategoryEvidenceRow(e, Localizer, ComputerLogons.OtherLogonEventIds))];
        Notes = NotesOf(result);
        LoadedText = SummaryOf(result);
        ShowSessionsNote();
        OnPropertyChanged(nameof(HasResult));
        RefreshCommands();
    }

    private string SummaryOf(LogonsResult result)
    {
        if (result.LogsRead == SessionSources.None && result.Report.Sessions.Count == 0)
        {
            return Localizer[result.Stopped ? L.EventLogsComputerLogons.NoSessionsStopped : L.EventLogsComputerLogons.SummaryNothingRead];
        }

        var culture = Localizer.Culture;
        var read = (result.SecurityRead ? 1 : 0) + (result.RemoteDesktopRead ? 1 : 0);
        return Localizer.Format(L.EventLogsComputerLogons.Summary, result.Report.Sessions.Count.ToString("N0", culture),
            result.Report.WithoutLogoffCount.ToString("N0", culture), read);
    }

    private List<AnalysisNoteRow> NotesOf(LogonsResult result)
    {
        var culture = Localizer.Culture;
        var notes = new List<AnalysisNoteRow>();
        void Warn(string key, params object[] args) => notes.Add(new AnalysisNoteRow(Localizer.Format(key, args), true));
        void Say(string key, params object[] args) => notes.Add(new AnalysisNoteRow(Localizer.Format(key, args), false));

        if (result.Stopped)
        {
            Warn(L.EventLogsComputerLogons.NoteStopped);
        }

        if (!result.SecurityRead)
        {
            Warn(L.EventLogsComputerLogons.NoteSecurityNotRead);
        }

        if (result.RemoteDesktopSkipped)
        {
            Warn(L.EventLogsComputerLogons.NoteRemoteDesktopSkipped);
        }
        else if (!result.RemoteDesktopRead)
        {
            Warn(L.EventLogsComputerLogons.NoteRemoteDesktopNotRead);
        }

        if (result.SecurityUncovered)
        {
            Warn(L.EventLogsComputerLogons.NoteSecurityCoverage);
        }

        if (result.RemoteDesktopUncovered)
        {
            Warn(L.EventLogsComputerLogons.NoteRemoteDesktopCoverage);
        }

        if (result.Dropped > 0)
        {
            Warn(L.EventLogsComputerLogons.NoteDropped, result.RecordsKept.ToString("N0", culture), result.RecordsTotal.ToString("N0", culture));
        }

        if (result.Report.Restarts.Count > 0)
        {
            var named = string.Join(", ", result.Report.Restarts.Take(RestartsNamed).Select(t => EventLogText.Moment(Localizer, t, Zone)))
                + (result.Report.Restarts.Count > RestartsNamed ? ", …" : string.Empty);
            Say(L.EventLogsComputerLogons.NoteRestarts, named);
        }

        Say(L.EventLogsComputerLogons.NoteAudit);
        Say(L.EventLogsComputerLogons.NoteAccess);
        Say(L.EventLogsComputerLogons.NoteRetention);
        Say(L.EventLogsComputerLogons.NoteScope);
        Say(L.EventLogsComputerLogons.NoteNotNow);
        return notes;
    }

    /// <summary>Why the list is empty: nothing is stated as fact that the read does not show.</summary>
    private void ShowSessionsNote()
    {
        if (_result is not { } result || Sessions.Count > 0)
        {
            SessionsNote = string.Empty;
            return;
        }

        if (_allSessions.Count > 0)
        {
            SessionsNote = Localizer[L.EventLogsComputerLogons.NoMatches];
        }
        else if (result.LogsRead == SessionSources.None)
        {
            SessionsNote = Localizer[result.Stopped ? L.EventLogsComputerLogons.NoSessionsStopped : L.EventLogsComputerLogons.NoSessionsNothingRead];
        }
        else
        {
            SessionsNote = Localizer.Format(
                result.IsIncomplete ? L.EventLogsComputerLogons.NoSessionsIncomplete : L.EventLogsComputerLogons.NoSessions,
                Localizer[EventLogText.SessionSourceKey(result.LogsRead)]);
        }
    }

    partial void OnSearchTextChanged(string value) => ApplyFilterAsync().Forget();

    partial void OnOnlyWithoutLogoffChanged(bool value) => ApplyFilterAsync().Forget();

    /// <summary>
    /// The rows that pass Ctrl+F and the check box: a text is searched off the UI thread (rule 6), a newer search (or read)
    /// cancels an older one and only the newest is shown.
    /// </summary>
    private async Task ApplyFilterAsync()
    {
        var token = _filter.Next();
        var all = _allSessions;
        var term = SearchText?.Trim() ?? string.Empty;
        var openOnly = OnlyWithoutLogoff;
        IReadOnlyList<ComputerSessionRow> shown;
        if (term.Length == 0)
        {
            shown = openOnly ? [.. all.Where(r => r.IsWithoutLogoff)] : all;
        }
        else
        {
            try
            {
                shown = await Task.Run(
                    () => (IReadOnlyList<ComputerSessionRow>)[.. all.Where(r => (!openOnly || r.IsWithoutLogoff) && r.Matches(term))],
                    token).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }

        if (!_filter.IsCurrent(token) || IsDisposed)
        {
            return;
        }

        var selected = SelectedSession?.Session;
        Sessions = shown;
        SelectedSession = selected is null ? null : Sessions.FirstOrDefault(r => ReferenceEquals(r.Session, selected));
        ShowSessionsNote();
    }

    // ---- Actions ----------------------------------------------------------------------------------------------------------

    /// <summary>
    /// "Właściwości" of the account of a row, found through the window's DC by its SID (or, for a Remote Desktop log session,
    /// by domain and name of the window's domain). A local account is not found, and the tab says so.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanOpenAccount))]
    private async Task OpenAccountAsync(ComputerSessionRow? row)
    {
        if ((row ?? SelectedSession) is not { CanOpenAccount: true } target || Session is not { } session)
        {
            return;
        }

        var account = target.Session;
        try
        {
            var found = account.Sid is { } sid
                ? await Services.ResolveObjectAsync(session, sid, isSid: true, domain: null, CancellationToken.None).ConfigureAwait(true)
                : await Services.ResolveObjectAsync(session, account.Domain + @"\" + account.Account, isSid: false, domain: null, CancellationToken.None)
                    .ConfigureAwait(true);
            if (found is { } obj)
            {
                await Services.Ui.Dialogs.ShowPropertiesAsync(obj.Dn).ConfigureAwait(true);
            }
            else
            {
                Services.Ui.Notifications.Show(NotificationSeverity.Warning, Localizer[L.EventLogsComputerLogons.AccountNotFound]);
            }
        }
        catch (DirectoryException ex)
        {
            SayFailure(L.EventLogsComputerLogons.OpenFailed, ex);
        }
    }

    private bool CanOpenAccount(ComputerSessionRow? row) => (row ?? SelectedSession)?.CanOpenAccount == true && HasSession;

    /// <summary>"Zdalne akcje" of the computer: who is logged on now.</summary>
    [RelayCommand(CanExecute = nameof(CanShowRemoteActions))]
    private Task RemoteActionsAsync() =>
        Services.Ui.Dialogs is IComputerDialogs dialogs ? dialogs.ShowRemoteActionsAsync(ComputerDn) : Task.CompletedTask;

    private bool CanShowRemoteActions() => CanOpenRemoteActions && HasSession;

    /// <summary>"Dziennik zdarzeń tego komputera": the reader preset to the computer.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenLog))]
    private void OpenLog() => Services.Launcher.OpenReader(computerDn: ComputerDn);

    private bool CanOpenLog() => Services.Launcher.IsAvailable && HasSession;

    /// <summary>"Pokaż w modelu": the K5 model of the computer of an evidence or source row.</summary>
    [RelayCommand(CanExecute = nameof(CanShowInModel))]
    private async Task ShowInModelAsync(object? row)
    {
        var host = row switch
        {
            AuditEvidenceRow audit => audit.Host,
            SubcategoryEvidenceRow evidence => evidence.Host,
            EventLogHostRow source => source.Host,
            string text => text,
            _ => _result?.Host,
        };
        if (host is not null && Session is { } session)
        {
            try
            {
                await Services.ShowInModelAsync(session, host, CancellationToken.None).ConfigureAwait(true);
            }
            catch (DirectoryException ex)
            {
                SayFailure(L.EventLogsStatus.ModelFailed, ex, host);
            }
        }
    }

    private bool CanShowInModel(object? row) => Services.GroupPolicy is not null && HasSession;

    // ---- Export -----------------------------------------------------------------------------------------------------------

    /// <summary>The sessions that pass the filters, to a CSV file the operator picks (with what it does not cover).</summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task ExportCsvAsync() => EventLogExport.ExportCsvAsync(Services.Ui, Services.Csv, Localizer[L.EventLogs.ExportCsv],
        $"{Title} – {Localizer[L.EventLogsComputerLogons.SessionsHeading]}", SessionsTable(),
        [WindowText, .. Notes.Where(n => n.IsWarning).Select(n => n.Text)]);

    private bool CanExport() => Sessions.Count > 0;

    private EventLogExportTable SessionsTable() => new(
        null,
        [.. new[]
        {
            L.EventLogsComputerLogons.ColumnAccount, L.EventLogsComputerLogons.ColumnSid, L.EventLogsComputerLogons.ColumnKind,
            L.EventLogsComputerLogons.ColumnStart, L.EventLogsComputerLogons.ColumnEnd, L.EventLogsComputerLogons.ColumnState,
            L.EventLogsComputerLogons.ColumnClientAddress, L.EventLogsComputerLogons.ColumnClientName, L.EventLogsComputerLogons.ColumnSource,
            L.EventLogsComputerLogons.ColumnLogonIds,
        }.Select(k => Localizer[k])],
        [.. Sessions.Select(r => (IReadOnlyList<string>)
        [
            r.AccountText, r.Session.Sid ?? string.Empty, r.KindText, r.StartText, r.EndText, r.StateText,
            r.Session.ClientAddress ?? string.Empty, r.Session.ClientName ?? string.Empty, r.SourceText, r.LogonIdsText,
        ])]);

    // ---- Lifecycle --------------------------------------------------------------------------------------------------------

    protected override void RefreshCommands()
    {
        base.RefreshCommands();
        RunCommand.NotifyCanExecuteChanged();
        OpenAccountCommand.NotifyCanExecuteChanged();
        RemoteActionsCommand.NotifyCanExecuteChanged();
        OpenLogCommand.NotifyCanExecuteChanged();
        ShowInModelCommand.NotifyCanExecuteChanged();
        ExportCsvCommand.NotifyCanExecuteChanged();
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        var preset = SelectedTimePreset.Value;
        TimePresetOptions = PresetOptions();
        SelectedTimePreset = TimePresetOptions.First(o => o.Value == preset);
        OnPropertyChanged(nameof(SelectedTimePreset));
        if (_result is { } result)
        {
            ShowAsync(result).Forget();
        }
        else
        {
            LoadedText = IsSupported ? Localizer[L.EventLogsComputerLogons.NeverRun] : string.Empty;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _rowBuild.Cancel();
            _filter.Cancel();
            _result = null;
            _allSessions = [];
            Sessions = [];
            SelectedSession = null;
            AuditRows = [];
            RareEventRows = [];
            Notes = [];
        }
    }

    private List<Option<EventLogTimePreset>> PresetOptions() =>
        [.. new[] { EventLogTimePreset.LastHour, EventLogTimePreset.Last24Hours, EventLogTimePreset.Last7Days, EventLogTimePreset.Custom }
            .Select(p => new Option<EventLogTimePreset>(p, EventLogText.TimePreset(Localizer, p)))];

    /// <summary>What a run read; in memory only, gone with the tab.</summary>
    private sealed record LogonsResult(string Host, DateTimeOffset From, DateTimeOffset To)
    {
        public required ComputerLogonReport Report { get; init; }

        /// <summary>The Security log was read completely.</summary>
        public required bool SecurityRead { get; init; }

        public required bool RemoteDesktopRead { get; init; }

        /// <summary>The Remote Desktop log was not asked for: the computer was not reached.</summary>
        public required bool RemoteDesktopSkipped { get; init; }

        /// <summary>The Security log was read but does not show that it covers the range.</summary>
        public required bool SecurityUncovered { get; init; }

        public required bool RemoteDesktopUncovered { get; init; }

        public required int RecordsKept { get; init; }

        public required int RecordsTotal { get; init; }

        public int Dropped => RecordsTotal - RecordsKept;

        public IReadOnlyList<AuditEvidenceEntry> AuditEvidence { get; init; } = [];

        public IReadOnlyList<SubcategoryEvidence> RareEvidence { get; init; } = [];

        /// <summary>The operator stopped the read.</summary>
        public bool Stopped { get; init; }

        public SessionSources LogsRead => (SecurityRead ? SessionSources.SecurityLog : SessionSources.None)
            | (RemoteDesktopRead ? SessionSources.RemoteDesktopLog : SessionSources.None);

        /// <summary>Something that was asked for is missing.</summary>
        public bool IsIncomplete => Stopped || !SecurityRead || !RemoteDesktopRead || SecurityUncovered || RemoteDesktopUncovered || Dropped > 0;

        /// <summary>Counts only (the host is a directory value).</summary>
        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"logons: {Report.Sessions.Count} sessions");
    }
}
