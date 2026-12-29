using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Csv;
using AdMng.Core.Directory;
using AdMng.Core.EventLogs;
using AdMng.Core.EventLogs.Analysis;
using AdMng.Core.Ldap;
using AdMng.Presentation.EventLogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Services;
using AdMng.Presentation.Shell;
using AdMng.Testing.EventLogs;

namespace AdMng.Presentation.Tests.EventLogs;

/// <summary>
/// "Gotowość na utwardzenie" (track E3, docs/dev/e3-hardening-readiness.md 6): the sample company that is not ready
/// (<see cref="EventLogSamples.HardeningScenario"/>) with a service account without AES (svc-sql), an account with a password
/// older than the AES keys (Zofia Żak), and an application server (SRV-APP01), read on both DCs of the harness, pl-PL unless
/// a test says otherwise. Both logs of both DCs cover the range unless a test says otherwise.
/// </summary>
public class HardeningDocumentTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private static readonly DateTimeOffset AesSince = new(2012, 5, 1, 0, 0, 0, TimeSpan.Zero);

    private const string Jan = EventLogSamples.JanKowalski;
    private const string Zofia = EventLogSamples.ZofiaZak;
    private const string Sql = EventLogSamples.SqlService;
    private const string AppServer = EventLogSamples.SrvApp01;

    private static DateTimeOffset At(int minutes) => EventLogSamples.Morning.AddMinutes(minutes);

    private static string Sid(int rid) => string.Create(CultureInfo.InvariantCulture, $"{EventLogSamples.DomainSid}-{rid}");

    private static string DnOf(EventLogHarness harness, string sam) => sam switch
    {
        Sql => $"CN=Usługa SQL,CN=Users,{harness.Session.Info.DefaultNamingContext}",
        Zofia => $"CN=Zofia Żak,CN=Users,{harness.Session.Info.DefaultNamingContext}",
        _ => throw new ArgumentOutOfRangeException(nameof(sam)),
    };

    /// <summary>The accounts the tickets name, with the Read-only Domain Controllers group that dates the AES keys.</summary>
    private static async Task AddAccountsAsync(EventLogHarness harness, bool aesDate = true)
    {
        var builder = harness.B2.Builder;
        if (aesDate)
        {
            builder.AddGroup("Read-only Domain Controllers", attributes: new Dictionary<string, object?>
            {
                [Attr.ObjectSid] = Sid(521),
                [Attr.WhenCreated] = AdConvert.ToGeneralizedTime(AesSince),
            });
        }

        // The SID the samples log for Zofia: taken from whoever has it.
        var search = new DirectorySearch
        {
            BaseDn = harness.Session.Info.DefaultNamingContext,
            Scope = SearchScope.Subtree,
            Filter = LdapFilter.Equal(Attr.ObjectSid, EventLogSamples.Sid(Zofia)),
            Attributes = [Attr.Name],
        };
        await foreach (var holder in harness.Session.SearchAsync(search, CancellationToken.None))
        {
            harness.Session.SetValues(holder.DistinguishedName, Attr.ObjectSid, builder.NextSid());
        }

        builder.AddUser("Usługa", "SQL", attributes: new Dictionary<string, object?>
        {
            [Attr.SamAccountName] = Sql,
            [Attr.ObjectSid] = Sid(1601),
            [Attr.SupportedEncryptionTypes] = 0x4,
            [Attr.ServicePrincipalName] = "MSSQLSvc/db.contoso.test:1433",
        });
        builder.AddUser("Zofia", "Żak", attributes: new Dictionary<string, object?>
        {
            [Attr.ObjectSid] = EventLogSamples.Sid(Zofia),
            [Attr.PwdLastSet] = AesSince.AddYears(-1),
        });
        builder.AddUser("Józef", "Żak");
        builder.AddComputer("SRV-APP01", attributes: new Dictionary<string, object?> { [Attr.ObjectSid] = Sid(1602) });
    }

    /// <summary>Both logs of both DCs reach ten days back.</summary>
    private static void Cover(EventLogHarness harness)
    {
        var now = harness.B2.Time.GetUtcNow();
        foreach (var host in new[] { EventLogHarness.Dc01, EventLogHarness.Dc02 })
        {
            foreach (var channel in new[] { "Security", "Directory Service" })
            {
                harness.Connector.SetCoverage(host, channel, new EventLogCoverage
                {
                    Host = host,
                    Channel = channel,
                    Oldest = now.AddDays(-10),
                    Newest = now,
                    RecordCount = 100,
                    Mode = EventLogMode.Circular,
                });
            }
        }
    }

    private static async Task<(EventLogHarness Harness, HardeningDocumentViewModel Document)> CreateAsync(
        string culture = "pl-PL", bool scenario = true, Action<EventLogHarness>? arrange = null, bool aesDate = true)
    {
        var harness = await EventLogHarness.CreateAsync(culture);
        await AddAccountsAsync(harness, aesDate);
        if (scenario)
        {
            harness.Connector.Add(EventLogSamples.HardeningScenario());
        }

        Cover(harness);
        harness.Lookup.Names[EventLogSamples.WawPc001Ip] = "waw-pc001.contoso.test";
        arrange?.Invoke(harness);
        return (harness, harness.Services.CreateHardening());
    }

    private static IEnumerable<string> Warnings(HardeningDocumentViewModel document) => document.Notes.Where(n => n.IsWarning).Select(n => n.Text);

    private static IEnumerable<FakeEventLogRead> Probes(EventLogHarness harness) => harness.Connector.Reads.Where(r => r.Query.MaxRecords == 1);

    private static HardeningTicketRow Ticket(HardeningDocumentViewModel document, string account) => document.Tickets.Single(t => t.AccountText == account);

    private static HardeningAccountRow Account(HardeningDocumentViewModel document, string account) =>
        document.Accounts.Single(a => a.AccountText == account);

    [Fact]
    public async Task BeforeARun_NothingIsRead_AndTheTabSaysWhatToDo()
    {
        var (harness, document) = await CreateAsync();

        Assert.Equal("Gotowość na utwardzenie", document.Title);
        Assert.Equal((PageStatusKind.Idle, document.LoadedText), (document.Status.Current.Kind, document.Status.Current.Message));
        Assert.StartsWith("Wybierz, co sprawdzić", document.LoadedText, StringComparison.Ordinal);
        Assert.Equal(EventLogTimePreset.Last24Hours, document.SelectedTimePreset.Value);
        Assert.Equal((true, true, true), (document.CheckKerberos, document.CheckNtlm, document.CheckLdap));
        Assert.Equal(["Jeszcze nie sprawdzono.", "Jeszcze nie sprawdzono.", "Jeszcze nie sprawdzono.", "Jeszcze nie sprawdzono.", "Jeszcze nie sprawdzono.", "Jeszcze nie sprawdzono."],
            new[] { document.TicketsNote, document.AccountsNote, document.NtlmNote, document.LdapClientsNote, document.LdapDomainControllersNote, document.DomainControllersNote });
        Assert.False(document.HasResult);
        Assert.False(document.ExportCsvCommand.CanExecute(null));
        Assert.True(document.RunCommand.CanExecute(null));
        Assert.StartsWith("Zdarzenie 4624", document.NtlmCaveat, StringComparison.Ordinal);
        Assert.Empty(harness.Connector.OpenedHosts);
    }

    [Fact]
    public async Task AFullRun_ShowsTheTickets_TheAccounts_NtlmAndLdap_OfBothDcs()
    {
        var (harness, document) = await CreateAsync();

        await document.RunAsync();

        Assert.Null(document.Error);
        Assert.Equal(
            [("jozef.zak", "krbtgt", "odmowa"), (Jan, Sql, "bilet"), (AppServer, "krbtgt", "klucz sesji"), (Zofia, Sql, "bilet")],
            document.Tickets.Select(t => (t.AccountText, t.ServiceText, t.WhereText)));
        Assert.Equal("0x17 – RC4-HMAC – słabe, wycofywane", Ticket(document, Jan).TypeText);
        Assert.Equal("odmowa: brak wspólnego typu szyfrowania (0xE)", Ticket(document, "jozef.zak").TypeText);
        Assert.Equal(EventLogSamples.WawPc001Ip, Ticket(document, Jan).AddressText);
        Assert.Equal("bilet usługi (4769)", Ticket(document, Jan).TicketText);
        Assert.Equal("TGT (4768)", Ticket(document, AppServer).TicketText);
        Assert.Equal("dc02", Ticket(document, Zofia).ControllersText);

        Assert.Equal(
            [
                (Sql, "AES niedozwolony", "tak, jako usługa"),
                (Zofia, "hasło starsze niż klucze AES", "tak, jako klient"),
                (Jan, "w ustawieniach nie widać", "tak, jako klient"),
                ("jozef.zak", "w ustawieniach nie widać", "tak, jako klient"),
                ("krbtgt", "w ustawieniach nie widać", "tak, jako usługa"),
                (AppServer, "w ustawieniach nie widać", "tak, jako klient"),
            ],
            document.Accounts.Select(a => (a.AccountText, a.ReasonsText, a.SeenText)));
        Assert.Equal(("konto usługi", "RC4"), (Account(document, Sql).KindText, Account(document, Sql).TypesText));
        Assert.Equal("krbtgt (konto wyłączone)", Account(document, "krbtgt").KindText);
        Assert.Equal("nie ustawiono", Account(document, Jan).TypesText);

        Assert.Equal(
            [("CONTOSO\\zofia.zak", "NTLMv1"), (Jan, "brak w zdarzeniu"), ("CONTOSO\\jan.kowalski", "NTLMv2")],
            document.NtlmRows.Select(n => (n.AccountText, n.VersionText)));
        Assert.True(document.NtlmRows[0].IsOldVersion);
        Assert.Equal(EventLogSamples.KrkLt001, document.NtlmRows[0].WorkstationText);
        Assert.Contains("(w tym, co odczytano: 1)", document.AnonymousCaveat, StringComparison.Ordinal);

        Assert.Equal(2, document.LdapClients.Count);
        var bind = document.LdapClients[0];
        Assert.Equal((EventLogSamples.SrvApp01Ip, "CONTOSO\\svc-ldap", "proste powiązanie jawnym tekstem", "2"),
            (bind.AddressText, bind.IdentityText, bind.BindText, bind.CountText));
        Assert.Equal("SASL bez podpisywania", document.LdapClients[1].BindText);
        Assert.StartsWith("fe80::1", document.LdapClients[1].AddressText, StringComparison.Ordinal);

        Assert.Equal([EventLogHarness.Dc01, EventLogHarness.Dc02], document.LdapDomainControllers.Select(d => d.Host));
        var dc01 = document.LdapDomainControllers[0];
        Assert.StartsWith("niewymagane (2886, ", dc01.SigningText, StringComparison.Ordinal);
        Assert.StartsWith("proste: 120, niepodpisane: 7 (", dc01.SummaryText, StringComparison.Ordinal);
        Assert.Equal("tak, odczytane zdarzenia 2889: 3", dc01.DetailsText);
        var dc02 = document.LdapDomainControllers[1];
        Assert.Equal("nie da się stwierdzić: brak zdarzeń", dc02.SigningText);
        Assert.StartsWith("proste: 3, niepodpisane: 0 (", dc02.SummaryText, StringComparison.Ordinal);
        // The summary counted hours before the range (24 hours back), so a missing 2889 proves nothing.
        Assert.Equal("brak 2889: za krótki przedział albo klientów nie zapisano", dc02.DetailsText);
        Assert.True(dc02.IsWarning);
        Assert.Equal("odczytano", dc02.StateText);

        // One row per DC and log: the Security logs first.
        Assert.Equal(4, document.Hosts.Count);
        Assert.All(document.Hosts, h => Assert.Equal(EventLogHostState.Done, h.State));
        Assert.StartsWith("Zabezpieczenia", document.Hosts[0].KindText, StringComparison.Ordinal);
        Assert.Contains("emulator PDC", document.Hosts[0].KindText, StringComparison.Ordinal);
        Assert.StartsWith("Usługa katalogowa", document.Hosts[2].KindText, StringComparison.Ordinal);
        Assert.Equal(4, document.Hosts[0].Records);

        // What each DC logs: dc01 logged no 4776 success although its log covers the range.
        var missing = Assert.Single(document.AuditRows,
            r => r.Host == EventLogHarness.Dc01 && r.Entry.Requirement is { EventId: 4776, Outcome: EventAuditOutcome.Success });
        Assert.Equal(AuditEvidenceState.NotSeenWhileCovered, missing.State);
        Assert.Contains(document.AuditRows, r => r.Host == EventLogHarness.Dc01 && r.Entry.Requirement.EventId == 4768 && r.State == AuditEvidenceState.Seen);
        Assert.Contains(Warnings(document), t => t.StartsWith("NTLM: kontrolery domeny, na których zdarzenia prawdopodobnie nie są zapisywane", StringComparison.Ordinal));

        Assert.Contains(document.Notes, n => !n.IsWarning && n.Text.StartsWith("Hasło ustawione przed", StringComparison.Ordinal));
        Assert.Contains(document.Notes, n => n.Text.Contains("16 LDAP Interface Events", StringComparison.Ordinal));
        Assert.Contains(document.Notes, n => n.Text.StartsWith("Odczytywane są tylko dzienniki kontrolerów", StringComparison.Ordinal));
        Assert.DoesNotContain(Warnings(document), t => t.StartsWith("Odczyt nie został dokończony", StringComparison.Ordinal));

        Assert.Equal(
            "Wiersze Kerberos z DES lub RC4: 4 · konta zagrożone: 2 · wiersze NTLM: 3 · klienci LDAP: 2 · kontrolery domeny odczytane w całości: 2 z 2",
            document.LoadedText);
        Assert.Equal((PageStatusKind.Idle, document.LoadedText), (document.Status.Current.Kind, document.Status.Current.Message));
        Assert.Equal((string.Empty, string.Empty, string.Empty, string.Empty),
            (document.TicketsNote, document.AccountsNote, document.NtlmNote, document.LdapClientsNote));

        Assert.Equal(12, harness.Connector.Reads.Count(r => r.Query.Channel == "Security" && r.Query.MaxRecords != 1));
        Assert.Equal(4, harness.Connector.Reads.Count(r => r.Query.Channel == "Directory Service"));
        Assert.NotEmpty(Probes(harness));
        Assert.DoesNotContain(harness.Session.Operations, o => o.IsWrite);
        Assert.Equal(0, harness.Connector.OpenReaders);
    }

    [Fact]
    public async Task TheAddresses_AreNamedByDns_AfterTheRows()
    {
        var (harness, document) = await CreateAsync();

        await document.RunAsync();
        await EventLogHarness.WaitAsync(() => !document.IsResolvingNames && Ticket(document, Jan).HostName is not null);

        Assert.Equal("waw-pc001.contoso.test", Ticket(document, Jan).HostName);
        Assert.Contains(document.NtlmRows, n => n.HostName == "waw-pc001.contoso.test");
        Assert.Contains(EventLogSamples.SrvApp01Ip, harness.Lookup.Asked);
        Assert.Equal(harness.Lookup.Asked.Count, harness.Lookup.Asked.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public async Task ADeniedDc_IsSaid_AndNoEmptyTableIsAFact()
    {
        var (_, document) = await CreateAsync(arrange: h => h.Connector.FailHost(EventLogHarness.Dc02, EventLogAccessError.AccessDenied));

        await document.RunAsync();

        Assert.Equal([("jozef.zak", "krbtgt"), (Jan, Sql)], document.Tickets.Select(t => (t.AccountText, t.ServiceText)));
        Assert.Single(document.NtlmRows);
        Assert.Equal("nie odczytano: " + EventLogText.AccessErrorShort(new ResxLocalizer(CultureInfo.GetCultureInfo("pl-PL")), EventLogAccessError.AccessDenied),
            document.LdapDomainControllers[1].StateText);
        Assert.Equal("–", document.LdapDomainControllers[1].SummaryText);
        Assert.Contains(Warnings(document), t => t == "Dzienniki „Zabezpieczenia” nieodczytane w całości: kontrolery domeny 1 z 2.");
        Assert.Contains(Warnings(document), t => t == "Dzienniki „Usługa katalogowa” nieodczytane w całości: kontrolery domeny 1 z 2.");
        Assert.EndsWith("kontrolery domeny odczytane w całości: 1 z 2", document.LoadedText, StringComparison.Ordinal);
        Assert.Equal(PageStatusKind.Attention, document.Status.Current.Kind);
        Assert.Contains("dc02.contoso.test (Zabezpieczenia)", document.Status.Current.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(document.AuditRows, r => r.Host == EventLogHarness.Dc02);
    }

    [Fact]
    public async Task NoLogRead_SaysNothingAboutWhatHappened_ButShowsTheAccounts()
    {
        var (harness, document) = await CreateAsync(arrange: h => h.Connector
            .FailHost(EventLogHarness.Dc01, EventLogAccessError.AccessDenied)
            .FailHost(EventLogHarness.Dc02, EventLogAccessError.RpcUnavailable));

        await document.RunAsync();

        Assert.Empty(document.Tickets);
        Assert.Empty(document.NtlmRows);
        Assert.Empty(document.LdapClients);
        const string Nothing = "Żadnego dziennika nie odczytano w całości (kontrolery domeny: 0 z 2), więc nic nie można stwierdzić.";
        Assert.Equal((Nothing, Nothing, Nothing), (document.TicketsNote, document.NtlmNote, document.LdapClientsNote));
        Assert.Equal([Sql, Zofia], document.Accounts.Select(a => a.AccountText));
        Assert.All(document.Accounts, a => Assert.Equal("nie da się stwierdzić: nie odczytano żadnego dziennika Zabezpieczenia", a.SeenText));
        Assert.Equal("Nie udało się w całości odczytać żadnego dziennika (kontrolery domeny: 2) · konta zagrożone: 2", document.LoadedText);
        Assert.Empty(document.AuditRows);
        Assert.Empty(Probes(harness));
    }

    [Fact]
    public async Task NothingWeak_IsSaidOnlyWhenEveryDcWasReadAndLogsTheEvents()
    {
        static IEnumerable<EventLogRecord> Clean() =>
        [
            EventLogSamples.KerberosTgt(EventLogSamples.Dc01, 1, At(1), Jan, EventLogSamples.WawPc001Ip),
            EventLogSamples.KerberosServiceTicket(EventLogSamples.Dc01, 2, At(2), Jan, Sql, Sid(1601), EventLogSamples.WawPc001Ip),
            EventLogSamples.KerberosTgt(EventLogSamples.Dc02, 3, At(3), Jan, EventLogSamples.WawPc001Ip),
            EventLogSamples.KerberosServiceTicket(EventLogSamples.Dc02, 4, At(4), Jan, Sql, Sid(1601), EventLogSamples.WawPc001Ip),
            EventLogSamples.LogonSucceeded(EventLogSamples.Dc01, 5, At(5), Jan, EventLogSamples.WawPc001Ip, EventLogSamples.WawPc001),
            EventLogSamples.LogonSucceeded(EventLogSamples.Dc02, 6, At(6), Jan, EventLogSamples.WawPc001Ip, EventLogSamples.WawPc001),
        ];

        var (_, document) = await CreateAsync(scenario: false, arrange: h => h.Connector.Add(Clean()));
        document.CheckLdap = false;

        await document.RunAsync();

        Assert.Empty(document.Tickets);
        Assert.Equal("W zdarzeniach odczytanych ze wszystkich kontrolerów domeny (2) nie znaleziono użycia DES ani RC4.", document.TicketsNote);
        // No 4776 was logged on either DC: an empty NTLM table may be the audit setting.
        Assert.Equal(
            "W tym, co udało się odczytać (kontrolery domeny: 2 z 2), nie znaleziono zdarzeń NTLM. Odczyt jest niepełny, więc nie wynika z tego, że ich nie ma.",
            document.NtlmNote);
        Assert.Equal("Tej części nie sprawdzano.", document.LdapClientsNote);
        Assert.Equal("Tej części nie sprawdzano.", document.LdapDomainControllersNote);

        var (_, one) = await CreateAsync(scenario: false,
            arrange: h => h.Connector.Add(Clean()).FailHost(EventLogHarness.Dc02, EventLogAccessError.AccessDenied));
        one.CheckLdap = false;
        await one.RunAsync();

        Assert.Equal(
            "W tym, co udało się odczytać (kontrolery domeny: 1 z 2), nie znaleziono użycia DES ani RC4. Odczyt jest niepełny, więc nie wynika z tego, że go nie ma.",
            one.TicketsNote);
    }

    [Fact]
    public async Task AShortLog_IsSaid_AndMakesAnEmptyTableIncomplete()
    {
        var (_, document) = await CreateAsync(scenario: false, arrange: h => h.Connector.SetCoverage(EventLogHarness.Dc02, "Security", new EventLogCoverage
        {
            Host = EventLogHarness.Dc02,
            Channel = "Security",
            Oldest = h.B2.Time.GetUtcNow().AddHours(-1),
            RecordCount = 3,
            Mode = EventLogMode.Circular,
        }));

        await document.RunAsync();

        Assert.Contains("Odczyt jest niepełny", document.TicketsNote, StringComparison.Ordinal);
        Assert.Contains(Warnings(document), t => t.StartsWith("Dzienniki „Zabezpieczenia”, które nie dają pewności", StringComparison.Ordinal));
        Assert.True(document.Hosts.Single(h => h.Host == EventLogHarness.Dc02 && h.KindText.StartsWith("Zabezpieczenia", StringComparison.Ordinal)).HasWarning);
        Assert.True(document.HasHostProblems);
    }

    [Fact]
    public async Task Summaries_WithoutAny2889_SayThatTheClientsAreNotLogged()
    {
        var (_, document) = await CreateAsync(scenario: false, arrange: h => h.Connector.Add(
            EventLogSamples.LdapBindSummary(EventLogSamples.Dc01, 1, At(-60), 120, 0),
            EventLogSamples.LdapSigningNotRequired(EventLogSamples.Dc01, 2, At(-60)),
            EventLogSamples.LdapBindSummary(EventLogSamples.Dc02, 3, At(-60), 0, 3),
            EventLogSamples.LdapRejectedSummary(EventLogSamples.Dc02, 4, At(-60), 5, 6)));
        document.CheckKerberos = false;
        document.CheckNtlm = false;
        document.SelectedTimePreset = document.TimePresetOptions.Single(o => o.Value == EventLogTimePreset.Last7Days);

        await document.RunAsync();

        Assert.Empty(document.LdapClients);
        Assert.StartsWith("Powiązania bez podpisywania lub jawnym tekstem występują na kontrolerach domeny, które nie zapisują ich klientów (2).",
            document.LdapClientsNote, StringComparison.Ordinal);
        Assert.All(document.LdapDomainControllers, d => Assert.True(d.ClientsNotLogged));
        Assert.All(document.LdapDomainControllers, d => Assert.Equal("nie: powiązania występują, a klientów nie zapisano", d.DetailsText));
        Assert.StartsWith("proste: 5, niepodpisane: 6 (", document.LdapDomainControllers[1].RejectedText, StringComparison.Ordinal);
        Assert.Equal("nie da się stwierdzić: brak zdarzeń", document.LdapDomainControllers[0].RejectedText);
        Assert.Equal("klienci LDAP: 0 · kontrolery domeny odczytane w całości: 2 z 2", document.LoadedText);
    }

    [Fact]
    public async Task ManyAccountsAndAddresses_AreLookedUpUpToTheLimits_AndSaid()
    {
        var (harness, document) = await CreateAsync(scenario: false, arrange: h => h.Connector.Add(Enumerable.Range(1, 205).Select(i =>
            EventLogSamples.KerberosServiceTicket(EventLogSamples.Dc01, 50_000 + i, At(1), string.Create(CultureInfo.InvariantCulture, $"user{i:D3}"), Sql,
                Sid(1601), string.Create(CultureInfo.InvariantCulture, $"10.50.{i / 100}.{i % 100 + 1}"), ticketType: "0x17"))));
        document.CheckNtlm = false;
        document.CheckLdap = false;

        await document.RunAsync();
        await EventLogHarness.WaitAsync(() => !document.IsResolvingNames && harness.Lookup.Asked.Count >= HardeningDocumentViewModel.MaxNameLookups);

        Assert.Equal(205, document.Tickets.Count);
        Assert.Contains(Warnings(document), t => t == "Spośród pozostałych kont wymienionych w biletach (205) wyszukano 200; ustawień reszty nie pokazano.");
        Assert.Equal(HardeningDocumentViewModel.MaxNameLookups, harness.Lookup.Asked.Count);
    }

    [Fact]
    public async Task APartNotChecked_IsNotRead_AndOneIsAlwaysNeeded()
    {
        var (harness, document) = await CreateAsync();
        document.CheckKerberos = false;
        document.CheckLdap = false;

        await document.RunAsync();

        Assert.Equal(3, document.NtlmRows.Count);
        Assert.Empty(document.Tickets);
        Assert.Empty(document.Accounts);
        Assert.Empty(document.LdapClients);
        Assert.Equal(("Tej części nie sprawdzano.", "Tej części nie sprawdzano.", "Tej części nie sprawdzano."),
            (document.TicketsNote, document.AccountsNote, document.LdapClientsNote));
        Assert.All(harness.Connector.Reads, r => Assert.Equal("Security", r.Query.Channel));
        Assert.DoesNotContain(harness.Connector.Reads, r => r.Query.EventIds.Contains(4768) || r.Query.EventIds.Contains(4769));
        Assert.DoesNotContain(harness.Session.Operations, o => o.Search?.Filter.Contains("sAMAccountType", StringComparison.Ordinal) == true);
        Assert.Equal(2, document.Hosts.Count);
        Assert.DoesNotContain(document.Notes, n => n.Text.Contains("16 LDAP Interface Events", StringComparison.Ordinal));

        document.CheckNtlm = false;
        Assert.False(document.RunCommand.CanExecute(null));
        var reads = harness.Connector.Reads.Count;
        await document.RefreshAsync();
        Assert.Equal(reads, harness.Connector.Reads.Count);
    }

    [Fact]
    public async Task Stop_KeepsWhatWasRead_AndSaysItIsPartial()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (harness, document) = await CreateAsync(arrange: h => h.Connector.BeforeRead = async (host, query, token) =>
        {
            if (query.Channel == "Directory Service" && string.Equals(host, EventLogHarness.Dc02, StringComparison.OrdinalIgnoreCase))
            {
                started.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
            }
        });

        var run = document.RunAsync();
        await started.Task.WaitAsync(Limit, TestContext.Current.CancellationToken);
        await EventLogHarness.WaitAsync(() => document.Hosts[2].State == EventLogHostState.Done);

        // The Security logs are already shown while the directory logs are read.
        Assert.Equal(4, document.Tickets.Count);
        Assert.True(document.IsLoading);
        Assert.Equal("Odczytywanie…", document.LdapClientsNote);

        document.Status.CancelCommand.Execute(null);
        await run.WaitAsync(Limit, TestContext.Current.CancellationToken);

        Assert.Equal(4, document.Tickets.Count);
        Assert.Equal(2, document.LdapClients.Count);
        Assert.Equal(["odczytano", "nie odczytano"], document.LdapDomainControllers.Select(d => d.StateText));
        Assert.Equal(PageStatusKind.Attention, document.Status.Current.Kind);
        Assert.StartsWith("EventLogs.Status.StoppedPartial", document.Status.Current.Log.ToString(), StringComparison.Ordinal);
        Assert.Contains(Warnings(document), t => t.StartsWith("Odczyt nie został dokończony", StringComparison.Ordinal));
        Assert.EndsWith("kontrolery domeny odczytane w całości: 1 z 2", document.LoadedText, StringComparison.Ordinal);
        Assert.Empty(Probes(harness));
        Assert.Empty(document.AuditRows);
        // The accounts of the tickets were not looked up: the accounts at risk and krbtgt are what is shown.
        Assert.Equal([Sql, Zofia, "krbtgt"], document.Accounts.Select(a => a.AccountText));
    }

    [Fact]
    public async Task ARunGivenUpByAnotherDc_LeavesWhatWasShownSaidAsPartial()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (harness, document) = await CreateAsync(arrange: h => h.Connector.BeforeRead = async (_, query, token) =>
        {
            if (query.Channel == "Directory Service")
            {
                started.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
            }
        });

        var run = document.RunAsync();
        await started.Task.WaitAsync(Limit, TestContext.Current.CancellationToken);
        await harness.B2.Sessions.SwitchDomainControllerAsync(EventLogHarness.Dc02, null, TestContext.Current.CancellationToken);
        await run.WaitAsync(Limit, TestContext.Current.CancellationToken);

        Assert.False(document.IsLoading);
        Assert.Equal(4, document.Tickets.Count);
        Assert.Contains(Warnings(document), t => t.StartsWith("Odczyt nie został dokończony", StringComparison.Ordinal));
        Assert.DoesNotContain("Odczytywanie", document.LdapClientsNote, StringComparison.Ordinal);
        Assert.NotEmpty(document.LdapDomainControllers);
    }

    [Fact]
    public async Task ANewerRun_IsNotOverwrittenByTheOlderOne()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var held = 0;
        var (_, document) = await CreateAsync(arrange: h => h.Connector.BeforeRead = async (_, query, token) =>
        {
            if (query.Channel == "Directory Service" && Interlocked.Exchange(ref held, 1) == 0)
            {
                started.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
            }
        });

        var first = document.RunAsync();
        await started.Task.WaitAsync(Limit, TestContext.Current.CancellationToken);
        var second = document.RunAsync();
        await Task.WhenAll(first, second).WaitAsync(Limit, TestContext.Current.CancellationToken);

        Assert.Equal((4, 2, 3), (document.Tickets.Count, document.LdapClients.Count, document.NtlmRows.Count));
        Assert.DoesNotContain(Warnings(document), t => t.StartsWith("Odczyt nie został dokończony", StringComparison.Ordinal));
        Assert.Equal(PageStatusKind.Idle, document.Status.Current.Kind);
    }

    [Fact]
    public async Task AFailedAccountRead_IsSaid_AndTheLogsAreReadStill()
    {
        var (harness, document) = await CreateAsync();
        harness.Session.BeforeOperation = operation =>
        {
            if (operation.Search?.Filter.Contains("sAMAccountType", StringComparison.Ordinal) == true)
            {
                throw new DirectoryException(DirectoryErrorKind.AccessDenied, "denied");
            }
        };

        await document.RunAsync();

        Assert.Equal(4, document.Tickets.Count);
        // krbtgt was read before the search failed; nothing is counted as a result of the search.
        Assert.Equal(["krbtgt"], document.Accounts.Select(a => a.AccountText));
        Assert.Contains(Warnings(document), t => t.StartsWith("Nie udało się odczytać kont z AD:", StringComparison.Ordinal));
        Assert.Equal(PageStatusKind.Attention, document.Status.Current.Kind);
        Assert.DoesNotContain("konta zagrożone", document.LoadedText, StringComparison.Ordinal);

        var (other, nothing) = await CreateAsync();
        other.Session.BeforeOperation = operation =>
        {
            if (operation.Search?.Filter.StartsWith("(objectSid=", StringComparison.Ordinal) == true)
            {
                throw new DirectoryException(DirectoryErrorKind.AccessDenied, "denied");
            }
        };

        await nothing.RunAsync();

        Assert.Empty(nothing.Accounts);
        Assert.Equal("Kont nie odczytano z AD, więc nic nie można o nich stwierdzić.", nothing.AccountsNote);
        Assert.Equal(4, nothing.Tickets.Count);
    }

    [Fact]
    public async Task TheFixText_FollowsTheSelectedRowOfTheShownTab()
    {
        var (_, document) = await CreateAsync();
        await document.RunAsync();
        Assert.False(document.HasFix);

        document.SelectedTicket = Ticket(document, Jan);
        Assert.Equal(Sql + ": Sprawdź, czy system obsługuje AES, włącz AES na koncie, a potem zmień hasło.", document.FixText);

        // The accounts table of the same tab has its own row; the fix text never speaks of the hidden ticket.
        document.SelectedKerberosTableIndex = 1;
        Assert.False(document.HasFix);
        document.SelectedAccount = Account(document, Zofia);
        Assert.Null(document.SelectedTicket);
        Assert.Equal("Zmień hasło: prawdopodobnie ustawiono je, zanim domena zaczęła tworzyć klucze AES.", document.FixText);

        // A row picked in the tickets table deselects the account.
        document.SelectedKerberosTableIndex = 0;
        Assert.False(document.HasFix);
        document.SelectedTicket = Ticket(document, AppServer);
        Assert.Null(document.SelectedAccount);
        Assert.StartsWith("W ustawieniach konta nie widać powodu", document.FixText, StringComparison.Ordinal);

        document.SelectedTicket = Ticket(document, "jozef.zak");
        Assert.StartsWith("Kontroler domeny odrzucił żądanie", document.FixText, StringComparison.Ordinal);
        Assert.Contains("W ustawieniach konta nie widać powodu", document.FixText, StringComparison.Ordinal);

        document.SelectedSectionIndex = 1;
        Assert.False(document.HasFix);
        document.SelectedNtlm = document.NtlmRows[0];
        Assert.StartsWith("Znajdź klienta po nazwie stacji", document.FixText, StringComparison.Ordinal);
        document.SelectedNtlm = document.NtlmRows[1];
        Assert.StartsWith("Ustal, dlaczego nie jest używany Kerberos", document.FixText, StringComparison.Ordinal);

        document.SelectedSectionIndex = 2;
        document.SelectedLdapClient = document.LdapClients[0];
        Assert.StartsWith("Włącz w aplikacji LDAPS", document.FixText, StringComparison.Ordinal);
        document.SelectedLdapTableIndex = 1;
        Assert.False(document.HasFix);
        document.SelectedLdapDomainController = document.LdapDomainControllers[1];
        Assert.Null(document.SelectedLdapClient);
        Assert.StartsWith("Włącz w aplikacji LDAPS", document.FixText, StringComparison.Ordinal);

        // The Kerberos tab still has its own selection.
        document.SelectedSectionIndex = 0;
        Assert.StartsWith("Kontroler domeny odrzucił żądanie", document.FixText, StringComparison.Ordinal);
        document.SelectedSectionIndex = 3;
        Assert.False(document.HasFix);
    }

    [Fact]
    public async Task Properties_OpenTheAccountOfTheRow()
    {
        var (harness, document) = await CreateAsync(arrange: h => h.Connector.Add(
            EventLogSamples.LdapBind(EventLogSamples.Dc01, 40_000, At(20), "10.10.0.99:5000", "CONTOSO\\nie.ma", "0")));
        await document.RunAsync();
        Assert.False(document.OpenAccountCommand.CanExecute(null));

        document.SelectedKerberosTableIndex = 1;
        document.SelectedAccount = Account(document, Zofia);
        Assert.True(document.OpenAccountCommand.CanExecute(null));
        Assert.False(document.OpenServiceCommand.CanExecute(null));
        await document.OpenAccountCommand.ExecuteAsync(null);
        Assert.Equal(DnOf(harness, Zofia), harness.B2.Dialogs.PropertiesShown[^1]);

        document.SelectedKerberosTableIndex = 0;
        Assert.False(document.OpenAccountCommand.CanExecute(null));
        document.SelectedTicket = Ticket(document, Jan);
        await document.OpenAccountCommand.ExecuteAsync(null);
        Assert.Equal(harness.Company.JanKowalski, harness.B2.Dialogs.PropertiesShown[^1]);
        await document.OpenServiceCommand.ExecuteAsync(null);
        Assert.Equal(DnOf(harness, Sql), harness.B2.Dialogs.PropertiesShown[^1]);

        await document.OpenAccountCommand.ExecuteAsync(document.NtlmRows[0]);
        Assert.Equal(DnOf(harness, Zofia), harness.B2.Dialogs.PropertiesShown[^1]);

        var shown = harness.B2.Dialogs.PropertiesShown.Count;
        await document.OpenAccountCommand.ExecuteAsync(document.LdapClients.Single(c => c.IdentityText == "CONTOSO\\nie.ma"));
        Assert.Equal(shown, harness.B2.Dialogs.PropertiesShown.Count);
        Assert.Contains(harness.B2.Notifications.Items, n => n.Severity == NotificationSeverity.Warning);

        // An identity written as a DN of the window's domain opens as it is.
        var scanner = document.LdapClients.Single(c => c.IdentityText.StartsWith("CN=Skaner", StringComparison.Ordinal));
        await document.OpenAccountCommand.ExecuteAsync(scanner);
        Assert.Equal(scanner.IdentityText, harness.B2.Dialogs.PropertiesShown[^1]);
    }

    [Fact]
    public async Task Search_NarrowsEveryTable_AndKeepsTheSelection()
    {
        var (_, document) = await CreateAsync();
        await document.RunAsync();
        document.SelectedTicket = Ticket(document, Jan);

        document.SearchText = Sql;
        await EventLogHarness.WaitAsync(() => document.Tickets.Count == 2 && document.Accounts.Count == 1);

        Assert.Equal(Jan, document.SelectedTicket!.AccountText);
        Assert.Empty(document.NtlmRows);
        Assert.Empty(document.LdapClients);
        Assert.Equal("Żaden wiersz nie pasuje do wyszukiwania.", document.NtlmNote);
        Assert.Equal("Żaden wiersz nie pasuje do wyszukiwania.", document.LdapDomainControllersNote);
        Assert.Equal(4, document.Hosts.Count);

        document.SearchText = string.Empty;
        await EventLogHarness.WaitAsync(() => document.Tickets.Count == 4 && document.NtlmRows.Count == 3);
        Assert.Equal(string.Empty, document.NtlmNote);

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
        await document.RunAsync();
        document.SelectedTicket = Ticket(document, Jan);
        var raised = new List<string?>();
        document.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        harness.B2.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));
        await EventLogHarness.WaitAsync(() => document.Tickets.Any(t => t.WhereText == "ticket") && document.SelectedTicket is not null);

        Assert.Equal(EventLogTimePreset.Last7Days, document.SelectedTimePreset.Value);
        Assert.Equal("Last 7 days", document.SelectedTimePreset.Text);
        Assert.Contains(nameof(document.SelectedTimePreset), raised);
        Assert.Equal("Hardening readiness", document.Title);
        Assert.Equal(Jan, document.SelectedTicket!.AccountText);
        Assert.StartsWith(Sql + ": Check that the system supports AES", document.FixText, StringComparison.Ordinal);
        Assert.StartsWith("Kerberos rows with DES or RC4: 4", document.LoadedText, StringComparison.Ordinal);
        Assert.StartsWith("A 4624 on a domain controller", document.NtlmCaveat, StringComparison.Ordinal);
        Assert.Contains(document.Notes, n => n.Text.StartsWith("Only the logs of the domain controllers", StringComparison.Ordinal));
        Assert.All(document.AuditRows, a => Assert.DoesNotContain("EvtLog.", a.StateText, StringComparison.Ordinal));
        Assert.All(document.Accounts, a => Assert.DoesNotContain("EvtHard.", a.SeenText + a.ReasonsText + a.KindText, StringComparison.Ordinal));
        Assert.Equal(4, document.Hosts.Count);
        Assert.StartsWith("Security", document.Hosts[0].KindText, StringComparison.Ordinal);
        Assert.StartsWith("Directory Service", document.Hosts[2].KindText, StringComparison.Ordinal);
        Assert.All(document.Hosts, h => Assert.Equal(EventLogHostState.Done, h.State));
    }

    [Fact]
    public async Task TheCsvFile_HasTheShownTable_ThePersonalDataNote_AndFormulaProtection()
    {
        var (harness, document) = await CreateAsync(arrange: h => h.Connector.Add(
            EventLogSamples.LdapBind(EventLogSamples.Dc01, 40_000, At(20), "10.10.0.99:5000", "=HYPERLINK(\"x\")", "1")));
        await document.RunAsync();
        var path = Path.Combine(Path.GetTempPath(), "admng-test-" + Guid.NewGuid().ToString("N") + ".csv");
        try
        {
            document.SelectedSectionIndex = 2;
            Assert.Equal(HardeningTable.LdapClients, document.ShownTable);
            harness.B2.Files.NextSavePath = path;
            await document.ExportCsvCommand.ExecuteAsync(null);
            Assert.StartsWith("Gotowość na utwardzenie", harness.B2.Files.LastDefaultFileName, StringComparison.Ordinal);
            var text = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
            Assert.StartsWith(harness.B2.Localizer[L.EventLogs.PersonalDataNote], text.TrimStart('﻿').Trim('"'), StringComparison.Ordinal);
            Assert.Contains("'=HYPERLINK", text, StringComparison.Ordinal);
            Assert.Contains("CONTOSO\\svc-ldap", text, StringComparison.Ordinal);
            Assert.DoesNotContain("zofia", text, StringComparison.Ordinal);

            foreach (var (table, expected) in new[]
            {
                (HardeningTable.Tickets, "klucz sesji"),
                (HardeningTable.Accounts, "AES niedozwolony"),
                (HardeningTable.Ntlm, "NTLMv1"),
                (HardeningTable.LdapDomainControllers, "dc02.contoso.test"),
                (HardeningTable.DomainControllers, "Usługa katalogowa"),
            })
            {
                Assert.True(document.ExportCsvCommand.CanExecute(table), table.ToString());
                harness.B2.Files.NextSavePath = path;
                await document.ExportCsvCommand.ExecuteAsync(table);
                Assert.Contains(expected, await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), StringComparison.Ordinal);
            }

            // The rows that pass the search.
            document.SearchText = Sql;
            await EventLogHarness.WaitAsync(() => document.Accounts.Count == 1);
            harness.B2.Files.NextSavePath = path;
            await document.ExportCsvCommand.ExecuteAsync(HardeningTable.Accounts);
            var accounts = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
            Assert.DoesNotContain(Zofia, accounts, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task AWrongRange_IsSaid_AndNothingIsRead()
    {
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
    public async Task TheStatusLogs_AndTheRows_CarryNoDirectoryValues()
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
        Assert.Contains("Working: EvtHard.Running", logs);
        Assert.DoesNotContain(logs, log => log.Contains("kowalski", StringComparison.OrdinalIgnoreCase) || log.Contains("contoso", StringComparison.OrdinalIgnoreCase)
            || log.Contains("dc0", StringComparison.OrdinalIgnoreCase));
        var rows = string.Join(' ', document.Tickets.Select(r => r.ToString())
            .Concat(document.Accounts.Select(r => r.ToString()))
            .Concat(document.NtlmRows.Select(r => r.ToString()))
            .Concat(document.LdapClients.Select(r => r.ToString()))
            .Concat(document.LdapDomainControllers.Select(r => r.ToString())));
        Assert.DoesNotContain("zofia", rows, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("10.10.", rows, StringComparison.Ordinal);
        Assert.DoesNotContain("contoso", rows, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TheDocument_DisposedDuringARead_ShowsNothing()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (harness, document) = await CreateAsync(arrange: h => h.Connector.BeforeRead = async (_, _, token) =>
        {
            started.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
        });

        var run = document.RunAsync();
        await started.Task.WaitAsync(Limit, TestContext.Current.CancellationToken);
        document.Dispose();
        await run.WaitAsync(Limit, TestContext.Current.CancellationToken);

        Assert.False(document.HasResult);
        Assert.Empty(document.Tickets);
        Assert.Empty(document.Accounts);
        await EventLogHarness.WaitAsync(() => harness.Connector.OpenReaders == 0);
    }

    [Fact]
    public async Task No2889InARangeShorterThanTheSummaryCounted_DoesNotSayTheClientsAreNotLogged()
    {
        // dc01 logs 2889 (level 2): a nightly job bound three hours before "now", the daily summary two hours before counts it.
        var (harness, document) = await CreateAsync(scenario: false, arrange: h => h.Connector.Add(
            EventLogSamples.LdapBind(EventLogSamples.Dc01, 1, h.B2.Time.GetUtcNow().AddHours(-3), "10.0.0.5:5000", "CONTOSO\\svc-ldap", "1"),
            EventLogSamples.LdapBindSummary(EventLogSamples.Dc01, 2, h.B2.Time.GetUtcNow().AddHours(-2), 1, 0)));
        document.CheckKerberos = false;
        document.CheckNtlm = false;
        document.SelectedTimePreset = document.TimePresetOptions.Single(o => o.Value == EventLogTimePreset.LastHour);

        await document.RunAsync();

        var dc01 = document.LdapDomainControllers[0];
        Assert.False(dc01.ClientsNotLogged);
        Assert.True(dc01.ClientsOutsideRange);
        Assert.Equal("brak 2889: za krótki przedział albo klientów nie zapisano", dc01.DetailsText);
        Assert.StartsWith("Kontrolery domeny zgłaszają powiązania bez podpisywania lub jawnym tekstem (1), ale w wybranym przedziale",
            document.LdapClientsNote, StringComparison.Ordinal);

        // A range that holds the whole day the summary counted finds the client.
        document.SelectedTimePreset = document.TimePresetOptions.Single(o => o.Value == EventLogTimePreset.Last7Days);
        await document.RunAsync();

        Assert.Single(document.LdapClients);
        Assert.Equal("tak, odczytane zdarzenia 2889: 1", document.LdapDomainControllers[0].DetailsText);

        // A log that does not reach back over the counted day cannot say it either, whatever the range.
        harness.Connector.SetCoverage(EventLogHarness.Dc02, "Directory Service", new EventLogCoverage
        {
            Host = EventLogHarness.Dc02,
            Channel = "Directory Service",
            Oldest = harness.B2.Time.GetUtcNow().AddHours(-3),
            RecordCount = 3,
            Mode = EventLogMode.Circular,
        });
        harness.Connector.Add(EventLogSamples.LdapBindSummary(EventLogSamples.Dc02, 3, harness.B2.Time.GetUtcNow().AddHours(-2), 4, 0));
        await document.RunAsync();

        var dc02 = document.LdapDomainControllers[1];
        Assert.False(dc02.ClientsNotLogged);
        Assert.False(dc02.ClientsOutsideRange);
        Assert.Equal("brak 2889: nie da się stwierdzić", dc02.DetailsText);
    }

    [Theory]
    [InlineData(DirectoryErrorKind.Timeout)]
    [InlineData(DirectoryErrorKind.NoSuchObject)] // no sites container: the list is empty
    public async Task AnUnreadableDcList_IsSaid_AndNoTableSpeaksOfAllDomainControllers(DirectoryErrorKind kind)
    {
        // dc02, which is not the window's DC, issues an RC4 ticket that is never read.
        var (harness, document) = await CreateAsync(scenario: false, arrange: h => h.Connector.Add(
            EventLogSamples.KerberosTgt(EventLogSamples.Dc01, 1, At(1), Jan, EventLogSamples.WawPc001Ip),
            EventLogSamples.KerberosServiceTicket(EventLogSamples.Dc02, 2, At(2), Jan, Sql, Sid(1601), EventLogSamples.WawPc001Ip, ticketType: "0x17")));
        harness.Session.BeforeOperation = operation =>
        {
            if (operation.Search?.Filter.Contains("objectClass=server", StringComparison.Ordinal) == true)
            {
                throw new DirectoryException(kind, "list");
            }
        };

        await document.RunAsync();

        var window = harness.Session.Info.Server;
        Assert.Equal([window], harness.Connector.OpenedHosts.Distinct(StringComparer.OrdinalIgnoreCase));
        Assert.Contains(Warnings(document), t => t.StartsWith("Nie udało się odczytać listy kontrolerów domeny", StringComparison.Ordinal) && t.Contains(window, StringComparison.Ordinal));
        Assert.Empty(document.Tickets);
        Assert.Equal(
            $"W tym, co udało się odczytać z kontrolera domeny {window}, nie znaleziono użycia DES ani RC4. Listy kontrolerów domeny nie udało się odczytać, więc nie wynika z tego, że go nie ma.",
            document.TicketsNote);
        Assert.Contains("Listy kontrolerów domeny nie udało się odczytać", document.NtlmNote, StringComparison.Ordinal);
        Assert.Contains("Listy kontrolerów domeny nie udało się odczytać", document.LdapClientsNote, StringComparison.Ordinal);
        Assert.EndsWith("kontrolery domeny odczytane w całości: 1 (nie udało się odczytać listy kontrolerów domeny)", document.LoadedText,
            StringComparison.Ordinal);
        Assert.Equal(PageStatusKind.Attention, document.Status.Current.Kind);
        Assert.StartsWith("Nie udało się odczytać listy kontrolerów domeny", document.Status.Current.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("contoso", document.Status.Current.Log.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AnUnreadableDcList_WithNoLogRead_SaysNothing_WithoutCountingDomainControllers()
    {
        var (harness, document) = await CreateAsync(arrange: h => h.Connector.FailHost(EventLogHarness.Dc01, EventLogAccessError.AccessDenied));
        harness.Session.BeforeOperation = operation =>
        {
            if (operation.Search?.Filter.Contains("objectClass=server", StringComparison.Ordinal) == true)
            {
                throw new DirectoryException(DirectoryErrorKind.Timeout, "list");
            }
        };

        await document.RunAsync();

        const string Nothing = "Żadnego dziennika nie odczytano w całości, a listy kontrolerów domeny nie udało się odczytać, więc nic nie można stwierdzić.";
        Assert.Equal((Nothing, Nothing, Nothing), (document.TicketsNote, document.NtlmNote, document.LdapClientsNote));
        Assert.StartsWith("Nie udało się w całości odczytać żadnego dziennika (nie udało się też", document.LoadedText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutTheAesDate_NothingIsSaidAboutTheAgeOfPasswords()
    {
        // No Read-only Domain Controllers group. No account has a reason, though one has a password from 2003.
        var harness = await EventLogHarness.CreateAsync("pl-PL");
        harness.B2.Builder.AddUser("Stary", "Haslo", attributes: new Dictionary<string, object?>
        {
            [Attr.PwdLastSet] = new DateTimeOffset(2003, 1, 1, 0, 0, 0, TimeSpan.Zero),
        });
        Cover(harness);
        var empty = harness.Services.CreateHardening();
        empty.CheckNtlm = false;
        empty.CheckLdap = false;

        await empty.RunAsync();

        Assert.Empty(empty.Accounts);
        Assert.Equal("Nie znaleziono włączonego użytkownika ani komputera tylko z DES ani bez AES. Wieku haseł nie oceniano.", empty.AccountsNote);

        // The fix text of a row does not point only at the client when the password's age was not judged.
        var (_, document) = await CreateAsync(aesDate: false);
        await document.RunAsync();
        document.SelectedTicket = Ticket(document, AppServer);
        Assert.StartsWith("Sprawdź ustawienia konta i usługi", document.FixText, StringComparison.Ordinal);
        document.SelectedKerberosTableIndex = 1;
        document.SelectedAccount = Account(document, Jan);
        Assert.StartsWith("Sprawdź ustawienia konta i usługi", document.FixText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LanguageChangeDuringARun_RewritesTheDomainControllerRows()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (harness, document) = await CreateAsync(arrange: h => h.Connector.BeforeRead = async (_, query, token) =>
        {
            if (query.Channel == "Directory Service")
            {
                await release.Task.WaitAsync(token);
            }
        });

        var run = document.RunAsync();
        await EventLogHarness.WaitAsync(() => document.NtlmRows.Count > 0 && document.Hosts.Count == 4 && document.Hosts[1].State == EventLogHostState.Done);
        var records = document.Hosts[0].Records;

        harness.B2.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));
        await EventLogHarness.WaitAsync(() => document.Hosts[0].KindText.StartsWith("Security", StringComparison.Ordinal));

        // The rows that were read keep their state and numbers.
        var done = EventLogText.HostState(harness.B2.Localizer, EventLogHostState.Done);
        Assert.Equal((done, records, true), (document.Hosts[0].StateText, document.Hosts[0].Records, document.Hosts[0].Coverage is not null));

        release.SetResult();
        await run.WaitAsync(Limit, TestContext.Current.CancellationToken);

        Assert.Equal(4, document.Hosts.Count);
        Assert.All(document.Hosts, h => Assert.Equal(done, h.StateText));
        Assert.All(document.Hosts.Take(2), h => Assert.StartsWith("Security", h.KindText, StringComparison.Ordinal));
        Assert.All(document.Hosts.Skip(2), h => Assert.StartsWith("Directory Service", h.KindText, StringComparison.Ordinal));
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
    public async Task Shell_OpensOneTabPerWindow_WithoutRunningIt()
    {
        var harness = await EventLogHarness.CreateAsync();
        using var shell = CreateShell(harness);
        Assert.NotNull(shell.CommandPalette.Find("events.hardening"));
        Assert.True(shell.OpenHardeningCommand.CanExecute(null));

        shell.OpenHardeningCommand.Execute(null);
        shell.OpenHardeningCommand.Execute(null);
        Assert.True(harness.Launcher.OpenHardening());

        var document = Assert.Single(shell.Documents.OfType<HardeningDocumentViewModel>());
        Assert.Same(document, shell.SelectedTab);
        Assert.False(document.IsLoading);
        Assert.Empty(harness.Connector.OpenedHosts);
        Assert.Contains(harness.Requests, r => r.Kind == EventLogDocumentKind.Hardening);
    }
}
