using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.EventLogs;
using AdMng.Core.EventLogs.Analysis;
using AdMng.Core.Model;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Shell;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.EventLogs;

/// <summary>
/// "Historia z dzienników DC – &lt;nazwa&gt;" (track E2, design note e2-dc-history.md): one tab per user or group per
/// connection window. Reads the object through the window's DC, then the Security logs of every DC in two passes – first
/// the changes of the account and of memberships (shown as soon as they are read), then, for a user, its logons – so
/// that many logons never push changes out of the memory limit; a DC that failed in the first pass is not read in the
/// second. Small unfiltered probes then say what each DC logs. Read only (no change plan); everything stays in memory while
/// the tab is open (rule 1), the only file is a CSV the operator asks for. Stop keeps what was read and says it is partial,
/// and no empty list is ever stated as "nothing happened" when a DC, its log or the limit leaves something out.
/// </summary>
public sealed partial class DcHistoryDocumentViewModel : EventLogDocumentBase, ISearchableDocument
{
    /// <summary>Source addresses looked up in DNS once the rows are shown, at most.</summary>
    public const int MaxNameLookups = 64;

    /// <summary>Lookups running at the same time, at most.</summary>
    public const int ParallelNameLookups = 8;

    private static readonly TimeSpan NameLookupTimeout = TimeSpan.FromSeconds(10);

    private static readonly string[] SubjectAttributes =
    [
        Attr.ObjectClass, Attr.SamAccountName, Attr.ObjectSid, Attr.UserPrincipalName, Attr.ObjectGuid, Attr.Name, Attr.DisplayName,
    ];

    private readonly SerialCancellation _names = new();
    private readonly SerialCancellation _rowBuild = new();
    private readonly SerialCancellation _filter = new();
    private readonly ConcurrentDictionary<string, string> _hostNames = new(StringComparer.OrdinalIgnoreCase);

    private string _name;
    private bool _loaded;

    /// <summary>The number of the current run: an older one never shows anything.</summary>
    private int _run;

    /// <summary>The number of the current pass: progress reports of an older one are dropped.</summary>
    private int _pass;

    private HistoryResult? _result;
    private IReadOnlyList<DirectoryChangeRow> _allChanges = [];
    private IReadOnlyList<LogonHistoryRow> _allLogons = [];
    private IReadOnlyList<LogonSourceRow> _allSources = [];
    private ILookup<string, LogonHistoryRow> _logonsByAddress = Array.Empty<LogonHistoryRow>().ToLookup(_ => string.Empty);

    public DcHistoryDocumentViewModel(EventLogServices services, string objectDn, string? name)
        : base(services)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectDn);
        ObjectDn = objectDn;
        _name = !string.IsNullOrWhiteSpace(name)
            ? name
            : Core.Ldap.DistinguishedName.TryParse(objectDn, out var dn) && !dn.IsRoot ? dn.Name : objectDn;
        TimePresetOptions = PresetOptions();
        SelectedTimePreset = TimePresetOptions.First(o => o.Value == EventLogTimePreset.Last24Hours);
        ResultOptions = FilterOptions();
        SelectedResult = ResultOptions[0];
        LoadedText = IsSupported ? Localizer[L.EventLogsHistory.NeverRun] : string.Empty;
    }

    /// <summary>The user or group.</summary>
    public string ObjectDn { get; }

    /// <summary>Its objectGUID once read (the Watchdog history link).</summary>
    public Guid? ObjectGuid { get; private set; }

    public override string Title => Localizer.Format(L.EventLogsHistory.Title, _name);

    public override ObjectIcon Icon => !_loaded ? ObjectIcon.Query : IsGroup ? ObjectIcon.Group : ObjectIcon.User;

    /// <summary>The history is a group's: only membership changes, no logons (known once the object was read).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Icon))]
    public partial bool IsGroup { get; private set; }

    // ---- Window and filters -----------------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial IReadOnlyList<Option<EventLogTimePreset>> TimePresetOptions { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomTime))]
    public partial Option<EventLogTimePreset> SelectedTimePreset { get; set; } = new(EventLogTimePreset.Last24Hours, string.Empty);

    public bool IsCustomTime => SelectedTimePreset.Value == EventLogTimePreset.Custom;

    /// <summary>"Własny": the start in local time.</summary>
    [ObservableProperty]
    public partial DateTime? CustomFrom { get; set; }

    /// <summary>"Własny": the last day in local time, included (null: now).</summary>
    [ObservableProperty]
    public partial DateTime? CustomTo { get; set; }

    /// <summary>Also read the service tickets (4769) of a user; off by default – there are very many of them.</summary>
    [ObservableProperty]
    public partial bool IncludeServiceTickets { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<Option<HistoryResultFilter>> ResultOptions { get; private set; } = [];

    /// <summary>All, successful or failed logons (and their sources).</summary>
    [ObservableProperty]
    public partial Option<HistoryResultFilter> SelectedResult { get; set; } = new(HistoryResultFilter.All, string.Empty);

    /// <summary>Ctrl+F: filters the changes, logons and sources shown (no new read).</summary>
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

    /// <summary>The changes that pass the filters, newest first.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportChangesCsvCommand))]
    public partial IReadOnlyList<DirectoryChangeRow> Changes { get; private set; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenMemberCommand))]
    public partial DirectoryChangeRow? SelectedChange { get; set; }

    /// <summary>Why the list of changes is empty (never "nothing changed"), empty when it is not.</summary>
    [ObservableProperty]
    public partial string ChangesNote { get; private set; } = string.Empty;

    /// <summary>The logons that pass the filters, newest first.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportLogonsCsvCommand))]
    public partial IReadOnlyList<LogonHistoryRow> Logons { get; private set; } = [];

    [ObservableProperty]
    public partial LogonHistoryRow? SelectedLogon { get; set; }

    /// <summary>Why the list of logons is empty, or that they are still being read; empty when it is not.</summary>
    [ObservableProperty]
    public partial string LogonsNote { get; private set; } = string.Empty;

    /// <summary>Where the logons came from, most failures first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<LogonSourceRow> Sources { get; private set; } = [];

    /// <summary>What the read cannot show and what has to be audited.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotes))]
    public partial IReadOnlyList<AnalysisNoteRow> Notes { get; private set; } = [];

    public bool HasNotes => Notes.Count > 0;

    /// <summary>Per DC and audit subcategory of the changes: seen or cannot tell.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<SubcategoryEvidenceRow> ChangeAuditRows { get; private set; } = [];

    /// <summary>Per DC and logon event: seen, probably not audited, or unknown.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<AuditEvidenceRow> LogonAuditRows { get; private set; } = [];

    /// <summary>DNS names of the source addresses are being looked up.</summary>
    [ObservableProperty]
    public partial bool IsResolvingNames { get; private set; }

    /// <summary>The Group Policy link of the audit evidence is offered.</summary>
    public bool CanUseGroupPolicy => Services.GroupPolicy is not null;

    /// <summary>"Historia w Watchdogu" is offered.</summary>
    public bool IsWatchdogHistoryAvailable => Services.History?.IsAvailable == true;

    // ---- Run --------------------------------------------------------------------------------------------------------------

    /// <summary>F5: reads again.</summary>
    public override Task RefreshAsync() => RunAsync();

    /// <summary>"Sprawdź": the object, the DCs, their logs, the audit evidence.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    public Task RunAsync() => RunExclusiveAsync(ReadAsync, new RunText(L.EventLogsHistory.Running, L.EventLogsHistory.Failed, _name));

    private bool CanRun() => IsSupported && HasSession && !IsLoading;

    private async Task ReadAsync(IDirectorySession session, CancellationToken token)
    {
        var run = ++_run;
        ReportStage(L.EventLogsHistory.StageObject);
        var found = await Task.Run(() => session.GetAsync(ObjectDn, SubjectAttributes, token), token).ConfigureAwait(true);
        EnsureCurrent(run, token);
        if (found is null)
        {
            ShowUnavailable(L.EventLogsHistory.ObjectNotFound);
            return;
        }

        if (SubjectOf(session.Info, found) is not { } subject)
        {
            ShowUnavailable(L.EventLogsHistory.NotUserOrGroup);
            return;
        }

        _name = found.GetString(Attr.DisplayName) is { Length: > 0 } display ? display : found.Name;
        _loaded = true;
        IsGroup = subject.IsGroup;
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Icon));
        ObjectGuid = found.ObjectGuid;
        WatchdogHistoryCommand.NotifyCanExecuteChanged();

        if (WindowOf(Services.Ui.Time.GetUtcNow()) is not { } window)
        {
            ShowUnavailable(L.EventLogs.InvalidRange);
            return;
        }

        var (from, to) = window;
        var serviceTickets = IncludeServiceTickets && !subject.IsGroup;

        ReportStage(L.EventLogsStatus.StageDomainControllers);
        var list = await Task.Run(() => Services.ReadDomainControllerListAsync(session, token), token).ConfigureAwait(true);
        var controllers = list.Controllers;
        EnsureCurrent(run, token);
        // Stopped before any log was read: what an earlier run showed stays.
        token.ThrowIfCancellationRequested();
        ResetHosts(controllers.Select(c => (c.Host, Localizer[c.IsPdcEmulator ? L.EventLogs.KindPdc : L.EventLogs.KindDomainController])));
        var pdcEmulators = controllers.Where(c => c.IsPdcEmulator).Select(c => c.Host).ToList();

        // Pass 1: the changes, on every DC. Few records, so they are shown first.
        var changeQueries = DirectoryChangeHistory.Queries(subject, from, to);
        var first = await RunPassAsync(session, [.. controllers.Select(c => new EventLogTarget(c.Host, changeQueries))], from, null,
            L.EventLogsHistory.StageChanges, token).ConfigureAwait(true);
        EnsureCurrent(run, token);
        var changes = await Task.Run(() => DirectoryChangeHistory.Read(first.Records, subject), CancellationToken.None).ConfigureAwait(true);
        EnsureCurrent(run, token);
        var completed = Completed(first);
        var result = new HistoryResult(subject, from, to, serviceTickets, controllers.Count)
        {
            OnlyServer = list.OnlyServer,
            Changes = changes,
            ChangeControllers = completed.Count,
            Uncovered = first.Hosts.Count(h => h.State == EventLogHostState.Done && h.Coverage?.Covers(from, to) != true),
            ChangeRecordsKept = first.Records.Count,
            ChangeRecordsTotal = first.Total,
            LogonsPending = !subject.IsGroup && completed.Count > 0 && !token.IsCancellationRequested,
        };
        ForgetNames();
        long events = first.Total;

        // From here the logons of a user are shown as being read: whatever ends the run before they are takes that back.
        EventLogRunResult? second = null;
        var changesShown = result;
        try
        {
            await ShowAsync(result).ConfigureAwait(true);
            EnsureCurrent(run, token);

            // Pass 2: the logons of a user, on the DCs that answered.
            if (!subject.IsGroup && completed.Count > 0 && !token.IsCancellationRequested)
            {
                var logonQueries = LogonHistory.Queries(subject, from, to, serviceTickets);
                var earlier = first.Hosts.ToDictionary(h => h.Host, h => h.Records, StringComparer.OrdinalIgnoreCase);
                second = await RunPassAsync(session, [.. completed.Select(h => new EventLogTarget(h, logonQueries))], from, earlier,
                    L.EventLogsHistory.StageLogons, token).ConfigureAwait(true);
                EnsureCurrent(run, token);
                var logons = await Task.Run(() => LogonHistory.Analyze(second.Records, subject, pdcEmulators), CancellationToken.None).ConfigureAwait(true);
                EnsureCurrent(run, token);
                events += second.Total;
                result = result with
                {
                    Logons = logons,
                    LogonsPending = false,
                    LogonControllers = Completed(second).Count,
                    LogonRecordsKept = second.Records.Count,
                    LogonRecordsTotal = second.Total,
                };
                await ShowAsync(result).ConfigureAwait(true);
                EnsureCurrent(run, token);
                StartNameLookups(logons);
            }
        }
        finally
        {
            await EndPendingLogonsAsync(changesShown).ConfigureAwait(true);
        }

        if (token.IsCancellationRequested)
        {
            Stop(result, events);
            return;
        }

        // Step 3: what the DCs log (a change event is rare: it can only be seen, never proven missing).
        ReportStage(L.EventLogsHistory.StageEvidence);
        var changeProbes = DirectoryChangeHistory.Probes(subject.Kind, first.Records, from, to, completed);
        var requirements = LogonHistory.Requirements(serviceTickets);
        IReadOnlyList<AuditProbe> logonProbes = second is null
            ? []
            : AuditEvidence.Probes(requirements, second.Records, second.Coverage, from, to, Completed(second));
        var targets = ProbeTargets(changeProbes, logonProbes);
        EventLogRunResult? probed = null;
        if (targets.Count > 0)
        {
            probed = await Task.Run(() => Services.CreateRunner().RunAsync(session, targets, null, token), CancellationToken.None).ConfigureAwait(true);
            EnsureCurrent(run, token);
        }

        var probeRecords = probed?.Records ?? [];
        var answered = probed is null ? [] : Completed(probed).ToHashSet(StringComparer.OrdinalIgnoreCase);
        result = result with
        {
            ChangeEvidence = DirectoryChangeHistory.Evidence(subject.Kind, [.. first.Records, .. probeRecords], completed),
            LogonEvidence = second is null
                ? []
                : AuditEvidence.Evaluate(requirements, [.. second.Records, .. probeRecords], second.Coverage, from, to,
                    [.. logonProbes.Where(p => answered.Contains(p.Host)).Select(p => p.Completed)], [.. second.Hosts.Select(h => h.Host)]),
        };
        if (token.IsCancellationRequested)
        {
            Stop(result, events);
            return;
        }

        if (result.OnlyServer is { } only)
        {
            MarkControllerListUnread(only);
        }

        _result = result;
        ShowTexts();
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
    /// A run that was given up (another DC, a disconnect, a newer run that ends early) or failed after its changes were
    /// shown: while they are still what is shown, the logons are said to be not read, not being read.
    /// </summary>
    private Task EndPendingLogonsAsync(HistoryResult shown) =>
        shown.LogonsPending && !IsDisposed && ReferenceEquals(_result, shown) ? ShowAsync(shown with { LogonsPending = false }) : Task.CompletedTask;

    /// <summary>"Zatrzymaj": what was read is shown and said to be partial.</summary>
    private void Stop(HistoryResult result, long events)
    {
        _result = result with { Stopped = true, LogonsPending = false };
        MarkPartial(events);
        ShowTexts();
    }

    private static List<string> Completed(EventLogRunResult result) =>
        [.. result.Hosts.Where(h => h.State == EventLogHostState.Done).Select(h => h.Host)];

    /// <summary>Reads one pass; the source rows show the records of this pass after those of the earlier one.</summary>
    private async Task<EventLogRunResult> RunPassAsync(IDirectorySession session, IReadOnlyList<EventLogTarget> targets, DateTimeOffset from,
        IReadOnlyDictionary<string, int>? earlier, string stageKey, CancellationToken token)
    {
        var pass = ++_pass;
        var progress = Dispatcher.CreateProgress<EventLogHostProgress>(report =>
        {
            if (pass == _pass && !IsDisposed)
            {
                ShowHost(report, earlier, from);
                ReportSources(stageKey);
            }
        });
        foreach (var target in targets)
        {
            // Before the runner's own reports: a source of an earlier pass is not "done" in this one.
            ShowHost(new EventLogHostProgress(target.Host, EventLogHostState.Waiting, 0), earlier, from);
        }

        ReportSources(stageKey);
        var result = await Task.Run(() => Services.CreateRunner().RunAsync(session, targets, progress, token), CancellationToken.None).ConfigureAwait(true);
        if (pass == _pass && !IsDisposed)
        {
            // The final state of every source (the progress reports may still be queued).
            _pass++;
            foreach (var host in result.Hosts)
            {
                ShowHost(host, earlier, from);
            }
        }

        return result;
    }

    private void ShowHost(EventLogHostProgress report, IReadOnlyDictionary<string, int>? earlier, DateTimeOffset from)
    {
        if (Hosts.FirstOrDefault(h => string.Equals(h.Host, report.Host, StringComparison.OrdinalIgnoreCase)) is { } row)
        {
            var records = earlier is not null && earlier.TryGetValue(report.Host, out var before) ? before + report.Records : report.Records;
            row.Update(report with { Records = records }, from, Services.Ui.Time.GetUtcNow());
            OnPropertyChanged(nameof(HasHostProblems));
        }
    }

    private static List<EventLogTarget> ProbeTargets(IReadOnlyList<SubcategoryProbe> changes, IReadOnlyList<AuditProbe> logons)
    {
        var hosts = new List<string>();
        var queries = new Dictionary<string, List<EventLogQuery>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (host, probe) in changes.Select(p => (p.Host, p.Queries)).Concat(logons.Select(p => (p.Host, p.Queries))))
        {
            if (!queries.TryGetValue(host, out var list))
            {
                queries[host] = list = [];
                hosts.Add(host);
            }

            list.AddRange(probe);
        }

        return [.. hosts.Select(h => new EventLogTarget(h, queries[h]))];
    }

    private (DateTimeOffset From, DateTimeOffset To)? WindowOf(DateTimeOffset now)
    {
        if (EventLogTimeWindows.Of(SelectedTimePreset.Value, now) is { } window)
        {
            return window;
        }

        // "Do" is a date: its whole day is read (up to now); "Od" = "Do" is that one day.
        var to = CustomTo is { } t ? EventLogTimeWindows.CustomEnd(t, Zone, now) : now;
        var from = CustomFrom is { } f ? EventLogTimeWindows.FromLocal(f, Zone) : to - EventLogLimits.DefaultWindow;
        return from >= to ? null : (from, to);
    }

    /// <summary>The subject of the history, null for anything but a user or a group with a SID and a logon name.</summary>
    private static HistorySubject? SubjectOf(SessionInfo info, DirectoryObject obj)
    {
        HistorySubjectKind? kind = obj.Kind switch
        {
            ObjectKind.User or ObjectKind.InetOrgPerson => HistorySubjectKind.User,
            ObjectKind.Group => HistorySubjectKind.Group,
            _ => null,
        };
        string? sid;
        try
        {
            sid = obj.ObjectSid;
        }
        catch (FormatException)
        {
            sid = null;
        }

        if (kind is not { } k || string.IsNullOrWhiteSpace(sid) || obj.GetString(Attr.SamAccountName) is not { Length: > 0 } sam)
        {
            return null;
        }

        var dns = info.DomainDnsName.Trim().TrimEnd('.');
        var netBios = string.IsNullOrWhiteSpace(info.DomainNetBiosName) ? dns.Split('.')[0] : info.DomainNetBiosName;
        return new HistorySubject(k, sid, sam)
        {
            UserPrincipalName = obj.GetString(Attr.UserPrincipalName),
            DnsDomain = dns.Length > 0 ? dns : null,
            NetBiosDomain = netBios.Length > 0 ? netBios : null,
        };
    }

    // ---- Showing ----------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Builds the rows of <paramref name="result"/> off the UI thread and shows them; a newer build wins, and nothing is
    /// shown once a newer run has started.
    /// </summary>
    private async Task ShowAsync(HistoryResult result)
    {
        _result = result;
        var run = _run;
        var token = _rowBuild.Next();
        var localizer = Localizer;
        var zone = Zone;
        var (changes, logons, sources) = await Task.Run(
            () =>
            (
                result.Changes.Select(c => new DirectoryChangeRow(c, result.Subject.IsGroup, localizer, zone)).ToList(),
                (result.Logons?.Entries ?? []).Select(e => new LogonHistoryRow(e, localizer, zone)).ToList(),
                (result.Logons?.Sources ?? []).Select(s => new LogonSourceRow(s, localizer, zone)).ToList()
            ),
            CancellationToken.None).ConfigureAwait(true);
        if (run != _run || !_rowBuild.IsCurrent(token) || IsDisposed)
        {
            return;
        }

        foreach (var row in logons)
        {
            if (row.LookupAddress is { } address && _hostNames.TryGetValue(address, out var name))
            {
                row.HostName = name;
            }
        }

        foreach (var row in sources)
        {
            if (row.LookupAddress is { } address && _hostNames.TryGetValue(address, out var name))
            {
                row.HostName = name;
            }
        }

        _allChanges = changes;
        _allLogons = logons;
        _allSources = sources;
        _logonsByAddress = logons.Where(r => r.LookupAddress is not null).ToLookup(r => r.LookupAddress!, StringComparer.OrdinalIgnoreCase);
        await ApplyFilterAsync().ConfigureAwait(true);
        if (run == _run)
        {
            ShowTexts();
        }
    }

    /// <summary>The window, notes, evidence, summary and empty-list texts of what is shown (also after a language change).</summary>
    private void ShowTexts()
    {
        if (_result is not { } result)
        {
            return;
        }

        var zone = Zone;
        WindowText = Localizer.Format(L.EventLogsLockout.Window, EventLogText.Moment(Localizer, result.From, zone), EventLogText.Moment(Localizer, result.To, zone));
        ChangeAuditRows = [.. result.ChangeEvidence.Select(e => new SubcategoryEvidenceRow(e, Localizer))];
        LogonAuditRows = [.. result.LogonEvidence.Select(e => new AuditEvidenceRow(e, Localizer))];
        Notes = NotesOf(result);
        if (!result.LogonsPending)
        {
            LoadedText = SummaryOf(result);
        }

        ShowEmptyNotes();
        OnPropertyChanged(nameof(HasResult));
        RefreshCommands();
    }

    private string SummaryOf(HistoryResult result)
    {
        var culture = Localizer.Culture;
        var changes = result.Changes.Count.ToString("N0", culture);
        if (result.OnlyServer is { } only)
        {
            return result.Subject.IsGroup
                ? Localizer.Format(L.EventLogsHistory.SummaryGroupListUnknown, changes, only)
                : result.Logons is { } read
                    ? Localizer.Format(L.EventLogsHistory.SummaryListUnknown, changes, read.Entries.Count.ToString("N0", culture), read.FailureCount.ToString("N0", culture), only)
                    : Localizer.Format(L.EventLogsHistory.SummaryLogonsNotReadListUnknown, changes, only);
        }

        if (result.Subject.IsGroup)
        {
            return Localizer.Format(L.EventLogsHistory.SummaryGroup, changes, result.ChangeControllers, result.Controllers);
        }

        return result.Logons is { } logons
            ? Localizer.Format(L.EventLogsHistory.Summary, changes, logons.Entries.Count.ToString("N0", culture), logons.FailureCount.ToString("N0", culture),
                result.LogonControllers, result.Controllers)
            : Localizer.Format(L.EventLogsHistory.SummaryLogonsNotRead, changes, result.ChangeControllers, result.Controllers);
    }

    private List<AnalysisNoteRow> NotesOf(HistoryResult result)
    {
        var culture = Localizer.Culture;
        var notes = new List<AnalysisNoteRow>();
        void Warn(string key, params object[] args) => notes.Add(new AnalysisNoteRow(Localizer.Format(key, args), true));
        void Say(string key) => notes.Add(new AnalysisNoteRow(Localizer[key], false));

        var group = result.Subject.IsGroup;
        var read = result.Logons is null ? result.ChangeControllers : result.LogonControllers;
        if (result.OnlyServer is { } only)
        {
            Warn(L.EventLogs.DcListUnread, only);
        }

        if (result.Stopped)
        {
            notes.Add(new AnalysisNoteRow(Localizer[L.EventLogsHistory.NoteStopped], true));
        }

        if (read < result.Controllers)
        {
            if (result.OnlyServer is { } unread)
            {
                Warn(L.EventLogsHistory.NoteNotReadListUnknown, unread);
            }
            else
            {
                Warn(L.EventLogsHistory.NoteNotRead, result.Controllers - read, result.Controllers);
            }
        }

        if (result.Uncovered > 0)
        {
            Warn(L.EventLogsHistory.NoteCoverage, result.Uncovered);
        }

        if (result.ChangesDropped > 0)
        {
            Warn(L.EventLogsHistory.NoteChangesDropped, result.ChangeRecordsKept.ToString("N0", culture), result.ChangeRecordsTotal.ToString("N0", culture));
        }

        if (result.LogonsDropped > 0)
        {
            Warn(L.EventLogsHistory.NoteLogonsDropped, result.LogonRecordsKept.ToString("N0", culture), result.LogonRecordsTotal.ToString("N0", culture));
        }

        Say(group ? L.EventLogsHistory.NoteAuditGroup : L.EventLogsHistory.NoteAuditUser);
        if (result.ServiceTickets)
        {
            Say(L.EventLogsHistory.NoteAuditServiceTickets);
        }

        Say(L.EventLogsHistory.NoteRetention);
        Say(L.EventLogsHistory.NoteWhereLogged);
        if (!group)
        {
            Say(L.EventLogsHistory.NoteLogonScope);
        }

        Say(L.EventLogsHistory.NoteMembershipScope);
        if (CanShowWatchdogHistory())
        {
            Say(L.EventLogsHistory.NoteWatchdog);
        }

        return notes;
    }

    /// <summary>Why a list is empty: nothing is stated as fact that the read does not show.</summary>
    private void ShowEmptyNotes()
    {
        if (_result is not { } result)
        {
            ChangesNote = string.Empty;
            LogonsNote = string.Empty;
            return;
        }

        var changesIncomplete = result.ChangeControllers < result.Controllers || result.Uncovered > 0 || result.ChangesDropped > 0;
        ChangesNote = Changes.Count > 0
            ? string.Empty
            : _allChanges.Count > 0
                ? Localizer[L.EventLogsHistory.NoMatches]
                : result.OnlyServer is { } only
                    ? ListUnknownNote(L.EventLogsHistory.NoChangesListUnknown, result.ChangeControllers, only)
                    : Localizer.Format(changesIncomplete ? L.EventLogsHistory.NoChangesIncomplete : L.EventLogsHistory.NoChanges, result.ChangeControllers, result.Controllers);
        if (result.Subject.IsGroup)
        {
            LogonsNote = string.Empty;
            return;
        }

        var logonsIncomplete = result.LogonControllers < result.Controllers || result.Uncovered > 0 || result.LogonsDropped > 0;
        LogonsNote = result.LogonsPending
            ? Localizer[L.EventLogsHistory.ReadingLogons]
            : result.Logons is null
                ? Localizer[L.EventLogsHistory.LogonsNotRead]
                : Logons.Count > 0
                    ? string.Empty
                    : _allLogons.Count > 0
                        ? Localizer[L.EventLogsHistory.NoMatches]
                        : result.OnlyServer is { } askedOnly
                            ? ListUnknownNote(L.EventLogsHistory.NoLogonsListUnknown, result.LogonControllers, askedOnly)
                            : Localizer.Format(logonsIncomplete ? L.EventLogsHistory.NoLogonsIncomplete : L.EventLogsHistory.NoLogons, result.LogonControllers, result.Controllers);
    }

    /// <summary>Nothing listed with the DC list unread: never "nothing happened" for the domain.</summary>
    private string ListUnknownNote(string key, int read, string server) =>
        read > 0 ? Localizer.Format(key, server) : Localizer[L.EventLogs.DcListUnreadNothing];

    partial void OnSearchTextChanged(string value) => ApplyFilterAsync().Forget();

    partial void OnSelectedResultChanged(Option<HistoryResultFilter> value) => ApplyFilterAsync().Forget();

    /// <summary>
    /// The rows that pass Ctrl+F and the result filter: a text is searched off the UI thread (rule 6), a newer search (or
    /// read) cancels an older one and only the newest is shown.
    /// </summary>
    private async Task ApplyFilterAsync()
    {
        var token = _filter.Next();
        var changes = _allChanges;
        var logons = _allLogons;
        var sources = _allSources;
        var term = SearchText?.Trim() ?? string.Empty;
        var filter = SelectedResult?.Value ?? HistoryResultFilter.All;
        (IReadOnlyList<DirectoryChangeRow> Changes, IReadOnlyList<LogonHistoryRow> Logons, IReadOnlyList<LogonSourceRow> Sources) shown;
        if (term.Length == 0 && filter == HistoryResultFilter.All)
        {
            shown = (changes, logons, sources);
        }
        else if (term.Length == 0)
        {
            shown = (changes, [.. logons.Where(r => Passes(filter, r))], [.. sources.Where(r => Passes(filter, r))]);
        }
        else
        {
            try
            {
                shown = await Task.Run(
                    () =>
                    (
                        (IReadOnlyList<DirectoryChangeRow>)[.. changes.Where(r => r.Matches(term))],
                        (IReadOnlyList<LogonHistoryRow>)[.. logons.Where(r => Passes(filter, r) && r.Matches(term))],
                        (IReadOnlyList<LogonSourceRow>)[.. sources.Where(r => Passes(filter, r) && r.Matches(term))]
                    ),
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

        var selectedChange = SelectedChange?.Change.Record;
        var selectedLogon = SelectedLogon?.Entry.Record;
        Changes = shown.Changes;
        Logons = shown.Logons;
        Sources = shown.Sources;
        SelectedChange = selectedChange is null ? null : Changes.FirstOrDefault(r => r.Change.Record == selectedChange);
        SelectedLogon = selectedLogon is null ? null : Logons.FirstOrDefault(r => r.Entry.Record == selectedLogon);
        ShowEmptyNotes();
    }

    private static bool Passes(HistoryResultFilter filter, LogonHistoryRow row) => filter switch
    {
        HistoryResultFilter.Success => row.Entry.Succeeded,
        HistoryResultFilter.Failure => !row.Entry.Succeeded,
        _ => true,
    };

    private static bool Passes(HistoryResultFilter filter, LogonSourceRow row) => filter switch
    {
        HistoryResultFilter.Success => row.Summary.Successes > 0,
        HistoryResultFilter.Failure => row.Summary.Failures > 0,
        _ => true,
    };

    // ---- DNS names --------------------------------------------------------------------------------------------------------

    private void ForgetNames()
    {
        _names.Cancel();
        _hostNames.Clear();
        IsResolvingNames = false;
    }

    /// <summary>The DNS names of the source addresses, looked up once the rows are shown (the sources with most failures first).</summary>
    private void StartNameLookups(LogonHistoryReport logons)
    {
        if (Services.NameLookup is null)
        {
            return;
        }

        var addresses = logons.Sources.Where(s => s.Source.Kind == AttemptSourceKind.IpAddress).Select(s => s.Source.Value)
            .Concat(logons.Entries.Where(e => e.Source.Kind != AttemptSourceKind.Local).Select(e => e.Address).OfType<string>())
            .Where(IsRemoteAddress)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxNameLookups)
            .ToList();
        if (addresses.Count > 0)
        {
            ResolveNamesAsync(addresses).Forget();
        }
    }

    private static bool IsRemoteAddress(string text) =>
        IPAddress.TryParse(text, out var address) && !IPAddress.IsLoopback(address) && !address.Equals(IPAddress.Any) && !address.Equals(IPAddress.IPv6Any);

    private async Task ResolveNamesAsync(IReadOnlyList<string> addresses)
    {
        var token = _names.Next();
        IsResolvingNames = true;
        try
        {
            await Task.Run(
                () => Parallel.ForEachAsync(addresses, new ParallelOptions { MaxDegreeOfParallelism = ParallelNameLookups, CancellationToken = token },
                    async (address, cancel) =>
                    {
                        string? name;
                        try
                        {
                            name = await Services.LookupNameAsync(address, cancel).WaitAsync(NameLookupTimeout, Services.Ui.Time, cancel).ConfigureAwait(false);
                        }
                        catch (TimeoutException)
                        {
                            return;
                        }

                        if (name is not null)
                        {
                            await Dispatcher.InvokeAsync(() => SetHostName(address, name, token), UiDispatchPriority.Background).ConfigureAwait(false);
                        }
                    }),
                token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // A newer read or a closed tab: its names are not wanted.
        }
        finally
        {
            if (_names.IsCurrent(token))
            {
                IsResolvingNames = false;
            }
        }
    }

    private void SetHostName(string address, string name, CancellationToken token)
    {
        if (!_names.IsCurrent(token) || IsDisposed)
        {
            return;
        }

        _hostNames[address] = name;
        foreach (var row in _logonsByAddress[address])
        {
            row.HostName = name;
        }

        foreach (var row in _allSources.Where(r => string.Equals(r.LookupAddress, address, StringComparison.OrdinalIgnoreCase)))
        {
            row.HostName = name;
        }
    }

    // ---- Actions ----------------------------------------------------------------------------------------------------------

    /// <summary>"Właściwości" of the user or group.</summary>
    [RelayCommand]
    private Task OpenObjectAsync() => Services.Ui.Dialogs.ShowPropertiesAsync(ObjectDn);

    /// <summary>"Właściwości" of the other object of a membership row (the member, or the group in a user's history), found by its SID.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenMember))]
    private async Task OpenMemberAsync(DirectoryChangeRow? row)
    {
        if ((row ?? SelectedChange)?.RelatedSid is not { } sid || Session is not { } session)
        {
            return;
        }

        try
        {
            if (await Services.ResolveObjectAsync(session, sid, isSid: true, domain: null, CancellationToken.None).ConfigureAwait(true) is { } found)
            {
                await Services.Ui.Dialogs.ShowPropertiesAsync(found.Dn).ConfigureAwait(true);
            }
            else
            {
                Services.Ui.Notifications.Show(NotificationSeverity.Warning, Localizer[L.EventLogsHistory.MemberNotFound]);
            }
        }
        catch (DirectoryException ex)
        {
            SayFailure(L.EventLogsHistory.OpenFailed, ex);
        }
    }

    private bool CanOpenMember(DirectoryChangeRow? row) => (row ?? SelectedChange)?.CanOpenMember == true && HasSession;

    /// <summary>"Historia w Watchdogu" of the object (when a Watchdog is connected).</summary>
    [RelayCommand(CanExecute = nameof(CanShowWatchdogHistory))]
    private void WatchdogHistory()
    {
        if (ObjectGuid is { } guid)
        {
            Services.History?.Show(guid, _name);
        }
    }

    private bool CanShowWatchdogHistory() => Services.History?.CanShow(ObjectGuid) == true;

    /// <summary>"Pokaż w modelu": the K5 model of the DC of an evidence or source row.</summary>
    [RelayCommand(CanExecute = nameof(CanShowInModel))]
    private async Task ShowInModelAsync(object? row)
    {
        var host = row switch
        {
            AuditEvidenceRow audit => audit.Host,
            SubcategoryEvidenceRow evidence => evidence.Host,
            EventLogHostRow source => source.Host,
            string text => text,
            _ => null,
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

    /// <summary>The changes that pass the filters, to a CSV file the operator picks.</summary>
    [RelayCommand(CanExecute = nameof(CanExportChanges))]
    private Task ExportChangesCsvAsync() => EventLogExport.ExportCsvAsync(Services.Ui, Services.Csv, Localizer[L.EventLogs.ExportCsv],
        $"{Title} – {Localizer[L.EventLogsHistory.ChangesHeading]}", ChangesTable(), ExportWarnings());

    private bool CanExportChanges() => Changes.Count > 0;

    /// <summary>The logons that pass the filters, to a CSV file the operator picks.</summary>
    [RelayCommand(CanExecute = nameof(CanExportLogons))]
    private Task ExportLogonsCsvAsync() => EventLogExport.ExportCsvAsync(Services.Ui, Services.Csv, Localizer[L.EventLogs.ExportCsv],
        $"{Title} – {Localizer[L.EventLogsHistory.LogonsHeading]}", LogonsTable(), ExportWarnings());

    private bool CanExportLogons() => Logons.Count > 0;

    /// <summary>What a CSV file of this history does not cover, when the DC list could not be read.</summary>
    private IReadOnlyList<string>? ExportWarnings() =>
        _result?.OnlyServer is { } only ? [.. ControllerListWarnings(only, sources: false).Select(w => w.Text)] : null;

    private EventLogExportTable ChangesTable() => new(
        null,
        [.. new[]
        {
            L.EventLogs.ColumnTime, L.EventLogsLockout.ColumnDc, L.EventLogs.ColumnId, L.EventLogsHistory.ColumnChange, L.EventLogsHistory.ColumnResult,
            L.EventLogsHistory.ColumnActor, L.EventLogsHistory.ColumnActorSid, L.EventLogsHistory.ColumnTarget, L.EventLogsHistory.ColumnMember,
            L.EventLogsHistory.ColumnMemberDn, L.EventLogsHistory.ColumnMemberSid, L.EventLogsHistory.ColumnOldName, L.EventLogsHistory.ColumnNewName,
            L.EventLogsHistory.ColumnCallerComputer,
        }.Select(k => Localizer[k])],
        [.. Changes.Select(r => (IReadOnlyList<string>)
        [
            r.TimeText, r.Change.DomainController, r.EventIdText, r.KindText, r.ResultText, r.ActorText, r.Change.ActorSid ?? string.Empty, r.TargetText,
            r.MemberText, r.Change.MemberDn ?? string.Empty, r.Change.MemberSid ?? string.Empty, r.Change.OldName ?? string.Empty,
            r.Change.NewName ?? string.Empty, r.Change.CallerComputer ?? string.Empty,
        ])]);

    private EventLogExportTable LogonsTable() => new(
        null,
        [.. new[]
        {
            L.EventLogs.ColumnTime, L.EventLogsLockout.ColumnDc, L.EventLogs.ColumnId, L.EventLogsHistory.ColumnMethod, L.EventLogsHistory.ColumnResult,
            L.EventLogsHistory.ColumnCode, L.EventLogsHistory.ColumnLogonType, L.EventLogsHistory.ColumnSource, L.EventLogsHistory.ColumnWorkstation,
            L.EventLogsHistory.ColumnAddress, L.EventLogsHistory.ColumnHostName, L.EventLogsHistory.ColumnService,
        }.Select(k => Localizer[k])],
        [.. Logons.Select(r => (IReadOnlyList<string>)
        [
            r.TimeText, r.Entry.DomainController, r.EventIdText, r.MethodText, r.ResultText, r.CodeText, r.LogonTypeText, r.SourceText, r.WorkstationText,
            r.AddressText, r.HostName ?? string.Empty, r.ServiceText,
        ])]);

    // ---- Lifecycle --------------------------------------------------------------------------------------------------------

    protected override void RefreshCommands()
    {
        base.RefreshCommands();
        RunCommand.NotifyCanExecuteChanged();
        OpenMemberCommand.NotifyCanExecuteChanged();
        ShowInModelCommand.NotifyCanExecuteChanged();
        WatchdogHistoryCommand.NotifyCanExecuteChanged();
        ExportChangesCsvCommand.NotifyCanExecuteChanged();
        ExportLogonsCsvCommand.NotifyCanExecuteChanged();
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        var preset = SelectedTimePreset.Value;
        TimePresetOptions = PresetOptions();
        SelectedTimePreset = TimePresetOptions.First(o => o.Value == preset);
        OnPropertyChanged(nameof(SelectedTimePreset));
        var filter = SelectedResult.Value;
        ResultOptions = FilterOptions();
        SelectedResult = ResultOptions.First(o => o.Value == filter);
        OnPropertyChanged(nameof(SelectedResult));
        if (_result is { } result)
        {
            ShowAsync(result).Forget();
        }
        else
        {
            LoadedText = IsSupported ? Localizer[L.EventLogsHistory.NeverRun] : string.Empty;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _names.Cancel();
            _rowBuild.Cancel();
            _filter.Cancel();
            _hostNames.Clear();
            _result = null;
            _allChanges = [];
            _allLogons = [];
            _allSources = [];
            _logonsByAddress = Array.Empty<LogonHistoryRow>().ToLookup(_ => string.Empty);
            Changes = [];
            Logons = [];
            Sources = [];
            ChangeAuditRows = [];
            LogonAuditRows = [];
        }
    }

    private List<Option<EventLogTimePreset>> PresetOptions() =>
        [.. new[] { EventLogTimePreset.LastHour, EventLogTimePreset.Last24Hours, EventLogTimePreset.Last7Days, EventLogTimePreset.Custom }
            .Select(p => new Option<EventLogTimePreset>(p, EventLogText.TimePreset(Localizer, p)))];

    private List<Option<HistoryResultFilter>> FilterOptions() =>
        [.. Enum.GetValues<HistoryResultFilter>().Select(f => new Option<HistoryResultFilter>(f, Localizer[EventLogText.HistoryFilterKey(f)]))];

    /// <summary>What a run read; in memory only, gone with the tab.</summary>
    private sealed record HistoryResult(HistorySubject Subject, DateTimeOffset From, DateTimeOffset To, bool ServiceTickets, int Controllers)
    {
        public required IReadOnlyList<DirectoryChange> Changes { get; init; }

        /// <summary>The one DC read because the domain's DC list was not (nothing is said about other DCs), else null.</summary>
        public string? OnlyServer { get; init; }

        /// <summary>DCs whose changes were read completely.</summary>
        public required int ChangeControllers { get; init; }

        /// <summary>DCs whose logons were read completely (0 until they were read).</summary>
        public int LogonControllers { get; init; }

        /// <summary>DCs read whose log does not show that it covers the range.</summary>
        public required int Uncovered { get; init; }

        public required int ChangeRecordsKept { get; init; }

        public required int ChangeRecordsTotal { get; init; }

        public int ChangesDropped => ChangeRecordsTotal - ChangeRecordsKept;

        /// <summary>The logons, null while they are read, when none were asked for (a group) or when none could be read.</summary>
        public LogonHistoryReport? Logons { get; init; }

        /// <summary>The logons are still being read.</summary>
        public required bool LogonsPending { get; init; }

        public int LogonRecordsKept { get; init; }

        public int LogonRecordsTotal { get; init; }

        public int LogonsDropped => LogonRecordsTotal - LogonRecordsKept;

        public IReadOnlyList<SubcategoryEvidence> ChangeEvidence { get; init; } = [];

        public IReadOnlyList<AuditEvidenceEntry> LogonEvidence { get; init; } = [];

        /// <summary>The operator stopped the read.</summary>
        public bool Stopped { get; init; }

        /// <summary>Counts only (the subject is a directory value).</summary>
        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"history: {Changes.Count} changes, {Controllers} DCs");
    }
}
