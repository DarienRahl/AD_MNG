using AdMng.Core.EventLogs;
using AdMng.Core.EventLogs.Analysis;
using static AdMng.Testing.EventLogs.EventLogSamples;

namespace AdMng.Core.Tests.EventLogs.Analysis;

/// <summary>Who logged on to a computer – query plan and analysis (design note e2-computer-logons.md).</summary>
public sealed class ComputerLogonsTests
{
    private const string Host = WawPc001Host;
    private const string Jan = JanKowalski;
    private const string Zofia = ZofiaZak;

    private static DateTimeOffset At(int minutes) => Morning.AddMinutes(minutes);

    private static DateTimeOffset At(int minutes, int seconds) => Morning.AddMinutes(minutes).AddSeconds(seconds);

    private static ComputerLogonReport Analyze(params EventLogRecord[] records) =>
        ComputerLogons.Analyze(records, records, NetBiosDomain, DnsDomain);

    private static ComputerSession Single(params EventLogRecord[] records) => Assert.Single(Analyze(records).Sessions);

    private static EventLogRecord Logon(long id, int minutes, string account = Jan, string logonId = "0x100", int type = 2,
        string linked = "0x0", string process = "User32 ", string? address = "127.0.0.1") =>
        ComputerLogon(Host, id, At(minutes), account, logonId, type, address, linked, process);

    private static EventLogRecord Terminal(int eventId, long id, int minutes, string user = NetBiosDomain + @"\" + Jan, int session = 1,
        string? address = "LOCAL", int seconds = 2) => TerminalSession(Host, eventId, id, At(minutes, seconds), user, session, address);

    [Fact]
    public void Queries_SecurityInTwoAndRemoteDesktopInOne_AllBuild()
    {
        var to = Morning.AddDays(7);

        var security = ComputerLogons.SecurityQueries(Morning, to);
        var terminal = ComputerLogons.RemoteDesktopQueries(Morning, to);

        Assert.Equal([4624, 4634], security[0].EventIds);
        var data = Assert.Single(security[0].Data);
        Assert.Equal("LogonType", data.Name);
        Assert.Equal(["2", "10", "11"], data.Values);
        Assert.Equal([4647, 4778, 4779, 4800, 4801, 4608, 1100], security[1].EventIds);
        Assert.Empty(security[1].Data);
        var query = Assert.Single(terminal);
        Assert.Equal([21, 23, 24, 25], query.EventIds);
        Assert.Equal(ComputerLogons.RemoteDesktopChannel, query.Channel);
        Assert.All(security, q => Assert.Equal("Security", q.Channel));
        Assert.All([.. security, .. terminal], q =>
        {
            Assert.Equal(((DateTimeOffset?)Morning, (DateTimeOffset?)to), (q.From, q.To));
            Assert.Contains("TimeCreated", EventQueryXml.Build(q), StringComparison.Ordinal);
        });
        Assert.Throws<ArgumentException>(() => ComputerLogons.SecurityQueries(to, Morning));
        Assert.Throws<ArgumentException>(() => ComputerLogons.RemoteDesktopQueries(to, Morning));
    }

    [Fact]
    public void Queries_SelectTheSamplesTheyNeed()
    {
        var samples = ComputerLogonScenario();
        var to = Morning.AddDays(1);

        var security = ComputerLogons.SecurityQueries(Morning, to).SelectMany(q => EventLogMatcher.Apply(q, samples.Security)).ToList();
        var terminal = ComputerLogons.RemoteDesktopQueries(Morning, to).SelectMany(q => EventLogMatcher.Apply(q, samples.RemoteDesktop)).ToList();

        // Every sample is of an asked event and of an interactive type.
        Assert.Equal(samples.Security.Count, security.Count);
        Assert.Equal(samples.RemoteDesktop.Count, terminal.Count);
        Assert.Empty(EventLogMatcher.Apply(ComputerLogons.SecurityQueries(Morning, to)[0],
            [Logon(1, 1, type: 3), ComputerLogoff(Host, 2, At(2), Jan, "0x100", logonType: 5)]));
    }

    [Fact]
    public void Requirements_LogonAndLogoff_AndTheRareEventsAreSeenOrCannotTell()
    {
        Assert.Equal(
            [(4624, "Logon", EventAuditOutcome.Success), (4634, "Logoff", EventAuditOutcome.Success)],
            ComputerLogons.Requirements.Select(r => (r.EventId, r.Subcategory.Id, r.Outcome)));
        Assert.Equal([4778, 4779, 4800, 4801], ComputerLogons.OtherLogonEventIds);

        var nothing = new[] { Logon(1, 1) };
        var probe = ComputerLogons.OtherLogonProbe(Host, nothing, Morning, At(60))!;
        var query = Assert.Single(probe.Queries);
        Assert.Equal("OtherLogonLogoffEvents", Assert.Single(probe.Subcategories).Id);
        Assert.Equal([4778, 4779, 4800, 4801], query.EventIds);
        Assert.Equal(1, query.MaxRecords);
        Assert.Empty(query.Data);
        EventQueryXml.Build(query);
        var cannotTell = ComputerLogons.OtherLogonEvidence(Host, nothing);
        Assert.False(cannotTell.Seen);
        Assert.Equal((Host, "OtherLogonLogoffEvents"), (cannotTell.Host, cannotTell.Subcategory.Id));

        // Any spelling of the host.
        var locked = new[] { WorkstationLocked(Host, 2, At(2), Jan, "0x100") };
        Assert.True(ComputerLogons.OtherLogonEvidence("waw-pc001.contoso.test.", locked).Seen);
        Assert.False(ComputerLogons.OtherLogonEvidence("waw-pc002.contoso.test", locked).Seen);
        Assert.Null(ComputerLogons.OtherLogonProbe(Host, locked, Morning, At(60)));
    }

    [Fact]
    public void Analyze_SystemAccountsAreDropped()
    {
        EventLogRecord Logged(long id, string account, string domain, string sid) =>
            ComputerLogon(Host, id, At(1), account, "0x" + id, domain: domain, sid: sid);
        EventLogRecord[] records =
        [
            Logged(1, "ANONYMOUS LOGON", "NT AUTHORITY", "S-1-5-7"),
            Logged(2, "SYSTEM", "NT AUTHORITY", "S-1-5-18"),
            Logged(3, "LOCAL SERVICE", "NT AUTHORITY", "S-1-5-19"),
            Logged(4, "NETWORK SERVICE", "NT AUTHORITY", "S-1-5-20"),
            Logged(5, "DWM-1", "Window Manager", "S-1-5-90-0-1"),
            Logged(6, "UMFD-0", "Font Driver Host", "S-1-5-96-0-0"),
            ComputerLogoff(Host, 7, At(2), "DWM-1", "0x5", domain: "Window Manager", sid: "S-1-5-90-0-1"),
            UserLogoff(Host, 8, At(3), "SYSTEM", "0x2", domain: "NT AUTHORITY", sid: "S-1-5-18"),
        ];

        Assert.Empty(Analyze(records).Sessions);
    }

    [Fact]
    public void Analyze_AnInteractiveLogonIsASession_EndedByTheUserLogoff_LaterLogoffsIgnored()
    {
        var session = Single(
            Logon(1, 1),
            UserLogoff(Host, 2, At(30), Jan, "0x100"),
            ComputerLogoff(Host, 3, At(30, 1), Jan, "0x100"));

        Assert.Equal((Jan, NetBiosDomain, Sid(Jan)), (session.Account, session.Domain, session.Sid));
        Assert.Equal((LogonSessionKind.Console, SessionEndKind.LoggedOff, SessionSources.SecurityLog), (session.Kind, session.EndKind, session.Sources));
        Assert.Equal((At(1), At(30), At(1)), (session.Start!.Value, session.End!.Value, session.FirstSeen));
        Assert.Equal(["0x100"], session.LogonIds);
        Assert.Null(session.ClientAddress);
        Assert.Equal([1L, 2, 3], session.SecurityRecords.Select(r => r.RecordId));
        Assert.Empty(session.RemoteDesktopRecords);
    }

    [Fact]
    public void Analyze_WithoutAUserLogoff_4634EndsTheSession()
    {
        var session = Single(Logon(1, 1), ComputerLogoff(Host, 2, At(9), Jan, "0x100"));

        Assert.Equal((SessionEndKind.LoggedOff, At(9)), (session.EndKind, session.End!.Value));
    }

    [Fact]
    public void Analyze_NoLogoffLogged_StaysWithoutAnEnd()
    {
        var report = Analyze(Logon(1, 1));

        var session = Assert.Single(report.Sessions);
        Assert.Equal((SessionEndKind.NotLogged, null), (session.EndKind, session.End));
        Assert.Equal(1, report.WithoutLogoffCount);
    }

    [Fact]
    public void Analyze_TheUacPairIsOneSession_EndedWhenBothLogonsEnd()
    {
        var first = Logon(1, 1, logonId: "0x100", linked: "0x101");
        var second = Logon(2, 1, logonId: "0x101", linked: "0x100");

        var half = Single(first, second, ComputerLogoff(Host, 3, At(9), Jan, "0x100"));
        Assert.Equal(["0x100", "0x101"], half.LogonIds);
        Assert.Equal(SessionEndKind.NotLogged, half.EndKind);

        var whole = Single(first, second, ComputerLogoff(Host, 3, At(9), Jan, "0x100"), ComputerLogoff(Host, 4, At(9, 1), Jan, "0x101"));
        Assert.Equal((SessionEndKind.LoggedOff, At(9, 1)), (whole.EndKind, whole.End!.Value));
        Assert.Equal([1L, 2, 3, 4], whole.SecurityRecords.Select(r => r.RecordId));

        // The user logoff names one of the two IDs; the later 4634s of both add nothing.
        var logoff = Single(first, second, UserLogoff(Host, 3, At(8), Jan, "0x101"),
            ComputerLogoff(Host, 4, At(9), Jan, "0x100"), ComputerLogoff(Host, 5, At(9), Jan, "0x101"));
        Assert.Equal((SessionEndKind.LoggedOff, At(8)), (logoff.EndKind, logoff.End!.Value));

        // One half naming the other is enough, in either order.
        Assert.Single(Analyze(Logon(1, 1, logonId: "0x100", linked: "0x101"), Logon(2, 1, logonId: "0x101")).Sessions);
        Assert.Single(Analyze(Logon(1, 1, logonId: "0x100"), Logon(2, 1, logonId: "0x101", linked: "0x100")).Sessions);
    }

    [Fact]
    public void Analyze_LinkedLogonsOfAnotherAccountOrTypeStaySeparate()
    {
        var otherAccount = Analyze(Logon(1, 1, logonId: "0x100", linked: "0x101"), Logon(2, 1, Zofia, "0x101", linked: "0x100"));
        var otherType = Analyze(Logon(1, 1, logonId: "0x100", linked: "0x101"), Logon(2, 1, logonId: "0x101", type: 11, linked: "0x100"));
        var unlinked = Analyze(Logon(1, 1, logonId: "0x100"), Logon(2, 1, logonId: "0x101"));

        Assert.Equal(2, otherAccount.Sessions.Count);
        Assert.Equal(2, otherType.Sessions.Count);
        Assert.Equal(2, unlinked.Sessions.Count);
    }

    [Theory]
    [InlineData(2, "User32 ", LogonSessionKind.Console)]
    [InlineData(2, "seclogo", LogonSessionKind.RunAs)]
    [InlineData(2, "Advapi  ", LogonSessionKind.ProgramLogon)]
    [InlineData(10, "User32 ", LogonSessionKind.RemoteDesktop)]
    [InlineData(11, "User32 ", LogonSessionKind.CachedCredentials)]
    public void Analyze_Kinds(int type, string process, LogonSessionKind kind) =>
        Assert.Equal(kind, Single(Logon(1, 1, type: type, process: process)).Kind);

    [Fact]
    public void Analyze_OtherLogonTypesAreNotSessions()
    {
        foreach (var type in new[] { 3, 4, 5, 7, 8, 9, 12, 13 })
        {
            Assert.Empty(Analyze(Logon(1, 1, type: type), ComputerLogoff(Host, 2, At(2), Jan, "0x100", logonType: type)).Sessions);
        }
    }

    [Fact]
    public void Analyze_SessionsWithoutAStart()
    {
        // 4634 alone: the kind is the type of the record.
        var logoff = Single(ComputerLogoff(Host, 1, At(5), Jan, "0x100", logonType: 10));
        Assert.Equal((LogonSessionKind.RemoteDesktop, null, SessionEndKind.LoggedOff, At(5)),
            (logoff.Kind, logoff.Start, logoff.EndKind, logoff.End!.Value));
        Assert.Equal(At(5), logoff.FirstSeen);

        // A user logoff first, its 4634 then says the type.
        var user = Single(UserLogoff(Host, 1, At(5), Jan, "0x100"), ComputerLogoff(Host, 2, At(5, 1), Jan, "0x100", logonType: 11));
        Assert.Equal((LogonSessionKind.CachedCredentials, At(5)), (user.Kind, user.End!.Value));
        Assert.Equal([1L, 2], user.SecurityRecords.Select(r => r.RecordId));

        // A lock only: nothing says the kind or the end.
        var locked = Single(WorkstationLocked(Host, 1, At(5), Jan, "0x100", sessionId: 3));
        Assert.Equal((LogonSessionKind.Unknown, null, null, SessionEndKind.NotLogged, true, 3),
            (locked.Kind, locked.Start, locked.End, locked.EndKind, locked.Locked, locked.TerminalSessionId!.Value));

        // A reconnect only.
        var reconnected = Single(SessionReconnected(Host, 1, At(5), Jan, "0x100", KrkLt001, KrkLt001Ip));
        Assert.Equal((LogonSessionKind.Unknown, KrkLt001Ip, KrkLt001, NetBiosDomain, (string?)null),
            (reconnected.Kind, reconnected.ClientAddress, reconnected.ClientName, reconnected.Domain, reconnected.Sid));
    }

    [Fact]
    public void Analyze_SessionsWithoutAStart_AType2LogoffDoesNotSayTheConsole()
    {
        // Type 2 is also "run as" and a program's logon, so the kind stays unknown.
        Assert.Equal(LogonSessionKind.Unknown, Single(ComputerLogoff(Host, 1, At(5), Jan, "0x100")).Kind);
        var user = Single(UserLogoff(Host, 1, At(5), Jan, "0x100"), ComputerLogoff(Host, 2, At(5, 1), Jan, "0x100"));
        Assert.Equal((LogonSessionKind.Unknown, SessionEndKind.LoggedOff), (user.Kind, user.EndKind));

        // A Remote Desktop log session at the console makes it one row at the console; a remote one is another session.
        var console = Single(ComputerLogoff(Host, 1, At(30), Jan, "0x100"), Terminal(23, 1, 30, address: null), Terminal(25, 2, 25));
        Assert.Equal((LogonSessionKind.Console, SessionSources.SecurityLog | SessionSources.RemoteDesktopLog), (console.Kind, console.Sources));
        var apart = Analyze(ComputerLogoff(Host, 1, At(30), Jan, "0x100"), Terminal(25, 1, 25, address: KrkLt001Ip),
            Terminal(23, 2, 30, address: null));
        Assert.Equal([LogonSessionKind.RemoteDesktop, LogonSessionKind.Unknown], apart.Sessions.Select(s => s.Kind).OrderByDescending(k => k));
    }

    [Theory]
    [InlineData(4608)]
    [InlineData(1100)]
    public void Analyze_ARestartEndsEveryOpenSession_AndNothingIsMatchedAcrossIt(int eventId)
    {
        var boundary = eventId == 4608 ? WindowsStarting(Host, 3, At(20)) : EventLogServiceStopped(Host, 3, At(20));
        var report = Analyze(
            Logon(1, 1, logonId: "0x100"),
            Logon(2, 2, Zofia, "0x200"),
            boundary,
            WorkstationLocked(Host, 4, At(30), Jan, "0x100"),
            ComputerLogoff(Host, 5, At(31), Zofia, "0x200"),
            Logon(6, 40, logonId: "0x300"));

        Assert.Equal([At(20)], report.Restarts);
        // Newest first: the new logon, the lock and logoff without a start, the two ended by the restart.
        Assert.Equal(5, report.Sessions.Count);
        var newest = report.Sessions[0];
        Assert.Equal((Jan, At(40), SessionEndKind.NotLogged, false), (newest.Account, newest.Start!.Value, newest.EndKind, newest.Locked));
        var restarted = report.Sessions.Where(s => s.EndKind == SessionEndKind.Restart).ToList();
        Assert.Equal([(Zofia, At(20)), (Jan, At(20))], restarted.Select(s => (s.Account, s.End!.Value)));
        Assert.Contains(3L, restarted[0].SecurityRecords.Select(r => r.RecordId));
        var withoutStart = report.Sessions.Where(s => s.Start is null).ToList();
        Assert.Equal([(Zofia, SessionEndKind.LoggedOff), (Jan, SessionEndKind.NotLogged)], withoutStart.Select(s => (s.Account, s.EndKind)));

        // The same ID after a restart is another session, not one used again.
        var after = Analyze(Logon(1, 1), boundary, Logon(4, 40));
        Assert.Equal([SessionEndKind.NotLogged, SessionEndKind.Restart], after.Sessions.Select(s => s.EndKind));
    }

    [Fact]
    public void Analyze_ShutdownAndStartAreOneRestart_TwoStartsAreTwo()
    {
        var one = Analyze(EventLogServiceStopped(Host, 1, At(1)), WindowsStarting(Host, 2, At(2)));
        var two = Analyze(WindowsStarting(Host, 1, At(1)), WindowsStarting(Host, 2, At(2)));
        var apart = Analyze(EventLogServiceStopped(Host, 1, At(1)), Logon(2, 3), WindowsStarting(Host, 3, At(5)));

        Assert.Equal([At(1)], one.Restarts);
        Assert.Equal([At(2), At(1)], two.Restarts);
        Assert.Equal([At(5), At(1)], apart.Restarts);
    }

    [Fact]
    public void Analyze_ALogonIdUsedAgainClosesTheEarlierSession()
    {
        var report = Analyze(Logon(1, 1), Logon(2, 9, Zofia));

        var old = report.Sessions[1];
        Assert.Equal((Jan, SessionEndKind.IdReused, At(9)), (old.Account, old.EndKind, old.End!.Value));
        Assert.Equal(SessionEndKind.NotLogged, report.Sessions[0].EndKind);

        // Also when only an end event of another account arrives.
        var other = Analyze(Logon(1, 1), ComputerLogoff(Host, 2, At(9), Zofia, "0x100"));
        Assert.Equal([SessionEndKind.IdReused, SessionEndKind.LoggedOff], other.Sessions.OrderBy(s => s.Account).Select(s => s.EndKind));
    }

    [Fact]
    public void Analyze_LockAndDisconnectFollowTheLastEvent_AndAreHiddenOnceEnded()
    {
        var logon = Logon(1, 1, type: 10, address: WawPc002Ip);
        var locked = WorkstationLocked(Host, 2, At(2), Jan, "0x100", sessionId: 4);
        var unlocked = WorkstationUnlocked(Host, 3, At(3), Jan, "0x100", sessionId: 4);
        var disconnected = SessionDisconnected(Host, 4, At(4), Jan, "0x100", WawPc002, WawPc002Ip);
        var reconnected = SessionReconnected(Host, 5, At(5), Jan, "0x100", KrkLt001, KrkLt001Ip);
        var lockedAgain = WorkstationLocked(Host, 6, At(6), Jan, "0x100", sessionId: 4);

        Assert.True(Single(logon, locked).Locked);
        Assert.False(Single(logon, locked, unlocked).Locked);
        var away = Single(logon, disconnected);
        Assert.Equal((true, WawPc002Ip, WawPc002), (away.Disconnected, away.ClientAddress, away.ClientName));
        var back = Single(logon, locked, unlocked, disconnected, reconnected, lockedAgain);
        Assert.Equal((false, true, KrkLt001Ip, KrkLt001, 4), (back.Disconnected, back.Locked, back.ClientAddress, back.ClientName, back.TerminalSessionId!.Value));

        var ended = Single(logon, locked, disconnected, UserLogoff(Host, 7, At(9), Jan, "0x100"));
        Assert.Equal((false, false), (ended.Locked, ended.Disconnected));
    }

    [Fact]
    public void Analyze_ClientAddresses()
    {
        // IPv4-mapped prefix removed; the console's loopback address and "-" are no client.
        Assert.Equal(KrkLt001Ip, Single(Logon(1, 1, type: 10, address: "::ffff:" + KrkLt001Ip)).ClientAddress);
        Assert.Null(Single(Logon(1, 1, address: "::1")).ClientAddress);
        Assert.Null(Single(Logon(1, 1, type: 11)).ClientAddress);
        Assert.Null(Single(Logon(1, 1, type: 10, address: null)).ClientAddress);
        // A Remote Desktop session from the computer itself keeps the loopback address.
        Assert.Equal("127.0.0.1", Single(Logon(1, 1, type: 10)).ClientAddress);

        // A reconnect at the console has no client any more; "Unknown" is no client name.
        var local = Single(Logon(1, 1, type: 10, address: WawPc002Ip), SessionReconnected(Host, 2, At(2), Jan, "0x100", "Unknown", "LOCAL"));
        Assert.Equal((null, null), (local.ClientAddress, local.ClientName));

        // A reconnect from another address drops the old name.
        var moved = Single(Logon(1, 1, type: 10, address: WawPc002Ip),
            SessionReconnected(Host, 2, At(2), Jan, "0x100", WawPc002, WawPc002Ip),
            SessionReconnected(Host, 3, At(3), Jan, "0x100", null, KrkLt001Ip));
        Assert.Equal((KrkLt001Ip, null), (moved.ClientAddress, moved.ClientName));
    }

    [Fact]
    public void Analyze_RemoteDesktopLogAlone()
    {
        var zofia = NetBiosDomain + @"\" + Zofia;
        var console = Single(Terminal(21, 1, 1), Terminal(23, 2, 30, address: null));
        Assert.Equal((Jan, NetBiosDomain, LogonSessionKind.Console, At(1, 2), At(30, 2), SessionEndKind.LoggedOff, SessionSources.RemoteDesktopLog, 1),
            (console.Account, console.Domain, console.Kind, console.Start!.Value, console.End!.Value, console.EndKind, console.Sources,
                console.TerminalSessionId!.Value));
        Assert.Null(console.ClientAddress);
        Assert.Null(console.Sid);
        Assert.Empty(console.SecurityRecords);
        Assert.Equal([1L, 2], console.RemoteDesktopRecords.Select(r => r.RecordId));

        var remote = Single(Terminal(21, 1, 1, zofia, 4, WawPc002Ip), Terminal(24, 2, 2, zofia, 4, WawPc002Ip));
        Assert.Equal((LogonSessionKind.RemoteDesktop, WawPc002Ip, true), (remote.Kind, remote.ClientAddress, remote.Disconnected));

        var back = Single(Terminal(21, 1, 1, zofia, 4, WawPc002Ip), Terminal(24, 2, 2, zofia, 4, WawPc002Ip), Terminal(25, 3, 3, zofia, 4, KrkLt001Ip));
        Assert.Equal((false, KrkLt001Ip), (back.Disconnected, back.ClientAddress));

        // The logoff writes a disconnect after it: nothing new.
        var after = Single(Terminal(21, 1, 1, zofia, 4, WawPc002Ip), Terminal(23, 2, 2, zofia, 4, null), Terminal(24, 3, 2, zofia, 4, WawPc002Ip, seconds: 3));
        Assert.Equal((SessionEndKind.LoggedOff, false), (after.EndKind, after.Disconnected));
        Assert.Equal([1L, 2, 3], after.RemoteDesktopRecords.Select(r => r.RecordId));
    }

    [Fact]
    public void Analyze_RemoteDesktopSessionsWithoutAStart_AndSessionIdsUsedAgain()
    {
        var logoff = Single(Terminal(23, 1, 5, address: null));
        Assert.Equal((LogonSessionKind.Unknown, null, SessionEndKind.LoggedOff), (logoff.Kind, logoff.Start, logoff.EndKind));
        var reconnect = Single(Terminal(25, 1, 5, address: KrkLt001Ip));
        Assert.Equal((LogonSessionKind.RemoteDesktop, null, SessionEndKind.NotLogged, KrkLt001Ip),
            (reconnect.Kind, reconnect.Start, reconnect.EndKind, reconnect.ClientAddress));

        var reused = Analyze(Terminal(21, 1, 1), Terminal(21, 2, 9, NetBiosDomain + @"\" + Zofia));
        Assert.Equal((SessionEndKind.IdReused, At(9, 2)), (reused.Sessions[1].EndKind, reused.Sessions[1].End!.Value));
        Assert.Equal(SessionEndKind.NotLogged, reused.Sessions[0].EndKind);

        // A logoff of another account means that the logon of the open one was missed.
        var missed = Analyze(Terminal(21, 1, 1), Terminal(23, 2, 9, NetBiosDomain + @"\" + Zofia, address: null));
        Assert.Equal([(Jan, SessionEndKind.IdReused), (Zofia, SessionEndKind.LoggedOff)],
            missed.Sessions.OrderBy(s => s.Account).Select(s => (s.Account, s.EndKind)));

        // A restart closes them too.
        var restarted = Single(Terminal(21, 1, 1), WindowsStarting(Host, 2, At(20)));
        Assert.Equal((SessionEndKind.Restart, At(20)), (restarted.EndKind, restarted.End!.Value));
    }

    [Fact]
    public void Analyze_OneRowForOneSessionOfBothLogs()
    {
        var session = Single(
            Logon(1, 1, type: 10, address: WawPc002Ip),
            Terminal(21, 1, 1, address: WawPc002Ip, seconds: 3),
            UserLogoff(Host, 2, At(30), Jan, "0x100"),
            Terminal(23, 2, 30, address: null, seconds: 1));

        Assert.Equal((SessionSources.SecurityLog | SessionSources.RemoteDesktopLog, LogonSessionKind.RemoteDesktop, At(1), At(30), SessionEndKind.LoggedOff),
            (session.Sources, session.Kind, session.Start!.Value, session.End!.Value, session.EndKind));
        Assert.Equal((Sid(Jan), NetBiosDomain, WawPc002Ip, 1), (session.Sid, session.Domain, session.ClientAddress, session.TerminalSessionId!.Value));
        Assert.Equal([1L, 2], session.SecurityRecords.Select(r => r.RecordId));
        Assert.Equal([1L, 2], session.RemoteDesktopRecords.Select(r => r.RecordId));
    }

    [Fact]
    public void Analyze_Merge_TheMissingEndAndTheAddressComeFromEitherLog()
    {
        // No logoff in the Security log (logoff not audited); the address only in the Remote Desktop log.
        var fromTerminal = Single(
            Logon(1, 1, type: 10, address: null),
            Terminal(21, 1, 1, address: KrkLt001Ip),
            Terminal(23, 2, 30, address: null));
        Assert.Equal((SessionEndKind.LoggedOff, At(30, 2), KrkLt001Ip), (fromTerminal.EndKind, fromTerminal.End!.Value, fromTerminal.ClientAddress));

        // A logged logoff beats the end inferred from a restart.
        var logged = Single(Logon(1, 1), Terminal(21, 1, 1), Terminal(23, 2, 30, address: null), WindowsStarting(Host, 2, At(60)));
        Assert.Equal((SessionEndKind.LoggedOff, At(30, 2)), (logged.EndKind, logged.End!.Value));

        // Without starts the ends are compared; the unknown kind is taken from the other log.
        var ends = Single(UserLogoff(Host, 1, At(30), Jan, "0x100"), Terminal(25, 1, 25, address: KrkLt001Ip), Terminal(23, 2, 30, address: null));
        Assert.Equal((SessionSources.SecurityLog | SessionSources.RemoteDesktopLog, LogonSessionKind.RemoteDesktop, null),
            (ends.Sources, ends.Kind, ends.Start));
    }

    [Fact]
    public void Analyze_Merge_WithoutStartsAndEnds_TheDisconnectsAndReconnectsAreCompared()
    {
        var zofia = NetBiosDomain + @"\" + Zofia;
        EventLogRecord Away(int minutes, int seconds = 2) => Terminal(24, 1, minutes, zofia, 4, KrkLt001Ip, seconds);
        EventLogRecord Back(int minutes, int seconds = 2) => Terminal(25, 2, minutes, zofia, 4, KrkLt001Ip, seconds);
        var disconnected = SessionDisconnected(Host, 1, At(5), Zofia, "0x88d30", KrkLt001, KrkLt001Ip);
        var reconnected = SessionReconnected(Host, 2, At(9), Zofia, "0x88d30", KrkLt001, KrkLt001Ip);

        // A session that began before the range, disconnected and reconnected inside it.
        var one = Single(disconnected, reconnected, Away(5, 1), Back(9, 1));
        Assert.Equal((SessionSources.SecurityLog | SessionSources.RemoteDesktopLog, LogonSessionKind.RemoteDesktop, null, SessionEndKind.NotLogged, false),
            (one.Sources, one.Kind, one.Start, one.EndKind, one.Disconnected));
        Assert.True(Single(disconnected, Away(5, 30)).Disconnected);

        // More than thirty seconds apart, or one a disconnect and the other a reconnect: two rows.
        Assert.Equal(2, Analyze(disconnected, Away(5, 31)).Sessions.Count);
        Assert.Equal(2, Analyze(disconnected, Back(5)).Sessions.Count);
        Assert.Equal(2, Analyze(reconnected, Away(9)).Sessions.Count);
    }

    [Theory]
    [InlineData(31, false)]
    [InlineData(30, true)]
    public void Analyze_Merge_AtMostThirtySeconds(int seconds, bool one)
    {
        var report = Analyze(Logon(1, 1), Terminal(21, 1, 1, seconds: seconds));

        Assert.Equal(one ? 1 : 2, report.Sessions.Count);
    }

    [Fact]
    public void Analyze_Merge_OtherAccountDomainOrKindDoesNotMerge()
    {
        int Rows(EventLogRecord security, EventLogRecord terminal) => Analyze(security, terminal).Sessions.Count;

        Assert.Equal(2, Rows(Logon(1, 1), Terminal(21, 1, 1, NetBiosDomain + @"\" + Zofia)));
        Assert.Equal(2, Rows(Logon(1, 1), Terminal(21, 1, 1, @"FABRIKAM\" + Jan)));
        Assert.Equal(2, Rows(Logon(1, 1), Terminal(21, 1, 1, address: KrkLt001Ip)));
        Assert.Equal(2, Rows(Logon(1, 1, type: 10, address: KrkLt001Ip), Terminal(21, 1, 1)));
        Assert.Equal(2, Rows(Logon(1, 1, process: "seclogo"), Terminal(21, 1, 1)));
        Assert.Equal(2, Rows(Logon(1, 1, process: "Advapi"), Terminal(21, 1, 1)));

        // Both names of the window's domain, in any case; a local account with the computer's name in both logs.
        Assert.Equal(1, Rows(Logon(1, 1), Terminal(21, 1, 1, "contoso.test\\JAN.KOWALSKI")));
        Assert.Equal(1, Rows(Logon(1, 1), Terminal(21, 1, 1, Jan + "@contoso.test")));
        Assert.Equal(1, Rows(ComputerLogon(Host, 1, At(1), "administrator", "0x100", domain: "WAW-PC001"), Terminal(21, 1, 1, @"waw-pc001\Administrator")));
        // Cached credentials agree with the console and with Remote Desktop.
        Assert.Equal(1, Rows(Logon(1, 1, type: 11), Terminal(21, 1, 1)));
        Assert.Equal(1, Rows(Logon(1, 1, type: 11), Terminal(21, 1, 1, address: KrkLt001Ip)));
        // The window's domain names unknown: only equal domains match.
        Assert.Equal(2, ComputerLogons.Analyze([Logon(1, 1)], [Terminal(21, 1, 1, "contoso.test\\jan.kowalski")], null, null).Sessions.Count);
    }

    [Fact]
    public void Analyze_Merge_TheClosestPairWins_EachSessionOnce()
    {
        var report = Analyze(
            Logon(1, 1, logonId: "0x100"),
            ComputerLogon(Host, 2, At(1, 10), Jan, "0x200"),
            Terminal(21, 1, 1, session: 1, seconds: 12),
            Terminal(21, 2, 1, session: 2, seconds: 20));

        Assert.Equal(2, report.Sessions.Count);
        var first = report.Sessions.Single(s => s.LogonIds.SequenceEqual(["0x100"]));
        var second = report.Sessions.Single(s => s.LogonIds.SequenceEqual(["0x200"]));
        // 01:10 and 01:12 are the closest pair, then 01:00 and 01:20.
        Assert.Equal(1, second.TerminalSessionId);
        Assert.Equal(2, first.TerminalSessionId);
    }

    [Fact]
    public void Analyze_Merge_MatchingStartsWinOverTheSameEndOfARestart()
    {
        // The restart ends the logon of 01:00 and the lock-only session together: the Remote Desktop session is the logon's.
        var report = Analyze(
            Logon(1, 60, logonId: "0x100"),
            WorkstationLocked(Host, 2, At(90), Jan, "0x200"),
            Terminal(21, 1, 60, seconds: 3),
            WindowsStarting(Host, 3, At(120)));

        Assert.Equal(2, report.Sessions.Count);
        Assert.Equal(SessionSources.SecurityLog | SessionSources.RemoteDesktopLog,
            report.Sessions.Single(s => s.LogonIds.SequenceEqual(["0x100"])).Sources);
        Assert.Equal(SessionSources.SecurityLog, report.Sessions.Single(s => s.LogonIds.SequenceEqual(["0x200"])).Sources);
    }

    [Fact]
    public void Analyze_DuplicatesAndOtherChannelsAreDropped()
    {
        var logon = Logon(1, 1);
        var elsewhere = logon with { Channel = "ForwardedEvents", RecordId = 9 };
        var oddEvent = Terminal(22, 5, 1);

        var report = ComputerLogons.Analyze([logon, logon, elsewhere], [logon, oddEvent], NetBiosDomain, DnsDomain);

        var session = Assert.Single(report.Sessions);
        Assert.Equal([1L], session.SecurityRecords.Select(r => r.RecordId));
        Assert.Equal(SessionSources.SecurityLog, session.Sources);
        Assert.Empty(ComputerLogons.Analyze([], [], null, null).Sessions);
    }

    [Fact]
    public void Analyze_TheSampleDay()
    {
        var samples = ComputerLogonScenario();

        var report = ComputerLogons.Analyze(samples.Security, samples.RemoteDesktop, NetBiosDomain, DnsDomain);

        Assert.Equal(
            [
                ("administrator", LogonSessionKind.Console, SessionEndKind.NotLogged),
                (ZofiaZak, LogonSessionKind.RemoteDesktop, SessionEndKind.Restart),
                (MalgorzataWojcik, LogonSessionKind.RunAs, SessionEndKind.LoggedOff),
                (LukaszWisniewski, LogonSessionKind.CachedCredentials, SessionEndKind.Restart),
                (JanKowalski, LogonSessionKind.Console, SessionEndKind.LoggedOff),
                (PawelLewandowski, LogonSessionKind.Unknown, SessionEndKind.LoggedOff),
            ],
            report.Sessions.Select(s => (s.Account, s.Kind, s.EndKind)));
        Assert.Equal([Morning.AddHours(10)], report.Restarts);
        Assert.Equal(1, report.WithoutLogoffCount);

        var zofia = report.Sessions[1];
        Assert.Equal((KrkLt001Ip, KrkLt001, 4, SessionSources.SecurityLog | SessionSources.RemoteDesktopLog),
            (zofia.ClientAddress, zofia.ClientName, zofia.TerminalSessionId!.Value, zofia.Sources));
        var jan = report.Sessions[4];
        Assert.Equal(["0x61a00", "0x61a21"], jan.LogonIds);
        Assert.Equal((Morning.AddHours(1), Morning.AddHours(9), 1), (jan.Start!.Value, jan.End!.Value, jan.TerminalSessionId!.Value));
        Assert.Null(report.Sessions[5].Start);
        Assert.Equal(SessionSources.RemoteDesktopLog, report.Sessions[0].Sources);
    }

    [Fact]
    public void ToString_CarriesNoValues()
    {
        var samples = ComputerLogonScenario();
        var report = ComputerLogons.Analyze(samples.Security, samples.RemoteDesktop, NetBiosDomain, DnsDomain);

        var texts = report.Sessions.Select(s => s.ToString()).Append(report.ToString())
            .Concat(ComputerLogons.SecurityQueries(Morning, Morning.AddDays(1)).Select(q => q.ToString()))
            .Append(ComputerLogons.OtherLogonEvidence(Host, samples.Security).ToString())
            .ToList();

        foreach (var value in new[] { "kowalski", "zofia", "wisniewski", "CONTOSO", "WAW", "10.", "0x61a00", "S-1-5" })
        {
            Assert.DoesNotContain(texts, t => t.Contains(value, StringComparison.OrdinalIgnoreCase));
        }
    }
}
