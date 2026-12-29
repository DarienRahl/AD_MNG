using System.Globalization;

namespace AdMng.Core.EventLogs.Analysis;

/// <summary>How a DC saw one authentication attempt.</summary>
public enum LogonMethod
{
    /// <summary>4768: a Kerberos ticket-granting ticket was asked for.</summary>
    KerberosTicket,

    /// <summary>4769: a Kerberos service ticket was asked for.</summary>
    ServiceTicket,

    /// <summary>4771: Kerberos pre-authentication failed.</summary>
    PreAuthentication,

    /// <summary>4776: the DC checked credentials (NTLM).</summary>
    Ntlm,

    /// <summary>4624 / 4625: a logon to the DC itself.</summary>
    Logon,
}

/// <summary>One attempt of the account. Directory values in memory only; <see cref="ToString"/> carries none.</summary>
/// <param name="Time">When the record was written (UTC).</param>
/// <param name="DomainController">The DC whose log holds it (normalized: lower case, no trailing dot).</param>
/// <param name="EventId">The event ID.</param>
/// <param name="Method">How the DC saw it.</param>
/// <param name="Succeeded">The attempt worked.</param>
/// <param name="Source">Where it came from (an address, else a workstation name, else the DC itself).</param>
/// <param name="Record">The record, for drill-down.</param>
public sealed record LogonEntry(DateTimeOffset Time, string DomainController, int EventId, LogonMethod Method, bool Succeeded, AttemptSource Source,
    EventRecordRef Record)
{
    /// <summary>The result code of the record (null for 4624 / 4625 without one).</summary>
    public EventCode? Result { get; init; }

    /// <summary>The logon type (4624 / 4625).</summary>
    public int? LogonType { get; init; }

    /// <summary>The workstation name the client gave (4624 / 4625 / 4776), upper case.</summary>
    public string? Workstation { get; init; }

    /// <summary>The client address the DC saw, without the IPv4-mapped prefix.</summary>
    public string? Address { get; init; }

    /// <summary>The service of a service ticket (4769).</summary>
    public string? Service { get; init; }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{EventId} {Method} {(Succeeded ? "succeeded" : "failed")}");
}

/// <summary>The attempts from one source.</summary>
public sealed record LogonSourceSummary(AttemptSource Source, int Successes, int Failures, DateTimeOffset First, DateTimeOffset Last)
{
    /// <summary>The kind of source and the counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Source.Kind}: {Successes} succeeded, {Failures} failed");
}

/// <summary>The logon history of one user: its attempts, newest first, and where they came from.</summary>
public sealed record LogonHistoryReport(IReadOnlyList<LogonEntry> Entries, IReadOnlyList<LogonSourceSummary> Sources)
{
    public int SuccessCount => Sources.Sum(s => s.Successes);

    public int FailureCount => Sources.Sum(s => s.Failures);

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"logon history: {Entries.Count} attempts, {Sources.Count} sources");
}

/// <summary>
/// The logon history of a user in the DCs' Security logs (design note e2-dc-history.md 2 and 5): the query plan, what
/// must be audited for it and the pure analysis. Nothing here reads LDAP or an event log.
/// </summary>
public static class LogonHistory
{
    private static readonly AuditRequirement[] BaseRequirements =
    [
        new(AnalysisCodes.LogonSucceeded, AuditEvidence.Subcategory("Logon"), EventAuditOutcome.Success),
        new(AnalysisCodes.LogonFailed, AuditEvidence.Subcategory("Logon"), EventAuditOutcome.Failure),
        new(AnalysisCodes.TicketGrantingTicket, AuditEvidence.Subcategory("KerberosAuthenticationService"), EventAuditOutcome.Success),
        new(AnalysisCodes.PreAuthenticationFailed, AuditEvidence.Subcategory("KerberosAuthenticationService"), EventAuditOutcome.Failure),
        new(AnalysisCodes.CredentialValidation, AuditEvidence.Subcategory("CredentialValidation"), EventAuditOutcome.Success),
        new(AnalysisCodes.CredentialValidation, AuditEvidence.Subcategory("CredentialValidation"), EventAuditOutcome.Failure),
    ];

    /// <summary>The events the history reads and their audit subcategories; 4769 only with <paramref name="serviceTickets"/>.</summary>
    public static IReadOnlyList<AuditRequirement> Requirements(bool serviceTickets) => serviceTickets
        ? [.. BaseRequirements, new(AnalysisCodes.ServiceTicket, AuditEvidence.Subcategory("KerberosServiceTicketOperations"), EventAuditOutcome.Success)]
        : [.. BaseRequirements];

    /// <summary>
    /// The queries to run on <b>every</b> DC's <c>Security</c> log: 4624 by <c>TargetUserSid</c>; 4768 and 4771 by
    /// <c>TargetSid</c>; the failed 4768 (which may carry the NULL SID), 4776 and 4625 by <c>TargetUserName</c> in the forms of
    /// <see cref="LockoutInvestigation.Queries"/>; with <paramref name="serviceTickets"/> 4769 by <c>TargetUserName</c> =
    /// <c>name@REALM</c> (the realm in upper and in lower case), which needs the DNS domain name.
    /// </summary>
    public static IReadOnlyList<EventLogQuery> Queries(HistorySubject subject, DateTimeOffset from, DateTimeOffset to, bool serviceTickets)
    {
        CheckUser(subject);
        if (to < from)
        {
            throw new ArgumentException("The window ends before it starts.", nameof(to));
        }

        var sid = subject.QuerySid();
        var queries = new List<EventLogQuery>
        {
            Query([AnalysisCodes.LogonSucceeded], null, new EventDataCondition("TargetUserSid", [sid]), from, to),
            Query([AnalysisCodes.TicketGrantingTicket, AnalysisCodes.PreAuthenticationFailed], null, new EventDataCondition("TargetSid", [sid]), from, to),
        };

        var names = AccountEventNames.Query(subject.SamAccountName, subject.UserPrincipalName);
        if (names.Count > 0)
        {
            var byName = new EventDataCondition("TargetUserName", names);
            queries.Add(Query([AnalysisCodes.TicketGrantingTicket], EventAuditOutcome.Failure, byName, from, to));
            queries.Add(Query([AnalysisCodes.CredentialValidation, AnalysisCodes.LogonFailed], null, byName, from, to));
        }

        if (serviceTickets && TicketNames(subject) is { Count: > 0 } tickets)
        {
            queries.Add(Query([AnalysisCodes.ServiceTicket], null, new EventDataCondition("TargetUserName", tickets), from, to));
        }

        return queries;
    }

    /// <summary>
    /// The attempts of <paramref name="subject"/> in <paramref name="records"/> (newest first, without duplicate records)
    /// and their sources. Records of other accounts (an audit probe reads any) are dropped, as are attempts matched by name
    /// that name another domain or a computer (4776 names no domain). An NTLM failure that a PDC emulator logged again
    /// because another DC retried it there is one attempt.
    /// </summary>
    /// <param name="records">The records read.</param>
    /// <param name="subject">The user.</param>
    /// <param name="pdcEmulators">The DNS host names of the PDC emulators read.</param>
    public static LogonHistoryReport Analyze(IEnumerable<EventLogRecord> records, HistorySubject subject, IEnumerable<string> pdcEmulators)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(pdcEmulators);
        CheckUser(subject);
        var matcher = new AccountEventNames.Matcher(subject.SamAccountName, subject.Sid, subject.UserPrincipalName);
        var matched = AnalysisRecords.Prepare(records)
            .Where(r => string.Equals(r.Channel, AnalysisCodes.SecurityChannel, StringComparison.OrdinalIgnoreCase)
                && MethodOf(r.EventId) is not null && IsAttemptOf(r, subject, matcher))
            .ToList();
        var pdcHosts = pdcEmulators.Where(h => !string.IsNullOrWhiteSpace(h)).Select(AnalysisValues.Host).ToHashSet(StringComparer.Ordinal);
        var retries = AnalysisRecords.PdcRetries(matched, pdcHosts);
        var entries = matched.Where(r => !retries.Contains(r)).Select(EntryOf).ToList();
        entries.Reverse();

        var sources = entries
            .GroupBy(e => e.Source)
            .Select(g => new LogonSourceSummary(g.Key, g.Count(e => e.Succeeded), g.Count(e => !e.Succeeded), g.Min(e => e.Time), g.Max(e => e.Time)))
            .OrderByDescending(s => s.Failures)
            .ThenByDescending(s => s.Successes)
            .ThenByDescending(s => s.Last)
            .ThenBy(s => s.Source.Kind)
            .ThenBy(s => s.Source.Value, StringComparer.Ordinal)
            .ToList();
        return new LogonHistoryReport(entries, sources);
    }

    private static void CheckUser(HistorySubject subject)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject.SamAccountName, nameof(subject));
        if (subject.IsGroup)
        {
            throw new ArgumentException("A group has no logon history.", nameof(subject));
        }
    }

    private static EventLogQuery Query(IReadOnlyList<int> eventIds, EventAuditOutcome? outcome, EventDataCondition condition, DateTimeOffset from,
        DateTimeOffset to) => new()
        {
            Channel = AnalysisCodes.SecurityChannel,
            From = from,
            To = to,
            EventIds = eventIds,
            Outcome = outcome,
            Data = [condition],
        };

    /// <summary>The <c>TargetUserName</c> values of the account's service tickets; none without a DNS domain name.</summary>
    private static List<string> TicketNames(HistorySubject subject)
    {
        if (subject.DnsDomain?.Trim().TrimEnd('.') is not { Length: > 0 } domain)
        {
            return [];
        }

        // Without the UPN forms: a ticket names the account and the realm.
        return
        [
            .. AccountEventNames.Query(subject.SamAccountName, null)
                .SelectMany(name => new[] { name + "@" + domain.ToUpperInvariant(), name + "@" + domain.ToLowerInvariant() })
                .Where(AnalysisValues.IsQueryable)
                .Distinct(StringComparer.Ordinal),
        ];
    }

    private static bool IsAttemptOf(EventLogRecord record, HistorySubject subject, AccountEventNames.Matcher matcher)
    {
        if (record.EventId == AnalysisCodes.ServiceTicket)
        {
            // "name@REALM" and no SID: the UPN is no help here, its first part may be another account's logon name.
            if (AnalysisValues.AccountDisplay(record.Get("TargetUserName")) is not { } ticket)
            {
                return false;
            }

            var at = ticket.IndexOf('@', StringComparison.Ordinal);
            return string.Equals(at < 0 ? ticket : ticket[..at], subject.SamAccountName.Trim(), StringComparison.OrdinalIgnoreCase)
                && (at < 0 || IsOwnDomain(ticket[(at + 1)..], subject))
                && IsOwnDomain(record.Get("TargetDomainName"), subject);
        }

        if (!matcher.Matches(record))
        {
            return false;
        }

        var sid = record.Get("TargetSid") ?? record.Get("TargetUserSid");
        var bySid = sid is not null && !string.Equals(sid, AnalysisCodes.NullSid, StringComparison.OrdinalIgnoreCase);
        return bySid || IsOwnDomain(record.Get("TargetDomainName"), subject);
    }

    /// <summary>No domain named, one of the subject's domain names, or the subject's domain is not known.</summary>
    private static bool IsOwnDomain(string? domain, HistorySubject subject)
    {
        var text = domain?.Trim().TrimEnd('.');
        if (string.IsNullOrEmpty(text) || (string.IsNullOrWhiteSpace(subject.DnsDomain) && string.IsNullOrWhiteSpace(subject.NetBiosDomain)))
        {
            return true;
        }

        return string.Equals(text, subject.DnsDomain?.Trim().TrimEnd('.'), StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, subject.NetBiosDomain?.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static LogonMethod? MethodOf(int eventId) => eventId switch
    {
        AnalysisCodes.TicketGrantingTicket => LogonMethod.KerberosTicket,
        AnalysisCodes.ServiceTicket => LogonMethod.ServiceTicket,
        AnalysisCodes.PreAuthenticationFailed => LogonMethod.PreAuthentication,
        AnalysisCodes.CredentialValidation => LogonMethod.Ntlm,
        AnalysisCodes.LogonSucceeded or AnalysisCodes.LogonFailed => LogonMethod.Logon,
        _ => null,
    };

    private static LogonEntry EntryOf(EventLogRecord record)
    {
        var source = ParsedSource.Of(record);
        return new LogonEntry(record.TimeCreated, AnalysisValues.Host(record.Host), record.EventId, MethodOf(record.EventId)!.Value,
            !AnalysisCodes.IsFailure(record), source.Source, new EventRecordRef(record.Host, record.RecordId))
        {
            Result = EventCodes.ResultOf(record),
            LogonType = int.TryParse(record.Get("LogonType"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var logonType) ? logonType : null,
            Workstation = source.Workstation,
            Address = source.Address,
            Service = record.EventId == AnalysisCodes.ServiceTicket ? record.Get("ServiceName") : null,
        };
    }
}
