using System.Globalization;
using AdMng.Core.Pki;

namespace AdMng.Core.DnsZones.Review;

/// <summary>What a finding is about.</summary>
public enum DnsFindingCategory
{
    Permissions,
    ProtectionRecords,
    DynamicUpdates,
    Aging,
    Groups,
}

/// <summary>Extra facts of a finding (one resource per flag).</summary>
[Flags]
public enum DnsFindingNotes
{
    None = 0,

    /// <summary>The setting of a new zone (Authenticated Users may create records).</summary>
    FactorySetting = 1,

    /// <summary>The rights reach the records of the zone through inheritance.</summary>
    AppliesToRecords = 2,

    /// <summary>The trustee is of another domain and stays unnamed (the usual case: DnsAdmins of the forest root).</summary>
    OtherDomain = 4,

    /// <summary>The DNS server's global query block list may already block <c>wpad</c> (not visible over LDAP).</summary>
    QueryBlockListMayBlock = 8,
}

/// <summary>
/// The codes of <see cref="DnsFinding"/>. The arguments of each code (<see cref="DnsFinding.Arguments"/>) are listed on the
/// constant.
/// </summary>
public static class DnsFindingCodes
{
    /// <summary>A zone takes nonsecure dynamic updates. Arguments: zone.</summary>
    public const string NonsecureDynamicUpdate = "NonsecureDynamicUpdate";

    /// <summary>Broad groups may only create records (the factory setting). Arguments: zone.</summary>
    public const string AccountsCanCreateRecords = "AccountsCanCreateRecords";

    /// <summary>A broad group may change or delete the zone or its records, or anyone may create. Arguments: zone.</summary>
    public const string ZoneWritableByBroad = "ZoneWritableByBroad";

    /// <summary>An account or group that is neither Tier 0 nor broad holds a right. Arguments: zone.</summary>
    public const string ZoneDelegated = "ZoneDelegated";

    /// <summary>The zone's owner is not Tier 0. Arguments: zone, owner (name or SID).</summary>
    public const string ZoneOwnerUnexpected = "ZoneOwnerUnexpected";

    /// <summary>Records a broad group may change. Arguments: zone, record count.</summary>
    public const string RecordsWritableByBroad = "RecordsWritableByBroad";

    /// <summary><c>*</c>, <c>wpad</c> or <c>@</c> a broad or delegated trustee may change. Arguments: zone, record.</summary>
    public const string SensitiveRecordWritable = "SensitiveRecordWritable";

    /// <summary>A forward zone has no <c>*</c> or <c>wpad</c> record. Arguments: zone, record.</summary>
    public const string ProtectionRecordMissing = "ProtectionRecordMissing";

    /// <summary><c>*</c> or <c>wpad</c> answers with an address or a name. Arguments: zone, record, record types.</summary>
    public const string ProtectionRecordAnswers = "ProtectionRecordAnswers";

    /// <summary>Aging is off and dynamic records look stale. Arguments: zone, record count.</summary>
    public const string AgingOffStaleRecords = "AgingOffStaleRecords";

    /// <summary><c>DnsAdmins</c> has members. Arguments: group, member count.</summary>
    public const string DnsAdminsMembers = "DnsAdminsMembers";

    /// <summary><c>DnsUpdateProxy</c> has members. Arguments: group, member count.</summary>
    public const string DnsUpdateProxyMembers = "DnsUpdateProxyMembers";

    /// <summary>Every code.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        NonsecureDynamicUpdate, AccountsCanCreateRecords, ZoneWritableByBroad, ZoneDelegated, ZoneOwnerUnexpected,
        RecordsWritableByBroad, SensitiveRecordWritable, ProtectionRecordMissing, ProtectionRecordAnswers,
        AgingOffStaleRecords, DnsAdminsMembers, DnsUpdateProxyMembers,
    ];
}

/// <summary>
/// One finding of <see cref="DnsReviewAnalyzer"/>. Directory data lives in the properties for the window that shows it, in
/// memory only (CLAUDE.md rule 1); <see cref="ToString"/> carries none of it.
/// </summary>
public sealed record DnsFinding
{
    /// <summary>One of <see cref="DnsFindingCodes"/>.</summary>
    public required string Code { get; init; }

    public required PkiFindingSeverity Severity { get; init; }

    public required DnsFindingCategory Category { get; init; }

    /// <summary>The zone, null for the group findings.</summary>
    public string? ZoneDn { get; init; }

    public string? ZoneName { get; init; }

    /// <summary>The record name (<c>*</c>, <c>wpad</c>, <c>@</c>) of a finding about one record.</summary>
    public string? RecordName { get; init; }

    /// <summary>The group of a group finding.</summary>
    public string? GroupDn { get; init; }

    /// <summary>The message arguments of the code (see <see cref="DnsFindingCodes"/>).</summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /// <summary>The trustees and their rights (<see cref="PkiPrincipal.Right"/> is a <see cref="DnsRight"/> name, one entry per right).</summary>
    public IReadOnlyList<PkiPrincipal> Principals { get; init; } = [];

    /// <summary>The members of a group finding.</summary>
    public IReadOnlyList<DnsGroupMember> Members { get; init; } = [];

    /// <summary>Some names of the records of a finding about many.</summary>
    public IReadOnlyList<string> Examples { get; init; } = [];

    /// <summary>Records, members or trustees in all (also those not listed).</summary>
    public int TotalCount { get; init; }

    public DnsFindingNotes Notes { get; init; }

    /// <summary>Code, severity, category and counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{Code} {Severity} {Category} ({TotalCount})");
}

/// <summary>What the review could not check (<c>DnsReview.Notice.&lt;code&gt;</c>).</summary>
public enum DnsReviewNoticeCode
{
    /// <summary>A DNS partition the DC does not hold. Arguments: partition, the servers that hold it.</summary>
    PartitionNotHeld,

    /// <summary>A DNS partition the account may not read. Arguments: partition.</summary>
    PartitionAccessDenied,

    /// <summary>A custom partition that could not be read; whether it holds zones is not known. Arguments: partition.</summary>
    CustomPartitionNotRead,

    /// <summary>A zone's access list was not read. Arguments: zone.</summary>
    ZoneAclNotRead,

    /// <summary>A zone's owner was not read. Arguments: zone.</summary>
    ZoneOwnerNotRead,

    /// <summary>A zone's records could not be listed, or none are visible. Arguments: zone.</summary>
    ZoneRecordsNotRead,

    /// <summary>The access list of some records was not read. Arguments: zone, record count.</summary>
    RecordAclNotRead,

    /// <summary>Names without records (none there, or not readable). Arguments: zone, name count.</summary>
    RecordsWithoutData,

    /// <summary>Names with more records than were read. Arguments: zone, name count.</summary>
    RecordsTruncated,

    /// <summary><c>*</c> or <c>wpad</c> exists without readable records. Arguments: zone, record.</summary>
    ProtectionRecordNotChecked,

    /// <summary>A zone says nothing about dynamic updates. Arguments: zone.</summary>
    DynamicUpdateNotKnown,

    /// <summary>The domains of the forest could not be listed: names of child domains may be judged.</summary>
    ForestDomainsNotRead,

    /// <summary>The domain's SID could not be read.</summary>
    DomainSidNotRead,

    /// <summary>The computer accounts could not be read: stale records of zones with aging off were not looked for.</summary>
    ComputersNotRead,

    /// <summary>Records naming a host outside the window's domain were not judged. Arguments: zone, record count.</summary>
    NamesOutsideDomainNotJudged,

    /// <summary>The accounts named in access lists could not be looked up: an account of a Tier 0 group may be reported.</summary>
    TrusteesNotRead,

    /// <summary>The domain has no <c>DnsAdmins</c> group that could be read.</summary>
    DnsAdminsNotFound,

    /// <summary>The domain has no <c>DnsUpdateProxy</c> group that could be read.</summary>
    DnsUpdateProxyNotFound,

    /// <summary>The members of a group could not be read. Arguments: group.</summary>
    GroupMembersNotRead,

    /// <summary>
    /// A group has members of other domains of the forest, known by their DN only: what they are and whom they contain was
    /// not checked. Arguments: group, member count.
    /// </summary>
    OtherDomainMembersNotExpanded,
}

/// <summary>Something that was not checked (so it never counts as safe).</summary>
/// <param name="Code">What.</param>
/// <param name="Arguments">The message arguments (see <see cref="DnsReviewNoticeCode"/>).</param>
public sealed record DnsReviewNotice(DnsReviewNoticeCode Code, IReadOnlyList<string> Arguments)
{
    /// <summary>The zone the notice is about.</summary>
    public string? ZoneDn { get; init; }

    /// <summary>The code only (never a name).</summary>
    public override string ToString() => $"{nameof(DnsReviewNotice)}({Code})";
}

/// <summary>The outcome of a review.</summary>
/// <param name="Findings">Most severe first.</param>
/// <param name="Notices">What was not checked.</param>
/// <param name="ZonesChecked">Zones looked at.</param>
/// <param name="RecordsChecked">Records read.</param>
public sealed record DnsReviewResult(
    IReadOnlyList<DnsFinding> Findings,
    IReadOnlyList<DnsReviewNotice> Notices,
    int ZonesChecked,
    int RecordsChecked)
{
    /// <summary>The trustees the findings name, by SID (their DNs, to open the account).</summary>
    public IReadOnlyDictionary<string, DnsTrustee> Trustees { get; init; } = new Dictionary<string, DnsTrustee>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(DnsReviewResult)}({Findings.Count} findings, {Notices.Count} notices, {ZonesChecked} zones, {RecordsChecked} records)");
}
