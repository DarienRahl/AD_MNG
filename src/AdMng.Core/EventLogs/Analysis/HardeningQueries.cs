namespace AdMng.Core.EventLogs.Analysis;

/// <summary>Which parts of the hardening readiness check run (design note e3-hardening-readiness.md 1).</summary>
[Flags]
public enum HardeningParts
{
    None = 0,

    /// <summary>RC4 and DES in Kerberos (4768, 4769 and the account settings).</summary>
    Kerberos = 1,

    /// <summary>NTLM and NTLMv1 (4624, 4776).</summary>
    Ntlm = 2,

    /// <summary>LDAP binds without signing or with a clear text simple bind (2886–2889).</summary>
    Ldap = 4,

    All = Kerberos | Ntlm | Ldap,
}

/// <summary>What one query of the check asks for; <see cref="HardeningAggregator"/> reads it to count each event once.</summary>
public enum HardeningQueryKind
{
    /// <summary>4768, 4769 with a DES or RC4 ticket.</summary>
    KerberosTicket,

    /// <summary>4768, 4769 with a DES or RC4 session key.</summary>
    KerberosSessionKey,

    /// <summary>4768 with DES or RC4 pre-authentication.</summary>
    KerberosPreAuthentication,

    /// <summary>4768, 4769 refused because the DC supports none of the encryption types (status <c>0xE</c>).</summary>
    KerberosRefused,

    /// <summary>4624 with an NTLM package name.</summary>
    NtlmLogon,

    /// <summary>4776 success (NTLM check of a domain account for any server, without a version).</summary>
    NtlmValidation,

    /// <summary>2889: one client that binds without signing or with a clear text simple bind.</summary>
    LdapBind,

    /// <summary>2886, 2887, 2888: the daily summaries of such binds.</summary>
    LdapSummary,
}

/// <summary>One query of the check with what it asks for.</summary>
public sealed record HardeningQuery(HardeningQueryKind Kind, EventLogQuery Query)
{
    /// <summary>The kind only.</summary>
    public override string ToString() => Kind.ToString();
}

/// <summary>
/// The queries of the hardening readiness check on every DC (design note e3-hardening-readiness.md 2.2): the
/// <c>Security</c> pass and the <c>Directory Service</c> pass, and the audit settings behind the Security events. Nothing
/// here reads an event log; the values are constants (no operator or directory text goes into a query).
/// </summary>
public static class HardeningQueries
{
    /// <summary>The channel of the LDAP events.</summary>
    public const string DirectoryServiceChannel = "Directory Service";

    /// <summary>The daily summaries (2886–2888) are read from at least this long before the end of the range.</summary>
    public static readonly TimeSpan SummaryLookback = TimeSpan.FromHours(25);

    /// <summary>What a daily summary counts: the hours before it (2887 and 2888).</summary>
    public static readonly TimeSpan SummaryPeriod = TimeSpan.FromHours(24);

    /// <summary>The LDAP bind event.</summary>
    internal const int LdapBindEvent = 2889;

    /// <summary>Signing is not required.</summary>
    internal const int LdapSigningNotRequiredEvent = 2886;

    /// <summary>The unsigned and simple binds of the last 24 hours.</summary>
    internal const int LdapBindSummaryEvent = 2887;

    /// <summary>The binds refused in the last 24 hours.</summary>
    internal const int LdapRejectedSummaryEvent = 2888;

    /// <summary>The <c>LmPackageName</c> values of NTLM logons.</summary>
    internal static readonly string[] NtlmPackages = ["NTLM V1", "NTLM V2", "LM"];

    private static readonly string[] WeakTypeValues =
    [
        .. new[] { EventCodes.EncryptionDesCbcCrc, EventCodes.EncryptionDesCbcMd5, EventCodes.EncryptionRc4Hmac, EventCodes.EncryptionRc4HmacExp }
            .Select(t => EventCodes.Format(EventCodeKind.KerberosEncryptionType, t)),
    ];

    /// <summary>The <c>Status</c> of a refused request; the event log compares values case-sensitively.</summary>
    private static readonly string[] RefusedStatuses = ["0xE", "0xe"];

    /// <summary>The queries of pass 1 (the <c>Security</c> log) for the checked parts, in order; empty for LDAP alone.</summary>
    /// <exception cref="ArgumentException">The window ends before it starts.</exception>
    public static IReadOnlyList<HardeningQuery> Security(HardeningParts parts, DateTimeOffset from, DateTimeOffset to)
    {
        CheckWindow(from, to);
        var queries = new List<HardeningQuery>();
        if (parts.HasFlag(HardeningParts.Kerberos))
        {
            int[] both = [AnalysisCodes.TicketGrantingTicket, AnalysisCodes.ServiceTicket];
            queries.Add(Data(HardeningQueryKind.KerberosTicket, both, "TicketEncryptionType", WeakTypeValues, from, to));
            queries.Add(Data(HardeningQueryKind.KerberosSessionKey, both, "SessionKeyEncryptionType", WeakTypeValues, from, to));
            queries.Add(Data(HardeningQueryKind.KerberosPreAuthentication, [AnalysisCodes.TicketGrantingTicket], "PreAuthEncryptionType",
                WeakTypeValues, from, to));
            queries.Add(Data(HardeningQueryKind.KerberosRefused, both, "Status", RefusedStatuses, from, to));
        }

        if (parts.HasFlag(HardeningParts.Ntlm))
        {
            queries.Add(Data(HardeningQueryKind.NtlmLogon, [AnalysisCodes.LogonSucceeded], "LmPackageName", NtlmPackages, from, to));
            queries.Add(new HardeningQuery(HardeningQueryKind.NtlmValidation, new EventLogQuery
            {
                Channel = AnalysisCodes.SecurityChannel,
                From = from,
                To = to,
                EventIds = [AnalysisCodes.CredentialValidation],
                Outcome = EventAuditOutcome.Success,
            }));
        }

        return queries;
    }

    /// <summary>
    /// The queries of pass 2 (the <c>Directory Service</c> log) when LDAP is checked: 2889 in the range, the summaries from
    /// the start of the range or <see cref="SummaryLookback"/> before its end, whichever is earlier.
    /// </summary>
    /// <exception cref="ArgumentException">The window ends before it starts.</exception>
    public static IReadOnlyList<HardeningQuery> DirectoryService(HardeningParts parts, DateTimeOffset from, DateTimeOffset to)
    {
        CheckWindow(from, to);
        if (!parts.HasFlag(HardeningParts.Ldap))
        {
            return [];
        }

        var earliest = to - SummaryLookback;
        return
        [
            new(HardeningQueryKind.LdapBind, new EventLogQuery
            {
                Channel = DirectoryServiceChannel,
                From = from,
                To = to,
                EventIds = [LdapBindEvent],
            }),
            new(HardeningQueryKind.LdapSummary, new EventLogQuery
            {
                Channel = DirectoryServiceChannel,
                From = from < earliest ? from : earliest,
                To = to,
                EventIds = [LdapSigningNotRequiredEvent, LdapBindSummaryEvent, LdapRejectedSummaryEvent],
            }),
        ];
    }

    /// <summary>
    /// The audit settings the checked parts need, for <see cref="AuditEvidence"/>. A refused Kerberos request is an audit
    /// failure, so the two Kerberos subcategories are needed for success and failure. The LDAP part needs a diagnostic
    /// level, not an audit setting (the tab states it).
    /// </summary>
    public static IReadOnlyList<AuditRequirement> Requirements(HardeningParts parts)
    {
        var requirements = new List<AuditRequirement>();
        if (parts.HasFlag(HardeningParts.Kerberos))
        {
            var authentication = AuditEvidence.Subcategory("KerberosAuthenticationService");
            var serviceTickets = AuditEvidence.Subcategory("KerberosServiceTicketOperations");
            requirements.Add(new AuditRequirement(AnalysisCodes.TicketGrantingTicket, authentication, EventAuditOutcome.Success));
            requirements.Add(new AuditRequirement(AnalysisCodes.ServiceTicket, serviceTickets, EventAuditOutcome.Success));
            requirements.Add(new AuditRequirement(AnalysisCodes.TicketGrantingTicket, authentication, EventAuditOutcome.Failure));
            requirements.Add(new AuditRequirement(AnalysisCodes.ServiceTicket, serviceTickets, EventAuditOutcome.Failure));
        }

        if (parts.HasFlag(HardeningParts.Ntlm))
        {
            requirements.Add(new AuditRequirement(AnalysisCodes.CredentialValidation, AuditEvidence.Subcategory("CredentialValidation"),
                EventAuditOutcome.Success));
            requirements.Add(new AuditRequirement(AnalysisCodes.LogonSucceeded, AuditEvidence.Subcategory("Logon"), EventAuditOutcome.Success));
        }

        return requirements;
    }

    private static HardeningQuery Data(HardeningQueryKind kind, IReadOnlyList<int> eventIds, string name, IReadOnlyList<string> values,
        DateTimeOffset from, DateTimeOffset to) => new(kind, new EventLogQuery
        {
            Channel = AnalysisCodes.SecurityChannel,
            From = from,
            To = to,
            EventIds = eventIds,
            Data = [new EventDataCondition(name, values)],
        });

    private static void CheckWindow(DateTimeOffset from, DateTimeOffset to)
    {
        if (to < from)
        {
            throw new ArgumentException("The window ends before it starts.", nameof(to));
        }
    }
}
