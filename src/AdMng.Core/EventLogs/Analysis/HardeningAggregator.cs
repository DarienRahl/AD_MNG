using System.Globalization;
using System.Net;

namespace AdMng.Core.EventLogs.Analysis;

/// <summary>
/// Counts the events of the hardening readiness check as they are read (design note e3-hardening-readiness.md 2.2): no
/// record is buffered, only one per DC, channel, event ID and outcome as audit evidence. One event that two queries match
/// is counted once, decided by the query's kind. At most <see cref="MaxGroups"/> rows per table; events of further rows
/// are counted as not listed. Thread-safe (the DCs are read in parallel); data in an unexpected form is skipped or kept
/// empty, never thrown.
/// </summary>
public sealed class HardeningAggregator
{
    /// <summary>The most rows of one table.</summary>
    public const int MaxGroups = 20_000;

    private const string AnonymousSid = "S-1-5-7";
    private const string AnonymousName = "ANONYMOUS LOGON";

    private readonly int _maxGroups;
    private readonly Lock _gate = new();
    private readonly Dictionary<KerberosKey, KerberosGroup> _kerberos = [];
    private readonly Dictionary<NtlmKey, NtlmGroup> _ntlm = [];
    private readonly Dictionary<LdapKey, LdapGroup> _ldap = [];
    private readonly Dictionary<string, DcGroup> _domainControllers = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Host, string Channel, int EventId, bool Failure), EventLogRecord> _evidence = [];
    private long _anonymous;
    private long _kerberosNotListed;
    private long _ntlmNotListed;
    private long _ldapNotListed;

    /// <param name="maxGroups">The most rows of one table.</param>
    public HardeningAggregator(int maxGroups = MaxGroups)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxGroups);
        _maxGroups = maxGroups;
    }

    /// <summary>Counts one record read by <paramref name="query"/>.</summary>
    public void Add(HardeningQuery query, EventLogRecord record)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(record);
        var host = AnalysisValues.Host(record.Host);
        lock (_gate)
        {
            _evidence.TryAdd((host, record.Channel.ToLowerInvariant(), record.EventId, AnalysisCodes.IsFailure(record)), record);
            switch (query.Kind)
            {
                case HardeningQueryKind.KerberosTicket when IsKerberos(record) && Weak(record, "TicketEncryptionType") is { } ticket:
                    AddKerberos(record, host, KerberosUsage.Ticket, ticket);
                    break;
                case HardeningQueryKind.KerberosSessionKey when IsKerberos(record) && !IsRefused(record)
                    && Weak(record, "TicketEncryptionType") is null && Weak(record, "SessionKeyEncryptionType") is { } session:
                    AddKerberos(record, host, KerberosUsage.SessionKey, session);
                    break;
                case HardeningQueryKind.KerberosPreAuthentication when record.EventId == AnalysisCodes.TicketGrantingTicket && !IsRefused(record)
                    && Weak(record, "TicketEncryptionType") is null && Weak(record, "SessionKeyEncryptionType") is null
                    && Weak(record, "PreAuthEncryptionType") is { } preAuthentication:
                    AddKerberos(record, host, KerberosUsage.PreAuthentication, preAuthentication);
                    break;
                case HardeningQueryKind.KerberosRefused when IsKerberos(record) && IsRefused(record) && Weak(record, "TicketEncryptionType") is null:
                    AddKerberos(record, host, KerberosUsage.Refused, type: null);
                    break;
                case HardeningQueryKind.NtlmLogon when record.EventId == AnalysisCodes.LogonSucceeded && VersionOf(record) is { } version:
                    if (IsAnonymous(record))
                    {
                        _anonymous++;
                    }
                    else
                    {
                        AddNtlm(record, host, version);
                    }

                    break;
                case HardeningQueryKind.NtlmValidation when record.EventId == AnalysisCodes.CredentialValidation && AnalysisCodes.IsSuccess(record):
                    AddNtlm(record, host, version: null);
                    break;
                case HardeningQueryKind.LdapBind when record.EventId == HardeningQueries.LdapBindEvent:
                    AddBind(record, host);
                    break;
                case HardeningQueryKind.LdapSummary:
                    AddSummary(record, host);
                    break;
            }
        }
    }

    /// <summary>What was counted so far (a copy; reading can go on).</summary>
    public HardeningEvents Snapshot()
    {
        lock (_gate)
        {
            return new HardeningEvents
            {
                Kerberos =
                [
                    .. _kerberos.Values
                        .Select(g => g.ToRow())
                        .OrderBy(Rank)
                        .ThenByDescending(r => r.Count)
                        .ThenBy(r => r.Account, StringComparer.OrdinalIgnoreCase)
                        .ThenBy(r => r.Service, StringComparer.OrdinalIgnoreCase)
                        .ThenBy(r => r.Address, StringComparer.Ordinal)
                        .ThenBy(r => r.Kind)
                        .ThenBy(r => r.Usage)
                        .ThenBy(r => r.EncryptionType),
                ],
                Ntlm =
                [
                    .. _ntlm.Values
                        .Select(g => g.ToRow())
                        .OrderByDescending(r => r.IsOldVersion)
                        .ThenByDescending(r => r.Count)
                        .ThenBy(r => r.Account, StringComparer.OrdinalIgnoreCase)
                        .ThenBy(r => r.Workstation, StringComparer.Ordinal)
                        .ThenBy(r => r.Address, StringComparer.Ordinal)
                        .ThenBy(r => r.Version)
                        .ThenBy(r => r.EventId),
                ],
                LdapClients =
                [
                    .. _ldap.Values
                        .Select(g => g.ToRow())
                        .OrderByDescending(r => r.Count)
                        .ThenBy(r => r.Address, StringComparer.Ordinal)
                        .ThenBy(r => r.Identity, StringComparer.OrdinalIgnoreCase)
                        .ThenBy(r => r.BindType),
                ],
                LdapDomainControllers = [.. _domainControllers.OrderBy(d => d.Key, StringComparer.Ordinal).Select(d => d.Value.ToRow(d.Key))],
                AnonymousLogons = _anonymous,
                KerberosNotListed = _kerberosNotListed,
                NtlmNotListed = _ntlmNotListed,
                LdapNotListed = _ldapNotListed,
                Evidence =
                [
                    .. _evidence
                        .OrderBy(e => e.Key.Host, StringComparer.Ordinal)
                        .ThenBy(e => e.Key.Channel, StringComparer.Ordinal)
                        .ThenBy(e => e.Key.EventId)
                        .ThenBy(e => e.Key.Failure)
                        .Select(e => e.Value),
                ],
            };
        }
    }

    /// <summary>Counts only.</summary>
    public override string ToString() => "hardening aggregator";

    /// <summary>Refused first (it fails already), then DES, then RC4.</summary>
    private static int Rank(KerberosUse use) => use.Usage == KerberosUsage.Refused
        ? 0
        : use.EncryptionType is EventCodes.EncryptionDesCbcCrc or EventCodes.EncryptionDesCbcMd5 ? 1 : 2;

    private static bool IsKerberos(EventLogRecord record) =>
        record.EventId is AnalysisCodes.TicketGrantingTicket or AnalysisCodes.ServiceTicket;

    private static bool IsRefused(EventLogRecord record) =>
        EventCodes.TryParseCode(record.Get("Status"), out var status) && status == EventCodes.KerberosEncryptionTypeNotSupported;

    /// <summary>The DES or RC4 type code of the value, null otherwise.</summary>
    private static long? Weak(EventLogRecord record, string name) =>
        EventCodes.TryParseCode(record.Get(name), out var type)
        && type is EventCodes.EncryptionDesCbcCrc or EventCodes.EncryptionDesCbcMd5 or EventCodes.EncryptionRc4Hmac or EventCodes.EncryptionRc4HmacExp
            ? type
            : null;

    private static NtlmVersion? VersionOf(EventLogRecord record)
    {
        var package = record.Get("LmPackageName")?.Trim();
        return package switch
        {
            _ when string.Equals(package, "NTLM V1", StringComparison.OrdinalIgnoreCase) => NtlmVersion.V1,
            _ when string.Equals(package, "NTLM V2", StringComparison.OrdinalIgnoreCase) => NtlmVersion.V2,
            _ when string.Equals(package, "LM", StringComparison.OrdinalIgnoreCase) => NtlmVersion.LanManager,
            _ => null,
        };
    }

    private static bool IsAnonymous(EventLogRecord record) => record.Get("TargetUserSid") is { } sid
        ? string.Equals(sid.Trim(), AnonymousSid, StringComparison.OrdinalIgnoreCase)
        : string.Equals(record.Get("TargetUserName")?.Trim(), AnonymousName, StringComparison.OrdinalIgnoreCase);

    /// <summary>A SID as an identity: null for none and the NULL SID a failed request carries.</summary>
    private static string? Sid(string? value)
    {
        var text = value?.Trim();
        return string.IsNullOrEmpty(text) || string.Equals(text, AnalysisCodes.NullSid, StringComparison.OrdinalIgnoreCase) ? null : text;
    }

    private static string Text(string? value) => value?.Trim() ?? string.Empty;

    private static string Lower(string? value) => value?.ToLowerInvariant() ?? string.Empty;

    /// <summary>
    /// The account and realm of a 4768 or 4769. A 4769 writes <c>name@REALM</c>: the realm part is removed (the last
    /// <c>@</c>, when it is the event's <c>TargetDomainName</c>).
    /// </summary>
    private static (string Account, string? Realm) AccountOf(EventLogRecord record)
    {
        var name = Text(record.Get("TargetUserName"));
        var realm = record.Get("TargetDomainName")?.Trim();
        if (record.EventId == AnalysisCodes.ServiceTicket && name.LastIndexOf('@') is var at and > 0)
        {
            var suffix = name[(at + 1)..];
            if (realm is null || string.Equals(suffix, realm, StringComparison.OrdinalIgnoreCase))
            {
                realm ??= suffix;
                name = name[..at];
            }
        }

        return (AnalysisValues.AccountDisplay(name) ?? string.Empty, realm);
    }

    /// <summary>
    /// The address of a 2889 client without its port: <c>10.0.0.5:51000</c>, <c>[fe80::1]:51000</c> or
    /// <c>fe80::1:51000</c> (the event always writes a port). The IPv4-mapped prefix is removed, lower case.
    /// </summary>
    private static string? ClientAddress(string? value)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text) || text == "-")
        {
            return null;
        }

        if (text[0] == '[' && text.IndexOf(']', StringComparison.Ordinal) is var end and > 0)
        {
            text = text[1..end];
        }
        else if (text.LastIndexOf(':') is var colon and > 0
            && ushort.TryParse(text.AsSpan(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out _))
        {
            var head = text[..colon];

            // Without a second colon the tail is the port; an IPv6 address without one keeps its last group.
            if (!head.Contains(':', StringComparison.Ordinal) || IPAddress.TryParse(head, out _))
            {
                text = head;
            }
        }

        return AnalysisValues.Address(text);
    }

    private void AddKerberos(EventLogRecord record, string host, KerberosUsage usage, long? type)
    {
        var (account, realm) = AccountOf(record);
        var sid = Sid(record.Get("TargetSid"));
        var service = Text(record.Get("ServiceName"));
        var serviceSid = Sid(record.Get("ServiceSid"));
        var address = AnalysisValues.Address(record.Get("IpAddress"));
        var kind = record.EventId == AnalysisCodes.ServiceTicket ? KerberosTicketKind.ServiceTicket : KerberosTicketKind.TicketGrantingTicket;
        var key = new KerberosKey(Lower(account), Lower(sid ?? realm), Lower(service), Lower(serviceSid), address, kind, usage, type);
        if (!_kerberos.TryGetValue(key, out var group))
        {
            if (_kerberos.Count >= _maxGroups)
            {
                _kerberosNotListed++;
                return;
            }

            _kerberos[key] = group = new KerberosGroup
            {
                Account = account,
                Realm = realm,
                AccountSid = sid,
                Service = service,
                ServiceSid = serviceSid,
                Address = address,
                Kind = kind,
                Usage = usage,
                EncryptionType = type,
            };
        }

        group.Count(record.TimeCreated, host);
    }

    private void AddNtlm(EventLogRecord record, string host, NtlmVersion? version)
    {
        var account = AnalysisValues.AccountDisplay(record.Get("TargetUserName")) ?? string.Empty;
        var logon = record.EventId == AnalysisCodes.LogonSucceeded;
        var domain = logon ? record.Get("TargetDomainName")?.Trim() : null;
        var sid = logon ? Sid(record.Get("TargetUserSid")) : null;
        var workstation = AnalysisValues.Computer(record.Get(logon ? "WorkstationName" : "Workstation"));
        var address = logon ? AnalysisValues.Address(record.Get("IpAddress")) : null;
        var key = new NtlmKey(Lower(account), Lower(sid ?? domain), workstation, address, version, record.EventId);
        if (!_ntlm.TryGetValue(key, out var group))
        {
            if (_ntlm.Count >= _maxGroups)
            {
                _ntlmNotListed++;
                return;
            }

            _ntlm[key] = group = new NtlmGroup
            {
                Account = account,
                Domain = domain,
                AccountSid = sid,
                Workstation = workstation,
                Address = address,
                Version = version,
                EventId = record.EventId,
            };
        }

        group.Count(record.TimeCreated, host);
    }

    private void AddBind(EventLogRecord record, string host)
    {
        DomainController(host).Binds++;

        // 2889 has no data names: client address and port, identity, binding type.
        var address = ClientAddress(record.Get("Data1"));
        var identity = Text(record.Get("Data2"));
        var type = EventCodes.TryParseCode(record.Get("Data3"), out var code)
            ? code switch
            {
                0 => LdapBindType.Unsigned,
                1 => LdapBindType.Simple,
                _ => LdapBindType.Other,
            }
            : LdapBindType.Other;
        var key = new LdapKey(address, Lower(identity), type);
        if (!_ldap.TryGetValue(key, out var group))
        {
            if (_ldap.Count >= _maxGroups)
            {
                _ldapNotListed++;
                return;
            }

            _ldap[key] = group = new LdapGroup { Address = address, Identity = identity, BindType = type };
        }

        group.Count(record.TimeCreated, host);
    }

    private void AddSummary(EventLogRecord record, string host)
    {
        var time = record.TimeCreated;
        switch (record.EventId)
        {
            case HardeningQueries.LdapSigningNotRequiredEvent:
                var signing = DomainController(host);
                if (signing.SigningNotRequired is not { } last || time > last)
                {
                    signing.SigningNotRequired = time;
                }

                break;
            case HardeningQueries.LdapBindSummaryEvent:
                var summary = DomainController(host);
                if (summary.SummaryTime is not { } previous || time >= previous)
                {
                    summary.SummaryTime = time;
                    summary.SimpleBinds = Number(record.Get("Data1"));
                    summary.UnsignedBinds = Number(record.Get("Data2"));
                }

                break;
            case HardeningQueries.LdapRejectedSummaryEvent:
                var rejected = DomainController(host);
                if (rejected.RejectedTime is not { } earlier || time >= earlier)
                {
                    rejected.RejectedTime = time;
                    rejected.RejectedSimpleBinds = Number(record.Get("Data1"));
                    rejected.RejectedUnsignedBinds = Number(record.Get("Data2"));
                }

                break;
        }
    }

    private DcGroup DomainController(string host)
    {
        if (!_domainControllers.TryGetValue(host, out var group))
        {
            _domainControllers[host] = group = new DcGroup();
        }

        return group;
    }

    private static long? Number(string? value) =>
        long.TryParse(value?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    private readonly record struct KerberosKey(string Account, string Owner, string Service, string ServiceOwner, string? Address,
        KerberosTicketKind Kind, KerberosUsage Usage, long? Type)
    {
        public override string ToString() => "Kerberos key";
    }

    private readonly record struct NtlmKey(string Account, string Owner, string? Workstation, string? Address, NtlmVersion? Version, int EventId)
    {
        public override string ToString() => "NTLM key";
    }

    private readonly record struct LdapKey(string? Address, string Identity, LdapBindType Type)
    {
        public override string ToString() => "LDAP key";
    }

    private abstract class Group
    {
        private readonly HashSet<string> _hosts = new(StringComparer.Ordinal);

        protected long Total { get; private set; }

        protected DateTimeOffset First { get; private set; }

        protected DateTimeOffset Last { get; private set; }

        protected IReadOnlyList<string> Hosts => [.. _hosts.Order(StringComparer.Ordinal)];

        public void Count(DateTimeOffset time, string host)
        {
            if (Total == 0 || time < First)
            {
                First = time;
            }

            if (Total == 0 || time > Last)
            {
                Last = time;
            }

            Total++;
            _hosts.Add(host);
        }
    }

    private sealed class KerberosGroup : Group
    {
        public required string Account { get; init; }

        public string? Realm { get; init; }

        public string? AccountSid { get; init; }

        public required string Service { get; init; }

        public string? ServiceSid { get; init; }

        public string? Address { get; init; }

        public KerberosTicketKind Kind { get; init; }

        public KerberosUsage Usage { get; init; }

        public long? EncryptionType { get; init; }

        public KerberosUse ToRow() => new()
        {
            Account = Account,
            Realm = Realm,
            AccountSid = AccountSid,
            Service = Service,
            ServiceSid = ServiceSid,
            Address = Address,
            Kind = Kind,
            Usage = Usage,
            EncryptionType = EncryptionType,
            Count = Total,
            First = First,
            Last = Last,
            DomainControllers = Hosts,
        };
    }

    private sealed class NtlmGroup : Group
    {
        public required string Account { get; init; }

        public string? Domain { get; init; }

        public string? AccountSid { get; init; }

        public string? Workstation { get; init; }

        public string? Address { get; init; }

        public NtlmVersion? Version { get; init; }

        public int EventId { get; init; }

        public NtlmUse ToRow() => new()
        {
            Account = Account,
            Domain = Domain,
            AccountSid = AccountSid,
            Workstation = Workstation,
            Address = Address,
            Version = Version,
            EventId = EventId,
            Count = Total,
            First = First,
            Last = Last,
            DomainControllers = Hosts,
        };
    }

    private sealed class LdapGroup : Group
    {
        public string? Address { get; init; }

        public required string Identity { get; init; }

        public LdapBindType BindType { get; init; }

        public LdapClientUse ToRow() => new()
        {
            Address = Address,
            Identity = Identity,
            BindType = BindType,
            Count = Total,
            First = First,
            Last = Last,
            DomainControllers = Hosts,
        };
    }

    private sealed class DcGroup
    {
        public DateTimeOffset? SigningNotRequired { get; set; }

        public DateTimeOffset? SummaryTime { get; set; }

        public long? SimpleBinds { get; set; }

        public long? UnsignedBinds { get; set; }

        public DateTimeOffset? RejectedTime { get; set; }

        public long? RejectedSimpleBinds { get; set; }

        public long? RejectedUnsignedBinds { get; set; }

        public long Binds { get; set; }

        public LdapDcSummary ToRow(string host) => new()
        {
            DomainController = host,
            SigningNotRequired = SigningNotRequired,
            SummaryTime = SummaryTime,
            SimpleBinds = SimpleBinds,
            UnsignedBinds = UnsignedBinds,
            RejectedTime = RejectedTime,
            RejectedSimpleBinds = RejectedSimpleBinds,
            RejectedUnsignedBinds = RejectedUnsignedBinds,
            Binds = Binds,
        };
    }
}
