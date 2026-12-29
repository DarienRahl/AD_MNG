using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Computers;
using AdMng.Core.Csv;
using AdMng.Core.EventLogs;
using AdMng.Core.EventLogs.Analysis;
using AdMng.Presentation.Computers;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.EventLogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Services;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.AccountReview;
using AdMng.Presentation.Tests.Computers;
using AdMng.Testing.EventLogs;

namespace AdMng.Presentation.Tests.EventLogs;

/// <summary>
/// "Logowania na komputerze" (track E2, docs/dev/e2-computer-logons.md): the sessions of WAW-PC001 of the logon scenario
/// (a Security log and a Remote Desktop log), pl-PL unless a test says otherwise. Both logs cover the range unless a test
/// says otherwise.
/// </summary>
public class ComputerLogonsDocumentTests
{
    private const string Host = "waw-pc001.contoso.test";
    private const string Rdp = ComputerLogons.RemoteDesktopChannel;

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private static DateTimeOffset At(double hours) => EventLogSamples.Morning.AddHours(hours);

    private static void Cover(EventLogHarness harness, string channel, DateTimeOffset? oldest = null)
    {
        var now = harness.B2.Time.GetUtcNow();
        harness.Connector.SetCoverage(Host, channel, new EventLogCoverage
        {
            Host = Host,
            Channel = channel,
            Oldest = oldest ?? now.AddDays(-10),
            Newest = now,
            RecordCount = 100,
            Mode = EventLogMode.Circular,
        });
    }

    private static async Task<(EventLogHarness Harness, ComputerLogonsDocumentViewModel Document)> CreateAsync(
        string culture = "pl-PL", Action<EventLogHarness>? arrange = null, bool scenario = true, Func<EventLogHarness, string>? computer = null)
    {
        var harness = await EventLogHarness.CreateAsync(culture);
        harness.B2.Time.SetUtcNow(At(11));
        harness.Connector.AddHost(Host, "Security", Rdp);
        if (scenario)
        {
            var samples = EventLogSamples.ComputerLogonScenario();
            harness.Connector.Add(samples.Security).Add(samples.RemoteDesktop);
        }

        Cover(harness, "Security");
        Cover(harness, Rdp);
        arrange?.Invoke(harness);
        var document = harness.Services.CreateComputerLogons(computer?.Invoke(harness) ?? harness.Company.Computer1, null);
        return (harness, document);
    }

    private static IEnumerable<string> Warnings(ComputerLogonsDocumentViewModel document) => document.Notes.Where(n => n.IsWarning).Select(n => n.Text);

    private static string Accounts(ComputerLogonsDocumentViewModel document) => string.Join(", ", document.Sessions.Select(s => s.AccountText));

    [Fact]
    public async Task Run_ShowsTheSessionsOfBothLogs_NewestFirst()
    {
        var (harness, document) = await CreateAsync();
        Assert.Equal((PageStatusKind.Idle, "Wybierz Sprawdź, aby odczytać dzienniki Zabezpieczenia i pulpitu zdalnego tego komputera."),
            (document.Status.Current.Kind, document.Status.Current.Message));
        Assert.Equal(ObjectIcon.Query, document.Icon);
        Assert.Equal(EventLogTimePreset.Last7Days, document.SelectedTimePreset.Value);
        Assert.False(document.HasResult);

        await document.RunAsync();

        Assert.Null(document.Error);
        Assert.Equal("Logowania na komputerze WAW-PC001", document.Title);
        Assert.Equal(ObjectIcon.Computer, document.Icon);
        Assert.Equal(
            [@"WAW-PC001\administrator", @"CONTOSO\zofia.zak", @"CONTOSO\malgorzata.wojcik", @"CONTOSO\lukasz.wisniewski", @"CONTOSO\jan.kowalski",
                @"CONTOSO\pawel.lewandowski"],
            document.Sessions.Select(s => s.AccountText));
        Assert.Equal(
            ["przy komputerze", "pulpit zdalny", "uruchom jako", "poświadczenia z pamięci podręcznej", "przy komputerze", "nieznany"],
            document.Sessions.Select(s => s.KindText));
        Assert.Equal(
            ["brak zapisanego wylogowania", "zakończona przez ponowne uruchomienie", "wylogowanie zapisane", "zakończona przez ponowne uruchomienie",
                "wylogowanie zapisane", "wylogowanie zapisane"],
            document.Sessions.Select(s => s.StateText));

        var (admin, zofia, pawel) = (document.Sessions[0], document.Sessions[1], document.Sessions[5]);
        Assert.Equal(("lokalnie", "dziennik pulpitu zdalnego", string.Empty), (admin.ClientText, admin.SourceText, admin.EndText));
        Assert.Equal("10.20.5.40 (KRK-LT001)", zofia.ClientText);
        Assert.Equal("dzienniki Zabezpieczenia i pulpitu zdalnego", zofia.SourceText);
        Assert.StartsWith("najpóźniej ", zofia.EndText, StringComparison.Ordinal);
        Assert.Equal("przed przedziałem albo niezapisany", pawel.StartText);
        Assert.Equal("dziennik Zabezpieczenia", pawel.SourceText);
        Assert.Equal("0x61a00, 0x61a21", document.Sessions[4].LogonIdsText);

        Assert.Equal("Sesje: 6, bez zapisanego wylogowania: 1, odczytane dzienniki: 2 z 2", document.LoadedText);
        Assert.Equal((PageStatusKind.Idle, document.LoadedText), (document.Status.Current.Kind, document.Status.Current.Message));
        Assert.Equal(string.Empty, document.SessionsNote);
        Assert.Empty(Warnings(document));
        Assert.Contains(document.Notes, n => n.Text.StartsWith("Ponowne uruchomienia w przedziale: ", StringComparison.Ordinal));
        Assert.Contains(document.Notes, n => n.Text.Contains("Inspekcja innych zdarzeń logowania/wylogowywania", StringComparison.Ordinal));
        Assert.Contains(document.Notes, n => n.Text.Contains("nie oznacza, że sesja nadal trwa", StringComparison.Ordinal));
        Assert.StartsWith("Przedział: ", document.WindowText, StringComparison.Ordinal);

        Assert.Equal(["komputer – dziennik Zabezpieczenia", "komputer – dziennik pulpitu zdalnego"], document.Hosts.Select(h => h.KindText));
        Assert.All(document.Hosts, h => Assert.Equal((Host, EventLogHostState.Done), (h.Host, h.State)));
        Assert.Equal([19, 8], document.Hosts.Select(h => h.Records));
        Assert.Equal(["Security", "Security", Rdp], harness.Connector.Reads.Select(r => r.Query.Channel));
        Assert.Equal(0, harness.Connector.OpenReaders);

        Assert.Equal([AuditEvidenceState.Seen, AuditEvidenceState.Seen], document.AuditRows.Select(a => a.State));
        Assert.True(document.HasRareEventRows);
        var rare = Assert.Single(document.RareEventRows);
        Assert.True(rare.IsSeen);
        Assert.Equal("4778, 4779, 4800, 4801", rare.EventsText);
    }

    [Fact]
    public async Task Evidence_IsProbablyNotAudited_OnlyAfterAProbe_AndRareEventsAreOnlyCannotTell()
    {
        // Only a network logon (type 3) is logged: it is no session, but it proves that Logon is audited.
        var (harness, document) = await CreateAsync(scenario: false, arrange: h => h.Connector.Add(
            EventLogSamples.ComputerLogon(Host, 1, At(10), EventLogSamples.JanKowalski, "0x100", logonType: 3)));

        await document.RunAsync();

        Assert.Empty(document.Sessions);
        Assert.Equal([AuditEvidenceState.Seen, AuditEvidenceState.NotSeenWhileCovered], document.AuditRows.Select(a => a.State));
        var rare = Assert.Single(document.RareEventRows);
        Assert.False(rare.IsSeen);
        Assert.Contains("nie da się stwierdzić", rare.StateText, StringComparison.Ordinal);
        Assert.Equal(1, harness.Connector.Reads.Count(r => r.Query.EventIds.Contains(4778) && r.Query.MaxRecords == 1));
        Assert.Equal(2, harness.Connector.Reads.Count(r => r.Query.MaxRecords == 1 && r.Query.Outcome is not null));
        Assert.Equal(
            "Nie znaleziono sesji. Odczytano: dzienniki Zabezpieczenia i pulpitu zdalnego. Nie wynika z tego, że nikt się nie logował – zobacz uwagi.",
            document.SessionsNote);
        Assert.Equal("Sesje: 0, bez zapisanego wylogowania: 0, odczytane dzienniki: 2 z 2", document.LoadedText);

        await document.ShowInModelCommand.ExecuteAsync(document.AuditRows[1]);
        Assert.Single(harness.GroupPolicyRequests);
    }

    [Theory]
    [InlineData(EventLogAccessError.AccessDenied)]
    [InlineData(EventLogAccessError.ChannelNotFound)]
    public async Task RemoteDesktopLogNotRead_ShowsTheSecuritySessions_AndSaysSo(EventLogAccessError error)
    {
        var (_, document) = await CreateAsync(arrange: h => h.Connector.FailChannel(Host, Rdp, error));

        await document.RunAsync();

        Assert.Null(document.Error);
        Assert.Equal(5, document.Sessions.Count);
        Assert.All(document.Sessions, s => Assert.Equal("dziennik Zabezpieczenia", s.SourceText));
        Assert.Equal(EventLogHostState.Done, document.Hosts[0].State);
        Assert.Equal(EventLogHostState.Failed, document.Hosts[1].State);
        Assert.Equal(error, document.Hosts[1].Error);
        Assert.True(document.HasHostProblems);
        Assert.Contains(Warnings(document), t => t.StartsWith("Dziennika pulpitu zdalnego nie odczytano", StringComparison.Ordinal));
        Assert.Equal(PageStatusKind.Attention, document.Status.Current.Kind);
        Assert.Contains("1 z 2", document.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal(2, document.Status.Current.Message.Split(Host).Length);
        Assert.Contains("odczytane dzienniki: 1 z 2", document.LoadedText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SecurityLogDenied_StillReadsTheRemoteDesktopLog_AndProbesNothing()
    {
        var (harness, document) = await CreateAsync(arrange: h => h.Connector.FailChannel(Host, "Security", EventLogAccessError.AccessDenied));

        await document.RunAsync();

        Assert.Equal([Rdp], harness.Connector.Reads.Select(r => r.Query.Channel));
        Assert.Equal(@"WAW-PC001\administrator, CONTOSO\zofia.zak, CONTOSO\lukasz.wisniewski, CONTOSO\jan.kowalski", Accounts(document));
        Assert.All(document.Sessions, s => Assert.Equal("dziennik pulpitu zdalnego", s.SourceText));
        Assert.Equal(EventLogHostState.Failed, document.Hosts[0].State);
        Assert.Contains("Czytelnicy dziennika zdarzeń", document.Hosts[0].ErrorText, StringComparison.Ordinal);
        Assert.Contains(Warnings(document), t => t.StartsWith("Dziennika Zabezpieczenia nie odczytano", StringComparison.Ordinal));
        Assert.All(document.AuditRows, a => Assert.Equal(AuditEvidenceState.Unknown, a.State));
        // Nothing was read, so "no event in the range" is not said of the rare events.
        Assert.Empty(document.RareEventRows);
        Assert.False(document.HasRareEventRows);
    }

    [Theory]
    [InlineData(EventLogAccessError.Unreachable)]
    [InlineData(EventLogAccessError.RpcUnavailable)]
    public async Task ComputerNotReached_TheRemoteDesktopLogIsNotAskedFor(EventLogAccessError error)
    {
        var (harness, document) = await CreateAsync(arrange: h => h.Connector.FailHost(Host, error, 1722));

        await document.RunAsync();

        Assert.Equal([Host], harness.Connector.OpenedHosts);
        Assert.Empty(harness.Connector.Reads);
        Assert.All(document.Hosts, h => Assert.Equal((EventLogHostState.Failed, (EventLogAccessError?)error), (h.State, h.Error)));
        Assert.Contains(Warnings(document), t => t.StartsWith("Dziennika pulpitu zdalnego nie czytano", StringComparison.Ordinal));
        Assert.DoesNotContain(Warnings(document), t => t.StartsWith("Dziennika pulpitu zdalnego nie odczytano", StringComparison.Ordinal));
        Assert.Empty(document.Sessions);
        Assert.Empty(document.RareEventRows);
        Assert.Equal("Nie udało się odczytać żadnego dziennika tego komputera.", document.LoadedText);
        Assert.Equal("Nie odczytano żadnego dziennika, więc o logowaniach nic nie wiadomo – zobacz Zasięg i inspekcja.", document.SessionsNote);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("waw-pc001")]
    [InlineData("10.10.1.21")]
    public async Task NoFullDnsName_ReadsNothing(string? dnsName)
    {
        var (harness, document) = await CreateAsync(arrange: h =>
            h.Session.SetValues(h.Company.Computer1, Attr.DnsHostName, dnsName is null ? [] : [dnsName]));

        await document.RunAsync();

        Assert.Equal("Komputer nie ma w AD pełnej nazwy DNS, więc nie można odczytać jego dzienników.", document.Error);
        Assert.Empty(harness.Connector.OpenedHosts);
        Assert.False(document.HasResult);
        Assert.Equal(PageStatusKind.Error, document.Status.Current.Kind);
    }

    [Fact]
    public async Task NotAComputer_OrGone_ReadsNothing()
    {
        var (harness, document) = await CreateAsync(computer: h => h.Company.JanKowalski);

        await document.RunAsync();

        Assert.Equal("Obiekt nie jest komputerem.", document.Error);

        var gone = harness.Services.CreateComputerLogons("CN=WAW-PC999,CN=Computers," + harness.Session.Info.DefaultNamingContext, null);
        Assert.Equal("Logowania na komputerze WAW-PC999", gone.Title);
        await gone.RunAsync();
        Assert.Equal("Konto komputera już nie istnieje.", gone.Error);
        Assert.Empty(harness.Connector.OpenedHosts);
    }

    [Fact]
    public async Task CoverageShort_IsWarned_PerLog()
    {
        var (_, document) = await CreateAsync(arrange: h => Cover(h, "Security", At(1)));

        await document.RunAsync();

        Assert.True(document.Hosts[0].HasWarning);
        Assert.False(document.Hosts[1].HasWarning);
        Assert.Contains(Warnings(document), t => t.StartsWith("Dziennik Zabezpieczenia nie daje pewności", StringComparison.Ordinal));
        Assert.DoesNotContain(Warnings(document), t => t.StartsWith("Dziennik pulpitu zdalnego nie daje pewności", StringComparison.Ordinal));
        // Not covered: a logoff that is missing is not proven missing.
        Assert.All(document.AuditRows, a => Assert.NotEqual(AuditEvidenceState.NotSeenWhileCovered, a.State));
    }

    [Fact]
    public async Task EmptyAndIncomplete_NeverSayNobodyLoggedOn()
    {
        var (_, document) = await CreateAsync(scenario: false, arrange: h => Cover(h, Rdp, At(10)));

        await document.RunAsync();

        Assert.Equal(
            "Nie znaleziono sesji w tym, co udało się odczytać (dzienniki Zabezpieczenia i pulpitu zdalnego). Odczyt jest niepełny, więc nie wynika z tego, że nikt się nie logował.",
            document.SessionsNote);
    }

    [Fact]
    public async Task Stop_DuringTheRemoteDesktopLog_KeepsTheSecuritySessions_AndSaysItIsPartial()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (harness, document) = await CreateAsync(arrange: h => h.Connector.BeforeRead = async (_, query, token) =>
        {
            if (query.Channel == Rdp)
            {
                started.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
            }
        });

        var run = document.RunAsync();
        await started.Task.WaitAsync(Limit, TestContext.Current.CancellationToken);
        document.Status.CancelCommand.Execute(null);
        await run.WaitAsync(Limit, TestContext.Current.CancellationToken);

        Assert.Equal(5, document.Sessions.Count);
        Assert.Equal(EventLogHostState.Cancelled, document.Hosts[1].State);
        Assert.Equal(PageStatusKind.Attention, document.Status.Current.Kind);
        Assert.StartsWith("EventLogs.Status.StoppedPartial", document.Status.Current.Log.ToString(), StringComparison.Ordinal);
        Assert.Contains(Warnings(document), t => t.StartsWith("Odczyt zatrzymano", StringComparison.Ordinal));
        Assert.DoesNotContain(harness.Connector.Reads, r => r.Query.MaxRecords == 1);
        Assert.True(document.ExportCsvCommand.CanExecute(null));
    }

    [Fact]
    public async Task Stop_DuringTheSecurityLog_SaysNothingAboutWhoLoggedOn()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (harness, document) = await CreateAsync(scenario: false, arrange: h => h.Connector.BeforeRead = async (_, _, token) =>
        {
            started.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
        });

        var run = document.RunAsync();
        await started.Task.WaitAsync(Limit, TestContext.Current.CancellationToken);
        document.Status.CancelCommand.Execute(null);
        await run.WaitAsync(Limit, TestContext.Current.CancellationToken);

        Assert.Equal([Host], harness.Connector.OpenedHosts);
        Assert.Equal(EventLogHostState.Cancelled, document.Hosts[1].State);
        Assert.Empty(document.RareEventRows);
        Assert.Equal("Odczyt zatrzymano, zanim znaleziono sesje. Nie wynika z tego, że nikt się nie logował.", document.SessionsNote);
        Assert.Contains(Warnings(document), t => t.StartsWith("Odczyt zatrzymano", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ASecondRun_ReplacesTheFirst()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var held = 0;
        var (_, document) = await CreateAsync(arrange: h => h.Connector.BeforeRead = async (_, _, token) =>
        {
            if (Interlocked.Exchange(ref held, 1) == 0)
            {
                started.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
            }
        });

        var first = document.RunAsync();
        await started.Task.WaitAsync(Limit, TestContext.Current.CancellationToken);
        var second = document.RunAsync();
        await Task.WhenAll(first, second).WaitAsync(Limit, TestContext.Current.CancellationToken);

        Assert.Equal(6, document.Sessions.Count);
        Assert.Empty(Warnings(document));
        Assert.Equal(PageStatusKind.Idle, document.Status.Current.Kind);
        Assert.All(document.Hosts, h => Assert.Equal(EventLogHostState.Done, h.State));
    }

    [Fact]
    public async Task Filters_NarrowWhatIsShown_AndSayWhenNothingMatches()
    {
        var (_, document) = await CreateAsync();
        await document.RunAsync();
        document.SelectedSession = document.Sessions[1];

        document.OnlyWithoutLogoff = true;
        await EventLogHarness.WaitAsync(() => document.Sessions.Count == 1);
        Assert.Equal(@"WAW-PC001\administrator", Assert.Single(document.Sessions).AccountText);
        Assert.Null(document.SelectedSession);

        document.OnlyWithoutLogoff = false;
        await EventLogHarness.WaitAsync(() => document.Sessions.Count == 6);
        document.SearchText = "krk-lt001";
        await EventLogHarness.WaitAsync(() => document.Sessions.Count == 1);
        Assert.Equal(@"CONTOSO\zofia.zak", document.Sessions[0].AccountText);

        document.SearchText = "nikt taki";
        await EventLogHarness.WaitAsync(() => document.Sessions.Count == 0);
        Assert.Equal("Żadna sesja nie pasuje do filtrów.", document.SessionsNote);
        Assert.False(document.ExportCsvCommand.CanExecute(null));

        var focused = 0;
        document.SearchFocusRequested += (_, _) => focused++;
        document.FocusSearch();
        Assert.Equal(1, focused);
    }

    [Fact]
    public async Task LanguageChange_RebuildsTheTexts()
    {
        var (harness, document) = await CreateAsync();
        await document.RunAsync();
        document.SelectedSession = document.Sessions[1];
        var selected = document.SelectedSession.Session;

        harness.B2.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));
        await EventLogHarness.WaitAsync(() => document.Sessions.Count > 0 && document.Sessions[0].KindText == "at the console");

        Assert.Equal("Logons on WAW-PC001", document.Title);
        Assert.Equal("Sessions: 6, without a logged logoff: 1, logs read: 2 of 2", document.LoadedText);
        Assert.Equal("local", document.Sessions[0].ClientText);
        Assert.Equal(EventLogTimePreset.Last7Days, document.SelectedTimePreset.Value);
        Assert.Contains(document.SelectedTimePreset, document.TimePresetOptions);
        Assert.Same(selected, document.SelectedSession?.Session);
        Assert.Equal("Audit Logon", document.AuditRows[0].SubcategoryText);
        Assert.Contains(document.Notes, n => n.Text.StartsWith("Restarts seen in the range", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CustomRange_IsRead_AndAnEmptyOneIsNot()
    {
        var (harness, document) = await CreateAsync();
        document.SelectedTimePreset = document.TimePresetOptions.Single(o => o.Value == EventLogTimePreset.Custom);
        Assert.True(document.IsCustomTime);
        document.CustomFrom = new DateTime(2030, 1, 2);
        document.CustomTo = new DateTime(2030, 1, 1);

        await document.RunAsync();

        Assert.Equal("Początek przedziału musi być przed jego końcem.", document.Error);
        Assert.Empty(harness.Connector.OpenedHosts);
    }

    [Fact]
    public async Task Csv_HasTheNoteFirst_WhatIsNotCovered_AndProtectsFormulas()
    {
        var (harness, document) = await CreateAsync(arrange: h =>
        {
            h.Connector.FailChannel(Host, Rdp, EventLogAccessError.AccessDenied);
            h.Connector.Add(
                EventLogSamples.ComputerLogon(Host, 500, At(10.5), EventLogSamples.ZofiaZak, "0x99", logonType: 10, ipAddress: "10.1.2.3"),
                EventLogSamples.SessionReconnected(Host, 501, At(10.6), EventLogSamples.ZofiaZak, "0x99", "=1+2", "10.1.2.3"));
        });
        await document.RunAsync();
        document.SearchText = "zofia";
        await EventLogHarness.WaitAsync(() => document.Sessions.Count == 2);
        var path = Path.Combine(Path.GetTempPath(), "admng-test-" + Guid.NewGuid().ToString("N") + ".csv");
        try
        {
            harness.B2.Files.NextSavePath = path;
            await document.ExportCsvCommand.ExecuteAsync(null);

            Assert.StartsWith("Logowania na komputerze WAW-PC001", harness.B2.Files.LastDefaultFileName, StringComparison.Ordinal);
            var text = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
            Assert.StartsWith(harness.B2.Localizer[L.EventLogs.PersonalDataNote], text.TrimStart('﻿').Trim('"'), StringComparison.Ordinal);
            Assert.Contains("Przedział: ", text, StringComparison.Ordinal);
            Assert.Contains("Dziennika pulpitu zdalnego nie odczytano", text, StringComparison.Ordinal);
            Assert.Contains("'=1+2", text, StringComparison.Ordinal);
            Assert.Contains(@"CONTOSO\zofia.zak", text, StringComparison.Ordinal);
            Assert.DoesNotContain("jan.kowalski", text, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task OpenAccount_BySidThroughTheWindowsDc_AndSaysWhenNotFound()
    {
        var (harness, document) = await CreateAsync();
        await document.RunAsync();

        var jan = document.Sessions.Single(s => s.AccountText == @"CONTOSO\jan.kowalski");
        Assert.True(document.OpenAccountCommand.CanExecute(jan));
        await document.OpenAccountCommand.ExecuteAsync(jan);
        Assert.Equal([harness.Company.JanKowalski], harness.B2.Dialogs.PropertiesShown);

        // A local account of the computer (only in the Remote Desktop log, no SID) is not an account of the domain.
        var local = document.Sessions.Single(s => s.AccountText == @"WAW-PC001\administrator");
        Assert.Null(local.Session.Sid);
        document.SelectedSession = local;
        await document.OpenAccountCommand.ExecuteAsync(null);
        Assert.Single(harness.B2.Dialogs.PropertiesShown);
        Assert.Contains(harness.B2.Notifications.Items, n => n.Severity == NotificationSeverity.Warning);
    }

    [Fact]
    public async Task OpenLog_AndRemoteActions_OfTheComputer()
    {
        var (harness, document) = await CreateAsync();
        Assert.True(document.OpenLogCommand.CanExecute(null));
        document.OpenLogCommand.Execute(null);
        var request = Assert.Single(harness.Requests);
        Assert.Equal((EventLogDocumentKind.Reader, harness.Company.Computer1), (request.Kind, request.ComputerDn));

        // The harness's dialogs have no computer windows: not offered.
        Assert.False(document.CanOpenRemoteActions);
        Assert.False(document.RemoteActionsCommand.CanExecute(null));

        var dialogs = new ComputerAwareDialogs(harness.B2.Dialogs);
        var services = harness.B2.Services;
        var withComputers = new EventLogServices(
            new DialogServices(harness.B2.Sessions, services.Localizer, services.Dispatcher, services.Settings, services.Errors, services.Changes,
                services.Time, dialogs, services.Files, services.Clipboard, services.Notifications, services.Coordinator, services.Activities,
                services.Lists, services.Regional),
            new CsvCodec(), harness.Launcher, harness.Connector);
        var other = withComputers.CreateComputerLogons(harness.Company.Computer1, "WAW-PC001");
        Assert.True(other.RemoteActionsCommand.CanExecute(null));
        await other.RemoteActionsCommand.ExecuteAsync(null);
        Assert.Equal([harness.Company.Computer1], dialogs.RemoteWindows);
    }

    [Fact]
    public async Task Disposed_ShowsNothingOfARunningRead()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (_, document) = await CreateAsync(arrange: h => h.Connector.BeforeRead = async (_, _, token) =>
        {
            started.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
        });

        var run = document.RunAsync();
        await started.Task.WaitAsync(Limit, TestContext.Current.CancellationToken);
        document.Dispose();
        await run.WaitAsync(Limit, TestContext.Current.CancellationToken);

        Assert.False(document.HasResult);
        Assert.Empty(document.Sessions);
    }

    [Fact]
    public async Task RowsAndTheDocument_PrintNoValues()
    {
        var (_, document) = await CreateAsync();
        await document.RunAsync();

        var texts = document.Sessions.Select(s => s.ToString()!).Concat(document.Hosts.Select(h => h.ToString())).ToList();

        foreach (var value in new[] { "kowalski", "zofia", "CONTOSO", "waw", "10.", "0x61a00", "S-1-5" })
        {
            Assert.DoesNotContain(texts, t => t.Contains(value, StringComparison.OrdinalIgnoreCase));
        }
    }

    private static ShellViewModel CreateShell(EventLogHarness harness)
    {
        var b2 = harness.B2;
        return new ShellViewModel(
            b2.Lists,
            new NavigationTreeViewModel(b2.Sessions, b2.Settings, b2.Localizer, b2.Dispatcher, b2.Errors, b2.Views, b2.Changes),
            b2.Activities,
            b2.Coordinator,
            b2.Views,
            b2.Dialogs,
            b2.Files,
            b2.Clipboard,
            b2.Notifications,
            new CsvCodec(),
            b2.Regional,
            eventLogs: harness.Services);
    }

    [Fact]
    public async Task Shell_OpensTheLogons_ForTheSelectedOrAPickedComputer_OncePerComputer()
    {
        var (harness, _) = await CreateAsync();
        using var shell = CreateShell(harness);
        Assert.NotNull(shell.CommandPalette.Find("events.computerLogons"));
        Assert.True(shell.OpenComputerLogonsCommand.CanExecute(null));

        harness.B2.Dialogs.PickedObjects.Enqueue([harness.Company.Computer1]);
        await shell.OpenComputerLogonsCommand.ExecuteAsync(null);
        await shell.OpenComputerLogonsCommand.ExecuteAsync(harness.Company.Computer1);
        Assert.True(harness.Launcher.OpenComputerLogons(harness.Company.Computer1, "WAW-PC001"));
        await shell.OpenComputerLogonsCommand.ExecuteAsync(harness.Company.Computer2);

        var documents = shell.Documents.OfType<ComputerLogonsDocumentViewModel>().ToList();
        Assert.Equal([harness.Company.Computer1, harness.Company.Computer2], documents.Select(d => d.ComputerDn));
        Assert.Same(documents[1], shell.SelectedTab);
        await EventLogHarness.WaitAsync(() => documents.All(d => !d.IsLoading) && documents[0].HasResult);
        Assert.Equal(6, documents[0].Sessions.Count);

        await shell.CloseTabCommand.ExecuteAsync(documents[0]);
        Assert.Single(shell.Documents.OfType<ComputerLogonsDocumentViewModel>());
    }

    [Fact]
    public async Task ComputerReview_OpensTheLogonsOfTheSelectedComputer()
    {
        var scenario = await ComputerScenario.CreateAsync();
        var launcher = new EventLogLauncher();
        var factory = new ComputerViewModelFactory(scenario.Services, scenario.Harness.Engines, scenario.Harness.Views, new WindowsReleaseCatalog(),
            scenario.Actions, scenario.Harness.AuditLog, scenario.Harness.PowerShell, new ServerConnector(scenario.Harness), scenario.Resolver,
            scenario.Remote, scenario.Ping, launcher);
        using var review = factory.CreateReview();
        await review.InitializeAsync();
        await review.RunCommand.ExecuteAsync(null);
        var row = review.Items[0];
        review.SelectedItems = new[] { row };
        Assert.False(review.IsLogonsAvailable);
        Assert.False(review.ShowLogonsCommand.CanExecute(null));

        var requests = new List<EventLogDocumentRequest>();
        launcher.Requested += (_, request) => requests.Add(request);
        review.SelectedItems = new[] { row };
        Assert.True(review.IsLogonsAvailable);
        Assert.True(review.ShowLogonsCommand.CanExecute(null));
        review.ShowLogonsCommand.Execute(null);

        var request = Assert.Single(requests);
        Assert.Equal((EventLogDocumentKind.ComputerLogons, row.Dn, row.Name), (request.Kind, request.ComputerDn, request.Name));

        review.SelectedItems = new[] { row, review.Items[1] };
        Assert.False(review.ShowLogonsCommand.CanExecute(null));

        // A window without the event log documents does not offer it.
        using var plain = scenario.Factory.CreateReview();
        Assert.False(plain.IsLogonsAvailable);
    }
}
