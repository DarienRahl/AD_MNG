using System.Globalization;
using AdMng.Core.GroupPolicy.Security;

namespace AdMng.Core.EventLogs.Analysis;

/// <summary>What a change of an account or of a group membership did.</summary>
public enum DirectoryChangeKind
{
    Created,
    Enabled,
    Disabled,

    /// <summary>4723: an attempt to change the password (<see cref="DirectoryChange.Succeeded"/> says whether it worked).</summary>
    PasswordChanged,

    /// <summary>4724: an attempt to reset the password (<see cref="DirectoryChange.Succeeded"/> says whether it worked).</summary>
    PasswordReset,
    LockedOut,
    Unlocked,

    /// <summary>4781: the logon name (sAMAccountName) changed.</summary>
    Renamed,
    Deleted,
    MemberAdded,
    MemberRemoved,
}

/// <summary>
/// One change of the history, from one Security record of one DC. Directory values in memory only; <see cref="ToString"/>
/// carries none.
/// </summary>
/// <param name="Time">When the record was written (UTC).</param>
/// <param name="DomainController">The DC whose log holds it (normalized: lower case, no trailing dot).</param>
/// <param name="EventId">The event ID.</param>
/// <param name="Kind">What happened.</param>
/// <param name="Record">The record, for drill-down.</param>
public sealed record DirectoryChange(DateTimeOffset Time, string DomainController, int EventId, DirectoryChangeKind Kind, EventRecordRef Record)
{
    /// <summary>False for an audit failure (a password change or reset that did not work).</summary>
    public bool Succeeded { get; init; } = true;

    /// <summary>Who did it, as <c>DOMAIN\name</c> (SYSTEM or the DC's account for a lockout).</summary>
    public string? ActorName { get; init; }

    public string? ActorSid { get; init; }

    /// <summary>
    /// The account or group the record is about, as <c>DOMAIN\name</c> (a lockout names it without a domain; a logon name
    /// change by the new name).
    /// </summary>
    public string? TargetName { get; init; }

    public string? TargetSid { get; init; }

    /// <summary>The DN of the member of a membership change, null when the record does not name it.</summary>
    public string? MemberDn { get; init; }

    public string? MemberSid { get; init; }

    /// <summary>The logon name before a change (4781).</summary>
    public string? OldName { get; init; }

    /// <summary>The logon name after a change (4781).</summary>
    public string? NewName { get; init; }

    /// <summary>The computer a lockout came from (4740, the client says it), upper case.</summary>
    public string? CallerComputer { get; init; }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{EventId} {Kind}");
}

/// <summary>The unfiltered probe of one DC: per subcategory not seen there one query, at most one record.</summary>
/// <param name="Host">The DC as given to <see cref="DirectoryChangeHistory.Probes"/>.</param>
/// <param name="Subcategories">The subcategories probed.</param>
/// <param name="Queries">The queries, one per subcategory in the same order.</param>
public sealed record SubcategoryProbe(string Host, IReadOnlyList<AuditSubcategoryDefinition> Subcategories, IReadOnlyList<EventLogQuery> Queries)
{
    /// <summary>Never the host.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"subcategory probe: {Queries.Count} queries");
}

/// <summary>
/// Whether an event of an audit subcategory was seen on one DC. Change events are rare, so "not seen" only means that the
/// program cannot tell – never that the subcategory is not audited (design note e2-dc-history.md 4).
/// </summary>
/// <param name="Host">The DC as given to <see cref="DirectoryChangeHistory.Evidence"/>.</param>
/// <param name="Subcategory">The advanced audit subcategory.</param>
/// <param name="Seen">True when a record of one of its events was read from the DC.</param>
public sealed record SubcategoryEvidence(string Host, AuditSubcategoryDefinition Subcategory, bool Seen)
{
    /// <summary>Never the host.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Subcategory.Id}: {(Seen ? "seen" : "cannot tell")}");
}

/// <summary>
/// The changes of an account and of group memberships in the DCs' Security logs (design note e2-dc-history.md 2 and 5):
/// the query plan, the records as changes and the audit evidence. Nothing here reads LDAP or an event log.
/// </summary>
public static class DirectoryChangeHistory
{
    private static readonly (AuditSubcategoryDefinition Subcategory, IReadOnlyList<int> EventIds)[] SubcategoryEvents =
    [
        (AuditEvidence.Subcategory("UserAccountManagement"), [4720, 4722, 4723, 4724, 4725, 4726, 4740, 4767, 4781]),
        (AuditEvidence.Subcategory("SecurityGroupManagement"), [4728, 4729, 4732, 4733, 4756, 4757]),
        (AuditEvidence.Subcategory("DistributionGroupManagement"), [4746, 4747, 4751, 4752, 4761, 4762]),
    ];

    /// <summary>The changes of the account itself, matched by <c>TargetSid</c>.</summary>
    public static IReadOnlyList<int> AccountEventIds { get; } = SubcategoryEvents[0].EventIds;

    /// <summary>"A member was added": global, local and universal groups, security and distribution.</summary>
    public static IReadOnlyList<int> MemberAddedEventIds { get; } = [4728, 4732, 4746, 4751, 4756, 4761];

    /// <summary>"A member was removed".</summary>
    public static IReadOnlyList<int> MemberRemovedEventIds { get; } = [4729, 4733, 4747, 4752, 4757, 4762];

    /// <summary>Both membership lists, in ascending order.</summary>
    public static IReadOnlyList<int> MemberEventIds { get; } = [.. MemberAddedEventIds.Concat(MemberRemovedEventIds).Order()];

    /// <summary>The audit subcategories behind the changes of a subject of <paramref name="kind"/>.</summary>
    public static IReadOnlyList<AuditSubcategoryDefinition> Subcategories(HistorySubjectKind kind) =>
        [.. SubcategoryEvents.Skip(kind == HistorySubjectKind.Group ? 1 : 0).Select(s => s.Subcategory)];

    /// <summary>The event IDs of <paramref name="subcategory"/> that the history reads.</summary>
    public static IReadOnlyList<int> EventIdsOf(AuditSubcategoryDefinition subcategory)
    {
        ArgumentNullException.ThrowIfNull(subcategory);
        return SubcategoryEvents.FirstOrDefault(s => s.Subcategory.Id == subcategory.Id).EventIds ?? [];
    }

    /// <summary>
    /// The queries to run on <b>every</b> DC's <c>Security</c> log: for a user its account changes by <c>TargetSid</c> and
    /// the membership changes that name it in <c>MemberSid</c>; for a group the membership changes by <c>TargetSid</c>.
    /// </summary>
    public static IReadOnlyList<EventLogQuery> Queries(HistorySubject subject, DateTimeOffset from, DateTimeOffset to)
    {
        ArgumentNullException.ThrowIfNull(subject);
        if (to < from)
        {
            throw new ArgumentException("The window ends before it starts.", nameof(to));
        }

        var sid = subject.QuerySid();
        return subject.IsGroup
            ? [Query(MemberEventIds, "TargetSid", sid, from, to)]
            : [Query(AccountEventIds, "TargetSid", sid, from, to), Query(MemberEventIds, "MemberSid", sid, from, to)];
    }

    /// <summary>
    /// The changes of <paramref name="subject"/> in <paramref name="records"/>, without duplicate records, newest first.
    /// Records of another account or group (an audit probe reads any) and other events are dropped.
    /// </summary>
    public static IReadOnlyList<DirectoryChange> Read(IEnumerable<EventLogRecord> records, HistorySubject subject)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(subject);
        var changes = new List<DirectoryChange>();
        foreach (var record in AnalysisRecords.Prepare(records))
        {
            if (string.Equals(record.Channel, AnalysisCodes.SecurityChannel, StringComparison.OrdinalIgnoreCase) && ChangeOf(record, subject) is { } change)
            {
                changes.Add(change);
            }
        }

        changes.Reverse();
        return changes;
    }

    /// <summary>
    /// The probes worth running: per DC of <paramref name="hosts"/> (in order, each once, spelled as given) the
    /// subcategories of which <paramref name="records"/> show no event there, each with one query – its event IDs in the
    /// window, no data condition, newest first, at most one record. A DC with nothing to probe is left out.
    /// </summary>
    /// <param name="kind">What the history is about.</param>
    /// <param name="records">The records read so far (of any account or group).</param>
    /// <param name="from">The window start.</param>
    /// <param name="to">The window end.</param>
    /// <param name="hosts">The DCs whose reads completed (a DC that could not be read is not probed).</param>
    public static IReadOnlyList<SubcategoryProbe> Probes(HistorySubjectKind kind, IEnumerable<EventLogRecord> records, DateTimeOffset from,
        DateTimeOffset to, IEnumerable<string> hosts)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(hosts);
        if (to < from)
        {
            throw new ArgumentException("The window ends before it starts.", nameof(to));
        }

        var seen = SeenOn(records);
        var probes = new List<SubcategoryProbe>();
        foreach (var host in Hosts(hosts))
        {
            var key = AnalysisValues.Host(host);
            var needed = Subcategories(kind).Where(s => !seen.Contains((key, s.Id))).ToList();
            if (needed.Count > 0)
            {
                probes.Add(new SubcategoryProbe(host, needed,
                    [.. needed.Select(s => new EventLogQuery { Channel = AnalysisCodes.SecurityChannel, From = from, To = to, EventIds = EventIdsOf(s), MaxRecords = 1 })]));
            }
        }

        return probes;
    }

    /// <summary>Per DC of <paramref name="hosts"/> and subcategory of <paramref name="kind"/> whether an event was seen.</summary>
    /// <param name="kind">What the history is about.</param>
    /// <param name="records">Every record read, of the subject and of the probes.</param>
    /// <param name="hosts">The DCs that were read.</param>
    public static IReadOnlyList<SubcategoryEvidence> Evidence(HistorySubjectKind kind, IEnumerable<EventLogRecord> records, IEnumerable<string> hosts)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(hosts);
        var seen = SeenOn(records);
        var subcategories = Subcategories(kind);
        return
        [
            .. Hosts(hosts).SelectMany(host => subcategories.Select(s => new SubcategoryEvidence(host, s, seen.Contains((AnalysisValues.Host(host), s.Id))))),
        ];
    }

    private static IEnumerable<string> Hosts(IEnumerable<string> hosts) =>
        hosts.Where(h => !string.IsNullOrWhiteSpace(h)).DistinctBy(AnalysisValues.Host).Select(h => h.Trim());

    /// <summary>The (normalized DC, subcategory) pairs the records prove.</summary>
    private static HashSet<(string Host, string Subcategory)> SeenOn(IEnumerable<EventLogRecord> records)
    {
        var seen = new HashSet<(string, string)>();
        foreach (var record in records)
        {
            if (!string.Equals(record.Channel, AnalysisCodes.SecurityChannel, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            foreach (var (subcategory, eventIds) in SubcategoryEvents)
            {
                if (eventIds.Contains(record.EventId))
                {
                    seen.Add((AnalysisValues.Host(record.Host), subcategory.Id));
                }
            }
        }

        return seen;
    }

    private static EventLogQuery Query(IReadOnlyList<int> eventIds, string dataName, string sid, DateTimeOffset from, DateTimeOffset to) => new()
    {
        Channel = AnalysisCodes.SecurityChannel,
        From = from,
        To = to,
        EventIds = eventIds,
        Data = [new EventDataCondition(dataName, [sid])],
    };

    private static DirectoryChange? ChangeOf(EventLogRecord record, HistorySubject subject)
    {
        if (KindOf(record.EventId) is not { } kind)
        {
            return null;
        }

        var membership = kind is DirectoryChangeKind.MemberAdded or DirectoryChangeKind.MemberRemoved;
        if (subject.IsGroup && !membership)
        {
            return null;
        }

        var sid = record.Get(membership && !subject.IsGroup ? "MemberSid" : "TargetSid");
        if (!string.Equals(sid?.Trim(), subject.Sid?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var change = new DirectoryChange(record.TimeCreated, AnalysisValues.Host(record.Host), record.EventId, kind, new EventRecordRef(record.Host, record.RecordId))
        {
            Succeeded = !record.IsAuditFailure,
            ActorName = Qualified(record.Get("SubjectDomainName"), record.Get("SubjectUserName")),
            ActorSid = record.Get("SubjectUserSid"),
            TargetSid = record.Get("TargetSid"),
        };

        var domain = record.Get("TargetDomainName");
        return kind switch
        {
            DirectoryChangeKind.MemberAdded or DirectoryChangeKind.MemberRemoved => change with
            {
                TargetName = Qualified(domain, record.Get("TargetUserName")),
                MemberDn = record.Get("MemberName"),
                MemberSid = record.Get("MemberSid"),
            },
            // 4740 puts the caller computer where the other events put the domain.
            DirectoryChangeKind.LockedOut => change with
            {
                TargetName = record.Get("TargetUserName"),
                CallerComputer = AnalysisValues.Computer(domain),
            },
            DirectoryChangeKind.Renamed => change with
            {
                TargetName = Qualified(domain, record.Get("NewTargetUserName")),
                OldName = record.Get("OldTargetUserName"),
                NewName = record.Get("NewTargetUserName"),
            },
            _ => change with { TargetName = Qualified(domain, record.Get("TargetUserName")) },
        };
    }

    private static DirectoryChangeKind? KindOf(int eventId) => eventId switch
    {
        4720 => DirectoryChangeKind.Created,
        4722 => DirectoryChangeKind.Enabled,
        4723 => DirectoryChangeKind.PasswordChanged,
        4724 => DirectoryChangeKind.PasswordReset,
        4725 => DirectoryChangeKind.Disabled,
        4726 => DirectoryChangeKind.Deleted,
        AnalysisCodes.AccountLockedOut => DirectoryChangeKind.LockedOut,
        AnalysisCodes.AccountUnlocked => DirectoryChangeKind.Unlocked,
        4781 => DirectoryChangeKind.Renamed,
        _ when MemberAddedEventIds.Contains(eventId) => DirectoryChangeKind.MemberAdded,
        _ when MemberRemovedEventIds.Contains(eventId) => DirectoryChangeKind.MemberRemoved,
        _ => null,
    };

    private static string? Qualified(string? domain, string? name) => name is null ? null : domain is null ? name : domain + "\\" + name;
}
