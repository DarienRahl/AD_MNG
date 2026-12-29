using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using AdMng.Core.Directory;
using AdMng.Core.EventLogs;
using AdMng.Core.EventLogs.Analysis;
using AdMng.Core.Ldap;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Shell;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.EventLogs;

/// <summary>
/// "Gotowość na utwardzenie" (track E, stage E3, design note e3-hardening-readiness.md): who will stop working without RC4,
/// NTLMv1 or unsigned LDAP. One tab per connection window; it does not run by itself. A run reads the accounts at risk from AD,
/// the <c>Security</c> log and then the <c>Directory Service</c> log of every DC of the window's domain (the records are
/// counted as they arrive, none is buffered), what each DC logs, the accounts the tickets name and the DNS names of the
/// addresses; each step shows its result when it ends. Read only (no change plan); everything stays in memory while the tab
/// is open (rule 1), the only file is a CSV the operator asks for. Stop keeps what was read and says it is partial, and no
/// empty table is ever stated as "nothing found" when a DC, its log, its audit setting or a limit leaves something out.
/// </summary>
public sealed partial class HardeningDocumentViewModel : EventLogDocumentBase, ISearchableDocument
{
    /// <summary>Source addresses looked up in DNS once the rows are shown, at most.</summary>
    public const int MaxNameLookups = 64;

    /// <summary>Lookups running at the same time, at most.</summary>
    public const int ParallelNameLookups = 8;

    private static readonly TimeSpan NameLookupTimeout = TimeSpan.FromSeconds(10);

    private readonly SerialCancellation _names = new();
    private readonly SerialCancellation _rowBuild = new();
    private readonly SerialCancellation _filter = new();
    private readonly ConcurrentDictionary<string, string> _hostNames = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The source rows of each log by DC: one row per DC and log in <see cref="EventLogDocumentBase.Hosts"/>.</summary>
    private readonly Dictionary<string, EventLogHostRow> _securityRows = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, EventLogHostRow> _directoryRows = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The last report of each of those rows, to fill the rows again after a language change.</summary>
    private readonly Dictionary<EventLogHostRow, EventLogHostProgress> _reports = [];

    /// <summary>The number of the current run: an older one never shows anything.</summary>
    private int _run;

    /// <summary>The number of the current pass: progress reports of an older one are dropped.</summary>
    private int _pass;

    private ReadResult? _result;
    private Rows _all = Rows.Empty;

    public HardeningDocumentViewModel(EventLogServices services)
        : base(services)
    {
        TimePresetOptions = PresetOptions();
        SelectedTimePreset = TimePresetOptions.First(o => o.Value == EventLogTimePreset.Last24Hours);
        LoadedText = IsSupported ? Localizer[L.EventLogsHardening.NeverRun] : string.Empty;
        ShowTexts();
    }

    public override string Title => Localizer[L.EventLogsHardening.Title];

    public override ObjectIcon Icon => ObjectIcon.Query;

    // ---- What to check ----------------------------------------------------------------------------------------------------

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

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunCommand))]
    public partial bool CheckKerberos { get; set; } = true;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunCommand))]
    public partial bool CheckNtlm { get; set; } = true;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunCommand))]
    public partial bool CheckLdap { get; set; } = true;

    private HardeningParts Parts =>
        (CheckKerberos ? HardeningParts.Kerberos : HardeningParts.None)
        | (CheckNtlm ? HardeningParts.Ntlm : HardeningParts.None)
        | (CheckLdap ? HardeningParts.Ldap : HardeningParts.None);

    /// <summary>Ctrl+F: filters the rows of the five result tables (no new read).</summary>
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

    /// <summary>The tab shown: 0 Kerberos, 1 NTLM, 2 LDAP, 3 domain controllers.</summary>
    [ObservableProperty]
    public partial int SelectedSectionIndex { get; set; }

    /// <summary>The table of the Kerberos tab in use: 0 tickets, 1 accounts.</summary>
    [ObservableProperty]
    public partial int SelectedKerberosTableIndex { get; set; }

    /// <summary>The table of the LDAP tab in use: 0 clients, 1 per DC.</summary>
    [ObservableProperty]
    public partial int SelectedLdapTableIndex { get; set; }

    /// <summary>The table the operator looks at (what <see cref="ExportCsvCommand"/> exports without a parameter).</summary>
    public HardeningTable ShownTable => SelectedSectionIndex switch
    {
        0 => SelectedKerberosTableIndex == 1 ? HardeningTable.Accounts : HardeningTable.Tickets,
        1 => HardeningTable.Ntlm,
        2 => SelectedLdapTableIndex == 1 ? HardeningTable.LdapDomainControllers : HardeningTable.LdapClients,
        _ => HardeningTable.DomainControllers,
    };

    [ObservableProperty]
    public partial IReadOnlyList<HardeningTicketRow> Tickets { get; private set; } = [];

    [ObservableProperty]
    public partial HardeningTicketRow? SelectedTicket { get; set; }

    [ObservableProperty]
    public partial string TicketsNote { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<HardeningAccountRow> Accounts { get; private set; } = [];

    [ObservableProperty]
    public partial HardeningAccountRow? SelectedAccount { get; set; }

    [ObservableProperty]
    public partial string AccountsNote { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<HardeningNtlmRow> NtlmRows { get; private set; } = [];

    [ObservableProperty]
    public partial HardeningNtlmRow? SelectedNtlm { get; set; }

    [ObservableProperty]
    public partial string NtlmNote { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<HardeningLdapClientRow> LdapClients { get; private set; } = [];

    [ObservableProperty]
    public partial HardeningLdapClientRow? SelectedLdapClient { get; set; }

    [ObservableProperty]
    public partial string LdapClientsNote { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<HardeningLdapDcRow> LdapDomainControllers { get; private set; } = [];

    [ObservableProperty]
    public partial HardeningLdapDcRow? SelectedLdapDomainController { get; set; }

    [ObservableProperty]
    public partial string LdapDomainControllersNote { get; private set; } = string.Empty;

    /// <summary>The selected row of the DC and log table (<see cref="EventLogDocumentBase.Hosts"/>).</summary>
    [ObservableProperty]
    public partial EventLogHostRow? SelectedHost { get; set; }

    /// <summary>Why the DC and log table is empty, empty when it is not.</summary>
    [ObservableProperty]
    public partial string DomainControllersNote { get; private set; } = string.Empty;

    /// <summary>What the read cannot show and what has to be logged.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotes))]
    public partial IReadOnlyList<AnalysisNoteRow> Notes { get; private set; } = [];

    public bool HasNotes => Notes.Count > 0;

    /// <summary>
    /// Per DC and audit requirement: seen, probably not audited, or unknown. The record count of these rows is not a number
    /// of events (one record per DC and outcome is kept as proof), so the view does not show it.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyList<AuditEvidenceRow> AuditRows { get; private set; } = [];

    /// <summary>Next to the NTLM table.</summary>
    [ObservableProperty]
    public partial string NtlmCaveat { get; private set; } = string.Empty;

    /// <summary>Next to the NTLM table: anonymous logons are counted apart.</summary>
    [ObservableProperty]
    public partial string AnonymousCaveat { get; private set; } = string.Empty;

    /// <summary>Next to the LDAP tables.</summary>
    [ObservableProperty]
    public partial string LdapCaveat { get; private set; } = string.Empty;

    /// <summary>The proposed fix of the selected row of the shown table (text only), empty without one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFix))]
    public partial string FixText { get; private set; } = string.Empty;

    public bool HasFix => FixText.Length > 0;

    /// <summary>DNS names of the source addresses are being looked up.</summary>
    [ObservableProperty]
    public partial bool IsResolvingNames { get; private set; }

    /// <summary>The Group Policy link of the audit evidence is offered.</summary>
    public bool CanUseGroupPolicy => Services.GroupPolicy is not null;

    // ---- Run --------------------------------------------------------------------------------------------------------------

    /// <summary>F5: checks again.</summary>
    public override Task RefreshAsync() => RunAsync();

    /// <summary>"Sprawdź": the accounts, both logs of every DC, the audit evidence.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    public Task RunAsync() => Parts == HardeningParts.None
        ? Task.CompletedTask
        : RunExclusiveWithResultAsync(ReadAsync, new RunText(L.EventLogsHardening.Running, L.EventLogsHardening.Failed));

    private bool CanRun() => IsSupported && HasSession && !IsLoading && Parts != HardeningParts.None;

    private async Task<PageStatus?> ReadAsync(IDirectorySession session, CancellationToken token)
    {
        var run = ++_run;
        var parts = Parts;
        if (WindowOf(Services.Ui.Time.GetUtcNow()) is not { } window)
        {
            ShowUnavailable(L.EventLogs.InvalidRange);
            return null;
        }

        var (from, to) = window;
        ReportStage(L.EventLogsStatus.StageDomainControllers);
        var list = await Task.Run(() => Services.ReadDomainControllerListAsync(session, token), token).ConfigureAwait(true);
        var controllers = list.Controllers;
        EnsureCurrent(run, token);
        // Stopped before anything was read: what an earlier run showed stays.
        token.ThrowIfCancellationRequested();

        var security = HardeningQueries.Security(parts, from, to);
        var directory = HardeningQueries.DirectoryService(parts, from, to);
        var hosts = controllers.Select(c => c.Host).ToList();
        ResetHostRows(controllers, security.Count > 0, directory.Count > 0);
        ForgetNames();
        var aggregator = new HardeningAggregator();
        var result = new ReadResult(run, parts, from, to, controllers, session.Info) { ControllerListUnknown = !list.IsDomainList };
        var events = 0L;
        try
        {
            await ShowAsync(result).ConfigureAwait(true);
            EnsureCurrent(run, token);

            if (parts.HasFlag(HardeningParts.Kerberos))
            {
                ReportStage(L.EventLogsHardening.StageAccounts);
                result = await ReadAccountsAsync(session, result, token).ConfigureAwait(true);
                EnsureCurrent(run, token);
                await ShowAsync(result).ConfigureAwait(true);
                EnsureCurrent(run, token);
            }

            if (security.Count > 0 && !token.IsCancellationRequested)
            {
                var read = await RunPassAsync(session, hosts, security, _securityRows, aggregator, from, token).ConfigureAwait(true);
                EnsureCurrent(run, token);
                events += read.Total;
                result = result with { Events = aggregator.Snapshot(), Security = read.Hosts };
                await ShowAsync(result).ConfigureAwait(true);
                EnsureCurrent(run, token);
            }

            if (directory.Count > 0 && !token.IsCancellationRequested)
            {
                var read = await RunPassAsync(session, hosts, directory, _directoryRows, aggregator, from, token).ConfigureAwait(true);
                EnsureCurrent(run, token);
                events += read.Total;
                result = result with { Events = aggregator.Snapshot(), Directory = read.Hosts };
                await ShowAsync(result).ConfigureAwait(true);
                EnsureCurrent(run, token);
            }

            if (security.Count > 0 && !token.IsCancellationRequested)
            {
                ReportStage(L.EventLogsHardening.StageEvidence);
                result = result with { Evidence = await ReadEvidenceAsync(session, result, token).ConfigureAwait(true) };
                EnsureCurrent(run, token);
                await ShowAsync(result).ConfigureAwait(true);
                EnsureCurrent(run, token);
            }

            if (parts.HasFlag(HardeningParts.Kerberos) && !token.IsCancellationRequested)
            {
                result = await ReadSeenAsync(session, result, token).ConfigureAwait(true);
                EnsureCurrent(run, token);
            }

            if (token.IsCancellationRequested)
            {
                MarkPartial(events);
                await ShowAsync(result with { Unfinished = true }).ConfigureAwait(true);
                return null;
            }

            result = result with { Complete = true };
            await ShowAsync(result).ConfigureAwait(true);
            EnsureCurrent(run, token);
            StartNameLookups(result.Events);
            return StatusOf(result);
        }
        finally
        {
            await EndUnfinishedAsync(run).ConfigureAwait(true);
        }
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
    /// A run that was given up (another DC, a disconnect, a newer run that ends early) or failed after it showed something:
    /// while that is still what is shown, it is said to be partial, not being read.
    /// </summary>
    private Task EndUnfinishedAsync(int run) =>
        !IsDisposed && _result is { Complete: false, Unfinished: false } shown && shown.Run == run
            ? ShowAsync(shown with { Unfinished = true })
            : Task.CompletedTask;

    /// <summary>
    /// The accounts at risk (the window's DC). A failure to read them is said and does not end the run; a Stop keeps what
    /// had arrived.
    /// </summary>
    private async Task<ReadResult> ReadAccountsAsync(IDirectorySession session, ReadResult result, CancellationToken token)
    {
        var found = new List<AccountKeyInfo>();
        AccountKeyContext? context = null;
        var cut = false;
        try
        {
            context = await Task.Run(() => AccountKeyReader.ReadContextAsync(session, token), CancellationToken.None).ConfigureAwait(true);
            if (context.DomainSid is not null)
            {
                var read = context;
                cut = await Task.Run(() => AccountKeyReader.ReadAtRiskAsync(session, read, found.Add, token), CancellationToken.None).ConfigureAwait(true);
            }
        }
        catch (DirectoryException ex)
        {
            return result with { Context = context, Accounts = found, AccountsError = Services.Ui.Errors.Translate(ex) };
        }
        catch (OperationCanceledException) when (CancelRequested)
        {
            return result with { Context = context, Accounts = found };
        }

        return result with { Context = context, Accounts = found, AccountsRead = context.DomainSid is not null, AccountsCut = cut };
    }

    /// <summary>The settings of the accounts and services the tickets name and that are not listed already.</summary>
    private async Task<ReadResult> ReadSeenAsync(IDirectorySession session, ReadResult result, CancellationToken token)
    {
        if (result.Context is not { DomainSid: { } domainSid } context || result.AccountsError is not null)
        {
            return result;
        }

        var known = result.Accounts.Select(a => a.SamAccountName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = result.Events.AccountNames(domainSid, result.Session.DomainDnsName, int.MaxValue).Where(n => !known.Contains(n)).ToList();
        if (names.Count == 0)
        {
            return result;
        }

        ReportStage(L.EventLogsHardening.StageSeen);
        try
        {
            var found = await Task.Run(() => AccountKeyReader.ReadByNamesAsync(session, context, names, token), CancellationToken.None).ConfigureAwait(true);
            var accounts = result.Accounts.Concat(found).DistinctBy(a => a.DistinguishedName, StringComparer.OrdinalIgnoreCase).ToList();
            return result with { Accounts = accounts, NamesNamed = names.Count };
        }
        catch (DirectoryException ex)
        {
            return result with { AccountsError = Services.Ui.Errors.Translate(ex) };
        }
        catch (OperationCanceledException) when (CancelRequested)
        {
            return result;
        }
    }

    /// <summary>
    /// What the DCs log: a kept record proves an audit setting; where none was read, one unfiltered record is asked for, and
    /// only that can say "probably not audited".
    /// </summary>
    private async Task<IReadOnlyList<AuditEvidenceEntry>> ReadEvidenceAsync(IDirectorySession session, ReadResult result, CancellationToken token)
    {
        var requirements = HardeningQueries.Requirements(result.Parts);
        var security = result.Security ?? [];
        var done = security.Where(h => h.State == EventLogHostState.Done).Select(h => h.Host).ToList();
        var coverage = security.Select(h => h.Coverage).OfType<EventLogCoverage>().ToList();
        var probes = AuditEvidence.Probes(requirements, result.Events.Evidence, coverage, result.From, result.To, done);
        EventLogRunResult? probed = null;
        if (probes.Count > 0)
        {
            var targets = probes.Select(p => new EventLogTarget(p.Host, p.Queries)).ToList();
            probed = await Task.Run(() => Services.CreateRunner().RunAsync(session, targets, null, token), CancellationToken.None).ConfigureAwait(true);
        }

        var answered = probed?.Hosts.Where(h => h.State == EventLogHostState.Done).Select(h => h.Host).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
        return AuditEvidence.Evaluate(requirements, [.. result.Events.Evidence, .. probed?.Records ?? []], coverage, result.From, result.To,
            [.. probes.Where(p => answered.Contains(p.Host)).Select(p => p.Completed)], done);
    }

    /// <summary>One row per DC and log: the security rows first, then the directory service rows.</summary>
    private void ResetHostRows(IReadOnlyList<EventLogDomainController> controllers, bool security, bool directory)
    {
        var rows = new List<(string Host, string KindText)>();
        if (security)
        {
            rows.AddRange(controllers.Select(c => (c.Host, LogKindText(EventLogText.SecurityChannel, c))));
        }

        if (directory)
        {
            rows.AddRange(controllers.Select(c => (c.Host, LogKindText(HardeningQueries.DirectoryServiceChannel, c))));
        }

        ResetHosts(rows);
        _securityRows.Clear();
        _directoryRows.Clear();
        _reports.Clear();
        var index = 0;
        if (security)
        {
            foreach (var controller in controllers)
            {
                _securityRows[controller.Host] = Hosts[index++];
            }
        }

        if (directory)
        {
            foreach (var controller in controllers)
            {
                _directoryRows[controller.Host] = Hosts[index++];
            }
        }
    }

    /// <summary>
    /// The DC and log rows again after a language change: their texts are made when they are shown, so new rows get the last
    /// report of each. Also while a read runs - its later reports go to the new rows.
    /// </summary>
    private void RebuildHostRows(ReadResult result)
    {
        if (Hosts.Count == 0)
        {
            return;
        }

        var selected = SelectedHost is { } row ? Hosts.IndexOf(row) : -1;
        var reports = Hosts.Select(h => _reports.GetValueOrDefault(h)).ToList();
        ResetHostRows(result.Controllers, (result.Parts & (HardeningParts.Kerberos | HardeningParts.Ntlm)) != 0, result.Parts.HasFlag(HardeningParts.Ldap));
        for (var i = 0; i < reports.Count && i < Hosts.Count; i++)
        {
            if (reports[i] is { } report)
            {
                ShowRow(Hosts[i], report, result.From);
            }
        }

        SelectedHost = selected >= 0 && selected < Hosts.Count ? Hosts[selected] : null;
    }

    private string LogKindText(string channel, EventLogDomainController controller) =>
        $"{EventLogText.Channel(Localizer, channel)} – {Localizer[controller.IsPdcEmulator ? L.EventLogs.KindPdc : L.EventLogs.KindDomainController]}";

    /// <summary>Reads one log of every DC into <paramref name="aggregator"/>; no record is buffered.</summary>
    private async Task<EventLogRunResult> RunPassAsync(IDirectorySession session, IReadOnlyList<string> hosts, IReadOnlyList<HardeningQuery> queries,
        IReadOnlyDictionary<string, EventLogHostRow> rows, HardeningAggregator aggregator, DateTimeOffset from, CancellationToken token)
    {
        var pass = ++_pass;
        // The sink is told the query object it was given: the hardening query behind it is found by reference.
        var byQuery = new Dictionary<EventLogQuery, HardeningQuery>(ReferenceEqualityComparer.Instance);
        foreach (var query in queries)
        {
            byQuery[query.Query] = query;
        }

        EventLogQuery[] reads = [.. queries.Select(q => q.Query)];
        var targets = hosts.Select(h => new EventLogTarget(h, reads)).ToList();
        var progress = Dispatcher.CreateProgress<EventLogHostProgress>(report =>
        {
            if (pass == _pass && !IsDisposed)
            {
                ShowHost(rows, report, from);
                ReportSources(L.EventLogsHardening.StageLogs);
            }
        });
        ReportSources(L.EventLogsHardening.StageLogs);
        var result = await Task.Run(
            () => Services.CreateRunner().RunAsync(session, targets, progress, token, sink: (query, record) => aggregator.Add(byQuery[query], record)),
            CancellationToken.None).ConfigureAwait(true);
        if (pass == _pass && !IsDisposed)
        {
            // The final state of every source (the progress reports may still be queued).
            _pass++;
            foreach (var host in result.Hosts)
            {
                ShowHost(rows, host, from);
            }
        }

        return result;
    }

    private void ShowHost(IReadOnlyDictionary<string, EventLogHostRow> rows, EventLogHostProgress report, DateTimeOffset from)
    {
        if (rows.TryGetValue(report.Host, out var row))
        {
            ShowRow(row, report, from);
        }
    }

    private void ShowRow(EventLogHostRow row, EventLogHostProgress report, DateTimeOffset from)
    {
        // A report without coverage keeps the one an earlier report had, as the row does.
        _reports[row] = report.Coverage is null && _reports.TryGetValue(row, out var before) ? report with { Coverage = before.Coverage } : report;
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
        var from = CustomFrom is { } f ? EventLogTimeWindows.FromLocal(f, Zone) : to - EventLogLimits.DefaultWindow;
        return from >= to ? null : (from, to);
    }

    /// <summary>A finished run that could not read some logs, or the accounts, says so on the status line.</summary>
    private PageStatus? StatusOf(ReadResult result)
    {
        var failed = FailedLogs(_securityRows, EventLogText.SecurityChannel)
            .Concat(FailedLogs(_directoryRows, HardeningQueries.DirectoryServiceChannel))
            .ToList();
        if (failed.Count > 0)
        {
            const int Named = 3;
            var names = string.Join(", ", failed.Take(Named)) + (failed.Count > Named ? ", …" : string.Empty);
            return PageStatus.Attention(
                Localizer.Format(L.EventLogsStatus.NotRead, Localizer[L.EventLogsHardening.Running],
                    PageStatusText.Progress(Localizer, failed.Count, Hosts.Count), names, Localizer[L.EventLogsHardening.SectionControllers]),
                new PageStatusLog(L.EventLogsStatus.NotRead, failed.Count, Hosts.Count));
        }

        if (result.ControllerListUnknown)
        {
            return PageStatus.Attention(Localizer.Format(L.EventLogsHardening.NoteControllerListUnknown, result.Controllers[0].Host),
                new PageStatusLog(L.EventLogsHardening.NoteControllerListUnknown));
        }

        return result.AccountsError is { } error
            ? PageStatus.Attention(Localizer.Format(L.EventLogsHardening.NoteAccountsFailed, error),
                new PageStatusLog(L.EventLogsHardening.NoteAccountsFailed))
            : null;
    }

    private IEnumerable<string> FailedLogs(Dictionary<string, EventLogHostRow> rows, string channel) =>
        rows.Where(r => r.Value.HasFailed).Select(r => $"{r.Key} ({EventLogText.Channel(Localizer, channel)})");

    // ---- Showing ----------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Builds the rows of <paramref name="result"/> off the UI thread and shows them; a newer build wins, and nothing is
    /// shown once a newer run has started.
    /// </summary>
    private async Task ShowAsync(ReadResult result)
    {
        _result = result;
        var run = _run;
        var token = _rowBuild.Next();
        var localizer = Localizer;
        var zone = Zone;
        var rows = await Task.Run(() => Rows.Build(result, localizer, zone), CancellationToken.None).ConfigureAwait(true);
        if (run != _run || !_rowBuild.IsCurrent(token) || IsDisposed)
        {
            return;
        }

        foreach (var (address, name) in _hostNames)
        {
            rows.SetHostName(address, name);
        }

        _all = rows;
        AuditRows = [.. result.Evidence.Select(e => new AuditEvidenceRow(e, localizer))];
        await ApplyFilterAsync().ConfigureAwait(true);
        if (run == _run)
        {
            ShowTexts();
        }
    }

    /// <summary>The window, notes, caveats, summary and empty-table texts (also after a language change).</summary>
    private void ShowTexts()
    {
        NtlmCaveat = Localizer[L.EventLogsHardening.NtlmCaveat];
        LdapCaveat = Localizer[L.EventLogsHardening.LdapCaveat];
        if (_result is not { } result)
        {
            AnonymousCaveat = Localizer[L.EventLogsHardening.AnonymousCaveat];
            ShowEmptyNotes();
            return;
        }

        var zone = Zone;
        WindowText = Localizer.Format(L.EventLogsLockout.Window, EventLogText.Moment(Localizer, result.From, zone), EventLogText.Moment(Localizer, result.To, zone));
        AnonymousCaveat = result.Parts.HasFlag(HardeningParts.Ntlm) && result.Security is not null
            ? Localizer.Format(L.EventLogsHardening.AnonymousCaveatCounted, result.Events.AnonymousLogons.ToString("N0", Localizer.Culture))
            : Localizer[L.EventLogsHardening.AnonymousCaveat];
        Notes = NotesOf(result);
        if (result.Complete || result.Unfinished)
        {
            LoadedText = SummaryOf(result);
        }

        ShowEmptyNotes();
        OnPropertyChanged(nameof(HasResult));
        RefreshCommands();
    }

    private string SummaryOf(ReadResult result)
    {
        var culture = Localizer.Culture;
        string Count(int count) => count.ToString("N0", culture);
        var security = result.SecurityRead;
        var directory = result.DirectoryRead;
        var total = result.Controllers.Count;
        var parts = new List<string>();
        var nothing = (result.Parts & (HardeningParts.Kerberos | HardeningParts.Ntlm)) == 0 || security == 0;
        nothing &= !result.Parts.HasFlag(HardeningParts.Ldap) || directory == 0;
        if (nothing)
        {
            parts.Add(result.ControllerListUnknown
                ? Localizer[L.EventLogsHardening.SummaryNothingReadListUnknown]
                : Localizer.Format(L.EventLogsHardening.SummaryNothingRead, total));
        }

        if (result.Parts.HasFlag(HardeningParts.Kerberos))
        {
            if (!nothing)
            {
                parts.Add(security == 0
                    ? Localizer.Format(L.EventLogsHardening.SummaryNotRead, Localizer[L.EventLogsHardening.SectionKerberos])
                    : Localizer.Format(L.EventLogsHardening.SummaryKerberos, Count(result.Events.Kerberos.Count)));
            }

            if (result.AccountsRead && result.AccountsError is null)
            {
                parts.Add(Localizer.Format(L.EventLogsHardening.SummaryAccounts, Count(result.Accounts.Count(a => a.Risk != AccountKeyRisk.None)
                    + (result.Context?.Krbtgt is { Risk: not AccountKeyRisk.None } ? 1 : 0))));
            }
        }

        if (nothing)
        {
            return string.Join(" · ", parts);
        }

        if (result.Parts.HasFlag(HardeningParts.Ntlm))
        {
            parts.Add(security == 0
                ? Localizer.Format(L.EventLogsHardening.SummaryNotRead, Localizer[L.EventLogsHardening.SectionNtlm])
                : Localizer.Format(L.EventLogsHardening.SummaryNtlm, Count(result.Events.Ntlm.Count)));
        }

        if (result.Parts.HasFlag(HardeningParts.Ldap))
        {
            parts.Add(directory == 0
                ? Localizer.Format(L.EventLogsHardening.SummaryNotRead, Localizer[L.EventLogsHardening.SectionLdap])
                : Localizer.Format(L.EventLogsHardening.SummaryLdap, Count(result.Events.LdapClients.Count)));
        }

        parts.Add(result.ControllerListUnknown
            ? Localizer.Format(L.EventLogsHardening.SummaryControllersListUnknown, result.CompleteControllers)
            : Localizer.Format(L.EventLogsHardening.SummaryControllers, result.CompleteControllers, total));
        return string.Join(" · ", parts);
    }

    private List<AnalysisNoteRow> NotesOf(ReadResult result)
    {
        var culture = Localizer.Culture;
        var notes = new List<AnalysisNoteRow>();
        void Warn(string key, params object[] args) => notes.Add(new AnalysisNoteRow(Localizer.Format(key, args), true));
        void Say(string key, params object[] args) => notes.Add(new AnalysisNoteRow(Localizer.Format(key, args), false));
        var total = result.Controllers.Count;
        var finished = result.Complete || result.Unfinished;
        var kerberos = result.Parts.HasFlag(HardeningParts.Kerberos);
        var ntlm = result.Parts.HasFlag(HardeningParts.Ntlm);
        var ldap = result.Parts.HasFlag(HardeningParts.Ldap);

        if (result.Unfinished)
        {
            Warn(L.EventLogsHardening.NoteStopped);
        }

        if (result.ControllerListUnknown)
        {
            Warn(L.EventLogsHardening.NoteControllerListUnknown, result.Controllers[0].Host);
        }

        void LogNotes(string channel, IReadOnlyList<EventLogHostProgress>? log)
        {
            if (log is null && !result.Unfinished)
            {
                return;
            }

            var name = EventLogText.Channel(Localizer, channel);
            var read = result.ReadCount(log);
            if (read < total)
            {
                Warn(L.EventLogsHardening.NoteNotRead, name, total - read, total);
            }

            if (result.UncoveredCount(log) is > 0 and var uncovered)
            {
                Warn(L.EventLogsHardening.NoteCoverage, name, uncovered);
            }
        }

        if (kerberos || ntlm)
        {
            LogNotes(EventLogText.SecurityChannel, result.Security);
        }

        if (ldap)
        {
            LogNotes(HardeningQueries.DirectoryServiceChannel, result.Directory);
        }

        if (finished && kerberos && result.NotAudited(KerberosEvents) is > 0 and var blindKerberos)
        {
            Warn(L.EventLogsHardening.NoteProbablyNotAudited, Localizer[L.EventLogsHardening.SectionKerberos], blindKerberos);
        }

        if (finished && ntlm && result.NotAudited(NtlmEvents) is > 0 and var blindNtlm)
        {
            Warn(L.EventLogsHardening.NoteProbablyNotAudited, Localizer[L.EventLogsHardening.SectionNtlm], blindNtlm);
        }

        void NotListed(HardeningTable table, long count)
        {
            if (count > 0)
            {
                Warn(L.EventLogsHardening.NoteNotListed, Localizer[EventLogText.HardeningTableKey(table)], count.ToString("N0", culture),
                    HardeningAggregator.MaxGroups.ToString("N0", culture));
            }
        }

        NotListed(HardeningTable.Tickets, result.Events.KerberosNotListed);
        NotListed(HardeningTable.Ntlm, result.Events.NtlmNotListed);
        NotListed(HardeningTable.LdapClients, result.Events.LdapNotListed);

        if (result.AccountsCut)
        {
            Warn(L.EventLogsHardening.NoteAccountsCut, AccountKeyReader.MaxAccounts.ToString("N0", culture));
        }

        if (result.NamesNamed > AccountKeyReader.MaxNames)
        {
            Warn(L.EventLogsHardening.NoteNamesCut, AccountKeyReader.MaxNames, result.NamesNamed);
        }

        if (result.AccountsError is { } error)
        {
            Warn(L.EventLogsHardening.NoteAccountsFailed, error);
        }

        if (result.Context is { DomainSid: null })
        {
            Warn(L.EventLogsHardening.NoteNoDomainSid);
        }
        else if (result.Context is { AesSince: null })
        {
            Warn(L.EventLogsHardening.NoteAesDateUnknown);
        }

        if (kerberos)
        {
            if (result.Context?.AesSince is { } since)
            {
                Say(L.EventLogsHardening.NoteAesDate, EventLogText.Moment(Localizer, since, Zone));
            }

            Say(L.EventLogsHardening.NoteAuditKerberos);
            Say(L.EventLogsHardening.NoteNewFields);
            Say(L.EventLogsHardening.NoteHowToRead);
        }

        if (ntlm)
        {
            Say(L.EventLogsHardening.NoteAuditNtlm);
        }

        if (ldap)
        {
            Say(L.EventLogsHardening.NoteLdapLevel);
        }

        Say(L.EventLogsHardening.NoteScope);
        Say(L.EventLogsHardening.NoteReadOnly);
        return notes;
    }

    /// <summary>The events whose success audit tells whether a Kerberos table can be empty for a reason.</summary>
    private static readonly int[] KerberosEvents = [4768, 4769];

    /// <summary>The same for NTLM.</summary>
    private static readonly int[] NtlmEvents = [4624, 4776];

    /// <summary>Why a table is empty: nothing is stated as fact that the read does not show.</summary>
    private void ShowEmptyNotes()
    {
        if (_result is not { } result)
        {
            var notRun = Localizer[L.EventLogsHardening.NotRun];
            TicketsNote = AccountsNote = NtlmNote = LdapClientsNote = LdapDomainControllersNote = DomainControllersNote = notRun;
            return;
        }

        TicketsNote = EmptyNote(result, HardeningParts.Kerberos, Tickets.Count, _all.Tickets.Count, result.Security,
            result.Blind(KerberosEvents), result.Events.KerberosNotListed,
            new EmptyTexts(L.EventLogsHardening.NoTickets, L.EventLogsHardening.NoTicketsIncomplete, L.EventLogsHardening.NoTicketsListUnknown));
        NtlmNote = EmptyNote(result, HardeningParts.Ntlm, NtlmRows.Count, _all.Ntlm.Count, result.Security,
            result.Blind(NtlmEvents), result.Events.NtlmNotListed,
            new EmptyTexts(L.EventLogsHardening.NoNtlm, L.EventLogsHardening.NoNtlmIncomplete, L.EventLogsHardening.NoNtlmListUnknown));
        LdapClientsNote = EmptyNote(result, HardeningParts.Ldap, LdapClients.Count, _all.LdapClients.Count, result.Directory,
            0, result.Events.LdapNotListed,
            new EmptyTexts(L.EventLogsHardening.NoLdapClients, L.EventLogsHardening.NoLdapClientsIncomplete, L.EventLogsHardening.NoLdapClientsListUnknown));
        // Binds that the summaries count but no 2889 names: say so, whatever else was read.
        if (LdapClients.Count == 0 && _all.LdapClients.Count == 0 && result.Parts.HasFlag(HardeningParts.Ldap))
        {
            if (_all.LdapDomainControllers.Count(d => d.ClientsNotLogged) is > 0 and var silent)
            {
                LdapClientsNote = Localizer.Format(L.EventLogsHardening.LdapClientsNotLogged, silent);
            }
            else if (_all.LdapDomainControllers.Count(d => d.ClientsOutsideRange) is > 0 and var outside)
            {
                LdapClientsNote = Localizer.Format(L.EventLogsHardening.LdapClientsOutsideRange, outside);
            }
        }

        LdapDomainControllersNote = !result.Parts.HasFlag(HardeningParts.Ldap)
            ? Localizer[L.EventLogsHardening.NotChecked]
            : LdapDomainControllers.Count > 0
                ? string.Empty
                : _all.LdapDomainControllers.Count > 0
                    ? Localizer[L.EventLogsHardening.NoMatches]
                    : result.Unfinished
                        ? NothingReadText(result)
                        : Localizer[L.EventLogsHardening.Reading];
        AccountsNote = AccountsEmptyNote(result);
        DomainControllersNote = Hosts.Count > 0 ? string.Empty : Localizer[L.EventLogsHardening.NotRun];
    }

    private string EmptyNote(ReadResult result, HardeningParts part, int shown, int all, IReadOnlyList<EventLogHostProgress>? log, int blind, long notListed,
        EmptyTexts texts)
    {
        if (!result.Parts.HasFlag(part))
        {
            return Localizer[L.EventLogsHardening.NotChecked];
        }

        if (shown > 0)
        {
            return string.Empty;
        }

        if (all > 0)
        {
            return Localizer[L.EventLogsHardening.NoMatches];
        }

        var total = result.Controllers.Count;
        if (log is null)
        {
            return result.Unfinished ? NothingReadText(result) : Localizer[L.EventLogsHardening.Reading];
        }

        var read = result.ReadCount(log);
        if (read == 0)
        {
            return NothingReadText(result);
        }

        if (!result.Complete && !result.Unfinished)
        {
            return Localizer[L.EventLogsHardening.Reading];
        }

        // With the DC list unread there may be more DCs than were read: never "all of them", never "N of N".
        if (result.ControllerListUnknown)
        {
            return Localizer.Format(texts.ListUnknown, result.Controllers[0].Host);
        }

        return result.Unfinished || read < total || result.UncoveredCount(log) > 0 || blind > 0 || notListed > 0
            ? Localizer.Format(texts.Incomplete, read, total)
            : Localizer.Format(texts.None, total);
    }

    /// <summary>No log was read completely.</summary>
    private string NothingReadText(ReadResult result) => result.ControllerListUnknown
        ? Localizer[L.EventLogsHardening.NothingReadListUnknown]
        : Localizer.Format(L.EventLogsHardening.NothingRead, result.Controllers.Count);

    private string AccountsEmptyNote(ReadResult result)
    {
        if (!result.Parts.HasFlag(HardeningParts.Kerberos))
        {
            return Localizer[L.EventLogsHardening.NotChecked];
        }

        if (Accounts.Count > 0)
        {
            return string.Empty;
        }

        if (_all.Accounts.Count > 0)
        {
            return Localizer[L.EventLogsHardening.NoMatches];
        }

        if (result.AccountsError is not null || result.Context is { DomainSid: null })
        {
            return Localizer[L.EventLogsHardening.AccountsNotRead];
        }

        if (!result.Complete && !result.Unfinished)
        {
            return Localizer[L.EventLogsHardening.Reading];
        }

        if (!result.AccountsRead || result.Unfinished)
        {
            return Localizer[L.EventLogsHardening.NoAccountsIncomplete];
        }

        // Without the date of the AES keys no password was judged by its age.
        return Localizer[result.Context?.AesSince is null ? L.EventLogsHardening.NoAccountsNoAesDate : L.EventLogsHardening.NoAccounts];
    }

    partial void OnSearchTextChanged(string value) => ApplyFilterAsync().Forget();

    partial void OnSelectedSectionIndexChanged(int value) => ShowSelection();

    partial void OnSelectedKerberosTableIndexChanged(int value) => ShowSelection();

    partial void OnSelectedLdapTableIndexChanged(int value) => ShowSelection();

    // A tab has one selection: picking a row of one table drops that of the other, so the fix text is of what is marked.
    partial void OnSelectedTicketChanged(HardeningTicketRow? value)
    {
        if (value is not null)
        {
            SelectedAccount = null;
        }

        ShowSelection();
    }

    partial void OnSelectedAccountChanged(HardeningAccountRow? value)
    {
        if (value is not null)
        {
            SelectedTicket = null;
        }

        ShowSelection();
    }

    partial void OnSelectedNtlmChanged(HardeningNtlmRow? value) => ShowSelection();

    partial void OnSelectedLdapClientChanged(HardeningLdapClientRow? value)
    {
        if (value is not null)
        {
            SelectedLdapDomainController = null;
        }

        ShowSelection();
    }

    partial void OnSelectedLdapDomainControllerChanged(HardeningLdapDcRow? value)
    {
        if (value is not null)
        {
            SelectedLdapClient = null;
        }

        ShowSelection();
    }

    private void ShowSelection()
    {
        var passwordAgeJudged = _result?.Context?.AesSince is not null;
        FixText = SelectionOfSection() switch
        {
            HardeningTicketRow ticket => HardeningFixes.Ticket(Localizer, ticket.Use, Involved(ticket.Use), passwordAgeJudged),
            HardeningAccountRow account => HardeningFixes.Account(Localizer, account.Account, account.Seen, passwordAgeJudged),
            HardeningNtlmRow ntlm => HardeningFixes.Ntlm(Localizer, ntlm.Use),
            HardeningLdapClientRow => Localizer[L.EventLogsHardening.FixLdap],
            HardeningLdapDcRow { IsWarning: true } => Localizer[L.EventLogsHardening.FixLdap],
            _ => string.Empty,
        };
        OpenAccountCommand.NotifyCanExecuteChanged();
        OpenServiceCommand.NotifyCanExecuteChanged();
        ExportCsvCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The selected row of the table on screen: the fix text and the row actions never speak of a row that cannot be seen.</summary>
    private object? SelectionOfSection() => ShownTable switch
    {
        HardeningTable.Tickets => SelectedTicket,
        HardeningTable.Accounts => SelectedAccount,
        HardeningTable.Ntlm => SelectedNtlm,
        HardeningTable.LdapClients => SelectedLdapClient,
        HardeningTable.LdapDomainControllers => SelectedLdapDomainController,
        _ => null,
    };

    /// <summary>The accounts that can cause the type of a ticket row (design note 3), each as looked up or null.</summary>
    private List<AccountKeyInfo?> Involved(KerberosUse use)
    {
        AccountKeyInfo? Client() => KnownAccount(use.AccountSid, use.Account, use.Realm);
        AccountKeyInfo? Service() => KnownAccount(use.ServiceSid, use.Service, null);
        return use.Usage switch
        {
            KerberosUsage.Ticket => [Service()],
            KerberosUsage.PreAuthentication => [Client()],
            _ => [Client(), Service()],
        };
    }

    /// <summary>The looked-up account of a SID, else of a sign-in name of the window's domain; null when not looked up.</summary>
    private AccountKeyInfo? KnownAccount(string? sid, string name, string? domain)
    {
        if (_result is not { } result)
        {
            return null;
        }

        var known = result.Context?.Krbtgt is { } krbtgt ? result.Accounts.Prepend(krbtgt) : result.Accounts;
        return !string.IsNullOrEmpty(sid)
            ? known.FirstOrDefault(a => string.Equals(a.Sid, sid, StringComparison.OrdinalIgnoreCase))
            : name.Length > 0 && EventLogServices.IsWindowDomain(result.Session, domain)
                ? known.FirstOrDefault(a => string.Equals(a.SamAccountName, name, StringComparison.OrdinalIgnoreCase))
                : null;
    }

    /// <summary>
    /// The rows that pass Ctrl+F: a text is searched off the UI thread (rule 6), a newer search (or read) cancels an older one
    /// and only the newest is shown. The selections stay on the same rows.
    /// </summary>
    private async Task ApplyFilterAsync()
    {
        var token = _filter.Next();
        var all = _all;
        var term = SearchText?.Trim() ?? string.Empty;
        var shown = all;
        if (term.Length > 0)
        {
            try
            {
                shown = await Task.Run(() => all.Filter(term), token).ConfigureAwait(true);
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

        var ticket = SelectedTicket is { } t ? TicketKey(t.Use) : default((string, string?, string?, string, string?, string?, KerberosTicketKind, KerberosUsage, long?)?);
        var account = SelectedAccount?.Account.DistinguishedName;
        var ntlm = SelectedNtlm is { } n ? NtlmKey(n.Use) : default((string, string?, string?, string?, string?, NtlmVersion?, int)?);
        var client = SelectedLdapClient is { } c ? (c.Use.Address, c.Use.Identity, c.Use.BindType) : default((string?, string, LdapBindType)?);
        var controller = SelectedLdapDomainController?.Host;
        Tickets = shown.Tickets;
        Accounts = shown.Accounts;
        NtlmRows = shown.Ntlm;
        LdapClients = shown.LdapClients;
        LdapDomainControllers = shown.LdapDomainControllers;
        SelectedTicket = ticket is null ? null : Tickets.FirstOrDefault(r => TicketKey(r.Use) == ticket);
        SelectedAccount = account is null ? null : Accounts.FirstOrDefault(r => r.Account.DistinguishedName == account);
        SelectedNtlm = ntlm is null ? null : NtlmRows.FirstOrDefault(r => NtlmKey(r.Use) == ntlm);
        SelectedLdapClient = client is null ? null : LdapClients.FirstOrDefault(r => (r.Use.Address, r.Use.Identity, r.Use.BindType) == client);
        SelectedLdapDomainController = controller is null ? null : LdapDomainControllers.FirstOrDefault(r => r.Host == controller);
        ShowEmptyNotes();
        ShowSelection();
    }

    private static (string, string?, string?, string, string?, string?, KerberosTicketKind, KerberosUsage, long?) TicketKey(KerberosUse use) =>
        (use.Account, use.Realm, use.AccountSid, use.Service, use.ServiceSid, use.Address, use.Kind, use.Usage, use.EncryptionType);

    private static (string, string?, string?, string?, string?, NtlmVersion?, int) NtlmKey(NtlmUse use) =>
        (use.Account, use.Domain, use.AccountSid, use.Workstation, use.Address, use.Version, use.EventId);

    // ---- DNS names --------------------------------------------------------------------------------------------------------

    private void ForgetNames()
    {
        _names.Cancel();
        _hostNames.Clear();
        IsResolvingNames = false;
    }

    /// <summary>The DNS names of the source addresses, looked up once the rows are shown (the busiest addresses first).</summary>
    private void StartNameLookups(HardeningEvents events)
    {
        if (Services.NameLookup is null)
        {
            return;
        }

        var addresses = events.Kerberos.Select(u => (u.Address, u.Count))
            .Concat(events.Ntlm.Select(u => (u.Address, u.Count)))
            .Concat(events.LdapClients.Select(u => (u.Address, u.Count)))
            .Where(a => a.Address is not null && IsRemoteAddress(a.Address))
            .GroupBy(a => a.Address!, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Sum(a => a.Count))
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Take(MaxNameLookups)
            .Select(g => g.Key)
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
        _all.SetHostName(address, name);
    }

    // ---- Actions ----------------------------------------------------------------------------------------------------------

    /// <summary>"Properties" of the account of a row (the selected one without a parameter).</summary>
    [RelayCommand(CanExecute = nameof(CanOpenAccount))]
    private Task OpenAccountAsync(object? row) => (row ?? SelectionOfSection()) switch
    {
        HardeningAccountRow account => Services.Ui.Dialogs.ShowPropertiesAsync(account.Account.DistinguishedName),
        HardeningTicketRow ticket => OpenByAsync(ticket.Use.AccountSid, ticket.Use.Account, ticket.Use.Realm),
        HardeningNtlmRow ntlm => OpenByAsync(ntlm.Use.AccountSid, ntlm.Use.Account, ntlm.Use.Domain),
        HardeningLdapClientRow client => OpenIdentityAsync(client.Use.Identity),
        _ => Task.CompletedTask,
    };

    private bool CanOpenAccount(object? row) => HasSession && (row ?? SelectionOfSection()) switch
    {
        HardeningAccountRow => true,
        HardeningTicketRow ticket => ticket.Use.Account.Length > 0,
        HardeningNtlmRow ntlm => ntlm.Use.Account.Length > 0,
        HardeningLdapClientRow client => client.Use.Identity.Length > 0,
        _ => false,
    };

    /// <summary>"Properties" of the service account of a ticket row.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenService))]
    private Task OpenServiceAsync(object? row) => (row ?? SelectionOfSection()) is HardeningTicketRow ticket
        ? OpenByAsync(ticket.Use.ServiceSid, ticket.Use.Service, null)
        : Task.CompletedTask;

    private bool CanOpenService(object? row) => HasSession && (row ?? SelectionOfSection()) is HardeningTicketRow { Use.Service.Length: > 0 };

    /// <summary>The account of a SID or sign-in name: one looked up already, else searched on the window's DC.</summary>
    private async Task OpenByAsync(string? sid, string name, string? domain)
    {
        if (Session is not { } session)
        {
            return;
        }

        if (KnownAccount(sid, name, domain) is { } known)
        {
            await Services.Ui.Dialogs.ShowPropertiesAsync(known.DistinguishedName).ConfigureAwait(true);
            return;
        }

        await OpenFoundAsync(
            () => !string.IsNullOrEmpty(sid)
                ? Services.ResolveObjectAsync(session, sid, isSid: true, domain: null, CancellationToken.None)
                : Services.ResolveObjectAsync(session, name, isSid: false, domain, CancellationToken.None)).ConfigureAwait(true);
    }

    /// <summary>The identity of a 2889: a DN of the window's domain, else a <c>DOMAIN\name</c> or a sign-in name.</summary>
    private Task OpenIdentityAsync(string identity)
    {
        if (Session is not { } session)
        {
            return Task.CompletedTask;
        }

        if (identity.Contains('=', StringComparison.Ordinal))
        {
            return DistinguishedName.TryParse(identity, out var dn) && DistinguishedName.TryParse(session.Info.DefaultNamingContext, out var domain)
                && dn.IsDescendantOf(domain)
                    ? Services.Ui.Dialogs.ShowPropertiesAsync(identity)
                    : SayNotFound();
        }

        return OpenFoundAsync(() => Services.ResolveObjectAsync(session, identity, isSid: false, domain: null, CancellationToken.None));
    }

    private async Task OpenFoundAsync(Func<Task<(string Dn, string Name)?>> resolve)
    {
        try
        {
            if (await resolve().ConfigureAwait(true) is { } found)
            {
                await Services.Ui.Dialogs.ShowPropertiesAsync(found.Dn).ConfigureAwait(true);
            }
            else
            {
                await SayNotFound().ConfigureAwait(true);
            }
        }
        catch (DirectoryException ex)
        {
            SayFailure(L.EventLogsHardening.OpenFailed, ex);
        }
    }

    private Task SayNotFound()
    {
        Services.Ui.Notifications.Show(NotificationSeverity.Warning, Localizer[L.EventLogsHardening.AccountNotFound]);
        return Task.CompletedTask;
    }

    /// <summary>"Pokaż w modelu": the K5 model of the DC of an evidence, DC or source row.</summary>
    [RelayCommand(CanExecute = nameof(CanShowInModel))]
    private async Task ShowInModelAsync(object? row)
    {
        var host = row switch
        {
            AuditEvidenceRow audit => audit.Host,
            HardeningLdapDcRow controller => controller.Host,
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

    /// <summary>One table (the shown one without a parameter), the rows that pass the search, to a CSV file the operator picks.</summary>
    [RelayCommand(CanExecute = nameof(CanExportCsv))]
    private Task ExportCsvAsync(object? table)
    {
        var shown = TableOf(table);
        return EventLogExport.ExportCsvAsync(Services.Ui, Services.Csv, Localizer[L.EventLogs.ExportCsv],
            $"{Title} – {Localizer[EventLogText.HardeningTableKey(shown)]}", ExportTable(shown));
    }

    private bool CanExportCsv(object? table) => TableOf(table) switch
    {
        HardeningTable.Tickets => Tickets.Count > 0,
        HardeningTable.Accounts => Accounts.Count > 0,
        HardeningTable.Ntlm => NtlmRows.Count > 0,
        HardeningTable.LdapClients => LdapClients.Count > 0,
        HardeningTable.LdapDomainControllers => LdapDomainControllers.Count > 0,
        _ => Hosts.Count > 0,
    };

    private HardeningTable TableOf(object? table) => table is HardeningTable chosen ? chosen : ShownTable;

    private EventLogExportTable ExportTable(HardeningTable table) => table switch
    {
        HardeningTable.Tickets => Table(
            [
                L.EventLogsHardening.ColumnAccount, L.EventLogsHardening.ColumnService, L.EventLogsHardening.ColumnAddress, L.EventLogsHardening.ColumnHostName,
                L.EventLogsHardening.ColumnTicket, L.EventLogsHardening.ColumnWhere, L.EventLogsHardening.ColumnType, L.EventLogsHardening.ColumnCount,
                L.EventLogsHardening.ColumnFirst, L.EventLogsHardening.ColumnLast, L.EventLogsHardening.ColumnControllers,
            ],
            Tickets.Select(r => (IReadOnlyList<string>)
            [
                r.AccountText, r.ServiceText, r.AddressText, r.HostName ?? string.Empty, r.TicketText, r.WhereText, r.TypeText, r.CountText, r.FirstText,
                r.LastText, r.ControllersText,
            ])),
        HardeningTable.Accounts => Table(
            [
                L.EventLogsHardening.ColumnAccount, L.EventLogsHardening.ColumnKind, L.EventLogsHardening.ColumnReasons,
                L.EventLogsHardening.ColumnTypesAllowed, L.EventLogsHardening.ColumnPasswordSet, L.EventLogsHardening.ColumnLastLogon,
                L.EventLogsHardening.ColumnSeen, L.EventLogsHardening.ColumnOperatingSystem,
            ],
            Accounts.Select(r => (IReadOnlyList<string>)
            [
                r.AccountText, r.KindText, r.ReasonsText, r.TypesText, r.PasswordText, r.LastLogonText, r.SeenText, r.OperatingSystemText,
            ])),
        HardeningTable.Ntlm => Table(
            [
                L.EventLogsHardening.ColumnAccount, L.EventLogsHardening.ColumnWorkstation, L.EventLogsHardening.ColumnAddress,
                L.EventLogsHardening.ColumnHostName, L.EventLogsHardening.ColumnVersion, L.EventLogsHardening.ColumnEvent,
                L.EventLogsHardening.ColumnCount, L.EventLogsHardening.ColumnFirst, L.EventLogsHardening.ColumnLast, L.EventLogsHardening.ColumnControllers,
            ],
            NtlmRows.Select(r => (IReadOnlyList<string>)
            [
                r.AccountText, r.WorkstationText, r.AddressText, r.HostName ?? string.Empty, r.VersionText, r.EventText, r.CountText, r.FirstText,
                r.LastText, r.ControllersText,
            ])),
        HardeningTable.LdapClients => Table(
            [
                L.EventLogsHardening.ColumnAddress, L.EventLogsHardening.ColumnHostName, L.EventLogsHardening.ColumnIdentity,
                L.EventLogsHardening.ColumnBind, L.EventLogsHardening.ColumnCount, L.EventLogsHardening.ColumnFirst, L.EventLogsHardening.ColumnLast,
                L.EventLogsHardening.ColumnControllers,
            ],
            LdapClients.Select(r => (IReadOnlyList<string>)
            [
                r.AddressText, r.HostName ?? string.Empty, r.IdentityText, r.BindText, r.CountText, r.FirstText, r.LastText, r.ControllersText,
            ])),
        HardeningTable.LdapDomainControllers => Table(
            [
                L.EventLogsHardening.ColumnDc, L.EventLogsHardening.ColumnState, L.EventLogsHardening.ColumnSigning, L.EventLogsHardening.ColumnSummary,
                L.EventLogsHardening.ColumnRejected, L.EventLogsHardening.ColumnDetails,
            ],
            LdapDomainControllers.Select(r => (IReadOnlyList<string>)
            [
                r.Host, r.StateText, r.SigningText, r.SummaryText, r.RejectedText, r.DetailsText,
            ])),
        _ => Table(
            [
                L.EventLogsHardening.ColumnDc, L.EventLogsHardening.ColumnLog, L.EventLogsHardening.ColumnState, L.EventLogsHardening.ColumnRecords,
                L.EventLogsHardening.ColumnCoverage, L.EventLogsHardening.ColumnWarning, L.EventLogsHardening.ColumnError,
            ],
            Hosts.Select(h => (IReadOnlyList<string>)
            [
                h.Host, h.KindText, h.StateText, h.RecordsText, h.CoverageText, h.Warning ?? string.Empty, h.ErrorText ?? string.Empty,
            ])),
    };

    private EventLogExportTable Table(IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows) =>
        new(null, [.. headers.Select(k => Localizer[k])], [.. rows]);

    // ---- Lifecycle --------------------------------------------------------------------------------------------------------

    protected override void RefreshCommands()
    {
        base.RefreshCommands();
        RunCommand.NotifyCanExecuteChanged();
        OpenAccountCommand.NotifyCanExecuteChanged();
        OpenServiceCommand.NotifyCanExecuteChanged();
        ShowInModelCommand.NotifyCanExecuteChanged();
        ExportCsvCommand.NotifyCanExecuteChanged();
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        var preset = SelectedTimePreset.Value;
        TimePresetOptions = PresetOptions();
        SelectedTimePreset = TimePresetOptions.First(o => o.Value == preset);
        // The same value object is selected again: the list was replaced, so the view must ask for it.
        OnPropertyChanged(nameof(SelectedTimePreset));
        if (_result is { } result)
        {
            RebuildHostRows(result);
            ShowAsync(result).Forget();
        }
        else
        {
            LoadedText = IsSupported ? Localizer[L.EventLogsHardening.NeverRun] : string.Empty;
            ShowTexts();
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
            _securityRows.Clear();
            _directoryRows.Clear();
            _reports.Clear();
            _result = null;
            _all = Rows.Empty;
            Tickets = [];
            Accounts = [];
            NtlmRows = [];
            LdapClients = [];
            LdapDomainControllers = [];
            AuditRows = [];
        }
    }

    private List<Option<EventLogTimePreset>> PresetOptions() =>
        [.. new[] { EventLogTimePreset.LastHour, EventLogTimePreset.Last24Hours, EventLogTimePreset.Last7Days, EventLogTimePreset.Custom }
            .Select(p => new Option<EventLogTimePreset>(p, EventLogText.TimePreset(Localizer, p)))];

    /// <summary>The texts of an empty table after a read: all read, incomplete, and with the DC list unread.</summary>
    private readonly record struct EmptyTexts(string None, string Incomplete, string ListUnknown);

    /// <summary>The rows of one read, unfiltered or filtered.</summary>
    private sealed record Rows(
        IReadOnlyList<HardeningTicketRow> Tickets,
        IReadOnlyList<HardeningAccountRow> Accounts,
        IReadOnlyList<HardeningNtlmRow> Ntlm,
        IReadOnlyList<HardeningLdapClientRow> LdapClients,
        IReadOnlyList<HardeningLdapDcRow> LdapDomainControllers)
    {
        public static Rows Empty { get; } = new([], [], [], [], []);

        /// <summary>Builds every row (pure; off the UI thread).</summary>
        public static Rows Build(ReadResult result, ILocalizer localizer, TimeZoneInfo zone) => new(
            [.. result.Events.Kerberos.Select(u => new HardeningTicketRow(u, localizer, zone, !EventLogServices.IsWindowDomain(result.Session, u.Realm)))],
            AccountRows(result, localizer, zone),
            [.. result.Events.Ntlm.Select(u => new HardeningNtlmRow(u, localizer, zone))],
            [.. result.Events.LdapClients.Select(u => new HardeningLdapClientRow(u, localizer, zone))],
            LdapRows(result, localizer, zone));

        public Rows Filter(string term) => new(
            [.. Tickets.Where(r => r.Matches(term))],
            [.. Accounts.Where(r => r.Matches(term))],
            [.. Ntlm.Where(r => r.Matches(term))],
            [.. LdapClients.Where(r => r.Matches(term))],
            [.. LdapDomainControllers.Where(r => r.Matches(term))]);

        public void SetHostName(string address, string name)
        {
            foreach (var row in Tickets.Where(r => Same(r.LookupAddress, address)))
            {
                row.HostName = name;
            }

            foreach (var row in Ntlm.Where(r => Same(r.LookupAddress, address)))
            {
                row.HostName = name;
            }

            foreach (var row in LdapClients.Where(r => Same(r.LookupAddress, address)))
            {
                row.HostName = name;
            }
        }

        private static bool Same(string? left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

        /// <summary>The accounts at risk and those the tickets name, krbtgt when it has a reason or is named.</summary>
        private static List<HardeningAccountRow> AccountRows(ReadResult result, ILocalizer localizer, TimeZoneInfo zone)
        {
            if (!result.Parts.HasFlag(HardeningParts.Kerberos))
            {
                return [];
            }

            var seen = SeenIndex.Of(result);
            var accounts = result.Accounts.ToList();
            if (result.Context?.Krbtgt is { } krbtgt
                && accounts.All(a => !string.Equals(a.DistinguishedName, krbtgt.DistinguishedName, StringComparison.OrdinalIgnoreCase))
                && (krbtgt.Risk != AccountKeyRisk.None || seen.Is(krbtgt) is HardeningAccountSeen.AsService or HardeningAccountSeen.AsClient or HardeningAccountSeen.AsClientAndService))
            {
                accounts.Add(krbtgt);
            }

            return
            [
                .. accounts.Select(a => new HardeningAccountRow(a, seen.Is(a), localizer, zone))
                    .OrderByDescending(r => r.HasReason)
                    .ThenByDescending(r => r.Seen is HardeningAccountSeen.AsClient or HardeningAccountSeen.AsService or HardeningAccountSeen.AsClientAndService)
                    .ThenBy(r => r.AccountText, StringComparer.OrdinalIgnoreCase),
            ];
        }

        /// <summary>One row per DC once its <c>Directory Service</c> log was read, or the run ended without reading it.</summary>
        private static List<HardeningLdapDcRow> LdapRows(ReadResult result, ILocalizer localizer, TimeZoneInfo zone)
        {
            if (!result.Parts.HasFlag(HardeningParts.Ldap) || (result.Directory is null && !result.Unfinished))
            {
                return [];
            }

            return
            [
                .. result.Controllers.Select(c => new HardeningLdapDcRow(
                    c.Host,
                    result.Events.LdapDomainControllers.FirstOrDefault(s => SameHost(s.DomainController, c.Host)),
                    result.Directory?.FirstOrDefault(h => SameHost(h.Host, c.Host)),
                    result.From,
                    localizer,
                    zone)),
            ];
        }

        private static bool SameHost(string left, string right) => string.Equals(left.TrimEnd('.'), right.TrimEnd('.'), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The accounts and services the Kerberos events name, to say which listed accounts were seen.</summary>
    private sealed record SeenIndex(
        HashSet<string> ClientSids, HashSet<string> ClientNames, HashSet<string> ServiceSids, HashSet<string> ServiceNames,
        HardeningAccountSeen Missing)
    {
        public static SeenIndex Of(ReadResult result)
        {
            var index = new SeenIndex(
                new(StringComparer.OrdinalIgnoreCase),
                new(StringComparer.OrdinalIgnoreCase),
                new(StringComparer.OrdinalIgnoreCase),
                new(StringComparer.OrdinalIgnoreCase),
                result switch
                {
                    { Security: null, Unfinished: false } => HardeningAccountSeen.Reading,
                    { SecurityRead: 0, Events.Kerberos.Count: 0 } => HardeningAccountSeen.NotRead,
                    { Events.KerberosNotListed: > 0 } => HardeningAccountSeen.Unknown,
                    _ => HardeningAccountSeen.No,
                });
            foreach (var use in result.Events.Kerberos)
            {
                if (use.AccountSid is { } sid)
                {
                    index.ClientSids.Add(sid);
                }
                else if (EventLogServices.IsWindowDomain(result.Session, use.Realm))
                {
                    index.ClientNames.Add(use.Account);
                }

                if (use.ServiceSid is { } service)
                {
                    index.ServiceSids.Add(service);
                }
                else
                {
                    index.ServiceNames.Add(use.Service);
                }
            }

            return index;
        }

        public HardeningAccountSeen Is(AccountKeyInfo account)
        {
            var client = (account.Sid is { } sid && ClientSids.Contains(sid)) || ClientNames.Contains(account.SamAccountName);
            var service = (account.Sid is { } own && ServiceSids.Contains(own)) || ServiceNames.Contains(account.SamAccountName);
            return (client, service) switch
            {
                (true, true) => HardeningAccountSeen.AsClientAndService,
                (true, false) => HardeningAccountSeen.AsClient,
                (false, true) => HardeningAccountSeen.AsService,
                _ => Missing,
            };
        }
    }

    /// <summary>What a run read so far; in memory only, gone with the tab.</summary>
    private sealed record ReadResult(int Run, HardeningParts Parts, DateTimeOffset From, DateTimeOffset To,
        IReadOnlyList<EventLogDomainController> Controllers, SessionInfo Session)
    {
        public HardeningEvents Events { get; init; } = new();

        /// <summary>The domain SID, the AES date and krbtgt; null until read (or the read failed).</summary>
        public AccountKeyContext? Context { get; init; }

        /// <summary>The accounts at risk and those looked up by name.</summary>
        public IReadOnlyList<AccountKeyInfo> Accounts { get; init; } = [];

        /// <summary>The search for the accounts at risk ran to its end.</summary>
        public bool AccountsRead { get; init; }

        public bool AccountsCut { get; init; }

        public string? AccountsError { get; init; }

        /// <summary>Accounts named in the tickets that had to be looked up (at most <see cref="AccountKeyReader.MaxNames"/> were).</summary>
        public int NamesNamed { get; init; }

        /// <summary>The final state of each DC's <c>Security</c> log, null until read.</summary>
        public IReadOnlyList<EventLogHostProgress>? Security { get; init; }

        /// <summary>The final state of each DC's <c>Directory Service</c> log, null until read.</summary>
        public IReadOnlyList<EventLogHostProgress>? Directory { get; init; }

        public IReadOnlyList<AuditEvidenceEntry> Evidence { get; init; } = [];

        /// <summary>Every step ran.</summary>
        public bool Complete { get; init; }

        /// <summary>Stopped, given up or failed before the end.</summary>
        public bool Unfinished { get; init; }

        /// <summary>The domain's DC list was not read: <see cref="Controllers"/> is the window's DC alone, maybe one of many.</summary>
        public bool ControllerListUnknown { get; init; }

        public int SecurityRead => ReadCount(Security);

        public int DirectoryRead => ReadCount(Directory);

        /// <summary>DCs whose log was read completely.</summary>
        public int ReadCount(IReadOnlyList<EventLogHostProgress>? log) => log?.Count(h => h.State == EventLogHostState.Done) ?? 0;

        /// <summary>DCs read whose log does not show that it covers the range.</summary>
        public int UncoveredCount(IReadOnlyList<EventLogHostProgress>? log) =>
            log?.Count(h => h.State == EventLogHostState.Done && h.Coverage?.Covers(From, To) != true) ?? 0;

        /// <summary>DCs whose logs of the checked parts were all read.</summary>
        public int CompleteControllers => Controllers.Count(c =>
            ((Parts & (HardeningParts.Kerberos | HardeningParts.Ntlm)) == 0 || IsDone(Security, c.Host))
            && (!Parts.HasFlag(HardeningParts.Ldap) || IsDone(Directory, c.Host)));

        /// <summary>DCs read where a success audit of one of the events is not proven (seen).</summary>
        public int Blind(IReadOnlyList<int> events) => Entries(events).Where(e => e.State != AuditEvidenceState.Seen)
            .Select(e => e.Host).Distinct(StringComparer.OrdinalIgnoreCase).Count();

        /// <summary>DCs where a success audit of one of the events is probably off.</summary>
        public int NotAudited(IReadOnlyList<int> events) => Entries(events).Where(e => e.State == AuditEvidenceState.NotSeenWhileCovered)
            .Select(e => e.Host).Distinct(StringComparer.OrdinalIgnoreCase).Count();

        /// <summary>Counts only.</summary>
        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"hardening: {Events}, {Controllers.Count} DCs");

        private static bool IsDone(IReadOnlyList<EventLogHostProgress>? log, string host) =>
            log?.Any(h => h.State == EventLogHostState.Done && string.Equals(h.Host, host, StringComparison.OrdinalIgnoreCase)) == true;

        private IEnumerable<AuditEvidenceEntry> Entries(IReadOnlyList<int> events) => Evidence.Where(e =>
            e.Requirement.Outcome == EventAuditOutcome.Success && events.Contains(e.Requirement.EventId));
    }
}
