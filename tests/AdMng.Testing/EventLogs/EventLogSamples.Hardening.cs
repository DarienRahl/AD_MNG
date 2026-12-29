using System.Globalization;
using AdMng.Core.EventLogs;

namespace AdMng.Testing.EventLogs;

/// <summary>
/// The records of the hardening readiness check (design note e3-hardening-readiness.md): 4768 and 4769 with the newer
/// session key and pre-authentication fields, 4624 NTLM logons, and the <c>Directory Service</c> events 2886–2889, whose
/// values are unnamed. 4776 successes are <see cref="CredentialValidation"/> with status <c>0x0</c>.
/// </summary>
public static partial class EventLogSamples
{
    public const string DirectoryServiceChannel = "Directory Service";
    public const string DirectoryServiceProvider = "Microsoft-Windows-ActiveDirectory_DomainService";

    /// <summary>An application server that still uses RC4 and unsigned LDAP.</summary>
    public const string SrvApp01 = "SRV-APP01$";

    public const string SrvApp01Ip = "10.10.0.30";

    /// <summary>A service account without AES.</summary>
    public const string SqlService = "svc-sql";

    /// <summary>
    /// A 4768: with <paramref name="sessionKeyType"/> or <paramref name="preAuthEncryptionType"/> in the newer form
    /// (version 2), else as older DCs write it. A status other than <c>0x0</c> is a failure with ticket type
    /// <c>0xffffffff</c>.
    /// </summary>
    public static EventLogRecord KerberosTgt(string dc, long recordId, DateTimeOffset time, string account, string ipAddress,
        string ticketType = "0x12", string? sessionKeyType = null, string? preAuthEncryptionType = null, string status = "0x0",
        string? accountSid = null)
    {
        var success = status == "0x0";
        var data = new List<(string, string?)>
        {
            ("TargetUserName", account), ("TargetDomainName", DnsDomain), ("TargetSid", accountSid ?? Sid(account)), ("ServiceName", "krbtgt"),
            ("ServiceSid", DomainSid + "-502"), ("TicketOptions", "0x40810010"), ("Status", status),
            ("TicketEncryptionType", success ? ticketType : "0xffffffff"), ("PreAuthType", success ? "2" : "-"),
            ("IpAddress", "::ffff:" + ipAddress), ("IpPort", "50122"),
        };
        var newer = sessionKeyType is not null || preAuthEncryptionType is not null;
        if (sessionKeyType is not null)
        {
            data.Add(("SessionKeyEncryptionType", sessionKeyType));
        }

        if (preAuthEncryptionType is not null)
        {
            data.Add(("PreAuthEncryptionType", preAuthEncryptionType));
        }

        return Security(dc, 4768, recordId, time, success, task: 14339, data, version: newer ? 2 : 0);
    }

    /// <summary>A 4769 of <paramref name="account"/> for <paramref name="service"/> (the service account's name).</summary>
    public static EventLogRecord KerberosServiceTicket(string dc, long recordId, DateTimeOffset time, string account, string service,
        string serviceSid, string ipAddress, string ticketType = "0x12", string? sessionKeyType = null, string status = "0x0")
    {
        var success = status == "0x0";
        var data = new List<(string, string?)>
        {
            ("TargetUserName", account + "@" + DnsDomain), ("TargetDomainName", DnsDomain), ("ServiceName", service),
            ("ServiceSid", success ? serviceSid : "S-1-0-0"), ("TicketOptions", "0x40810000"),
            ("TicketEncryptionType", success ? ticketType : "0xffffffff"), ("IpAddress", "::ffff:" + ipAddress), ("IpPort", "50211"),
            ("Status", status),
        };
        if (sessionKeyType is not null)
        {
            data.Add(("SessionKeyEncryptionType", sessionKeyType));
        }

        return Security(dc, 4769, recordId, time, success, task: 14337, data, version: sessionKeyType is null ? 0 : 2);
    }

    /// <summary>A 4624 network logon with NTLM of the given <c>LmPackageName</c> (<c>NTLM V1</c>, <c>NTLM V2</c>, <c>LM</c>).</summary>
    public static EventLogRecord NtlmLogon(string computer, long recordId, DateTimeOffset time, string account, string? ipAddress,
        string? workstation, string lmPackage = "NTLM V2", string? accountSid = null, string domain = NetBiosDomain) =>
        Security(computer, 4624, recordId, time, success: true, task: 12544, version: 2, data:
        [
            ("SubjectUserSid", "S-1-0-0"), ("SubjectUserName", "-"), ("SubjectDomainName", "-"), ("SubjectLogonId", "0x0"),
            ("TargetUserSid", accountSid ?? Sid(account)), ("TargetUserName", account), ("TargetDomainName", domain),
            ("TargetLogonId", string.Create(CultureInfo.InvariantCulture, $"0x{0x40000 + recordId:x}")), ("LogonType", "3"),
            ("LogonProcessName", "NtLmSsp "), ("AuthenticationPackageName", "NTLM"), ("WorkstationName", workstation ?? "-"),
            ("LogonGuid", "{00000000-0000-0000-0000-000000000000}"), ("TransmittedServices", "-"), ("LmPackageName", lmPackage),
            ("KeyLength", "128"), ("ProcessId", "0x0"), ("ProcessName", "-"), ("IpAddress", ipAddress ?? "-"),
            ("IpPort", ipAddress is null ? "-" : "49827"),
        ]);

    /// <summary>A 4624 of <c>ANONYMOUS LOGON</c> (it often says <c>NTLM V1</c>).</summary>
    public static EventLogRecord AnonymousLogon(string computer, long recordId, DateTimeOffset time, string? ipAddress,
        string lmPackage = "NTLM V1") =>
        NtlmLogon(computer, recordId, time, "ANONYMOUS LOGON", ipAddress, null, lmPackage, "S-1-5-7", "NT AUTHORITY");

    /// <summary>A 2889: <paramref name="client"/> is <c>address:port</c>, <paramref name="bindingType"/> 0 unsigned, 1 simple.</summary>
    public static EventLogRecord LdapBind(string dc, long recordId, DateTimeOffset time, string client, string identity, string bindingType) =>
        DirectoryService(dc, 2889, recordId, time, level: 4, [client, identity, bindingType]);

    /// <summary>A 2886: the DC does not require signing.</summary>
    public static EventLogRecord LdapSigningNotRequired(string dc, long recordId, DateTimeOffset time) =>
        DirectoryService(dc, 2886, recordId, time, level: 3, []);

    /// <summary>A 2887: the simple and unsigned binds of the last 24 hours.</summary>
    public static EventLogRecord LdapBindSummary(string dc, long recordId, DateTimeOffset time, long simple, long unsigned) =>
        DirectoryService(dc, 2887, recordId, time, level: 3, [Number(simple), Number(unsigned)]);

    /// <summary>A 2888: the simple and unsigned binds refused in the last 24 hours.</summary>
    public static EventLogRecord LdapRejectedSummary(string dc, long recordId, DateTimeOffset time, long simple, long unsigned) =>
        DirectoryService(dc, 2888, recordId, time, level: 3, [Number(simple), Number(unsigned)]);

    /// <summary>
    /// A day of the company that is not ready, on <see cref="Dc01"/> and <see cref="Dc02"/>, times from
    /// <see cref="Morning"/>: <see cref="SqlService"/> issues RC4 service tickets, <see cref="SrvApp01"/> signs in with RC4
    /// keys, one DES request is refused, <see cref="ZofiaZak"/> logs on with NTLMv1 and an anonymous logon happens,
    /// <see cref="JanKowalski"/> is checked by NTLM, and an application binds in clear text and unsigned.
    /// </summary>
    public static IReadOnlyList<EventLogRecord> HardeningScenario() =>
    [
        KerberosTgt(Dc01, 30_001, Morning, JanKowalski, WawPc001Ip),
        KerberosServiceTicket(Dc01, 30_002, Morning.AddMinutes(1), JanKowalski, SqlService, DomainSid + "-1601", WawPc001Ip, ticketType: "0x17"),
        KerberosServiceTicket(Dc02, 30_003, Morning.AddMinutes(2), ZofiaZak, SqlService, DomainSid + "-1601", KrkLt001Ip, ticketType: "0x17"),
        KerberosTgt(Dc02, 30_004, Morning.AddMinutes(3), SrvApp01, SrvApp01Ip, ticketType: "0x12", sessionKeyType: "0x17",
            preAuthEncryptionType: "0x17", accountSid: DomainSid + "-1602"),
        KerberosTgt(Dc01, 30_005, Morning.AddMinutes(4), "jozef.zak", KrkLt001Ip, status: "0xe", accountSid: "S-1-0-0"),
        NtlmLogon(Dc01, 30_006, Morning.AddMinutes(5), ZofiaZak, KrkLt001Ip, KrkLt001, "NTLM V1"),
        AnonymousLogon(Dc01, 30_007, Morning.AddMinutes(6), SrvPliki01Ip),
        NtlmLogon(Dc02, 30_008, Morning.AddMinutes(7), JanKowalski, WawPc001Ip, WawPc001),
        CredentialValidation(Dc02, 30_009, Morning.AddMinutes(8), JanKowalski, WawPc001, "0x0"),
        LdapBind(Dc01, 30_010, Morning.AddMinutes(9), SrvApp01Ip + ":51820", "CONTOSO\\svc-ldap", "1"),
        LdapBind(Dc01, 30_011, Morning.AddMinutes(10), SrvApp01Ip + ":51821", "CONTOSO\\svc-ldap", "1"),
        LdapBind(Dc01, 30_012, Morning.AddMinutes(11), "[fe80::1%3]:50000", "CN=Skaner,OU=Sprzęt,DC=contoso,DC=test", "0"),
        LdapSigningNotRequired(Dc01, 30_013, Morning.AddHours(-20)),
        LdapBindSummary(Dc01, 30_014, Morning.AddHours(-20).AddMinutes(1), 120, 7),
        LdapBindSummary(Dc02, 30_015, Morning.AddHours(-19), 3, 0),
    ];

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static EventLogRecord DirectoryService(string dc, int eventId, long recordId, DateTimeOffset time, byte level,
        IReadOnlyList<string> values) =>
        Parse(
            EventXml(dc, DirectoryServiceChannel, DirectoryServiceProvider, null, eventId, recordId, time, level, task: 16,
                keywords: "0x8080000000000000", values.Select(v => (string.Empty, (string?)v))),
            dc);
}
