using AdMng.Core.EventLogs;
using AdMng.Core.EventLogs.Analysis;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.EventLogs;

/// <summary>A table of "Gotowość na utwardzenie" (design note e3-hardening-readiness.md 3), in the order of the tabs.</summary>
public enum HardeningTable
{
    Tickets,
    Accounts,
    Ntlm,
    LdapClients,
    LdapDomainControllers,

    /// <summary>Per DC and log: state, coverage and access (<see cref="EventLogDocumentBase.Hosts"/>).</summary>
    DomainControllers,
}

/// <summary>Where the events name an account of the accounts table.</summary>
public enum HardeningAccountSeen
{
    /// <summary>Not named in any event that was read.</summary>
    No,
    AsClient,
    AsService,
    AsClientAndService,

    /// <summary>Rows were left out (the group limit), so absence cannot be told.</summary>
    Unknown,

    /// <summary>No Security log was read.</summary>
    NotRead,

    /// <summary>The logs are still being read.</summary>
    Reading,
}

/// <summary>Events of one account, service, source address, request kind, usage and encryption type. Shown only (rule 1).</summary>
public sealed partial class HardeningTicketRow : ObservableObject
{
    public HardeningTicketRow(KerberosUse use, ILocalizer localizer, TimeZoneInfo zone, bool foreignRealm = false)
    {
        ArgumentNullException.ThrowIfNull(use);
        ArgumentNullException.ThrowIfNull(localizer);
        Use = use;
        AccountText = use.Account.Length == 0 ? "–" : foreignRealm && use.Realm is { } realm ? $"{use.Account}@{realm}" : use.Account;
        ServiceText = use.Service.Length == 0 ? "–" : use.Service;
        AddressText = use.Address ?? string.Empty;
        TicketText = localizer[EventLogText.HardeningTicketKindKey(use.Kind)];
        WhereText = localizer[EventLogText.HardeningUsageKey(use.Usage)];
        TypeText = use.EncryptionType is { } type
            ? EventLogText.CodeWithMeaning(localizer, EventCodes.Describe(EventCodeKind.KerberosEncryptionType, type))
            : localizer[L.EventLogsHardening.TypeRefused];
        CountText = use.Count.ToString("N0", localizer.Culture);
        FirstText = EventLogText.Moment(localizer, use.First, zone);
        LastText = EventLogText.Moment(localizer, use.Last, zone);
        ControllersText = HardeningRowText.Controllers(use.DomainControllers);
    }

    public KerberosUse Use { get; }

    /// <summary>The account; with its realm when it is of another domain.</summary>
    public string AccountText { get; }

    public string ServiceText { get; }

    public string AddressText { get; }

    public string? LookupAddress => Use.Address;

    /// <summary>The DNS name of the address now (reverse lookup), null until looked up or when it has none.</summary>
    [ObservableProperty]
    public partial string? HostName { get; set; }

    /// <summary>TGT or service ticket.</summary>
    public string TicketText { get; }

    /// <summary>Ticket, session key, pre-authentication or refused.</summary>
    public string WhereText { get; }

    /// <summary>"0x17 – RC4-HMAC – weak, being retired".</summary>
    public string TypeText { get; }

    public string CountText { get; }

    public string FirstText { get; }

    public string LastText { get; }

    public string ControllersText { get; }

    /// <summary>The DC refused the request: it fails already.</summary>
    public bool IsRefused => Use.Usage == KerberosUsage.Refused;

    public string AutomationName => $"{AccountText}, {ServiceText}, {AddressText}, {TicketText}, {WhereText}, {TypeText}, {CountText}";

    public bool Matches(string text) =>
        HardeningRowText.Contains(text, AccountText, ServiceText, AddressText, HostName, TicketText, WhereText, TypeText, ControllersText,
            Use.Account, Use.Realm);

    public override string ToString() => Use.ToString();
}

/// <summary>An account with its key settings, and whether the tickets name it.</summary>
public sealed class HardeningAccountRow
{
    public HardeningAccountRow(AccountKeyInfo account, HardeningAccountSeen seen, ILocalizer localizer, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(localizer);
        Account = account;
        Seen = seen;
        AccountText = account.SamAccountName;
        var kind = localizer[EventLogText.HardeningAccountKindKey(account.Kind)];
        KindText = account.IsDisabled ? localizer.Format(L.EventLogsHardening.KindDisabled, kind) : kind;
        ReasonsText = account.Risk == AccountKeyRisk.None
            ? localizer[L.EventLogsHardening.NoReason]
            : string.Join(", ", Reasons(account.Risk).Select(r => localizer[EventLogText.HardeningRiskKey(r)]));
        TypesText = account.AllowedTypes is { } types ? Types(localizer, types) : localizer[L.EventLogsHardening.TypesNotSet];
        PasswordText = account.PasswordSet is { } set ? EventLogText.Moment(localizer, set, zone) : localizer[L.EventLogsHardening.PasswordNotSet];
        LastLogonText = account.LastLogon is { } logon ? EventLogText.Moment(localizer, logon, zone) : localizer[L.EventLogsHardening.NeverLoggedOn];
        SeenText = localizer[SeenKey(seen)];
        OperatingSystemText = account.OperatingSystem ?? string.Empty;
    }

    public AccountKeyInfo Account { get; }

    public HardeningAccountSeen Seen { get; }

    public string AccountText { get; }

    /// <summary>User, service account, computer or krbtgt (with "disabled").</summary>
    public string KindText { get; }

    public string ReasonsText { get; }

    /// <summary>The encryption types set on the account, or "not set".</summary>
    public string TypesText { get; }

    public string PasswordText { get; }

    public string LastLogonText { get; }

    public string SeenText { get; }

    public string OperatingSystemText { get; }

    public bool HasReason => Account.Risk != AccountKeyRisk.None;

    public string AutomationName => $"{AccountText}, {KindText}, {ReasonsText}, {SeenText}";

    public bool Matches(string text) =>
        HardeningRowText.Contains(text, AccountText, KindText, ReasonsText, TypesText, PasswordText, LastLogonText, SeenText, OperatingSystemText);

    public override string ToString() => Account.ToString();

    /// <summary>The single reasons of a set of reasons.</summary>
    public static IEnumerable<AccountKeyRisk> Reasons(AccountKeyRisk risk) =>
        Enum.GetValues<AccountKeyRisk>().Where(r => r != AccountKeyRisk.None && risk.HasFlag(r));

    private static string SeenKey(HardeningAccountSeen seen) => seen switch
    {
        HardeningAccountSeen.AsClient => L.EventLogsHardening.SeenClient,
        HardeningAccountSeen.AsService => L.EventLogsHardening.SeenService,
        HardeningAccountSeen.AsClientAndService => L.EventLogsHardening.SeenBoth,
        HardeningAccountSeen.Unknown => L.EventLogsHardening.SeenUnknown,
        HardeningAccountSeen.NotRead => L.EventLogsHardening.SeenNotRead,
        HardeningAccountSeen.Reading => L.EventLogsHardening.SeenReading,
        _ => L.EventLogsHardening.NotSeen,
    };

    private static string Types(ILocalizer localizer, EncryptionTypes types)
    {
        var names = new List<string>();
        void Add(EncryptionTypes type, string name)
        {
            if (types.HasFlag(type))
            {
                names.Add(name);
            }
        }

        // The names of the algorithms are the same in every language.
        Add(EncryptionTypes.DesCbcCrc, "DES-CBC-CRC");
        Add(EncryptionTypes.DesCbcMd5, "DES-CBC-MD5");
        Add(EncryptionTypes.Rc4, "RC4");
        Add(EncryptionTypes.Aes128, "AES128");
        Add(EncryptionTypes.Aes256, "AES256");
        Add(EncryptionTypes.Aes256SessionKey, localizer[L.EventLogsHardening.TypesAesSessionKey]);
        return string.Join(", ", names);
    }
}

/// <summary>NTLM events of one account, workstation, address, version and event ID.</summary>
public sealed partial class HardeningNtlmRow : ObservableObject
{
    private const int LogonSucceededEvent = 4624;

    public HardeningNtlmRow(NtlmUse use, ILocalizer localizer, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(use);
        ArgumentNullException.ThrowIfNull(localizer);
        Use = use;
        AccountText = use.Account.Length == 0 ? "–" : string.IsNullOrEmpty(use.Domain) || use.Domain == "-" ? use.Account : $"{use.Domain}\\{use.Account}";
        WorkstationText = use.Workstation ?? string.Empty;
        AddressText = use.Address ?? string.Empty;
        VersionText = localizer[EventLogText.HardeningNtlmVersionKey(use.Version)];
        EventText = localizer[use.EventId == LogonSucceededEvent ? L.EventLogsHardening.EventNtlmLogon : L.EventLogsHardening.EventNtlmCheck];
        CountText = use.Count.ToString("N0", localizer.Culture);
        FirstText = EventLogText.Moment(localizer, use.First, zone);
        LastText = EventLogText.Moment(localizer, use.Last, zone);
        ControllersText = HardeningRowText.Controllers(use.DomainControllers);
    }

    public NtlmUse Use { get; }

    public string AccountText { get; }

    public string WorkstationText { get; }

    public string AddressText { get; }

    public string? LookupAddress => Use.Address;

    /// <summary>The DNS name of the address now (reverse lookup), null until looked up or when it has none.</summary>
    [ObservableProperty]
    public partial string? HostName { get; set; }

    /// <summary>"NTLMv1", "NTLMv2", "LM" or "not in the event".</summary>
    public string VersionText { get; }

    /// <summary>"4624 – logon to the domain controller" or "4776 – check for any server".</summary>
    public string EventText { get; }

    public string CountText { get; }

    public string FirstText { get; }

    public string LastText { get; }

    public string ControllersText { get; }

    /// <summary>NTLMv1 or LM.</summary>
    public bool IsOldVersion => Use.IsOldVersion;

    public string AutomationName => $"{AccountText}, {WorkstationText}, {AddressText}, {VersionText}, {EventText}, {CountText}";

    public bool Matches(string text) =>
        HardeningRowText.Contains(text, AccountText, WorkstationText, AddressText, HostName, VersionText, EventText, ControllersText);

    public override string ToString() => Use.ToString();
}

/// <summary>LDAP binds of one client address, identity and binding type (2889).</summary>
public sealed partial class HardeningLdapClientRow : ObservableObject
{
    public HardeningLdapClientRow(LdapClientUse use, ILocalizer localizer, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(use);
        ArgumentNullException.ThrowIfNull(localizer);
        Use = use;
        AddressText = use.Address ?? string.Empty;
        IdentityText = use.Identity.Length == 0 ? "–" : use.Identity;
        BindText = localizer[EventLogText.HardeningBindKey(use.BindType)];
        CountText = use.Count.ToString("N0", localizer.Culture);
        FirstText = EventLogText.Moment(localizer, use.First, zone);
        LastText = EventLogText.Moment(localizer, use.Last, zone);
        ControllersText = HardeningRowText.Controllers(use.DomainControllers);
    }

    public LdapClientUse Use { get; }

    public string AddressText { get; }

    public string? LookupAddress => Use.Address;

    /// <summary>The DNS name of the address now (reverse lookup), null until looked up or when it has none.</summary>
    [ObservableProperty]
    public partial string? HostName { get; set; }

    public string IdentityText { get; }

    public string BindText { get; }

    public string CountText { get; }

    public string FirstText { get; }

    public string LastText { get; }

    public string ControllersText { get; }

    public string AutomationName => $"{AddressText}, {IdentityText}, {BindText}, {CountText}";

    public bool Matches(string text) => HardeningRowText.Contains(text, AddressText, HostName, IdentityText, BindText, ControllersText);

    public override string ToString() => Use.ToString();
}

/// <summary>What the LDAP events of one DC say: each column says "cannot tell" when nothing of its kind was read.</summary>
public sealed class HardeningLdapDcRow
{
    /// <param name="host">The DC.</param>
    /// <param name="summary">What was counted on it, null when no LDAP event was read.</param>
    /// <param name="state">The state of its <c>Directory Service</c> log, null when the log was not read at all.</param>
    /// <param name="from">The start of the range the 2889 events were read for.</param>
    /// <param name="localizer">The texts.</param>
    /// <param name="zone">The time zone of the times shown.</param>
    public HardeningLdapDcRow(string host, LdapDcSummary? summary, EventLogHostProgress? state, DateTimeOffset from, ILocalizer localizer,
        TimeZoneInfo zone)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        ArgumentNullException.ThrowIfNull(localizer);
        Host = host;
        Summary = summary;
        HostText = EventHostNames.ShortName(host) is { Length: > 0 } shortName ? shortName : host;
        IsRead = state?.State == EventLogHostState.Done;
        StateText = state switch
        {
            { State: EventLogHostState.Done } => localizer[L.EventLogsHardening.DcRead],
            { Error: { } error } => localizer.Format(L.EventLogsHardening.DcNotReadBecause, EventLogText.AccessErrorShort(localizer, error)),
            { State: EventLogHostState.Cancelled, Records: > 0 } => localizer[L.EventLogsHardening.DcReadPartly],
            _ => localizer[L.EventLogsHardening.DcNotRead],
        };

        var readSomething = IsRead || summary is not null;
        var cannotTell = localizer[L.EventLogsHardening.CannotTell];
        var nothing = readSomething ? cannotTell : "–";
        SigningText = summary?.SigningNotRequired is { } signing
            ? localizer.Format(L.EventLogsHardening.SigningNotRequired, EventLogText.Moment(localizer, signing, zone))
            : nothing;
        SummaryText = summary?.SummaryTime is { } summaryTime
            ? Counts(localizer, zone, summary.SimpleBinds, summary.UnsignedBinds, summaryTime)
            : nothing;
        RejectedText = summary?.RejectedTime is { } rejected
            ? Counts(localizer, zone, summary.RejectedSimpleBinds, summary.RejectedUnsignedBinds, rejected)
            : nothing;
        BindsHappen = (summary?.SimpleBinds ?? 0) + (summary?.UnsignedBinds ?? 0) > 0;
        Binds = summary?.Binds ?? 0;

        // The summary counts the 24 hours before it, so "their clients are not logged" may be said only when the 2889 read
        // covers all of them: the range starts early enough and the log still reaches that far back.
        var silent = BindsHappen && Binds == 0;
        if (silent && IsRead && summary?.SummaryTime is { } counted)
        {
            var counting = counted - HardeningQueries.SummaryPeriod;
            ClientsOutsideRange = from > counting;
            ClientsNotLogged = !ClientsOutsideRange && state?.Coverage?.Covers(counting, counted) == true;
        }

        DetailsText = Binds > 0
            ? localizer.Format(L.EventLogsHardening.DetailsLogged, Binds.ToString("N0", localizer.Culture))
            : ClientsNotLogged
                ? localizer[L.EventLogsHardening.DetailsNotLogged]
                : ClientsOutsideRange
                    ? localizer[L.EventLogsHardening.DetailsOutsideRange]
                    : readSomething ? localizer[L.EventLogsHardening.DetailsUnknown] : "–";
    }

    public string Host { get; }

    public LdapDcSummary? Summary { get; }

    public string HostText { get; }

    /// <summary>The <c>Directory Service</c> log was read completely.</summary>
    public bool IsRead { get; }

    public string StateText { get; }

    public string SigningText { get; }

    public string SummaryText { get; }

    public string RejectedText { get; }

    public string DetailsText { get; }

    /// <summary>2889 events read from this DC.</summary>
    public long Binds { get; }

    /// <summary>The latest summary counts binds without signing or in clear text.</summary>
    public bool BindsHappen { get; }

    /// <summary>Binds happen, no 2889 names them although all hours the summary counted were read: their clients are not logged.</summary>
    public bool ClientsNotLogged { get; }

    /// <summary>Binds happen and no 2889 was read, but the range does not cover all hours the summary counted.</summary>
    public bool ClientsOutsideRange { get; }

    /// <summary>Signing is not required, or there are unsigned or clear text binds.</summary>
    public bool IsWarning => Summary?.SigningNotRequired is not null || BindsHappen || Binds > 0;

    public string AutomationName => $"{HostText}, {StateText}, {SigningText}, {SummaryText}, {DetailsText}";

    public bool Matches(string text) => HardeningRowText.Contains(text, HostText, Host, StateText, SigningText, SummaryText, RejectedText, DetailsText);

    public override string ToString() => Summary?.ToString() ?? "LDAP summary";

    private static string Counts(ILocalizer localizer, TimeZoneInfo zone, long? simple, long? unsigned, DateTimeOffset time) =>
        localizer.Format(L.EventLogsHardening.BindCounts, simple?.ToString("N0", localizer.Culture) ?? "?",
            unsigned?.ToString("N0", localizer.Culture) ?? "?", EventLogText.Moment(localizer, time, zone));
}

/// <summary>Helpers of the hardening readiness rows.</summary>
internal static class HardeningRowText
{
    /// <summary>The short names of the DCs.</summary>
    public static string Controllers(IReadOnlyList<string> controllers) =>
        string.Join(", ", controllers.Select(c => EventHostNames.ShortName(c) is { Length: > 0 } shortName ? shortName : c));

    /// <summary>Ctrl+F: the text is in one of the values (case-insensitive, ordinal).</summary>
    public static bool Contains(string term, params ReadOnlySpan<string?> values)
    {
        foreach (var value in values)
        {
            if (value?.Contains(term, StringComparison.OrdinalIgnoreCase) == true)
            {
                return true;
            }
        }

        return false;
    }
}
