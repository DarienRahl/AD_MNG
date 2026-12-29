using System.Globalization;
using AdMng.Core.GroupPolicy.Security;

namespace AdMng.Core.EventLogs.Analysis;

/// <summary>
/// Who logged on to a computer (design note e2-computer-logons.md 2, 3, 5 and 6): the queries on the computer's
/// <c>Security</c> and Remote Desktop logs, what must be audited for them and the pure analysis. Nothing here reads LDAP or
/// an event log.
/// </summary>
public static class ComputerLogons
{
    /// <summary>The log of the Remote Desktop session manager.</summary>
    public const string RemoteDesktopChannel = "Microsoft-Windows-TerminalServices-LocalSessionManager/Operational";

    private const int Logon = AnalysisCodes.LogonSucceeded;
    private const int Logoff = 4634;
    private const int UserLogoff = 4647;
    private const int WindowStationReconnected = 4778;
    private const int WindowStationDisconnected = 4779;
    private const int WorkstationLocked = 4800;
    private const int WorkstationUnlocked = 4801;
    private const int WindowsStarting = 4608;
    private const int EventLogStopped = 1100;

    private const int TerminalLogon = 21;
    private const int TerminalLogoff = 23;
    private const int TerminalDisconnected = 24;
    private const int TerminalReconnected = 25;

    private const int Interactive = 2;
    private const int RemoteInteractive = 10;
    private const int CachedInteractive = 11;

    /// <summary>How far apart the starts, ends or disconnects and reconnects of one session in the two logs may be.</summary>
    public static readonly TimeSpan MergeTolerance = TimeSpan.FromSeconds(30);

    private static readonly string[] LogonTypeValues = ["2", "10", "11"];

    private static readonly AuditSubcategoryDefinition OtherLogonLogoff = AuditEvidence.Subcategory("OtherLogonLogoffEvents");

    /// <summary>The rare events of <i>Other Logon/Logoff Events</i>: reconnect, disconnect, lock and unlock.</summary>
    public static IReadOnlyList<int> OtherLogonEventIds { get; } =
        [WindowStationReconnected, WindowStationDisconnected, WorkstationLocked, WorkstationUnlocked];

    /// <summary>
    /// What must be audited for the main events: 4624 – Logon success; 4634 – Logoff success. The rare events have their
    /// own probe (<see cref="OtherLogonProbe"/>): not seeing them never means that they are not audited.
    /// </summary>
    public static IReadOnlyList<AuditRequirement> Requirements { get; } =
    [
        new(Logon, AuditEvidence.Subcategory("Logon"), EventAuditOutcome.Success),
        new(Logoff, AuditEvidence.Subcategory("Logoff"), EventAuditOutcome.Success),
    ];

    /// <summary>
    /// The queries for the computer's <c>Security</c> log: 4624 and 4634 of the logon types 2, 10 and 11; then the user
    /// logoffs, reconnects, disconnects, locks, unlocks and the restart events (4608 and 1100).
    /// </summary>
    public static IReadOnlyList<EventLogQuery> SecurityQueries(DateTimeOffset from, DateTimeOffset to)
    {
        CheckWindow(from, to);
        return
        [
            Query(AnalysisCodes.SecurityChannel, [Logon, Logoff], from, to) with { Data = [new EventDataCondition("LogonType", LogonTypeValues)] },
            Query(AnalysisCodes.SecurityChannel,
                [UserLogoff, WindowStationReconnected, WindowStationDisconnected, WorkstationLocked, WorkstationUnlocked, WindowsStarting, EventLogStopped],
                from, to),
        ];
    }

    /// <summary>The query for <see cref="RemoteDesktopChannel"/>: session logon, logoff, disconnect and reconnect.</summary>
    public static IReadOnlyList<EventLogQuery> RemoteDesktopQueries(DateTimeOffset from, DateTimeOffset to)
    {
        CheckWindow(from, to);
        return [Query(RemoteDesktopChannel, [TerminalLogon, TerminalLogoff, TerminalDisconnected, TerminalReconnected], from, to)];
    }

    /// <summary>
    /// The one query worth running when none of the rare events was read from <paramref name="host"/>: any of
    /// <see cref="OtherLogonEventIds"/> in the window, at most one record; null when one was seen.
    /// </summary>
    public static SubcategoryProbe? OtherLogonProbe(string host, IEnumerable<EventLogRecord> records, DateTimeOffset from, DateTimeOffset to)
    {
        CheckWindow(from, to);
        return OtherLogonEvidence(host, records).Seen
            ? null
            : new SubcategoryProbe(host.Trim(), [OtherLogonLogoff], [Query(AnalysisCodes.SecurityChannel, OtherLogonEventIds, from, to) with { MaxRecords = 1 }]);
    }

    /// <summary>Whether one of the rare events was read from <paramref name="host"/>: seen, or the program cannot tell.</summary>
    public static SubcategoryEvidence OtherLogonEvidence(string host, IEnumerable<EventLogRecord> records)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        ArgumentNullException.ThrowIfNull(records);
        var key = AnalysisValues.Host(host);
        var seen = records.Any(r => IsSecurity(r) && OtherLogonEventIds.Contains(r.EventId) && AnalysisValues.Host(r.Host) == key);
        return new SubcategoryEvidence(host.Trim(), OtherLogonLogoff, seen);
    }

    /// <summary>
    /// The sessions of one computer (design note e2-computer-logons.md 3). <paramref name="security"/> and
    /// <paramref name="remoteDesktop"/> are the records of its two logs (other channels, events and logon types are
    /// dropped, as are system accounts); <paramref name="netBiosDomain"/> and <paramref name="dnsDomain"/> are the two
    /// names of the computer's domain, so that the same account matches between the logs.
    /// </summary>
    public static ComputerLogonReport Analyze(IEnumerable<EventLogRecord> security, IEnumerable<EventLogRecord> remoteDesktop,
        string? netBiosDomain, string? dnsDomain)
    {
        ArgumentNullException.ThrowIfNull(security);
        ArgumentNullException.ThrowIfNull(remoteDesktop);
        var records = AnalysisRecords.Prepare(security.Where(IsSecurity).Concat(remoteDesktop.Where(IsRemoteDesktop)));
        var tracker = new Tracker();
        foreach (var record in records)
        {
            tracker.Add(record);
        }

        var alone = Merge(tracker.Security, tracker.Terminals, DomainName(netBiosDomain), DomainName(dnsDomain));
        var sessions = tracker.Security.Concat(alone)
            .Select(d => d.Build())
            .OrderByDescending(s => s.SortTime)
            .ThenByDescending(s => s.FirstSeen)
            .ThenBy(s => s.Account, StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => string.Join(' ', s.LogonIds), StringComparer.Ordinal)
            .ThenBy(s => s.TerminalSessionId)
            .ToList();
        tracker.Restarts.Reverse();
        return new ComputerLogonReport(sessions, tracker.Restarts);
    }

    private static void CheckWindow(DateTimeOffset from, DateTimeOffset to)
    {
        if (to < from)
        {
            throw new ArgumentException("The window ends before it starts.", nameof(to));
        }
    }

    private static EventLogQuery Query(string channel, IReadOnlyList<int> eventIds, DateTimeOffset from, DateTimeOffset to) =>
        new() { Channel = channel, From = from, To = to, EventIds = eventIds };

    private static bool IsSecurity(EventLogRecord record) => string.Equals(record.Channel, AnalysisCodes.SecurityChannel, StringComparison.OrdinalIgnoreCase);

    private static bool IsRemoteDesktop(EventLogRecord record) => string.Equals(record.Channel, RemoteDesktopChannel, StringComparison.OrdinalIgnoreCase);

    private static string? DomainName(string? value) => value?.Trim().TrimEnd('.') is { Length: > 0 } name && name != "-" ? name : null;

    /// <summary>
    /// Merges each session of the Remote Desktop log into the Security session of the same account and kind that started (or
    /// ended, or was last disconnected or reconnected – see <see cref="Gap"/>) within <see cref="MergeTolerance"/>: the pairs
    /// matched by their starts first (then by ends, then by disconnects), the closest first. Returns the Remote Desktop
    /// sessions left alone.
    /// </summary>
    private static List<Draft> Merge(List<Draft> security, List<Draft> terminals, string? netBios, string? dns)
    {
        var byName = terminals.Select((draft, index) => (Draft: draft, Index: index)).ToLookup(x => x.Draft.Account, StringComparer.OrdinalIgnoreCase);
        var pairs = new List<(int Evidence, TimeSpan Distance, int Security, int Terminal)>();
        for (var s = 0; s < security.Count; s++)
        {
            foreach (var (terminal, index) in byName[security[s].Account])
            {
                if (SameDomain(security[s].Domain, terminal.Domain, netBios, dns) && KindsAgree(security[s], terminal.Kind)
                    && Gap(security[s], terminal) is { } gap && gap.Distance <= MergeTolerance)
                {
                    pairs.Add((gap.Evidence, gap.Distance, s, index));
                }
            }
        }

        pairs.Sort();
        var usedSecurity = new HashSet<int>();
        var usedTerminals = new HashSet<int>();
        foreach (var (_, _, s, t) in pairs)
        {
            if (!usedSecurity.Contains(s) && !usedTerminals.Contains(t))
            {
                security[s].Absorb(terminals[t]);
                usedSecurity.Add(s);
                usedTerminals.Add(t);
            }
        }

        return [.. terminals.Where((_, i) => !usedTerminals.Contains(i))];
    }

    private static bool SameDomain(string? first, string? second, string? netBios, string? dns)
    {
        var a = DomainName(first);
        var b = DomainName(second);
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        bool IsWindowDomain(string? domain) => domain is not null
            && (string.Equals(domain, netBios, StringComparison.OrdinalIgnoreCase) || string.Equals(domain, dns, StringComparison.OrdinalIgnoreCase));
        return IsWindowDomain(a) && IsWindowDomain(b);
    }

    /// <summary>
    /// <i>Run as</i> and program logons have no terminal session; cached agrees with any, and unknown with any but Remote
    /// Desktop when a logoff said that it was interactive (type 2).
    /// </summary>
    private static bool KindsAgree(Draft security, LogonSessionKind terminal) => security.Kind switch
    {
        LogonSessionKind.RunAs or LogonSessionKind.ProgramLogon => false,
        LogonSessionKind.Unknown => terminal != LogonSessionKind.RemoteDesktop || !security.LoggedOffAsInteractive,
        LogonSessionKind.CachedCredentials => true,
        var kind => terminal == LogonSessionKind.Unknown || terminal == kind,
    };

    /// <summary>
    /// The distance of the starts; without a start on either side, of the ends; without either, of the last disconnect or
    /// reconnect (of the same one of the two). Null when nothing can be compared. The first of the pair says which of the
    /// three it is, the strongest evidence lowest: a restart gives every session it ends the same end.
    /// </summary>
    private static (int Evidence, TimeSpan Distance)? Gap(Draft security, Draft terminal)
    {
        if (security.Start is { } start && terminal.Start is { } other)
        {
            return (0, (start - other).Duration());
        }

        if (security.End is { } end && terminal.End is { } otherEnd)
        {
            return (1, (end - otherEnd).Duration());
        }

        return security.Connection is { } own && terminal.Connection is { } theirs && own.Disconnected == theirs.Disconnected
            ? (2, (own.At - theirs.At).Duration())
            : null;
    }

    /// <summary>The window manager, the font driver and the system, service and anonymous accounts log on like people.</summary>
    private static bool IsSystemSid(string sid) =>
        sid is "S-1-5-7" or "S-1-5-18" or "S-1-5-19" or "S-1-5-20"
        || sid.StartsWith("S-1-5-90-", StringComparison.OrdinalIgnoreCase)
        || sid.StartsWith("S-1-5-96-", StringComparison.OrdinalIgnoreCase);

    /// <summary>The account of a record; null without a name and for a system account.</summary>
    private static Account? AccountOf(EventLogRecord record, string nameField, string domainField, string? sidField)
    {
        var name = record.Get(nameField)?.Trim();
        var sid = sidField is null ? null : record.Get(sidField)?.Trim();
        if (string.IsNullOrEmpty(name) || name == "-" || (sid is not null && IsSystemSid(sid)))
        {
            return null;
        }

        return new Account(name, DomainName(record.Get(domainField)), string.IsNullOrEmpty(sid) ? null : sid);
    }

    /// <summary>A logon ID as compared; null for none, <c>-</c> and <c>0x0</c>.</summary>
    private static string? LogonId(string? value)
    {
        var text = value?.Trim().ToLowerInvariant();
        return string.IsNullOrEmpty(text) || text is "-" or "0x0" ? null : text;
    }

    private static int? Number(string? value) =>
        int.TryParse(value?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static LogonSessionKind KindOf(int logonType, string? logonProcess) => logonType switch
    {
        RemoteInteractive => LogonSessionKind.RemoteDesktop,
        CachedInteractive => LogonSessionKind.CachedCredentials,
        _ => logonProcess?.Trim() is { } process && string.Equals(process, "seclogo", StringComparison.OrdinalIgnoreCase) ? LogonSessionKind.RunAs
            : string.Equals(logonProcess?.Trim(), "Advapi", StringComparison.OrdinalIgnoreCase) ? LogonSessionKind.ProgramLogon
            : LogonSessionKind.Console,
    };

    private static bool IsListedType(int? logonType) => logonType is Interactive or RemoteInteractive or CachedInteractive;

    private static EventRecordRef Ref(EventLogRecord record) => new(record.Host, record.RecordId);

    private readonly record struct Account(string Name, string? Domain, string? Sid)
    {
        /// <summary>By SID when both have one, else by name.</summary>
        public bool Matches(Draft draft) => Sid is not null && draft.Sid is not null
            ? string.Equals(Sid, draft.Sid, StringComparison.OrdinalIgnoreCase)
            : string.Equals(Name, draft.Account, StringComparison.OrdinalIgnoreCase);

        /// <summary>By name and domain – the Remote Desktop log has no SID.</summary>
        public bool MatchesTerminalUser(Draft draft) => string.Equals(Name, draft.Account, StringComparison.OrdinalIgnoreCase)
            && string.Equals(Domain, draft.Domain, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// What a record said about the client: an address (null for none), the name, whether the address was <c>LOCAL</c>,
    /// and when.
    /// </summary>
    private readonly record struct ClientSeen(string? Address, string? Name, bool Local, DateTimeOffset At)
    {
        public static ClientSeen? Of(string? address, string? name, DateTimeOffset at)
        {
            var local = string.Equals(address?.Trim(), "LOCAL", StringComparison.OrdinalIgnoreCase);
            var value = local ? null : EventCodes.NormalizeIpAddress(address);
            if (value is not null && EventCodes.IsUnspecifiedAddress(value))
            {
                value = null;
            }

            var client = name?.Trim();
            if (string.IsNullOrEmpty(client) || client == "-" || string.Equals(client, "Unknown", StringComparison.OrdinalIgnoreCase))
            {
                client = null;
            }

            return value is null && client is null && !local ? null : new ClientSeen(value, client, local, at);
        }

        /// <summary>
        /// The client with what <paramref name="other"/> only adds: nothing is replaced, a missing name is taken when the
        /// address is the same one.
        /// </summary>
        public static ClientSeen? Fill(ClientSeen? current, ClientSeen? other)
        {
            if (current is not { } c)
            {
                return other;
            }

            return other is { Name: { } name } o && c.Name is null && string.Equals(c.Address, o.Address, StringComparison.OrdinalIgnoreCase)
                ? c with { Name = name }
                : c;
        }

        /// <summary>The client after <paramref name="next"/>: the newer address; the name only while the address stays.</summary>
        public static ClientSeen? Later(ClientSeen? current, ClientSeen? next)
        {
            if (next is not { } n)
            {
                return current;
            }

            if (current is not { } c)
            {
                return next;
            }

            if (n.Address is null && !n.Local)
            {
                return c with { Name = n.Name ?? c.Name, At = n.At };
            }

            return n with { Name = n.Name ?? (string.Equals(n.Address, c.Address, StringComparison.OrdinalIgnoreCase) ? c.Name : null) };
        }
    }

    /// <summary>A session while it is built.</summary>
    private sealed class Draft
    {
        public required string Account { get; init; }

        public required DateTimeOffset FirstSeen { get; set; }

        public required SessionSources Sources { get; set; }

        public string? Domain { get; set; }

        public string? Sid { get; set; }

        public LogonSessionKind Kind { get; set; }

        public DateTimeOffset? Start { get; set; }

        public DateTimeOffset? End { get; private set; }

        public SessionEndKind EndKind { get; private set; }

        public bool Locked { get; set; }

        /// <summary>The last disconnect (true) or reconnect (false) and when.</summary>
        public (bool Disconnected, DateTimeOffset At)? Connection { get; set; }

        public ClientSeen? Client { get; set; }

        public int? LogonType { get; init; }

        /// <summary>
        /// A 4634 of a session without a start said type 2: an interactive logon, but not which (console, <i>run as</i> or a
        /// program's) – never Remote Desktop.
        /// </summary>
        public bool LoggedOffAsInteractive { get; set; }

        public int? TerminalSessionId { get; set; }

        public List<string> LogonIds { get; } = [];

        public HashSet<string> LoggedOffIds { get; } = new(StringComparer.Ordinal);

        public List<EventRecordRef> SecurityRecords { get; } = [];

        public List<EventRecordRef> TerminalRecords { get; } = [];

        public bool IsOpen => EndKind == SessionEndKind.NotLogged;

        public void Close(DateTimeOffset time, SessionEndKind kind)
        {
            End = time;
            EndKind = kind;
        }

        /// <summary>A later record of the account may know more of it than the first.</summary>
        public void Learn(Account account)
        {
            Sid ??= account.Sid;
            Domain ??= account.Domain;
        }

        /// <summary>
        /// The same session in the other log: kind and times come from the Security log; a missing start or end, a logged
        /// logoff instead of an inferred end, an unknown kind and the latest client and connection state from either.
        /// </summary>
        public void Absorb(Draft terminal)
        {
            if (terminal.EndKind != SessionEndKind.NotLogged
                && (EndKind == SessionEndKind.NotLogged
                    || (EndKind is SessionEndKind.Restart or SessionEndKind.IdReused && terminal.EndKind == SessionEndKind.LoggedOff)))
            {
                Close(terminal.End!.Value, terminal.EndKind);
            }

            if (Kind == LogonSessionKind.Unknown)
            {
                Kind = terminal.Kind;
            }

            if (terminal.Connection is { } other && (Connection is not { } own || other.At > own.At))
            {
                Connection = other;
            }

            Client = Client is { } mine && terminal.Client is { } theirs
                ? theirs.At > mine.At ? ClientSeen.Later(mine, theirs) : ClientSeen.Later(theirs, mine)
                : Client ?? terminal.Client;
            Domain ??= terminal.Domain;
            TerminalSessionId ??= terminal.TerminalSessionId;
            TerminalRecords.AddRange(terminal.TerminalRecords);
            Sources |= terminal.Sources;
            FirstSeen = terminal.FirstSeen < FirstSeen ? terminal.FirstSeen : FirstSeen;
            Start ??= terminal.Start;
        }

        public ComputerSession Build()
        {
            var address = Client?.Address;
            if (address is not null && Kind != LogonSessionKind.RemoteDesktop && EventCodes.IsLocalAddress(address))
            {
                address = null;
            }

            return new ComputerSession(Account, Kind, Sources)
            {
                Domain = Domain,
                Sid = Sid,
                Start = Start,
                End = End,
                EndKind = EndKind,
                FirstSeen = FirstSeen,
                Locked = IsOpen && Locked,
                Disconnected = IsOpen && Connection is { Disconnected: true },
                ClientAddress = address,
                ClientName = Client?.Name,
                LogonIds = LogonIds,
                TerminalSessionId = TerminalSessionId,
                SecurityRecords = SecurityRecords,
                RemoteDesktopRecords = TerminalRecords,
            };
        }
    }

    /// <summary>Walks the records of both logs oldest first.</summary>
    private sealed class Tracker
    {
        private readonly Dictionary<string, Draft> _open = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Draft> _closed = new(StringComparer.Ordinal);

        /// <summary>Sessions by the linked logon ID their 4624 named – the other half of a UAC pair.</summary>
        private readonly Dictionary<string, Draft> _linked = new(StringComparer.Ordinal);

        private readonly Dictionary<int, Draft> _terminals = [];
        private readonly Dictionary<int, Draft> _closedTerminals = [];

        /// <summary>The restart record read last when no session record followed it, else 0.</summary>
        private int _boundary;

        public List<Draft> Security { get; } = [];

        public List<Draft> Terminals { get; } = [];

        public List<DateTimeOffset> Restarts { get; } = [];

        public void Add(EventLogRecord record)
        {
            if (IsRemoteDesktop(record))
            {
                Terminal(record);
                return;
            }

            switch (record.EventId)
            {
                case WindowsStarting or EventLogStopped:
                    Restart(record);
                    break;
                case Logon:
                    LoggedOn(record);
                    break;
                case Logoff:
                    LoggedOff(record);
                    break;
                case UserLogoff:
                    UserLoggedOff(record);
                    break;
                case WindowStationReconnected or WindowStationDisconnected or WorkstationLocked or WorkstationUnlocked:
                    Activity(record);
                    break;
            }
        }

        /// <summary>Every open session ended at or before this record; nothing is matched across it.</summary>
        private void Restart(EventLogRecord record)
        {
            // The shutdown (1100) and the start that follows it (4608) are one restart.
            if (!(record.EventId == WindowsStarting && _boundary == EventLogStopped))
            {
                Restarts.Add(record.TimeCreated);
            }

            _boundary = record.EventId;
            foreach (var draft in _open.Values.Distinct().ToList())
            {
                draft.Close(record.TimeCreated, SessionEndKind.Restart);
                draft.SecurityRecords.Add(Ref(record));
            }

            foreach (var draft in _terminals.Values)
            {
                draft.Close(record.TimeCreated, SessionEndKind.Restart);
            }

            _open.Clear();
            _closed.Clear();
            _linked.Clear();
            _terminals.Clear();
            _closedTerminals.Clear();
        }

        private void LoggedOn(EventLogRecord record)
        {
            var type = Number(record.Get("LogonType"));
            if (!IsListedType(type) || AccountOf(record, "TargetUserName", "TargetDomainName", "TargetUserSid") is not { } account)
            {
                return;
            }

            _boundary = 0;
            var id = LogonId(record.Get("TargetLogonId"));
            var linked = LogonId(record.Get("TargetLinkedLogonId"));
            var client = ClientSeen.Of(record.Get("IpAddress"), null, record.TimeCreated);
            if (id is not null && PartnerOf(id, linked, account, type) is { } partner)
            {
                partner.LogonIds.Add(id);
                partner.SecurityRecords.Add(Ref(record));
                partner.Client = ClientSeen.Fill(partner.Client, client);
                _open[id] = partner;
                _closed.Remove(id);
                return;
            }

            if (id is not null && _open.TryGetValue(id, out var old))
            {
                Close(old, record.TimeCreated, SessionEndKind.IdReused);
            }

            var draft = new Draft
            {
                Account = account.Name,
                Domain = account.Domain,
                Sid = account.Sid,
                Kind = KindOf(type!.Value, record.Get("LogonProcessName")),
                LogonType = type,
                Start = record.TimeCreated,
                FirstSeen = record.TimeCreated,
                Sources = SessionSources.SecurityLog,
                Client = client,
            };
            draft.SecurityRecords.Add(Ref(record));
            Security.Add(draft);
            if (id is not null)
            {
                draft.LogonIds.Add(id);
                _open[id] = draft;
                _closed.Remove(id);
            }

            if (linked is not null)
            {
                _linked[linked] = draft;
            }
        }

        /// <summary>
        /// The session of the other logon of a UAC pair: one of the account and type whose linked ID is
        /// <paramref name="id"/>, or whose logon ID is <paramref name="linked"/>.
        /// </summary>
        private Draft? PartnerOf(string id, string? linked, Account account, int? type)
        {
            if (_linked.TryGetValue(id, out var waiting) && waiting.IsOpen && waiting.LogonType == type && account.Matches(waiting))
            {
                return waiting;
            }

            return linked is not null && _open.TryGetValue(linked, out var other) && other.LogonType == type && account.Matches(other) ? other : null;
        }

        private void LoggedOff(EventLogRecord record)
        {
            var type = Number(record.Get("LogonType"));
            if (!IsListedType(type) || AccountOf(record, "TargetUserName", "TargetDomainName", "TargetUserSid") is not { } account
                || LogonId(record.Get("TargetLogonId")) is not { } id)
            {
                return;
            }

            _boundary = 0;
            var draft = Find(id, account, record, out var ended);
            if (draft is null && !ended)
            {
                draft = WithoutStart(id, account, record);
            }

            if (draft is null)
            {
                // Ended before (4647): only the type of a session without a start is news.
                if (_closed.TryGetValue(id, out var closed) && closed.Start is null)
                {
                    LearnFromLogoff(closed, type!.Value);
                }

                return;
            }

            if (draft.Start is null)
            {
                LearnFromLogoff(draft, type!.Value);
            }

            draft.LoggedOffIds.Add(id);
            if (draft.LogonIds.TrueForAll(draft.LoggedOffIds.Contains))
            {
                Close(draft, record.TimeCreated, SessionEndKind.LoggedOff);
            }
        }

        /// <summary>
        /// What the logon type of a 4634 says of a session without a start. Type 2 is also <i>run as</i> and a program's
        /// logon, so the kind stays unknown; it only rules out Remote Desktop.
        /// </summary>
        private static void LearnFromLogoff(Draft draft, int type)
        {
            if (type == Interactive)
            {
                draft.LoggedOffAsInteractive = true;
            }
            else if (draft.Kind == LogonSessionKind.Unknown)
            {
                draft.Kind = KindOf(type, null);
            }
        }

        private void UserLoggedOff(EventLogRecord record)
        {
            if (AccountOf(record, "TargetUserName", "TargetDomainName", "TargetUserSid") is not { } account
                || LogonId(record.Get("TargetLogonId")) is not { } id)
            {
                return;
            }

            _boundary = 0;
            var draft = Find(id, account, record, out var ended);
            if (draft is null && !ended)
            {
                draft = WithoutStart(id, account, record);
            }

            if (draft is not null)
            {
                Close(draft, record.TimeCreated, SessionEndKind.LoggedOff);
            }
        }

        private void Activity(EventLogRecord record)
        {
            var windowStation = record.EventId is WindowStationReconnected or WindowStationDisconnected;
            var account = windowStation
                ? AccountOf(record, "AccountName", "AccountDomain", null)
                : AccountOf(record, "TargetUserName", "TargetDomainName", "TargetUserSid");
            if (account is not { } who || LogonId(record.Get(windowStation ? "LogonID" : "TargetLogonId")) is not { } id)
            {
                return;
            }

            _boundary = 0;
            var draft = Find(id, who, record, out var ended);
            if (draft is null && !ended)
            {
                draft = WithoutStart(id, who, record);
            }

            if (draft is null)
            {
                return;
            }

            switch (record.EventId)
            {
                case WorkstationLocked or WorkstationUnlocked:
                    draft.Locked = record.EventId == WorkstationLocked;
                    draft.TerminalSessionId ??= Number(record.Get("SessionId"));
                    break;
                case WindowStationReconnected:
                    draft.Connection = (false, record.TimeCreated);
                    draft.Client = ClientSeen.Later(draft.Client, ClientSeen.Of(record.Get("ClientAddress"), record.Get("ClientName"), record.TimeCreated));
                    break;
                default:
                    draft.Connection = (true, record.TimeCreated);
                    draft.Client = ClientSeen.Fill(draft.Client, ClientSeen.Of(record.Get("ClientAddress"), record.Get("ClientName"), record.TimeCreated));
                    break;
            }
        }

        /// <summary>
        /// The open session of the logon ID, with the record added to it. <paramref name="ended"/> is set when the session of
        /// the ID already ended (its later records are only noted). An open session of another account is closed: the ID was
        /// used again without a logged restart.
        /// </summary>
        private Draft? Find(string id, Account account, EventLogRecord record, out bool ended)
        {
            ended = false;
            if (_open.TryGetValue(id, out var open))
            {
                if (account.Matches(open))
                {
                    open.Learn(account);
                    open.SecurityRecords.Add(Ref(record));
                    return open;
                }

                Close(open, record.TimeCreated, SessionEndKind.IdReused);
                return null;
            }

            if (_closed.TryGetValue(id, out var closed) && account.Matches(closed))
            {
                closed.Learn(account);
                closed.SecurityRecords.Add(Ref(record));
                ended = true;
            }

            return null;
        }

        /// <summary>A session whose 4624 is before the range or was not logged; its kind is not known yet.</summary>
        private Draft WithoutStart(string id, Account account, EventLogRecord record)
        {
            var draft = new Draft
            {
                Account = account.Name,
                Domain = account.Domain,
                Sid = account.Sid,
                FirstSeen = record.TimeCreated,
                Sources = SessionSources.SecurityLog,
            };
            draft.LogonIds.Add(id);
            draft.SecurityRecords.Add(Ref(record));
            Security.Add(draft);
            _open[id] = draft;
            _closed.Remove(id);
            return draft;
        }

        /// <summary>Ends a session: all its logon IDs move to the ended ones.</summary>
        private void Close(Draft draft, DateTimeOffset time, SessionEndKind kind)
        {
            draft.Close(time, kind);
            foreach (var id in draft.LogonIds)
            {
                if (_open.TryGetValue(id, out var open) && ReferenceEquals(open, draft))
                {
                    _open.Remove(id);
                    _closed[id] = draft;
                }
            }
        }

        private void Terminal(EventLogRecord record)
        {
            if (record.EventId is not (TerminalLogon or TerminalLogoff or TerminalDisconnected or TerminalReconnected)
                || Number(record.Get("SessionID")) is not { } session
                || TerminalUser(record.Get("User")) is not { } account)
            {
                return;
            }

            _boundary = 0;
            var client = ClientSeen.Of(record.Get("Address"), null, record.TimeCreated);
            Draft? draft = null;
            if (record.EventId == TerminalLogon)
            {
                if (_terminals.TryGetValue(session, out var old))
                {
                    CloseTerminal(session, old, record.TimeCreated, SessionEndKind.IdReused);
                }
            }
            else if (_terminals.TryGetValue(session, out var open))
            {
                if (account.MatchesTerminalUser(open))
                {
                    draft = open;
                }
                else
                {
                    CloseTerminal(session, open, record.TimeCreated, SessionEndKind.IdReused);
                }
            }
            else if (_closedTerminals.TryGetValue(session, out var closed) && account.MatchesTerminalUser(closed))
            {
                // Remote Desktop writes a disconnect after the logoff; nothing new begins here.
                closed.TerminalRecords.Add(Ref(record));
                return;
            }

            if (draft is null)
            {
                draft = new Draft
                {
                    Account = account.Name,
                    Domain = account.Domain,
                    TerminalSessionId = session,
                    Start = record.EventId == TerminalLogon ? record.TimeCreated : null,
                    FirstSeen = record.TimeCreated,
                    Sources = SessionSources.RemoteDesktopLog,
                };
                Terminals.Add(draft);
                _terminals[session] = draft;
                _closedTerminals.Remove(session);
            }

            draft.TerminalRecords.Add(Ref(record));
            if (draft.Kind == LogonSessionKind.Unknown && client is { } seen && (seen.Local || seen.Address is not null))
            {
                draft.Kind = seen.Local ? LogonSessionKind.Console : LogonSessionKind.RemoteDesktop;
            }

            switch (record.EventId)
            {
                case TerminalLogon:
                    draft.Client = client;
                    break;
                case TerminalLogoff:
                    CloseTerminal(session, draft, record.TimeCreated, SessionEndKind.LoggedOff);
                    break;
                case TerminalDisconnected:
                    draft.Connection = (true, record.TimeCreated);
                    draft.Client = ClientSeen.Fill(draft.Client, client);
                    break;
                default:
                    draft.Connection = (false, record.TimeCreated);
                    draft.Client = ClientSeen.Later(draft.Client, client);
                    break;
            }
        }

        private void CloseTerminal(int session, Draft draft, DateTimeOffset time, SessionEndKind kind)
        {
            draft.Close(time, kind);
            _terminals.Remove(session);
            _closedTerminals[session] = draft;
        }

        /// <summary><c>DOMAIN\name</c> (or <c>name@domain</c>); null without a name.</summary>
        private static Account? TerminalUser(string? value)
        {
            var text = value?.Trim();
            if (string.IsNullOrEmpty(text) || text == "-")
            {
                return null;
            }

            var slash = text.LastIndexOf('\\');
            if (slash >= 0)
            {
                var name = text[(slash + 1)..].Trim();
                return name.Length == 0 ? null : new Account(name, DomainName(text[..slash]), null);
            }

            var at = text.LastIndexOf('@');
            return at > 0 && at < text.Length - 1
                ? new Account(text[..at], DomainName(text[(at + 1)..]), null)
                : new Account(text, null, null);
        }
    }
}
