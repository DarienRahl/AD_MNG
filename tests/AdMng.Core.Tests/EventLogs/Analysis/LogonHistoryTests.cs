using AdMng.Core.EventLogs;
using AdMng.Core.EventLogs.Analysis;
using static AdMng.Testing.EventLogs.EventLogSamples;

namespace AdMng.Core.Tests.EventLogs.Analysis;

/// <summary>Logon history of a user – query plan and analysis (design note e2-dc-history.md).</summary>
public sealed class LogonHistoryTests
{
    private static readonly HistorySubject Jan = new(HistorySubjectKind.User, Sid(JanKowalski), JanKowalski)
    {
        UserPrincipalName = "jan.kowalski@contoso.test",
        DnsDomain = "contoso.test",
        NetBiosDomain = NetBiosDomain,
    };

    private static DateTimeOffset At(int minutes) => Morning.AddMinutes(minutes);

    private static EventLogRecord With(EventLogRecord record, string name, string value) =>
        record with { Data = [.. record.Data.Where(d => d.Key != name), KeyValuePair.Create(name, value)] };

    /// <summary>One attempt of each event of Jan Kowalski and of Zofia Żak.</summary>
    private static List<EventLogRecord> Records() =>
    [
        LogonSucceeded(Dc01, 1, At(1), JanKowalski, WawPc001Ip, null, logonType: 3),
        TicketGranted(Dc02, 2, At(2), JanKowalski, WawPc001Ip),
        KerberosPreAuthFailed(Dc02, 3, At(3), JanKowalski, WawPc001Ip),
        CredentialValidation(Dc02, 4, At(4), JanKowalski, WawPc002),
        CredentialValidation(Dc02, 5, At(5), JanKowalski, WawPc002, status: "0x0"),
        LogonFailed(Dc01, 6, At(6), JanKowalski, KrkLt001Ip, KrkLt001),
        TicketGranted(Dc01, 7, At(7), JanKowalski, VpnIp, status: "0x6"),
        ServiceTicket(Dc01, 8, At(8), JanKowalski, "SRV-PLIKI01$", WawPc001Ip),
        LogonSucceeded(Dc01, 11, At(11), ZofiaZak, KrkLt001Ip, null),
        TicketGranted(Dc02, 12, At(12), ZofiaZak, KrkLt001Ip),
        KerberosPreAuthFailed(Dc02, 13, At(13), ZofiaZak, KrkLt001Ip),
        CredentialValidation(Dc02, 14, At(14), ZofiaZak, KrkLt001),
        LogonFailed(Dc01, 15, At(15), ZofiaZak, KrkLt001Ip, KrkLt001),
        ServiceTicket(Dc01, 16, At(16), ZofiaZak, "SRV-PLIKI01$", KrkLt001Ip),
    ];

    [Fact]
    public void Queries_BySidAndByName_ServiceTicketsOnlyWhenAsked()
    {
        var to = Morning.AddDays(1);

        var queries = LogonHistory.Queries(Jan, Morning, to, serviceTickets: false);
        var withTickets = LogonHistory.Queries(Jan, Morning, to, serviceTickets: true);

        Assert.Equal(4, queries.Count);
        Assert.Equal([4624], queries[0].EventIds);
        Assert.Equal(("TargetUserSid", Sid(JanKowalski)), (queries[0].Data[0].Name, Assert.Single(queries[0].Data[0].Values)));
        Assert.Equal([4768, 4771], queries[1].EventIds);
        Assert.Equal("TargetSid", queries[1].Data[0].Name);
        Assert.Equal([4768], queries[2].EventIds);
        Assert.Equal((EventAuditOutcome?)EventAuditOutcome.Failure, queries[2].Outcome);
        Assert.Equal([4776, 4625], queries[3].EventIds);
        Assert.Null(queries[3].Outcome);
        Assert.Equal(["jan.kowalski", "JAN.KOWALSKI", "Jan.Kowalski", "jan.kowalski@contoso.test", "Jan.Kowalski@contoso.test"],
            queries[3].Data[0].Values);
        Assert.Equal(queries[3].Data[0].Values, queries[2].Data[0].Values);
        Assert.All(queries, q => Assert.DoesNotContain(4769, q.EventIds));

        Assert.Equal(5, withTickets.Count);
        Assert.Equal([4769], withTickets[4].EventIds);
        Assert.Equal("TargetUserName", withTickets[4].Data[0].Name);
        Assert.Equal(
            [
                "jan.kowalski@CONTOSO.TEST", "jan.kowalski@contoso.test", "JAN.KOWALSKI@CONTOSO.TEST", "JAN.KOWALSKI@contoso.test",
                "Jan.Kowalski@CONTOSO.TEST", "Jan.Kowalski@contoso.test",
            ],
            withTickets[4].Data[0].Values);
        Assert.All(withTickets, q =>
        {
            Assert.Equal(("Security", (DateTimeOffset?)Morning, (DateTimeOffset?)to), (q.Channel, q.From, q.To));
            EventQueryXml.Build(q);
        });
        // Without the DNS domain name there is no realm to ask for.
        Assert.Equal(4, LogonHistory.Queries(Jan with { DnsDomain = null }, Morning, to, serviceTickets: true).Count);
    }

    [Fact]
    public void Queries_NamesWithQuotes_EveryQueryBuilds_AGroupHasNone()
    {
        var obrien = new HistorySubject(HistorySubjectKind.User, Sid("obrien"), "o'brien") { UserPrincipalName = "o'b\"rien@contoso.test", DnsDomain = "contoso.test" };

        var queries = LogonHistory.Queries(obrien, Morning, Morning.AddDays(1), serviceTickets: true);

        Assert.Equal(["o'brien", "O'BRIEN", "O'Brien"], queries[3].Data[0].Values);
        Assert.All(queries, q => EventQueryXml.Build(q));
        var group = new HistorySubject(HistorySubjectKind.Group, DomainSid + "-2001", "GG_Ksiegowosc");
        Assert.Throws<ArgumentException>(() => LogonHistory.Queries(group, Morning, Morning, false));
        Assert.Throws<ArgumentException>(() => LogonHistory.Analyze([], group, []));
        Assert.Throws<ArgumentException>(() => LogonHistory.Queries(Jan, Morning, Morning.AddMinutes(-1), false));
    }

    [Fact]
    public void Queries_SelectExactlyTheSubjectsRecords()
    {
        var records = Records();

        var selected = LogonHistory.Queries(Jan, Morning, Morning.AddDays(1), serviceTickets: true)
            .SelectMany(q => EventLogMatcher.Apply(q, records)).Select(r => r.RecordId).Distinct().Order();

        Assert.Equal([1L, 2, 3, 4, 5, 6, 7, 8], selected);
    }

    [Fact]
    public void Analyze_MethodsResultsAndSources_NewestFirst_OtherAccountsDropped()
    {
        var report = LogonHistory.Analyze(Records(), Jan, [Dc01]);

        Assert.Equal([8L, 7, 6, 5, 4, 3, 2, 1], report.Entries.Select(e => e.Record.RecordId));
        Assert.Equal(
            [
                (LogonMethod.ServiceTicket, true, "0x0"), (LogonMethod.KerberosTicket, false, "0x6"), (LogonMethod.Logon, false, "0xC000006A"),
                (LogonMethod.Ntlm, true, "0x00000000"), (LogonMethod.Ntlm, false, "0xC000006A"), (LogonMethod.PreAuthentication, false, "0x18"),
                (LogonMethod.KerberosTicket, true, "0x0"), (LogonMethod.Logon, true, null),
            ],
            report.Entries.Select(e => (e.Method, e.Succeeded, e.Result?.Display)));

        var ticket = report.Entries[0];
        Assert.Equal(("SRV-PLIKI01$", WawPc001Ip, "dc01.contoso.test"), (ticket.Service, ticket.Address, ticket.DomainController));
        Assert.Equal(new AttemptSource(AttemptSourceKind.IpAddress, WawPc001Ip), ticket.Source);
        var failed = report.Entries[2];
        Assert.Equal((3, KrkLt001, KrkLt001Ip), (failed.LogonType, failed.Workstation, failed.Address));
        Assert.Equal(new AttemptSource(AttemptSourceKind.Workstation, WawPc002), report.Entries[3].Source);
        Assert.Null(report.Entries[3].Service);

        Assert.Equal((4, 4), (report.SuccessCount, report.FailureCount));
        // Most failures first, then most successes, then the latest.
        Assert.Equal(
            [
                (AttemptSourceKind.IpAddress, WawPc001Ip, 3, 1), (AttemptSourceKind.Workstation, WawPc002, 1, 1),
                (AttemptSourceKind.IpAddress, VpnIp, 0, 1), (AttemptSourceKind.IpAddress, KrkLt001Ip, 0, 1),
            ],
            report.Sources.Select(s => (s.Source.Kind, s.Source.Value, s.Successes, s.Failures)));
        Assert.Equal((At(1), At(8)), (report.Sources[0].First, report.Sources[0].Last));
    }

    [Fact]
    public void Analyze_NameMatchedAttemptsOfAnotherDomainOrComputerAreDropped()
    {
        var mine = LogonFailed(Dc01, 1, At(1), JanKowalski, KrkLt001Ip, KrkLt001);
        var noDomain = With(LogonFailed(Dc01, 2, At(2), "jan.kowalski@contoso.test", KrkLt001Ip, KrkLt001), "TargetDomainName", " ");
        var dnsDomain = With(LogonFailed(Dc01, 3, At(3), "JAN.KOWALSKI", KrkLt001Ip, KrkLt001), "TargetDomainName", "Contoso.Test.");
        var otherDomain = With(LogonFailed(Dc01, 4, At(4), JanKowalski, KrkLt001Ip, KrkLt001), "TargetDomainName", "FABRIKAM");
        var localAccount = With(LogonFailed(Dc01, 5, At(5), JanKowalski, KrkLt001Ip, KrkLt001), "TargetDomainName", "DC01");
        var otherRealm = With(TicketGranted(Dc01, 6, At(6), JanKowalski, VpnIp, status: "0x6"), "TargetDomainName", "FABRIKAM.TEST");
        var ticketOfOtherRealm = With(ServiceTicket(Dc01, 7, At(7), JanKowalski, "SRV-PLIKI01$", VpnIp), "TargetUserName", "jan.kowalski@FABRIKAM.TEST");
        var namedByDomain = CredentialValidation(Dc01, 8, At(8), @"CONTOSO\jan.kowalski", WawPc001);

        EventLogRecord[] records = [mine, noDomain, dnsDomain, otherDomain, localAccount, otherRealm, ticketOfOtherRealm, namedByDomain];

        var report = LogonHistory.Analyze(records, Jan, []);

        Assert.Equal([8L, 3, 2, 1], report.Entries.Select(e => e.Record.RecordId));
        // Without the domain names nothing can be dropped for its domain.
        var unknown = Jan with { DnsDomain = null, NetBiosDomain = null };
        Assert.Equal(8, LogonHistory.Analyze(records, unknown, []).Entries.Count);
    }

    [Fact]
    public void Analyze_SidDecidesWhenTheRecordHasOne_AndServiceTicketsNeedTheLogonName()
    {
        // Jan's UPN starts like another account's logon name: that account's ticket is not Jan's.
        var renamed = Jan with { SamAccountName = "jkowalski" };
        var otherTicket = ServiceTicket(Dc01, 1, At(1), JanKowalski, "SRV-PLIKI01$", WawPc001Ip);
        var myTicket = ServiceTicket(Dc01, 2, At(2), "JKowalski", "SRV-PLIKI01$", WawPc001Ip, status: "0x6");
        // The NTLM and Kerberos events: the SID wins over a matching name.
        var sameNameOtherSid = With(TicketGranted(Dc01, 3, At(3), "jkowalski", WawPc001Ip), "TargetSid", Sid(ZofiaZak));

        var report = LogonHistory.Analyze([otherTicket, myTicket, sameNameOtherSid], renamed, []);

        var entry = Assert.Single(report.Entries);
        Assert.Equal((2L, false), (entry.Record.RecordId, entry.Succeeded));
    }

    [Fact]
    public void Analyze_NtlmRetryOfThePdcEmulatorIsOneAttempt_DuplicatesDropped()
    {
        var atDc02 = CredentialValidation(Dc02, 1, At(1), JanKowalski, WawPc001);
        var retry = CredentialValidation(Dc01, 2, At(1).AddSeconds(2), "JAN.KOWALSKI", WawPc001);
        var later = CredentialValidation(Dc01, 3, At(30), JanKowalski, WawPc001);
        EventLogRecord[] records = [atDc02, retry, later, atDc02, later];

        var report = LogonHistory.Analyze(records, Jan, ["dc01.contoso.test."]);

        Assert.Equal([3L, 1], report.Entries.Select(e => e.Record.RecordId));
        Assert.Equal(2, Assert.Single(report.Sources).Failures);
        Assert.Equal(3, LogonHistory.Analyze(records, Jan, []).Entries.Count);
    }

    [Fact]
    public void Analyze_LocalAndUnknownSources()
    {
        var local = LogonSucceeded(Dc01, 1, At(1), JanKowalski, "::1", null, logonType: 2);
        var nowhere = CredentialValidation(Dc02, 2, At(2), JanKowalski, null);

        var report = LogonHistory.Analyze([local, nowhere], Jan, []);

        Assert.Equal(
            [new AttemptSource(AttemptSourceKind.Unknown, string.Empty), new AttemptSource(AttemptSourceKind.Local, "dc01.contoso.test")],
            report.Entries.Select(e => e.Source));
        Assert.Equal(2, report.Entries[1].LogonType);
    }

    [Fact]
    public void Requirements_CoverBothOutcomes_ServiceTicketsOnlyWhenAsked()
    {
        var requirements = LogonHistory.Requirements(serviceTickets: false);

        Assert.Equal(
            [
                (4624, "Logon", EventAuditOutcome.Success), (4625, "Logon", EventAuditOutcome.Failure),
                (4768, "KerberosAuthenticationService", EventAuditOutcome.Success), (4771, "KerberosAuthenticationService", EventAuditOutcome.Failure),
                (4776, "CredentialValidation", EventAuditOutcome.Success), (4776, "CredentialValidation", EventAuditOutcome.Failure),
            ],
            requirements.Select(r => (r.EventId, r.Subcategory.Id, r.Outcome)));
        var withTickets = LogonHistory.Requirements(serviceTickets: true);
        Assert.Equal((4769, "KerberosServiceTicketOperations"), (withTickets[^1].EventId, withTickets[^1].Subcategory.Id));
        Assert.Equal(requirements, withTickets.Take(requirements.Count));

        // The success records prove their requirement, so no probe is needed for it.
        EventLogRecord[] records = [ServiceTicket(Dc01, 1, At(1), JanKowalski, "SRV-PLIKI01$", WawPc001Ip)];
        var coverage = SecurityRecords.Covered(Dc01, Morning);
        var evidence = AuditEvidence.Evaluate(withTickets, records, [coverage], Morning, At(2), [], [Dc01]);
        Assert.Equal(AuditEvidenceState.Seen, evidence.Single(e => e.Requirement.EventId == 4769).State);
        var probes = AuditEvidence.Probes(withTickets, records, [coverage], Morning, At(2), [Dc01]);
        Assert.DoesNotContain(4769, probes.Single().Requirements.Select(r => r.EventId));
    }

    [Fact]
    public void ToString_HoldsNoDirectoryValue()
    {
        var report = LogonHistory.Analyze(Records(), Jan, []);

        foreach (var text in new[] { report.ToString(), report.Entries[0].ToString(), report.Sources[0].ToString() })
        {
            Assert.DoesNotContain("kowalski", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("contoso", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("10.10.", text, StringComparison.Ordinal);
        }
    }
}
