using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Csv;
using AdMng.Core.EventLogs;
using AdMng.Core.EventLogs.Analysis;
using AdMng.Presentation.EventLogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Services;
using AdMng.Presentation.Shell;
using AdMng.Testing.EventLogs;

namespace AdMng.Presentation.Tests.EventLogs;

/// <summary>
/// "Historia z dzienników DC" (track E2, docs/dev/e2-dc-history.md): the changes and logons of Jan Kowalski and the changes
/// of a group, read on both DCs of the harness (dc01 = PDC emulator and the window's DC), pl-PL unless a test says
/// otherwise. Both DCs' logs cover the range unless a test says otherwise.
/// </summary>
public class DcHistoryDocumentTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private const string Jan = EventLogSamples.JanKowalski;

    private static DateTimeOffset At(int minutes) => EventLogSamples.Morning.AddMinutes(minutes);

    private static async Task<string> SidOfAsync(EventLogHarness harness, string dn)
    {
        var obj = await harness.Session.GetAsync(dn, [Attr.ObjectSid], CancellationToken.None);
        return Assert.IsType<string>(obj!.ObjectSid);
    }

    /// <summary>Seven changes and five logons of Jan (and a service ticket), one change and one logon of somebody else.</summary>
    private static async Task<IReadOnlyList<EventLogRecord>> UserRecordsAsync(EventLogHarness harness)
    {
        var jan = harness.Company.JanKowalski;
        var sid = EventLogSamples.Sid(Jan);
        var groupSid = await SidOfAsync(harness, harness.Company.GroupIt);
        return
        [
            EventLogSamples.UserCreated(EventLogSamples.Dc01, 101, At(1), Jan),
            EventLogSamples.PasswordReset(EventLogSamples.Dc02, 102, At(10), Jan),
            EventLogSamples.PasswordChanged(EventLogSamples.Dc01, 103, At(12), Jan, success: false),
            EventLogSamples.AccountLockedOut(EventLogSamples.Dc01, 104, At(20), Jan, EventLogSamples.WawPc001),
            EventLogSamples.AccountUnlocked(EventLogSamples.Dc01, 105, At(25), Jan),
            EventLogSamples.AccountRenamed(EventLogSamples.Dc02, 106, At(30), Jan, "j.kowalski", Jan),
            EventLogSamples.GroupMemberChanged(EventLogSamples.Dc02, 4728, 107, At(35), "GG_IT", groupSid, jan, sid),
            EventLogSamples.PasswordReset(EventLogSamples.Dc01, 108, At(36), EventLogSamples.ZofiaZak),
            EventLogSamples.LogonSucceeded(EventLogSamples.Dc01, 201, At(40), Jan, EventLogSamples.WawPc001Ip, EventLogSamples.WawPc001),
            EventLogSamples.TicketGranted(EventLogSamples.Dc02, 202, At(41), Jan, EventLogSamples.WawPc001Ip),
            EventLogSamples.KerberosPreAuthFailed(EventLogSamples.Dc01, 203, At(42), Jan, EventLogSamples.WawPc002Ip),
            EventLogSamples.CredentialValidation(EventLogSamples.Dc02, 204, At(43), Jan, EventLogSamples.WawPc001),
            EventLogSamples.LogonFailed(EventLogSamples.Dc01, 205, At(44), Jan, EventLogSamples.WawPc001Ip, EventLogSamples.WawPc001),
            EventLogSamples.ServiceTicket(EventLogSamples.Dc02, 206, At(45), Jan, "cifs/SRV-PLIKI01", EventLogSamples.WawPc001Ip),
            EventLogSamples.TicketGranted(EventLogSamples.Dc02, 207, At(46), EventLogSamples.ZofiaZak, EventLogSamples.KrkLt001Ip),
        ];
    }

    /// <summary>Both logs reach two days back.</summary>
    private static void CoverBoth(EventLogHarness harness)
    {
        var now = harness.B2.Time.GetUtcNow();
        foreach (var host in new[] { EventLogHarness.Dc01, EventLogHarness.Dc02 })
        {
            harness.Connector.SetCoverage(host, "Security", new EventLogCoverage
            {
                Host = host,
                Channel = "Security",
                Oldest = now.AddDays(-10),
                Newest = now,
                RecordCount = 100,
                Mode = EventLogMode.Circular,
            });
        }
    }

    private static async Task<(EventLogHarness Harness, DcHistoryDocumentViewModel Document)> CreateAsync(
        string culture = "pl-PL", Func<EventLogHarness, string>? subject = null, Action<EventLogHarness>? arrange = null)
    {
        var harness = await EventLogHarness.CreateAsync(culture);
        harness.Connector.Add(await UserRecordsAsync(harness));
        CoverBoth(harness);
        harness.Lookup.Names[EventLogSamples.WawPc001Ip] = "waw-pc001.contoso.test";
        arrange?.Invoke(harness);
        var document = harness.Services.CreateHistory(subject?.Invoke(harness) ?? harness.Company.JanKowalski, null);
        return (harness, document);
    }

    private static Task WaitForNamesAsync(DcHistoryDocumentViewModel document) =>
        EventLogHarness.WaitAsync(() => !document.IsResolvingNames && document.Sources.Any(s => s.HostName is not null));

    private static IEnumerable<string> Warnings(DcHistoryDocumentViewModel document) => document.Notes.Where(n => n.IsWarning).Select(n => n.Text);

    [Fact]
    public async Task User_ShowsTheChanges_AndTheLogons_OfBothDcs_NewestFirst()
    {
        var (harness, document) = await CreateAsync();
        Assert.Equal((PageStatusKind.Idle, "Wybierz Sprawdź, aby odczytać dzienniki Zabezpieczenia wszystkich kontrolerów domeny."),
            (document.Status.Current.Kind, document.Status.Current.Message));
        Assert.Equal(ObjectIcon.Query, document.Icon);

        await document.RunAsync();

        Assert.Null(document.Error);
        Assert.Equal("Historia z dzienników DC – Jan Kowalski", document.Title);
        Assert.False(document.IsGroup);
        Assert.Equal(ObjectIcon.User, document.Icon);
        Assert.Equal(
            ["Dodano do grupy", "Zmieniono nazwę logowania", "Odblokowano konto", "Zablokowano konto", "Nieudana zmiana hasła", "Zresetowano hasło", "Utworzono konto"],
            document.Changes.Select(c => c.KindText));
        Assert.Equal("j.kowalski → jan.kowalski", document.Changes[1].DetailsText);
        Assert.Equal("z komputera WAW-PC001", document.Changes[3].DetailsText);
        Assert.Equal("CONTOSO\\zofia.zak", document.Changes[5].ActorText);
        Assert.Equal("dc02", document.Changes[5].DcText);
        Assert.True(document.Changes[4].IsFailure);
        Assert.Equal("CONTOSO\\GG_IT", document.Changes[0].TargetText);
        Assert.Equal(["Logowanie na kontrolerze", "Sprawdzenie NTLM", "Wstępne uwierzytelnianie Kerberos", "Bilet Kerberos", "Logowanie na kontrolerze"],
            document.Logons.Select(l => l.MethodText));
        Assert.Equal([true, true, true, false, false], document.Logons.Select(l => l.IsFailure));
        Assert.Equal("0xC000006A – złe hasło", document.Logons[0].CodeText);
        Assert.Equal("3 – sieciowe (folder udostępniony, IIS …)", document.Logons[0].LogonTypeText);

        var address = Assert.Single(document.Sources, s => s.Value == EventLogSamples.WawPc001Ip);
        Assert.Equal(("2", "1"), (address.SuccessesText, address.FailuresText));
        Assert.Contains(document.Sources, s => s.Value == EventLogSamples.WawPc001 && s.FailuresText == "1");

        Assert.Equal("Zmiany: 7, logowania: 5 (nieudane: 3), odczytane kontrolery domeny: 2 z 2", document.LoadedText);
        Assert.Equal((PageStatusKind.Idle, document.LoadedText), (document.Status.Current.Kind, document.Status.Current.Message));
        Assert.Equal((string.Empty, string.Empty), (document.ChangesNote, document.LogonsNote));
        Assert.Empty(Warnings(document));
        Assert.Contains(document.Notes, n => n.Text.StartsWith("Kontroler domeny zapisuje te zdarzenia tylko przy włączonej", StringComparison.Ordinal));
        Assert.Contains(document.Notes, n => n.Text.StartsWith("To, jak daleko wstecz", StringComparison.Ordinal));
        Assert.DoesNotContain(document.Notes, n => n.Text.Contains("4769", StringComparison.Ordinal));

        Assert.All(document.Hosts, h => Assert.Equal(EventLogHostState.Done, h.State));
        // Four changes and three logons on dc01: the source rows count both passes.
        Assert.Equal(7, document.Hosts.Single(h => h.Host == EventLogHarness.Dc01).Records);
        Assert.All(harness.Connector.Reads, r => Assert.Equal("Security", r.Query.Channel));
        Assert.DoesNotContain(harness.Connector.Reads, r => r.Query.EventIds.Contains(4769));
    }

    [Fact]
    public async Task User_EvidenceSaysSeenOrCannotTell_ForChanges_AndProbablyNotAudited_OnlyForLogonsAfterAProbe()
    {
        var (harness, document) = await CreateAsync();

        await document.RunAsync();

        var dc01Groups = Assert.Single(document.ChangeAuditRows, r => r.Host == EventLogHarness.Dc01 && r.Evidence.Subcategory.Id == "SecurityGroupManagement");
        Assert.False(dc01Groups.IsSeen);
        Assert.Equal("brak zdarzeń w przedziale – nie da się stwierdzić, czy jest inspekcjonowana", dc01Groups.StateText);
        Assert.True(Assert.Single(document.ChangeAuditRows, r => r.Host == EventLogHarness.Dc02 && r.Evidence.Subcategory.Id == "SecurityGroupManagement").IsSeen);
        Assert.All(document.ChangeAuditRows, r => Assert.DoesNotContain("nie jest inspekcjonowane", r.StateText, StringComparison.Ordinal));
        Assert.Equal("4728, 4729, 4732, 4733, 4756, 4757", dc01Groups.EventsText);

        var missing = Assert.Single(document.LogonAuditRows, a => a.Host == EventLogHarness.Dc02 && a.Entry.Requirement.EventId == 4624);
        Assert.Equal(AuditEvidenceState.NotSeenWhileCovered, missing.State);
        Assert.Contains(document.LogonAuditRows, a => a.Host == EventLogHarness.Dc01 && a.Entry.Requirement.EventId == 4624 && a.State == AuditEvidenceState.Seen);
        Assert.DoesNotContain(document.LogonAuditRows, a => a.Entry.Requirement.EventId == 4769);
        Assert.Contains(harness.Connector.Reads, r => r.Query.MaxRecords == 1 && r.Query.Data.Count == 0);

        await document.ShowInModelCommand.ExecuteAsync(missing);
        Assert.Single(harness.GroupPolicyRequests);
    }

    [Fact]
    public async Task User_AddressesAreNamedByDns_AfterTheRows_NotLocalOnes()
    {
        var (harness, document) = await CreateAsync(arrange: h => h.Connector.Add(
            EventLogSamples.LogonSucceeded(EventLogSamples.Dc01, 300, At(50), Jan, "127.0.0.1", null)));

        await document.RunAsync();
        await WaitForNamesAsync(document);

        Assert.Equal("waw-pc001.contoso.test", Assert.Single(document.Sources, s => s.Value == EventLogSamples.WawPc001Ip).HostName);
        Assert.All(document.Logons.Where(l => l.AddressText == EventLogSamples.WawPc001Ip), l => Assert.Equal("waw-pc001.contoso.test", l.HostName));
        Assert.Equal([EventLogSamples.WawPc001Ip, EventLogSamples.WawPc002Ip], harness.Lookup.Asked.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task User_LooksUpAtMostSixtyFourAddresses()
    {
        var (harness, document) = await CreateAsync(arrange: h => h.Connector.Add(Enumerable.Range(1, 80).Select(i =>
            EventLogSamples.KerberosPreAuthFailed(EventLogSamples.Dc01, 1_000 + i, At(60), Jan, string.Create(CultureInfo.InvariantCulture, $"10.50.0.{i}")))));

        await document.RunAsync();
        await EventLogHarness.WaitAsync(() => !document.IsResolvingNames && harness.Lookup.Asked.Count >= DcHistoryDocumentViewModel.MaxNameLookups);

        Assert.Equal(DcHistoryDocumentViewModel.MaxNameLookups, harness.Lookup.Asked.Count);
    }

    [Fact]
    public async Task ServiceTickets_AreReadOnlyWhenAsked()
    {
        var (harness, document) = await CreateAsync();
        document.IncludeServiceTickets = true;

        await document.RunAsync();

        Assert.Contains(harness.Connector.Reads, r => r.Query.EventIds.Contains(4769));
        var ticket = Assert.Single(document.Logons, l => l.EventIdText == "4769");
        Assert.Equal(("Bilet usługi", "cifs/SRV-PLIKI01"), (ticket.MethodText, ticket.ServiceText));
        Assert.Contains(document.Notes, n => n.Text.Contains("4769", StringComparison.Ordinal));
        Assert.Contains(document.LogonAuditRows, a => a.Entry.Requirement.EventId == 4769);
    }

    [Fact]
    public async Task Group_ShowsOnlyTheMembershipChanges_AndOpensAMemberByItsSid()
    {
        var harness = await EventLogHarness.CreateAsync();
        CoverBoth(harness);
        var jan = harness.Company.JanKowalski;
        var lukasz = harness.Company.LukaszWisniewski;
        var groupSid = await SidOfAsync(harness, harness.Company.GroupIt);
        var lukaszSid = await SidOfAsync(harness, lukasz);
        harness.Connector.Add(
            EventLogSamples.GroupMemberChanged(EventLogSamples.Dc01, 4728, 1, At(10), "GG_IT", groupSid, jan, EventLogSamples.Sid(Jan)),
            EventLogSamples.GroupMemberChanged(EventLogSamples.Dc02, 4729, 2, At(20), "GG_IT", groupSid, lukasz, lukaszSid),
            EventLogSamples.GroupMemberChanged(EventLogSamples.Dc02, 4732, 3, At(30), "DL_Wszyscy", "S-1-5-21-1-2-3-9999", jan, EventLogSamples.Sid(Jan)),
            EventLogSamples.GroupMemberChanged(EventLogSamples.Dc02, 4728, 4, At(40), "GG_IT", groupSid, null, "S-1-5-21-1-2-3-4444"));
        var document = harness.Services.CreateHistory(harness.Company.GroupIt, null);

        await document.RunAsync();

        Assert.True(document.IsGroup);
        Assert.Equal(ObjectIcon.Group, document.Icon);
        Assert.Equal(["Dodano członka", "Usunięto członka", "Dodano członka"], document.Changes.Select(c => c.KindText));
        Assert.Equal(["S-1-5-21-1-2-3-4444", "Łukasz Wiśniewski", "Jan Kowalski"], document.Changes.Select(c => c.MemberText));
        Assert.Equal("Zmiany członków: 3, odczytane kontrolery domeny: 2 z 2", document.LoadedText);
        Assert.Empty(document.Logons);
        Assert.Equal(string.Empty, document.LogonsNote);
        Assert.Empty(document.LogonAuditRows);
        Assert.Equal(["DistributionGroupManagement", "SecurityGroupManagement"],
            document.ChangeAuditRows.Select(r => r.Evidence.Subcategory.Id).Distinct().Order(StringComparer.Ordinal));
        Assert.DoesNotContain(harness.Connector.Reads, r => r.Query.EventIds.Contains(4624) || r.Query.EventIds.Contains(4776));
        Assert.DoesNotContain(document.Notes, n => n.Text.Contains("4624", StringComparison.Ordinal));

        Assert.True(document.OpenMemberCommand.CanExecute(document.Changes[1]));
        await document.OpenMemberCommand.ExecuteAsync(document.Changes[1]);
        Assert.Equal([lukasz], harness.B2.Dialogs.PropertiesShown);

        await document.OpenMemberCommand.ExecuteAsync(document.Changes[0]);
        Assert.Single(harness.B2.Dialogs.PropertiesShown);
        Assert.Contains(harness.B2.Notifications.Items, n => n.Severity == NotificationSeverity.Warning);

        await document.OpenObjectCommand.ExecuteAsync(null);
        Assert.Equal(harness.Company.GroupIt, harness.B2.Dialogs.PropertiesShown[^1]);
    }

    [Fact]
    public async Task ADeniedDc_IsNotReadTwice_AndTheGapIsSaid()
    {
        var (harness, document) = await CreateAsync(arrange: h => h.Connector.FailHost(EventLogHarness.Dc02, EventLogAccessError.AccessDenied));

        await document.RunAsync();

        Assert.Single(harness.Connector.OpenedHosts, h => string.Equals(h, EventLogHarness.Dc02, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(["Odblokowano konto", "Zablokowano konto", "Nieudana zmiana hasła", "Utworzono konto"], document.Changes.Select(c => c.KindText));
        Assert.Equal("Zmiany: 4, logowania: 3 (nieudane: 2), odczytane kontrolery domeny: 1 z 2", document.LoadedText);
        Assert.Contains(Warnings(document), t => t.StartsWith("Kontrolery domeny, których nie odczytano w całości: 1 z 2", StringComparison.Ordinal));
        Assert.Equal(PageStatusKind.Attention, document.Status.Current.Kind);
        Assert.True(document.Hosts.Single(h => h.Host == EventLogHarness.Dc02).HasFailed);
        Assert.DoesNotContain(document.ChangeAuditRows, r => r.Host == EventLogHarness.Dc02);
        Assert.DoesNotContain(document.LogonAuditRows, r => r.Host == EventLogHarness.Dc02);
    }

    [Fact]
    public async Task NoDcRead_SaysNothingAboutWhatHappened()
    {
        var (harness, document) = await CreateAsync(arrange: h => h.Connector
            .FailHost(EventLogHarness.Dc01, EventLogAccessError.AccessDenied)
            .FailHost(EventLogHarness.Dc02, EventLogAccessError.RpcUnavailable));

        await document.RunAsync();

        Assert.Empty(document.Changes);
        Assert.Empty(document.Logons);
        Assert.Equal("W tym, co udało się odczytać (kontrolery domeny: 0 z 2), nie znaleziono zdarzeń zmian. Odczyt jest niepełny, więc nie wynika z tego, że nic się nie zmieniło.",
            document.ChangesNote);
        Assert.Equal("Logowań nie odczytano.", document.LogonsNote);
        Assert.Equal("Zmiany: 0, logowań nie odczytano, odczytane kontrolery domeny: 0 z 2", document.LoadedText);
        Assert.Empty(document.LogonAuditRows);
        Assert.False(document.ExportChangesCsvCommand.CanExecute(null));
        Assert.False(document.ExportLogonsCsvCommand.CanExecute(null));
        Assert.DoesNotContain(harness.Connector.Reads, r => r.Query.EventIds.Contains(4624));
    }

    [Fact]
    public async Task AShortLog_IsSaid_AndAnEmptyListIsNotAFact()
    {
        var (_, document) = await CreateAsync(subject: h => h.Company.PawelLewandowski);

        await document.RunAsync();

        Assert.Equal("Na odczytanych kontrolerach domeny (2 z 2) nie znaleziono zdarzeń zmian. Zmiana bez inspekcji albo już nadpisana w dzienniku nie zostawia zdarzenia.",
            document.ChangesNote);
        Assert.StartsWith("Na odczytanych kontrolerach domeny (2 z 2) nie znaleziono zdarzeń logowania.", document.LogonsNote, StringComparison.Ordinal);
        Assert.Empty(Warnings(document));

        var (_, shorter) = await CreateAsync(subject: h => h.Company.PawelLewandowski, arrange: h => h.Connector.SetCoverage(EventLogHarness.Dc02, "Security",
            new EventLogCoverage
            {
                Host = EventLogHarness.Dc02,
                Channel = "Security",
                Oldest = h.B2.Time.GetUtcNow().AddHours(-1),
                RecordCount = 3,
                Mode = EventLogMode.Circular,
            }));

        await shorter.RunAsync();

        Assert.Contains("Odczyt jest niepełny", shorter.ChangesNote, StringComparison.Ordinal);
        Assert.Contains("Odczyt jest niepełny", shorter.LogonsNote, StringComparison.Ordinal);
        Assert.Contains(Warnings(shorter), t => t.Contains("nie daje pewności, że obejmuje cały przedział: 1.", StringComparison.Ordinal));
        Assert.True(shorter.Hosts.Single(h => h.Host == EventLogHarness.Dc02).HasWarning);
    }

    [Fact]
    public async Task Stop_DuringTheLogons_KeepsTheChanges_AndWhatWasRead_AndSaysItIsPartial()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (harness, document) = await CreateAsync(arrange: h => h.Connector.BeforeRead = async (host, query, token) =>
        {
            if (query.EventIds.Contains(4624) && string.Equals(host, EventLogHarness.Dc02, StringComparison.OrdinalIgnoreCase))
            {
                started.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
            }
        });

        var run = document.RunAsync();
        await started.Task.WaitAsync(Limit, TestContext.Current.CancellationToken);
        await EventLogHarness.WaitAsync(() => document.Hosts.Single(h => h.Host == EventLogHarness.Dc01).State == EventLogHostState.Done);

        // The changes are there while the logons are read.
        Assert.Equal(7, document.Changes.Count);
        Assert.Equal("Odczytywanie logowań…", document.LogonsNote);
        Assert.True(document.IsLoading);

        document.Status.CancelCommand.Execute(null);
        await run.WaitAsync(Limit, TestContext.Current.CancellationToken);

        Assert.Equal(7, document.Changes.Count);
        Assert.Equal(["4625", "4771", "4624"], document.Logons.Select(l => l.EventIdText));
        Assert.Equal(PageStatusKind.Attention, document.Status.Current.Kind);
        Assert.StartsWith("EventLogs.Status.StoppedPartial", document.Status.Current.Log.ToString(), StringComparison.Ordinal);
        Assert.Contains(Warnings(document), t => t.StartsWith("Odczyt zatrzymano", StringComparison.Ordinal));
        Assert.Contains("1 z 2", document.LoadedText, StringComparison.Ordinal);
        Assert.DoesNotContain(harness.Connector.Reads, r => r.Query.MaxRecords == 1);
        Assert.True(document.ExportLogonsCsvCommand.CanExecute(null));
    }

    [Fact]
    public async Task Stop_DuringTheChanges_SaysTheLogonsWereNotRead()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (harness, document) = await CreateAsync(arrange: h => h.Connector.BeforeRead = async (host, _, token) =>
        {
            if (string.Equals(host, EventLogHarness.Dc02, StringComparison.OrdinalIgnoreCase))
            {
                started.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
            }
        });

        var run = document.RunAsync();
        await started.Task.WaitAsync(Limit, TestContext.Current.CancellationToken);
        await EventLogHarness.WaitAsync(() => document.Hosts.Single(h => h.Host == EventLogHarness.Dc01).State == EventLogHostState.Done);
        document.Status.CancelCommand.Execute(null);
        await run.WaitAsync(Limit, TestContext.Current.CancellationToken);

        Assert.Equal(4, document.Changes.Count);
        Assert.Equal("Logowań nie odczytano.", document.LogonsNote);
        Assert.DoesNotContain(harness.Connector.Reads, r => r.Query.EventIds.Contains(4624));
        Assert.Contains(Warnings(document), t => t.StartsWith("Odczyt zatrzymano", StringComparison.Ordinal));
        Assert.Equal(PageStatusKind.Attention, document.Status.Current.Kind);
    }

    /// <summary>Holds the first read of 4624 (the logon pass) until its run is cancelled.</summary>
    private static Action<EventLogHarness> HoldTheLogons(TaskCompletionSource started)
    {
        var held = 0;
        return h => h.Connector.BeforeRead = async (_, query, token) =>
        {
            if (query.EventIds.Contains(4624) && Interlocked.Exchange(ref held, 1) == 0)
            {
                started.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
            }
        };
    }

    private const string ChangesOnly = "Zmiany: 7, logowań nie odczytano, odczytane kontrolery domeny: 2 z 2";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARunGivenUpDuringTheLogons_KeepsTheChanges_AndSaysTheLogonsWereNotRead(bool disconnect)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (harness, document) = await CreateAsync(arrange: HoldTheLogons(started));
        var run = document.RunAsync();
        await started.Task.WaitAsync(Limit, TestContext.Current.CancellationToken);
        Assert.Equal("Odczytywanie logowań…", document.LogonsNote);

        // Not "Stop": the window's DC changes, or the window is disconnected.
        if (disconnect)
        {
            await harness.B2.Sessions.DisconnectAsync();
        }
        else
        {
            await harness.B2.Sessions.SwitchDomainControllerAsync(EventLogHarness.Dc02, null, TestContext.Current.CancellationToken);
        }

        await run.WaitAsync(Limit, TestContext.Current.CancellationToken);

        Assert.False(document.IsLoading);
        Assert.Equal(7, document.Changes.Count);
        Assert.Empty(document.Logons);
        Assert.Equal("Logowań nie odczytano.", document.LogonsNote);
        Assert.Equal(ChangesOnly, document.LoadedText);
        Assert.Equal(disconnect ? (PageStatusKind.Error, "Brak połączenia z domeną.") : (PageStatusKind.Idle, ChangesOnly),
            (document.Status.Current.Kind, document.Status.Current.Message));
    }

    [Fact]
    public async Task ANewerRunThatEndsEarly_LeavesTheLogonsSaidAsNotRead()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (harness, document) = await CreateAsync(arrange: HoldTheLogons(started));
        var first = document.RunAsync();
        await started.Task.WaitAsync(Limit, TestContext.Current.CancellationToken);
        document.SelectedTimePreset = document.TimePresetOptions.Single(o => o.Value == EventLogTimePreset.Custom);
        document.CustomFrom = new DateTime(2026, 11, 5);
        document.CustomTo = new DateTime(2026, 11, 4);

        await document.RefreshAsync();
        await first.WaitAsync(Limit, TestContext.Current.CancellationToken);

        Assert.False(document.IsLoading);
        Assert.Equal(harness.B2.Localizer[L.EventLogs.InvalidRange], document.Error);
        Assert.Equal(7, document.Changes.Count);
        Assert.Equal("Logowań nie odczytano.", document.LogonsNote);
        Assert.Equal(ChangesOnly, document.LoadedText);
    }

    [Fact]
    public async Task ANewerRun_IsNotOverwrittenByTheOlderOne()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var held = 0;
        var (_, document) = await CreateAsync(arrange: h => h.Connector.BeforeRead = async (_, query, token) =>
        {
            if (query.EventIds.Contains(4624) && Interlocked.Exchange(ref held, 1) == 0)
            {
                started.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
            }
        });

        var first = document.RunAsync();
        await started.Task.WaitAsync(Limit, TestContext.Current.CancellationToken);
        var second = document.RunAsync();
        await Task.WhenAll(first, second).WaitAsync(Limit, TestContext.Current.CancellationToken);

        Assert.Equal((7, 5), (document.Changes.Count, document.Logons.Count));
        Assert.Empty(Warnings(document));
        Assert.Equal(PageStatusKind.Idle, document.Status.Current.Kind);
        Assert.All(document.Hosts, h => Assert.Equal(EventLogHostState.Done, h.State));
    }

    [Fact]
    public async Task Filters_NarrowWhatIsShown_AndSayWhenNothingMatches()
    {
        var (_, document) = await CreateAsync();
        await document.RunAsync();

        document.SelectedResult = document.ResultOptions.Single(o => o.Value == HistoryResultFilter.Failure);
        Assert.Equal(["4625", "4776", "4771"], document.Logons.Select(l => l.EventIdText));
        Assert.All(document.Sources, s => Assert.NotEqual("0", s.FailuresText));
        Assert.Equal(7, document.Changes.Count);

        document.SearchText = EventLogSamples.WawPc002Ip;
        await EventLogHarness.WaitAsync(() => document.Logons.Count == 1);
        Assert.Equal("4771", document.Logons[0].EventIdText);
        await EventLogHarness.WaitAsync(() => document.Changes.Count == 0);
        Assert.Equal("Żaden wiersz nie pasuje do filtrów.", document.ChangesNote);

        document.SearchText = string.Empty;
        document.SelectedResult = document.ResultOptions[0];
        await EventLogHarness.WaitAsync(() => document.Changes.Count == 7 && document.Logons.Count == 5);
        Assert.Equal(string.Empty, document.ChangesNote);

        Assert.IsAssignableFrom<ISearchableDocument>(document);
        var focused = 0;
        document.SearchFocusRequested += (_, _) => focused++;
        document.FocusSearch();
        Assert.Equal(1, focused);
    }

    [Fact]
    public async Task LanguageChange_KeepsTheChoices_AndRewritesTheTexts()
    {
        var (harness, document) = await CreateAsync();
        document.SelectedTimePreset = document.TimePresetOptions.Single(o => o.Value == EventLogTimePreset.Last7Days);
        document.IncludeServiceTickets = true;
        await document.RunAsync();
        document.SelectedResult = document.ResultOptions.Single(o => o.Value == HistoryResultFilter.Success);
        var raised = new List<string?>();
        document.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        harness.B2.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));
        await EventLogHarness.WaitAsync(() => document.Changes.Any(c => c.KindText == "Account created"));

        Assert.Equal(EventLogTimePreset.Last7Days, document.SelectedTimePreset.Value);
        Assert.Equal("Last 7 days", document.SelectedTimePreset.Text);
        Assert.Equal(HistoryResultFilter.Success, document.SelectedResult.Value);
        Assert.Equal("Successful", document.SelectedResult.Text);
        Assert.True(document.IncludeServiceTickets);
        Assert.Contains(nameof(document.SelectedTimePreset), raised);
        Assert.Contains(nameof(document.SelectedResult), raised);
        Assert.Equal("DC log history – Jan Kowalski", document.Title);
        await EventLogHarness.WaitAsync(() => document.Logons.All(l => !l.IsFailure) && document.Logons.Count == 3);
        Assert.StartsWith("Changes: 7, logons: 6 (failed: 3)", document.LoadedText, StringComparison.Ordinal);
        Assert.Contains(document.Notes, n => n.Text.StartsWith("How far back", StringComparison.Ordinal));
        Assert.All(document.LogonAuditRows, a => Assert.DoesNotContain("EvtLog.", a.StateText, StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheCsvFiles_CarryThePersonalDataNote_AndTheRowsShown()
    {
        var (harness, document) = await CreateAsync();
        await document.RunAsync();
        document.SelectedResult = document.ResultOptions.Single(o => o.Value == HistoryResultFilter.Failure);
        var changes = Path.Combine(Path.GetTempPath(), "admng-test-" + Guid.NewGuid().ToString("N") + ".csv");
        var logons = Path.Combine(Path.GetTempPath(), "admng-test-" + Guid.NewGuid().ToString("N") + ".csv");
        try
        {
            harness.B2.Files.NextSavePath = changes;
            await document.ExportChangesCsvCommand.ExecuteAsync(null);
            Assert.StartsWith("Historia z dzienników DC", harness.B2.Files.LastDefaultFileName, StringComparison.Ordinal);
            var changesText = await File.ReadAllTextAsync(changes, TestContext.Current.CancellationToken);
            Assert.StartsWith(harness.B2.Localizer[L.EventLogs.PersonalDataNote], changesText.TrimStart('﻿').Trim('"'), StringComparison.Ordinal);
            Assert.Contains("Zresetowano hasło", changesText, StringComparison.Ordinal);
            Assert.Contains("dc02.contoso.test", changesText, StringComparison.Ordinal);

            harness.B2.Files.NextSavePath = logons;
            await document.ExportLogonsCsvCommand.ExecuteAsync(null);
            var logonsText = await File.ReadAllTextAsync(logons, TestContext.Current.CancellationToken);
            Assert.StartsWith(harness.B2.Localizer[L.EventLogs.PersonalDataNote], logonsText.TrimStart('﻿').Trim('"'), StringComparison.Ordinal);
            Assert.Contains("Sprawdzenie NTLM", logonsText, StringComparison.Ordinal);
            Assert.DoesNotContain("Bilet Kerberos", logonsText, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(changes);
            File.Delete(logons);
        }
    }

    [Fact]
    public async Task WhatIsNotAUserOrGroup_IsSaid_AndSoIsAWrongRange()
    {
        var (_, computer) = await CreateAsync(subject: h => h.Company.Computer1);
        await computer.RunAsync();
        Assert.Equal("Historię można odczytać tylko dla użytkowników i grup.", computer.Error);
        Assert.Equal(PageStatusKind.Error, computer.Status.Current.Kind);
        Assert.False(computer.HasResult);

        var (_, missing) = await CreateAsync(subject: h => $"CN=Nie Ma,{h.Company.EmployeesOu}");
        await missing.RunAsync();
        Assert.Equal("Obiekt już nie istnieje.", missing.Error);

        var (harness, document) = await CreateAsync();
        document.SelectedTimePreset = document.TimePresetOptions.Single(o => o.Value == EventLogTimePreset.Custom);
        Assert.True(document.IsCustomTime);
        document.CustomFrom = new DateTime(2026, 11, 5);
        document.CustomTo = new DateTime(2026, 11, 4);
        await document.RunAsync();
        Assert.Equal(harness.B2.Localizer[L.EventLogs.InvalidRange], document.Error);
        Assert.Empty(harness.Connector.OpenedHosts);
    }

    [Fact]
    public async Task ACustomRange_IsReadWithItsWholeLastDay()
    {
        var (harness, document) = await CreateAsync();
        document.SelectedTimePreset = document.TimePresetOptions.Single(o => o.Value == EventLogTimePreset.Custom);
        document.CustomFrom = new DateTime(2026, 11, 3);
        document.CustomTo = new DateTime(2026, 11, 3);

        await document.RunAsync();

        Assert.Equal(7, document.Changes.Count);
        var read = harness.Connector.Reads[0].Query;
        Assert.Equal(new DateTimeOffset(2026, 11, 3, 0, 0, 0, TimeSpan.Zero), read.From);
        Assert.Equal(harness.B2.Time.GetUtcNow(), read.To);
    }

    [Fact]
    public async Task TheStatusLogs_CarryNoDirectoryValues()
    {
        var (_, document) = await CreateAsync();
        var logs = new List<string>();
        document.Status.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PageStatusHolder.Current))
            {
                logs.Add(document.Status.Current.ToString());
            }
        };

        await document.RunAsync();

        Assert.NotEmpty(logs);
        Assert.Contains("Working: EvtHist.Running", logs);
        Assert.DoesNotContain(logs, log => log.Contains("kowalski", StringComparison.OrdinalIgnoreCase) || log.Contains("contoso", StringComparison.OrdinalIgnoreCase)
            || log.Contains("dc0", StringComparison.OrdinalIgnoreCase));
        Assert.All(document.Changes, c => Assert.DoesNotContain("kowalski", c.ToString(), StringComparison.OrdinalIgnoreCase));
        Assert.All(document.Logons, l => Assert.DoesNotContain("10.10.", l.ToString(), StringComparison.Ordinal));
        Assert.All(document.Sources, s => Assert.DoesNotContain("10.10.", s.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheDocument_DisposedDuringARead_ShowsNothing()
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
        Assert.Empty(document.Changes);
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
    public async Task Shell_OpensTheHistory_ForTheSelectedOrAPickedUserOrGroup_OncePerObject()
    {
        var harness = await EventLogHarness.CreateAsync();
        using var shell = CreateShell(harness);
        Assert.NotNull(shell.CommandPalette.Find("events.history"));
        Assert.True(shell.OpenHistoryCommand.CanExecute(null));

        harness.B2.Dialogs.PickedObjects.Enqueue([harness.Company.GroupIt]);
        await shell.OpenHistoryCommand.ExecuteAsync(null);
        await shell.OpenHistoryCommand.ExecuteAsync(harness.Company.GroupIt);
        await shell.OpenHistoryCommand.ExecuteAsync(harness.Company.JanKowalski);
        Assert.True(harness.Launcher.OpenHistory(harness.Company.JanKowalski, "Jan Kowalski"));

        var documents = shell.Documents.OfType<DcHistoryDocumentViewModel>().ToList();
        Assert.Equal([harness.Company.GroupIt, harness.Company.JanKowalski], documents.Select(d => d.ObjectDn));
        Assert.Same(documents[1], shell.SelectedTab);
        await EventLogHarness.WaitAsync(() => documents.All(d => d.HasResult && !d.IsLoading));
        Assert.Equal([true, false], documents.Select(d => d.IsGroup));
        Assert.Equal("Historia z dzienników DC – GG_IT", documents[0].Title);

        await shell.CloseTabCommand.ExecuteAsync(documents[0]);
        Assert.Single(shell.Documents.OfType<DcHistoryDocumentViewModel>());
    }
}
