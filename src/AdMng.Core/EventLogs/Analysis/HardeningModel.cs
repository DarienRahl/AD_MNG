using System.Globalization;

namespace AdMng.Core.EventLogs.Analysis;

/// <summary>Where DES or RC4 showed up in a Kerberos request.</summary>
public enum KerberosUsage
{
    /// <summary>The DC refused the request: it supports none of the encryption types asked for (status <c>0xE</c>).</summary>
    Refused,

    /// <summary>The ticket's type: it follows the service's keys (for a TGT: krbtgt).</summary>
    Ticket,

    /// <summary>The session key's type: the client or the service can cause it.</summary>
    SessionKey,

    /// <summary>The pre-authentication's type: it follows the signing-in account.</summary>
    PreAuthentication,
}

/// <summary>Which request: 4768 or 4769.</summary>
public enum KerberosTicketKind
{
    TicketGrantingTicket,
    ServiceTicket,
}

/// <summary>
/// Events of one account, service, source address, request kind, usage and encryption type. Directory values in memory
/// only (CLAUDE.md rule 1); <see cref="ToString"/> carries none.
/// </summary>
public sealed record KerberosUse
{
    /// <summary>The account as logged, without the realm; empty when the event names none.</summary>
    public required string Account { get; init; }

    /// <summary><c>TargetDomainName</c> (4769: also the part after <c>@</c>), null when the event has none.</summary>
    public string? Realm { get; init; }

    /// <summary>The account's SID (4768 only; 4769 has none).</summary>
    public string? AccountSid { get; init; }

    /// <summary>The service's account name (<c>krbtgt</c> for a TGT).</summary>
    public required string Service { get; init; }

    public string? ServiceSid { get; init; }

    /// <summary>The client address, lower case, without the IPv4-mapped prefix; null when the event has none.</summary>
    public string? Address { get; init; }

    public required KerberosTicketKind Kind { get; init; }

    public required KerberosUsage Usage { get; init; }

    /// <summary>The DES or RC4 type code (<c>0x1</c>, <c>0x3</c>, <c>0x17</c>, <c>0x18</c>), null when refused.</summary>
    public long? EncryptionType { get; init; }

    public required long Count { get; init; }

    public required DateTimeOffset First { get; init; }

    public required DateTimeOffset Last { get; init; }

    /// <summary>The DCs that logged the events (normalized, sorted).</summary>
    public required IReadOnlyList<string> DomainControllers { get; init; }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Kind} {Usage}: {Count}");
}

/// <summary>The version of an NTLM logon (4624 <c>LmPackageName</c>); a 4776 does not say.</summary>
public enum NtlmVersion
{
    LanManager,
    V1,
    V2,
}

/// <summary>NTLM events of one account, workstation, address, version and event ID.</summary>
public sealed record NtlmUse
{
    /// <summary>The account without a <c>DOMAIN\</c> prefix; empty when the event names none.</summary>
    public required string Account { get; init; }

    /// <summary><c>TargetDomainName</c> (4624 only).</summary>
    public string? Domain { get; init; }

    public string? AccountSid { get; init; }

    /// <summary>The workstation the client named, upper case.</summary>
    public string? Workstation { get; init; }

    /// <summary>The client address (4624 only).</summary>
    public string? Address { get; init; }

    /// <summary>Null for 4776: the event has no version.</summary>
    public NtlmVersion? Version { get; init; }

    /// <summary>4624 (a logon to the DC) or 4776 (a check of a domain account for any server).</summary>
    public required int EventId { get; init; }

    public required long Count { get; init; }

    public required DateTimeOffset First { get; init; }

    public required DateTimeOffset Last { get; init; }

    public required IReadOnlyList<string> DomainControllers { get; init; }

    /// <summary>NTLMv1 or LM.</summary>
    public bool IsOldVersion => Version is NtlmVersion.V1 or NtlmVersion.LanManager;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{EventId} {Version}: {Count}");
}

/// <summary>The binding type of a 2889.</summary>
public enum LdapBindType
{
    /// <summary>A SASL bind that did not ask for signing (0).</summary>
    Unsigned,

    /// <summary>A simple bind on a clear text connection (1).</summary>
    Simple,

    /// <summary>Another or no value.</summary>
    Other,
}

/// <summary>LDAP binds of one client address, identity and binding type (2889).</summary>
public sealed record LdapClientUse
{
    /// <summary>The client address without the port, null when the event has none.</summary>
    public string? Address { get; init; }

    /// <summary>The identity the client tried to authenticate as, empty when the event has none.</summary>
    public required string Identity { get; init; }

    public required LdapBindType BindType { get; init; }

    public required long Count { get; init; }

    public required DateTimeOffset First { get; init; }

    public required DateTimeOffset Last { get; init; }

    public required IReadOnlyList<string> DomainControllers { get; init; }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{BindType}: {Count}");
}

/// <summary>What the LDAP events say about one DC. A DC without any of them has no entry.</summary>
public sealed record LdapDcSummary
{
    /// <summary>Normalized: lower case, no trailing dot.</summary>
    public required string DomainController { get; init; }

    /// <summary>The latest 2886 (the DC does not require signing), null when none was read.</summary>
    public DateTimeOffset? SigningNotRequired { get; init; }

    /// <summary>The time of the latest 2887, null when none was read.</summary>
    public DateTimeOffset? SummaryTime { get; init; }

    /// <summary>Simple binds without TLS in the 24 hours before <see cref="SummaryTime"/>, when the event says.</summary>
    public long? SimpleBinds { get; init; }

    /// <summary>SASL binds without signing in the same period.</summary>
    public long? UnsignedBinds { get; init; }

    /// <summary>The time of the latest 2888 (binds refused), null when none was read.</summary>
    public DateTimeOffset? RejectedTime { get; init; }

    public long? RejectedSimpleBinds { get; init; }

    public long? RejectedUnsignedBinds { get; init; }

    /// <summary>2889 events read from this DC.</summary>
    public long Binds { get; init; }

    /// <summary>The DC logs the clients (at least one 2889 was read).</summary>
    public bool DetailsLogged => Binds > 0;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"LDAP summary: {Binds} binds");
}

/// <summary>The aggregates of the check (<see cref="HardeningAggregator.Snapshot"/>). In memory only.</summary>
public sealed record HardeningEvents
{
    /// <summary>Refused first, then DES, then RC4, each by count.</summary>
    public IReadOnlyList<KerberosUse> Kerberos { get; init; } = [];

    /// <summary>NTLMv1 and LM first, then by count.</summary>
    public IReadOnlyList<NtlmUse> Ntlm { get; init; } = [];

    /// <summary>By count.</summary>
    public IReadOnlyList<LdapClientUse> LdapClients { get; init; } = [];

    /// <summary>By DC name.</summary>
    public IReadOnlyList<LdapDcSummary> LdapDomainControllers { get; init; } = [];

    /// <summary>NTLM logons of <c>ANONYMOUS LOGON</c>: counted apart, in no row.</summary>
    public long AnonymousLogons { get; init; }

    /// <summary>Events of accounts and services past the group limit, in no row.</summary>
    public long KerberosNotListed { get; init; }

    public long NtlmNotListed { get; init; }

    public long LdapNotListed { get; init; }

    /// <summary>One record per DC, channel, event ID and outcome: the proof for <see cref="AuditEvidence"/>.</summary>
    public IReadOnlyList<EventLogRecord> Evidence { get; init; } = [];

    /// <summary>
    /// The sign-in names of the clients and services of the window's domain in the Kerberos rows (the most events first),
    /// for <see cref="AccountKeyReader.ReadByNamesAsync"/>. <c>krbtgt</c> is left out – it is read on its own.
    /// </summary>
    /// <param name="domainSid">The domain SID; null: only the realm decides (and no service is taken).</param>
    /// <param name="dnsDomain">The DNS name of the domain (4769 names the realm, not a SID).</param>
    /// <param name="max">The most names.</param>
    public IReadOnlyList<string> AccountNames(string? domainSid, string dnsDomain, int max = AccountKeyReader.MaxNames)
    {
        ArgumentNullException.ThrowIfNull(dnsDomain);
        var events = new Dictionary<string, (string Name, long Count)>(StringComparer.OrdinalIgnoreCase);
        foreach (var use in Kerberos)
        {
            var client = use.AccountSid is { } sid
                ? IsOfDomain(sid, domainSid)
                : string.Equals(use.Realm, dnsDomain, StringComparison.OrdinalIgnoreCase);
            if (client)
            {
                Add(use.Account, use.Count);
            }

            if (use.ServiceSid is { } service && IsOfDomain(service, domainSid))
            {
                Add(use.Service, use.Count);
            }
        }

        return
        [
            .. events.Values
                .OrderByDescending(v => v.Count)
                .ThenBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
                .Take(Math.Max(0, max))
                .Select(v => v.Name),
        ];

        void Add(string name, long count)
        {
            if (name.Length == 0 || name.Equals("krbtgt", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            events[name] = events.TryGetValue(name, out var current) ? (current.Name, current.Count + count) : (name, count);
        }
    }

    /// <summary>Counts only.</summary>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Kerberos.Count} Kerberos, {Ntlm.Count} NTLM, {LdapClients.Count} LDAP rows");

    private static bool IsOfDomain(string sid, string? domainSid) =>
        domainSid is not null && sid.StartsWith(domainSid + "-", StringComparison.OrdinalIgnoreCase);
}
