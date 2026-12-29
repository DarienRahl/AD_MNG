using AdMng.Core.EventLogs;
using AdMng.Core.EventLogs.Analysis;
using AdMng.Testing;
using AdMng.Testing.EventLogs;
using S = AdMng.Testing.EventLogs.EventLogSamples;

namespace AdMng.Core.Tests.EventLogs.Analysis;

/// <summary>The counting of the hardening readiness check (design note e3-hardening-readiness.md 2.2 and 3).</summary>
public sealed class HardeningAggregatorTests
{
    private static readonly DateTimeOffset From = S.Morning.AddHours(-1);
    private static readonly DateTimeOffset To = S.Morning.AddHours(2);
    private static readonly string Dc1 = S.Dc01.ToLowerInvariant();
    private static readonly string Dc2 = S.Dc02.ToLowerInvariant();

    [Fact]
    public async Task Scenario_EveryQueryOfBothPasses_CountsEachEventOnce()
    {
        var events = await RunAsync(S.HardeningScenario());

        Assert.Equal(
            [
                (KerberosUsage.Refused, "jozef.zak", "krbtgt", (long?)null, 1L),
                (KerberosUsage.Ticket, S.JanKowalski, S.SqlService, 0x17, 1),
                (KerberosUsage.SessionKey, S.SrvApp01, "krbtgt", 0x17, 1),
                (KerberosUsage.Ticket, S.ZofiaZak, S.SqlService, 0x17, 1),
            ],
            events.Kerberos.Select(k => (k.Usage, k.Account, k.Service, k.EncryptionType, k.Count)));
        Assert.Equal(
            [
                (S.ZofiaZak, (NtlmVersion?)NtlmVersion.V1, 4624),
                (S.JanKowalski, null, 4776),
                (S.JanKowalski, NtlmVersion.V2, 4624),
            ],
            events.Ntlm.Select(n => (n.Account, n.Version, n.EventId)));
        Assert.Equal(1, events.AnonymousLogons);
        Assert.Equal(
            [
                ("10.10.0.30", "CONTOSO\\svc-ldap", LdapBindType.Simple, 2L),
                ("fe80::1%3", "CN=Skaner,OU=Sprzęt,DC=contoso,DC=test", LdapBindType.Unsigned, 1),
            ],
            events.LdapClients.Select(c => (c.Address!, c.Identity, c.BindType, c.Count)));
        Assert.Equal([Dc1, Dc2], events.LdapDomainControllers.Select(d => d.DomainController));
        var first = events.LdapDomainControllers[0];
        Assert.Equal((120L, 7L, 3L, true), (first.SimpleBinds, first.UnsignedBinds, first.Binds, first.DetailsLogged));
        Assert.Equal(S.Morning.AddHours(-20), first.SigningNotRequired);
        var second = events.LdapDomainControllers[1];
        Assert.Equal((3L, 0L, 0L, false), (second.SimpleBinds, second.UnsignedBinds, second.Binds, second.DetailsLogged));
        Assert.Null(second.SigningNotRequired);
        Assert.Equal((0, 0, 0), (events.KerberosNotListed, events.NtlmNotListed, events.LdapNotListed));
    }

    [Fact]
    public async Task Scenario_OnePartOnly_ReadsOnlyThatPart()
    {
        var events = await RunAsync(S.HardeningScenario(), HardeningParts.Ntlm);

        Assert.NotEmpty(events.Ntlm);
        Assert.Empty(events.Kerberos);
        Assert.Empty(events.LdapClients);
        Assert.Empty(events.LdapDomainControllers);
    }

    [Theory]
    // Weak ticket, weak session key, weak pre-authentication: one row, under the ticket.
    [InlineData("0x17", "0x17", "0x17", KerberosUsage.Ticket)]
    // AES ticket: the session key decides.
    [InlineData("0x12", "0x17", "0x17", KerberosUsage.SessionKey)]
    // AES ticket and session key: the pre-authentication.
    [InlineData("0x12", "0x12", "0x17", KerberosUsage.PreAuthentication)]
    [InlineData("0x12", "0x12", "0x3", KerberosUsage.PreAuthentication)]
    public void OneEventMatchingSeveralQueries_IsCountedOnce(string ticket, string session, string preAuthentication, KerberosUsage usage)
    {
        var record = S.KerberosTgt(S.Dc01, 1, S.Morning, S.JanKowalski, S.WawPc001Ip, ticket, session, preAuthentication);
        var aggregator = new HardeningAggregator();

        foreach (var query in HardeningQueries.Security(HardeningParts.Kerberos, From, To))
        {
            aggregator.Add(query, record);
        }

        var use = Assert.Single(aggregator.Snapshot().Kerberos);
        Assert.Equal((usage, 1L), (use.Usage, use.Count));
    }

    [Fact]
    public void AesEverywhere_IsNotCounted()
    {
        var record = S.KerberosTgt(S.Dc01, 1, S.Morning, S.JanKowalski, S.WawPc001Ip, "0x12", "0x12", "0x11");
        var aggregator = new HardeningAggregator();

        foreach (var query in HardeningQueries.Security(HardeningParts.Kerberos, From, To))
        {
            aggregator.Add(query, record);
        }

        Assert.Empty(aggregator.Snapshot().Kerberos);
    }

    [Theory]
    [InlineData("0xe")]
    [InlineData("0xE")]
    public void Refused_IsCountedOnceWithoutAType(string status)
    {
        var record = S.KerberosTgt(S.Dc01, 1, S.Morning, S.JanKowalski, S.WawPc001Ip, sessionKeyType: "0x17", preAuthEncryptionType: "0x17",
            status: status, accountSid: "S-1-0-0");
        var aggregator = new HardeningAggregator();

        foreach (var query in HardeningQueries.Security(HardeningParts.Kerberos, From, To))
        {
            aggregator.Add(query, record);
        }

        var use = Assert.Single(aggregator.Snapshot().Kerberos);
        Assert.Equal((KerberosUsage.Refused, (long?)null, (string?)null), (use.Usage, use.EncryptionType, use.AccountSid));
        Assert.Equal((S.DnsDomain, KerberosTicketKind.TicketGrantingTicket), (use.Realm, use.Kind));
    }

    [Fact]
    public void ServiceTicketAccount_LosesItsRealmAndGroupsWithoutRegardToCase()
    {
        var sid = S.DomainSid + "-1601";
        var aggregator = new HardeningAggregator();
        var query = Kerberos(HardeningQueryKind.KerberosTicket);
        aggregator.Add(query, S.KerberosServiceTicket(S.Dc01, 1, S.Morning, "Jan.Kowalski", S.SqlService, sid, S.WawPc001Ip, "0x17"));
        aggregator.Add(query, S.KerberosServiceTicket(S.Dc02, 2, S.Morning.AddMinutes(5), S.JanKowalski, "SVC-SQL", sid, S.WawPc001Ip, "0x17"));
        aggregator.Add(query, S.KerberosServiceTicket(S.Dc01, 3, S.Morning.AddMinutes(1), S.JanKowalski, S.SqlService, sid, S.KrkLt001Ip, "0x17"));

        var uses = aggregator.Snapshot().Kerberos;

        Assert.Equal(2, uses.Count);
        var first = uses[0];
        Assert.Equal(("Jan.Kowalski", S.DnsDomain, S.SqlService, sid), (first.Account, first.Realm, first.Service, first.ServiceSid));
        Assert.Null(first.AccountSid);
        Assert.Equal((KerberosTicketKind.ServiceTicket, S.WawPc001Ip, 2L), (first.Kind, first.Address, first.Count));
        Assert.Equal((S.Morning, S.Morning.AddMinutes(5)), (first.First, first.Last));
        Assert.Equal([Dc1, Dc2], first.DomainControllers);
    }

    [Theory]
    [InlineData("jan@firma.test@CONTOSO.TEST", "jan@firma.test")]
    [InlineData("SRV-APP01$@CONTOSO.TEST", "SRV-APP01$")]
    [InlineData("CONTOSO\\jan.kowalski@CONTOSO.TEST", "jan.kowalski")]
    [InlineData("jan.kowalski@OTHER.TEST", "jan.kowalski@OTHER.TEST")]
    [InlineData("jan.kowalski", "jan.kowalski")]
    public void ServiceTicketAccountName(string logged, string expected)
    {
        var aggregator = new HardeningAggregator();
        aggregator.Add(Kerberos(HardeningQueryKind.KerberosTicket), Record(4769, ("TargetUserName", logged), ("TargetDomainName", "CONTOSO.TEST"),
            ("ServiceName", S.SqlService), ("TicketEncryptionType", "0x17")));

        Assert.Equal(expected, Assert.Single(aggregator.Snapshot().Kerberos).Account);
    }

    [Fact]
    public void KerberosRows_RefusedFirstThenDesThenRc4ByCount()
    {
        var aggregator = new HardeningAggregator();
        var ticket = Kerberos(HardeningQueryKind.KerberosTicket);
        var refused = Kerberos(HardeningQueryKind.KerberosRefused);
        for (var i = 0; i < 3; i++)
        {
            aggregator.Add(ticket, S.KerberosTgt(S.Dc01, i, S.Morning, S.ZofiaZak, S.KrkLt001Ip, "0x17"));
        }

        aggregator.Add(ticket, S.KerberosTgt(S.Dc01, 10, S.Morning, S.JanKowalski, S.WawPc001Ip, "0x18"));
        aggregator.Add(ticket, S.KerberosTgt(S.Dc01, 11, S.Morning, S.PawelLewandowski, S.WawPc002Ip, "0x3"));
        aggregator.Add(refused, S.KerberosTgt(S.Dc01, 12, S.Morning, S.LukaszWisniewski, S.WawPc002Ip, status: "0xe"));

        Assert.Equal(
            [(S.LukaszWisniewski, 1L), (S.PawelLewandowski, 1), (S.ZofiaZak, 3), (S.JanKowalski, 1)],
            aggregator.Snapshot().Kerberos.Select(k => (k.Account, k.Count)));
    }

    [Fact]
    public void Ntlm_OldVersionsFirstAndAnonymousApart()
    {
        var aggregator = new HardeningAggregator();
        var logon = Ntlm(HardeningQueryKind.NtlmLogon);
        var validation = Ntlm(HardeningQueryKind.NtlmValidation);
        aggregator.Add(logon, S.NtlmLogon(S.Dc01, 1, S.Morning, S.JanKowalski, S.WawPc001Ip, "waw-pc001"));
        aggregator.Add(logon, S.NtlmLogon(S.Dc01, 2, S.Morning.AddMinutes(1), S.JanKowalski, S.WawPc001Ip, "WAW-PC001$"));
        aggregator.Add(logon, S.NtlmLogon(S.Dc01, 3, S.Morning, S.ZofiaZak, "::ffff:10.20.5.40", null, "LM"));
        aggregator.Add(logon, S.AnonymousLogon(S.Dc01, 4, S.Morning, S.SrvPliki01Ip));
        aggregator.Add(logon, S.AnonymousLogon(S.Dc02, 5, S.Morning, null, "NTLM V2"));
        aggregator.Add(logon, Record(4624, ("TargetUserName", "anonymous logon"), ("LmPackageName", "NTLM V1")));
        aggregator.Add(validation, S.CredentialValidation(S.Dc02, 6, S.Morning, "CONTOSO\\grazyna.dabrowska", "\\\\KRK-LT001", "0x0"));
        // A failed check is not a use of NTLM that would stop working.
        aggregator.Add(validation, S.CredentialValidation(S.Dc02, 7, S.Morning, S.ZofiaZak, "KRK-LT001", "0xc000006a"));
        // Not an NTLM logon.
        aggregator.Add(logon, S.LogonSucceeded(S.Dc01, 8, S.Morning, S.JanKowalski, S.WawPc001Ip, "WAW-PC001"));

        var events = aggregator.Snapshot();

        Assert.Equal(3, events.AnonymousLogons);
        Assert.Equal(
            [
                (S.ZofiaZak, (NtlmVersion?)NtlmVersion.LanManager, (string?)null, (string?)"10.20.5.40", 1L),
                (S.JanKowalski, NtlmVersion.V2, "WAW-PC001", "10.10.1.21", 2),
                ("grazyna.dabrowska", null, "KRK-LT001", null, 1),
            ],
            events.Ntlm.Select(n => (n.Account, n.Version, n.Workstation, n.Address, n.Count)));
        Assert.True(events.Ntlm[0].IsOldVersion);
        Assert.Equal((4776, (string?)null), (events.Ntlm[2].EventId, events.Ntlm[2].Domain));
        Assert.Equal((S.NetBiosDomain, S.Sid(S.JanKowalski)), (events.Ntlm[1].Domain, events.Ntlm[1].AccountSid));
    }

    [Theory]
    [InlineData("10.0.0.5:51000", "10.0.0.5")]
    [InlineData("10.0.0.5", "10.0.0.5")]
    [InlineData("[fe80::1]:51000", "fe80::1")]
    [InlineData("fe80::1%3:51000", "fe80::1%3")]
    [InlineData("::1:51000", "::1")]
    [InlineData("::1", "::1")]
    [InlineData("fe80::1", "fe80::1")]
    [InlineData("[::ffff:10.0.0.5]:51000", "10.0.0.5")]
    [InlineData("::ffff:10.0.0.5:51000", "10.0.0.5")]
    [InlineData("SRV-APP01.contoso.test:51000", "srv-app01.contoso.test")]
    [InlineData("", null)]
    public void LdapClientAddress_LosesThePort(string client, string? expected)
    {
        var aggregator = new HardeningAggregator();
        aggregator.Add(Ldap(HardeningQueryKind.LdapBind), S.LdapBind(S.Dc01, 1, S.Morning, client, "CONTOSO\\a", "1"));

        Assert.Equal(expected, Assert.Single(aggregator.Snapshot().LdapClients).Address);
    }

    [Fact]
    public void LdapBinds_GroupByAddressIdentityAndType()
    {
        var aggregator = new HardeningAggregator();
        var bind = Ldap(HardeningQueryKind.LdapBind);
        aggregator.Add(bind, S.LdapBind(S.Dc01, 1, S.Morning, "10.0.0.5:1", "CONTOSO\\App", "0"));
        aggregator.Add(bind, S.LdapBind(S.Dc02, 2, S.Morning, "10.0.0.5:2", "contoso\\app", "0"));
        aggregator.Add(bind, S.LdapBind(S.Dc01, 3, S.Morning, "10.0.0.5:3", "CONTOSO\\App", "1"));
        aggregator.Add(bind, S.LdapBind(S.Dc01, 4, S.Morning, "10.0.0.5:4", "CONTOSO\\App", "7"));

        var events = aggregator.Snapshot();

        Assert.Equal(
            [(LdapBindType.Unsigned, 2L), (LdapBindType.Simple, 1), (LdapBindType.Other, 1)],
            events.LdapClients.Select(c => (c.BindType, c.Count)));
        Assert.Equal([Dc1, Dc2], events.LdapClients[0].DomainControllers);
        Assert.Equal([3L, 1L], events.LdapDomainControllers.Select(d => d.Binds));
    }

    [Fact]
    public void LdapSummaries_TheLatestOfEachWins()
    {
        var aggregator = new HardeningAggregator();
        var summary = Ldap(HardeningQueryKind.LdapSummary);
        aggregator.Add(summary, S.LdapBindSummary(S.Dc01, 2, S.Morning.AddHours(1), 5, 6));
        aggregator.Add(summary, S.LdapBindSummary(S.Dc01, 1, S.Morning.AddHours(-23), 100, 200));
        aggregator.Add(summary, S.LdapRejectedSummary(S.Dc01, 3, S.Morning, 8, 9));
        aggregator.Add(summary, S.LdapSigningNotRequired(S.Dc01, 4, S.Morning));
        aggregator.Add(summary, S.LdapSigningNotRequired(S.Dc01, 5, S.Morning.AddHours(-24)));

        var dc = Assert.Single(aggregator.Snapshot().LdapDomainControllers);

        Assert.Equal((S.Morning.AddHours(1), 5L, 6L), (dc.SummaryTime, dc.SimpleBinds, dc.UnsignedBinds));
        Assert.Equal((S.Morning, 8L, 9L), (dc.RejectedTime, dc.RejectedSimpleBinds, dc.RejectedUnsignedBinds));
        Assert.Equal(S.Morning, dc.SigningNotRequired);
        Assert.False(dc.DetailsLogged);
    }

    [Fact]
    public void PastTheGroupLimit_EventsAreCountedAsNotListed()
    {
        var aggregator = new HardeningAggregator(maxGroups: 2);
        var ticket = Kerberos(HardeningQueryKind.KerberosTicket);
        var logon = Ntlm(HardeningQueryKind.NtlmLogon);
        var bind = Ldap(HardeningQueryKind.LdapBind);
        for (var i = 0; i < 4; i++)
        {
            var account = S.Accounts[i];
            aggregator.Add(ticket, S.KerberosTgt(S.Dc01, i, S.Morning, account, S.WawPc001Ip, "0x17"));
            aggregator.Add(logon, S.NtlmLogon(S.Dc01, 10 + i, S.Morning, account, S.WawPc001Ip, null));
            aggregator.Add(bind, S.LdapBind(S.Dc01, 20 + i, S.Morning, "10.0.0.1:1", account, "1"));
        }

        // A row that exists keeps counting.
        aggregator.Add(ticket, S.KerberosTgt(S.Dc01, 30, S.Morning, S.Accounts[0], S.WawPc001Ip, "0x17"));

        var events = aggregator.Snapshot();

        Assert.Equal((2, 2, 2), (events.Kerberos.Count, events.Ntlm.Count, events.LdapClients.Count));
        Assert.Equal((2, 2, 2), (events.KerberosNotListed, events.NtlmNotListed, events.LdapNotListed));
        Assert.Equal(2, events.Kerberos.Single(k => k.Account == S.Accounts[0]).Count);
        // The DC's count of binds is complete, whatever the list holds.
        Assert.Equal(4, events.LdapDomainControllers[0].Binds);
    }

    [Fact]
    public void Evidence_OneRecordPerDcEventAndOutcome_ProvesTheAudit()
    {
        var aggregator = new HardeningAggregator();
        var ticket = Kerberos(HardeningQueryKind.KerberosTicket);
        for (var i = 0; i < 5; i++)
        {
            aggregator.Add(ticket, S.KerberosTgt(S.Dc01, i, S.Morning, S.JanKowalski, S.WawPc001Ip, "0x17"));
        }

        aggregator.Add(ticket, S.KerberosTgt(S.Dc02, 10, S.Morning, S.JanKowalski, S.WawPc001Ip, "0x12"));
        aggregator.Add(Kerberos(HardeningQueryKind.KerberosRefused), S.KerberosTgt(S.Dc01, 11, S.Morning, S.ZofiaZak, S.WawPc001Ip, status: "0xe"));

        var evidence = aggregator.Snapshot().Evidence;

        Assert.Equal([(Dc1, false), (Dc1, true), (Dc2, false)],
            evidence.Select(r => (r.Host.ToLowerInvariant(), r.IsAuditFailure)));
        var entries = AuditEvidence.Evaluate(HardeningQueries.Requirements(HardeningParts.Kerberos), evidence, [], From, To, [], [S.Dc01]);
        Assert.Equal(
            [(4768, EventAuditOutcome.Success, AuditEvidenceState.Seen), (4768, EventAuditOutcome.Failure, AuditEvidenceState.Seen)],
            entries.Where(e => e.State == AuditEvidenceState.Seen).Select(e => (e.Requirement.EventId, e.Requirement.Outcome, e.State)));
    }

    [Fact]
    public void RecordsWithoutTheirValues_DoNotThrow()
    {
        var aggregator = new HardeningAggregator();
        foreach (var kind in Enum.GetValues<HardeningQueryKind>())
        {
            var query = new HardeningQuery(kind, new EventLogQuery { Channel = "Security" });
            foreach (var id in new[] { 4624, 4768, 4769, 4776, 2886, 2887, 2888, 2889, 1 })
            {
                aggregator.Add(query, Record(id));
                aggregator.Add(query, Record(id, ("TargetUserName", "@"), ("TicketEncryptionType", "garbage"), ("Status", "0xe"),
                    ("LmPackageName", "NTLM V2"), ("IpAddress", "-"), ("Data1", ":"), ("Data2", " "), ("Data3", "x")));
            }
        }

        var events = aggregator.Snapshot();

        Assert.NotEmpty(events.LdapClients);
        Assert.All(events.Kerberos, k => Assert.Equal(KerberosUsage.Refused, k.Usage));
    }

    [Fact]
    public async Task ParallelHosts_CountEveryEvent()
    {
        var aggregator = new HardeningAggregator();
        var query = Kerberos(HardeningQueryKind.KerberosTicket);
        var records = Enumerable.Range(0, 2_000)
            .Select(i => S.KerberosTgt(i % 2 == 0 ? S.Dc01 : S.Dc02, i, S.Morning.AddSeconds(i), S.Accounts[i % S.Accounts.Count], S.WawPc001Ip, "0x17"))
            .ToList();

        await Parallel.ForEachAsync(records, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (record, _) =>
        {
            aggregator.Add(query, record);
            return ValueTask.CompletedTask;
        });

        var events = aggregator.Snapshot();
        Assert.Equal(S.Accounts.Count, events.Kerberos.Count);
        Assert.Equal(2_000, events.Kerberos.Sum(k => k.Count));
    }

    [Fact]
    public void AccountNames_OfTheWindowsDomain_MostEventsFirst()
    {
        var aggregator = new HardeningAggregator();
        var queries = HardeningQueries.Security(HardeningParts.Kerberos, From, To);
        var records = S.HardeningScenario().Where(r => r.EventId is 4768 or 4769).ToList();
        records.Add(S.KerberosServiceTicket(S.Dc01, 50, S.Morning, S.ZofiaZak, "SRV-OBCY", "S-1-5-21-1-2-3-1105", S.KrkLt001Ip, "0x17"));
        records.Add(Record(4769, ("TargetUserName", "obcy@OTHER.TEST"), ("TargetDomainName", "OTHER.TEST"), ("ServiceName", S.SqlService),
            ("ServiceSid", S.DomainSid + "-1601"), ("TicketEncryptionType", "0x17")));
        foreach (var record in records)
        {
            foreach (var query in queries)
            {
                aggregator.Add(query, record);
            }
        }

        var events = aggregator.Snapshot();

        // Clients and services of the domain; krbtgt, the other realm and a service of another domain are left out.
        Assert.Equal([S.SqlService, S.ZofiaZak, S.JanKowalski, "jozef.zak", S.SrvApp01], events.AccountNames(S.DomainSid, "contoso.test"));
        Assert.Equal([S.SqlService, S.ZofiaZak], events.AccountNames(S.DomainSid, "contoso.test", max: 2));
        // Without the domain SID only the realm decides.
        Assert.Equal([S.ZofiaZak, S.JanKowalski, "jozef.zak"], events.AccountNames(null, "contoso.test"));
    }

    [Fact]
    public async Task ToString_CarriesNoValue()
    {
        var events = await RunAsync(S.HardeningScenario());

        var texts = new List<string> { events.ToString(), new HardeningAggregator().ToString() };
        texts.AddRange(events.Kerberos.Select(k => k.ToString()));
        texts.AddRange(events.Ntlm.Select(n => n.ToString()));
        texts.AddRange(events.LdapClients.Select(c => c.ToString()));
        texts.AddRange(events.LdapDomainControllers.Select(d => d.ToString()));
        texts.AddRange(HardeningQueries.Security(HardeningParts.All, From, To).Select(q => q.ToString()));

        foreach (var text in texts)
        {
            Assert.DoesNotContain("contoso", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("kowalski", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("svc-", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("10.", text, StringComparison.Ordinal);
        }
    }

    private static HardeningQuery Kerberos(HardeningQueryKind kind) =>
        HardeningQueries.Security(HardeningParts.Kerberos, From, To).Single(q => q.Kind == kind);

    private static HardeningQuery Ntlm(HardeningQueryKind kind) =>
        HardeningQueries.Security(HardeningParts.Ntlm, From, To).Single(q => q.Kind == kind);

    private static HardeningQuery Ldap(HardeningQueryKind kind) =>
        HardeningQueries.DirectoryService(HardeningParts.Ldap, From, To).Single(q => q.Kind == kind);

    private static long _recordId = 70_000;

    private static EventLogRecord Record(int eventId, params (string Name, string Value)[] data) => new()
    {
        Host = S.Dc01,
        Computer = S.Dc01,
        Channel = eventId is >= 2886 and <= 2889 ? HardeningQueries.DirectoryServiceChannel : "Security",
        EventId = eventId,
        RecordId = Interlocked.Increment(ref _recordId),
        TimeCreated = S.Morning,
        Keywords = EventLogRecord.AuditSuccessKeyword,
        Data = [.. data.Select(d => KeyValuePair.Create(d.Name, d.Value))],
    };

    /// <summary>Both passes as the runner reads them: every query on each DC through the fake reader.</summary>
    private static async Task<HardeningEvents> RunAsync(IReadOnlyList<EventLogRecord> records, HardeningParts parts = HardeningParts.All)
    {
        var connector = new FakeEventLogConnector().Add(records);
        var session = new FakeDirectoryBuilder().Build();
        var aggregator = new HardeningAggregator();
        var queries = HardeningQueries.Security(parts, From, To).Concat(HardeningQueries.DirectoryService(parts, From, To)).ToList();
        foreach (var host in records.Select(r => r.Host).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            await using var reader = await connector.OpenComputerAsync(host, session, TestContext.Current.CancellationToken);
            var channels = await reader.GetChannelsAsync(TestContext.Current.CancellationToken);
            foreach (var query in queries.Where(q => channels.Contains(q.Query.Channel, StringComparer.OrdinalIgnoreCase)))
            {
                await foreach (var record in reader.ReadAsync(query.Query, TestContext.Current.CancellationToken))
                {
                    aggregator.Add(query, record);
                }
            }
        }

        return aggregator.Snapshot();
    }
}
