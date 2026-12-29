using System.Globalization;

namespace AdMng.Core.EventLogs.Analysis;

/// <summary>How somebody was logged on to a computer (design note e2-computer-logons.md 3).</summary>
public enum LogonSessionKind
{
    /// <summary>The logs do not say (a session without a start and without a logon type).</summary>
    Unknown,

    /// <summary>At the computer (4624 type 2; a Remote Desktop log session with the address <c>LOCAL</c>).</summary>
    Console,

    /// <summary>Over Remote Desktop (4624 type 10).</summary>
    RemoteDesktop,

    /// <summary>With cached domain credentials, without reaching a DC (4624 type 11).</summary>
    CachedCredentials,

    /// <summary><i>Run as</i> another account (4624 type 2 by <c>seclogo</c>).</summary>
    RunAs,

    /// <summary>A logon a program made (4624 type 2 by <c>Advapi</c>).</summary>
    ProgramLogon,
}

/// <summary>What the logs show about the end of a session.</summary>
public enum SessionEndKind
{
    /// <summary>No logoff is logged – which does not mean that the account is still logged on.</summary>
    NotLogged,

    /// <summary>A logoff was logged (4647, 4634 or Remote Desktop 23).</summary>
    LoggedOff,

    /// <summary>The computer restarted (4608, 1100) – the session ended then or before.</summary>
    Restart,

    /// <summary>The logon ID or the Remote Desktop session ID was used again.</summary>
    IdReused,
}

/// <summary>Which logs a session was read from.</summary>
[Flags]
public enum SessionSources
{
    None = 0,

    /// <summary>The computer's <c>Security</c> log.</summary>
    SecurityLog = 1,

    /// <summary><see cref="ComputerLogons.RemoteDesktopChannel"/>.</summary>
    RemoteDesktopLog = 2,
}

/// <summary>
/// One session of one account on one computer. Directory and log values in memory only; <see cref="ToString"/> carries
/// none.
/// </summary>
/// <param name="Account">The account name as logged (without the domain).</param>
/// <param name="Kind">How the account was logged on.</param>
/// <param name="Sources">The logs the session was read from.</param>
public sealed record ComputerSession(string Account, LogonSessionKind Kind, SessionSources Sources)
{
    /// <summary>The domain as logged: the NetBIOS or DNS name, or the computer's name for a local account.</summary>
    public string? Domain { get; init; }

    /// <summary>The account's SID, when a Security record carried it.</summary>
    public string? Sid { get; init; }

    /// <summary>When the session started; null when the start is before the range or was not logged.</summary>
    public DateTimeOffset? Start { get; init; }

    /// <summary>When the session ended (for <see cref="SessionEndKind.Restart"/> and <see cref="SessionEndKind.IdReused"/>: at or before).</summary>
    public DateTimeOffset? End { get; init; }

    public SessionEndKind EndKind { get; init; }

    /// <summary>The time of the first record of the session.</summary>
    public required DateTimeOffset FirstSeen { get; init; }

    /// <summary>Locked at the last lock or unlock event; false once the session ended.</summary>
    public bool Locked { get; init; }

    /// <summary>Disconnected at the last disconnect or reconnect event; false once the session ended.</summary>
    public bool Disconnected { get; init; }

    /// <summary>The client's address (of the last reconnect); null at the console and when the logs name none.</summary>
    public string? ClientAddress { get; init; }

    /// <summary>The client's name, when a reconnect or disconnect event gave one.</summary>
    public string? ClientName { get; init; }

    /// <summary>The Security logon IDs (two for an administrator's UAC pair).</summary>
    public IReadOnlyList<string> LogonIds { get; init; } = [];

    /// <summary>The Remote Desktop (terminal) session ID.</summary>
    public int? TerminalSessionId { get; init; }

    /// <summary>The records of the <c>Security</c> log behind the session, oldest first.</summary>
    public IReadOnlyList<EventRecordRef> SecurityRecords { get; init; } = [];

    /// <summary>The records of the Remote Desktop log behind the session, oldest first (record IDs are per log).</summary>
    public IReadOnlyList<EventRecordRef> RemoteDesktopRecords { get; init; } = [];

    /// <summary>The time the list is ordered by: the start, else the end, else the first record.</summary>
    public DateTimeOffset SortTime => Start ?? End ?? FirstSeen;

    /// <summary>The kind and the end only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"session: {Kind}, {EndKind}");
}

/// <summary>The sessions on one computer, newest first, and the restarts seen in its <c>Security</c> log, newest first.</summary>
public sealed record ComputerLogonReport(IReadOnlyList<ComputerSession> Sessions, IReadOnlyList<DateTimeOffset> Restarts)
{
    /// <summary>How many sessions have no logoff logged.</summary>
    public int WithoutLogoffCount => Sessions.Count(s => s.EndKind == SessionEndKind.NotLogged);

    /// <summary>Counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"computer logons: {Sessions.Count} sessions, {Restarts.Count} restarts");
}
