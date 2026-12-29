using System.Globalization;
using System.Xml.Linq;
using AdMng.Core.EventLogs;
using AdMng.Core.EventLogs.Analysis;

namespace AdMng.Testing.EventLogs;

/// <summary>
/// The records of the logons on a computer (design note e2-computer-logons.md 2 and 3): 4624 (types 2, 10 and 11, with the
/// linked logon ID of a UAC pair), 4634, 4647, 4778, 4779, 4800, 4801, 4608 and 1100 of a computer's <c>Security</c> log,
/// and the <c>UserData</c> events 21, 23, 24 and 25 of the Remote Desktop session manager. The field names and formats are
/// the ones Windows documents; no Windows computer was read.
/// </summary>
public static partial class EventLogSamples
{
    /// <summary>The computer the logon samples are read from.</summary>
    public const string WawPc001Host = "WAW-PC001.contoso.test";

    public const string RemoteDesktopProvider = "Microsoft-Windows-TerminalServices-LocalSessionManager";

    private const string RemoteDesktopNamespace = "Event_NS";

    /// <summary>A 4624 of an interactive, Remote Desktop or cached logon.</summary>
    public static EventLogRecord ComputerLogon(string computer, long recordId, DateTimeOffset time, string account, string logonId,
        int logonType = 2, string? ipAddress = "127.0.0.1", string linkedLogonId = "0x0", string logonProcess = "User32 ",
        string domain = NetBiosDomain, string? sid = null) =>
        Security(computer, 4624, recordId, time, success: true, task: 12544, version: 2, data:
        [
            ("SubjectUserSid", "S-1-5-18"), ("SubjectUserName", computer.Split('.')[0] + "$"), ("SubjectDomainName", NetBiosDomain),
            ("SubjectLogonId", "0x3e7"), ("TargetUserSid", sid ?? Sid(account)), ("TargetUserName", account), ("TargetDomainName", domain),
            ("TargetLogonId", logonId), ("LogonType", logonType.ToString(CultureInfo.InvariantCulture)), ("LogonProcessName", logonProcess),
            ("AuthenticationPackageName", "Negotiate"), ("WorkstationName", computer.Split('.')[0]), ("TransmittedServices", "-"),
            ("LmPackageName", "-"), ("KeyLength", "0"), ("ProcessId", "0x2c4"), ("ProcessName", @"C:\Windows\System32\svchost.exe"),
            ("IpAddress", ipAddress ?? "-"), ("IpPort", ipAddress is null ? "-" : "0"), ("ImpersonationLevel", "%%1833"),
            ("RestrictedAdminMode", "-"), ("TargetOutboundUserName", "-"), ("TargetOutboundDomainName", "-"), ("VirtualAccount", "%%1843"),
            ("TargetLinkedLogonId", linkedLogonId), ("ElevatedToken", "%%1842"),
        ]);

    /// <summary>A 4634 – the logon session was destroyed.</summary>
    public static EventLogRecord ComputerLogoff(string computer, long recordId, DateTimeOffset time, string account, string logonId,
        int logonType = 2, string domain = NetBiosDomain, string? sid = null) =>
        Security(computer, 4634, recordId, time, success: true, task: 12545,
        [
            ("TargetUserSid", sid ?? Sid(account)), ("TargetUserName", account), ("TargetDomainName", domain), ("TargetLogonId", logonId),
            ("LogonType", logonType.ToString(CultureInfo.InvariantCulture)),
        ]);

    /// <summary>A 4647 – the user asked to log off.</summary>
    public static EventLogRecord UserLogoff(string computer, long recordId, DateTimeOffset time, string account, string logonId,
        string domain = NetBiosDomain, string? sid = null) =>
        Security(computer, 4647, recordId, time, success: true, task: 12545,
        [
            ("TargetUserSid", sid ?? Sid(account)), ("TargetUserName", account), ("TargetDomainName", domain), ("TargetLogonId", logonId),
        ]);

    /// <summary>A 4778 – a session was reconnected to a window station (no SID in this event).</summary>
    public static EventLogRecord SessionReconnected(string computer, long recordId, DateTimeOffset time, string account, string logonId,
        string? clientName, string? clientAddress, string sessionName = "RDP-Tcp#3", string domain = NetBiosDomain) =>
        WindowStation(computer, 4778, recordId, time, account, logonId, clientName, clientAddress, sessionName, domain);

    /// <summary>A 4779 – a session was disconnected from a window station.</summary>
    public static EventLogRecord SessionDisconnected(string computer, long recordId, DateTimeOffset time, string account, string logonId,
        string? clientName, string? clientAddress, string sessionName = "RDP-Tcp#3", string domain = NetBiosDomain) =>
        WindowStation(computer, 4779, recordId, time, account, logonId, clientName, clientAddress, sessionName, domain);

    /// <summary>A 4800 – the workstation was locked.</summary>
    public static EventLogRecord WorkstationLocked(string computer, long recordId, DateTimeOffset time, string account, string logonId,
        int sessionId = 1, string domain = NetBiosDomain, string? sid = null) =>
        Screen(computer, 4800, recordId, time, account, logonId, sessionId, domain, sid);

    /// <summary>A 4801 – the workstation was unlocked.</summary>
    public static EventLogRecord WorkstationUnlocked(string computer, long recordId, DateTimeOffset time, string account, string logonId,
        int sessionId = 1, string domain = NetBiosDomain, string? sid = null) =>
        Screen(computer, 4801, recordId, time, account, logonId, sessionId, domain, sid);

    /// <summary>A 4608 – Windows is starting.</summary>
    public static EventLogRecord WindowsStarting(string computer, long recordId, DateTimeOffset time) =>
        Security(computer, 4608, recordId, time, success: true, task: 12288, []);

    /// <summary>A 1100 – the event logging service has shut down (no fields).</summary>
    public static EventLogRecord EventLogServiceStopped(string computer, long recordId, DateTimeOffset time) =>
        Parse(EventXml(computer, SecurityChannel, "Microsoft-Windows-Eventlog", null, 1100, recordId, time, level: 4, task: 103,
            "0x4020000000000000", []), computer);

    /// <summary>
    /// A record of <see cref="ComputerLogons.RemoteDesktopChannel"/>: 21 (logon), 23 (logoff), 24 (disconnect) or 25
    /// (reconnect) with the <c>UserData/EventXML</c> fields <c>User</c> (<c>DOMAIN\name</c>), <c>SessionID</c> and,
    /// except for 23, <c>Address</c> (<c>LOCAL</c> at the console).
    /// </summary>
    public static EventLogRecord TerminalSession(string computer, int eventId, long recordId, DateTimeOffset time, string user, int sessionId,
        string? address = null)
    {
        var xml = XElement.Parse(EventXml(computer, ComputerLogons.RemoteDesktopChannel, RemoteDesktopProvider,
            "{5D896912-022D-40AA-A3A8-4FA5515C76D7}", eventId, recordId, time, level: 4, task: 0, "0x1000000000000000", [], userSid: "S-1-5-18"));
        XNamespace events = EventNamespace;
        XNamespace ns = RemoteDesktopNamespace;
        var fields = new XElement(ns + "EventXML", new XElement(ns + "User", user),
            new XElement(ns + "SessionID", sessionId.ToString(CultureInfo.InvariantCulture)),
            address is null ? null : new XElement(ns + "Address", address));
        xml.Element(events + "EventData")!.ReplaceWith(new XElement(events + "UserData", fields));
        return Parse(xml.ToString(SaveOptions.DisableFormatting), computer);
    }

    /// <summary>The records of one computer's two logs, from <see cref="Morning"/> on.</summary>
    public sealed record ComputerLogonRecords(IReadOnlyList<EventLogRecord> Security, IReadOnlyList<EventLogRecord> RemoteDesktop);

    /// <summary>
    /// A day on <paramref name="computer"/>: the administrator <see cref="JanKowalski"/> (a UAC pair) at the console, locks,
    /// unlocks and logs off; <see cref="ZofiaZak"/> connects with Remote Desktop, reconnects from another computer and
    /// disconnects; <see cref="LukaszWisniewski"/> logs on with cached credentials until a restart;
    /// <see cref="MalgorzataWojcik"/> uses <i>Run as</i>; <see cref="PawelLewandowski"/> logs off a session that started
    /// before the range. The window manager and the font driver log on too.
    /// </summary>
    public static ComputerLogonRecords ComputerLogonScenario(string computer = WawPc001Host)
    {
        var at = Morning;
        var host = computer.Split('.')[0];
        var jan = NetBiosDomain + @"\" + JanKowalski;
        var zofia = NetBiosDomain + @"\" + ZofiaZak;
        var lukasz = NetBiosDomain + @"\" + LukaszWisniewski;
        EventLogRecord[] security =
        [
            UserLogoff(computer, 100, at.AddMinutes(30), PawelLewandowski, "0x2a001"),
            ComputerLogoff(computer, 101, at.AddMinutes(30).AddSeconds(1), PawelLewandowski, "0x2a001"),
            ComputerLogon(computer, 102, at.AddMinutes(59), "DWM-1", "0x51000", domain: "Window Manager", sid: "S-1-5-90-0-1", ipAddress: null,
                logonProcess: "Advapi  "),
            ComputerLogon(computer, 103, at.AddMinutes(59), "UMFD-1", "0x51001", domain: "Font Driver Host", sid: "S-1-5-96-0-1", ipAddress: null,
                logonProcess: "Advapi  "),
            ComputerLogon(computer, 104, at.AddHours(1), JanKowalski, "0x61a00", linkedLogonId: "0x61a21"),
            ComputerLogon(computer, 105, at.AddHours(1), JanKowalski, "0x61a21", linkedLogonId: "0x61a00"),
            WorkstationLocked(computer, 106, at.AddHours(2), JanKowalski, "0x61a00"),
            WorkstationUnlocked(computer, 107, at.AddHours(2).AddMinutes(15), JanKowalski, "0x61a00"),
            ComputerLogon(computer, 108, at.AddHours(3), LukaszWisniewski, "0x70b10", logonType: 11),
            ComputerLogon(computer, 109, at.AddHours(3).AddMinutes(5), MalgorzataWojcik, "0x70c20", logonProcess: "seclogo"),
            ComputerLogoff(computer, 110, at.AddHours(3).AddMinutes(9), MalgorzataWojcik, "0x70c20"),
            ComputerLogon(computer, 111, at.AddHours(4), ZofiaZak, "0x88d30", logonType: 10, ipAddress: WawPc002Ip),
            SessionReconnected(computer, 112, at.AddHours(5), ZofiaZak, "0x88d30", KrkLt001, KrkLt001Ip),
            SessionDisconnected(computer, 113, at.AddHours(6), ZofiaZak, "0x88d30", KrkLt001, KrkLt001Ip),
            UserLogoff(computer, 114, at.AddHours(9), JanKowalski, "0x61a00"),
            ComputerLogoff(computer, 115, at.AddHours(9).AddSeconds(1), JanKowalski, "0x61a00"),
            ComputerLogoff(computer, 116, at.AddHours(9).AddSeconds(1), JanKowalski, "0x61a21"),
            EventLogServiceStopped(computer, 117, at.AddHours(10)),
            WindowsStarting(computer, 118, at.AddHours(10).AddMinutes(5)),
        ];
        EventLogRecord[] remoteDesktop =
        [
            TerminalSession(computer, 21, 1, at.AddHours(1).AddSeconds(3), jan, 1, "LOCAL"),
            TerminalSession(computer, 21, 2, at.AddHours(3).AddSeconds(4), lukasz, 3, "LOCAL"),
            TerminalSession(computer, 21, 3, at.AddHours(4).AddSeconds(2), zofia, 4, WawPc002Ip),
            TerminalSession(computer, 24, 4, at.AddHours(5).AddSeconds(-1), zofia, 4, WawPc002Ip),
            TerminalSession(computer, 25, 5, at.AddHours(5).AddSeconds(1), zofia, 4, KrkLt001Ip),
            TerminalSession(computer, 24, 6, at.AddHours(6).AddSeconds(1), zofia, 4, KrkLt001Ip),
            TerminalSession(computer, 23, 7, at.AddHours(9).AddSeconds(2), jan, 1),
            TerminalSession(computer, 21, 8, at.AddHours(10).AddMinutes(8), host + @"\administrator", 1, "LOCAL"),
        ];
        return new ComputerLogonRecords(security, remoteDesktop);
    }

    private static EventLogRecord WindowStation(string computer, int eventId, long recordId, DateTimeOffset time, string account, string logonId,
        string? clientName, string? clientAddress, string sessionName, string domain) =>
        Security(computer, eventId, recordId, time, success: true, task: 12551,
        [
            ("AccountName", account), ("AccountDomain", domain), ("LogonID", logonId), ("SessionName", sessionName),
            ("ClientName", clientName ?? "-"), ("ClientAddress", clientAddress ?? "-"),
        ]);

    private static EventLogRecord Screen(string computer, int eventId, long recordId, DateTimeOffset time, string account, string logonId,
        int sessionId, string domain, string? sid) =>
        Security(computer, eventId, recordId, time, success: true, task: 12551,
        [
            ("TargetUserSid", sid ?? Sid(account)), ("TargetUserName", account), ("TargetDomainName", domain), ("TargetLogonId", logonId),
            ("SessionId", sessionId.ToString(CultureInfo.InvariantCulture)),
        ]);
}
