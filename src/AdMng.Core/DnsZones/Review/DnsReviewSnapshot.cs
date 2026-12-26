using System.Globalization;
using AdMng.Core.Model;
using AdMng.Core.Pki;
using AdMng.Core.PrivilegedAccess;

namespace AdMng.Core.DnsZones.Review;

/// <summary>A trustee named in an access list or as an owner, with what the review found out about it.</summary>
/// <param name="Sid">Its SID.</param>
/// <param name="Name">Its name; null for a well-known principal (the UI names it), a trustee of another domain or one not found.</param>
/// <param name="Class">Tier 0, broad (also a group with a broad group nested in it) or other.</param>
public sealed record DnsTrustee(string Sid, string? Name, PrincipalClass Class)
{
    /// <summary>The DN of the group or account, when it was found.</summary>
    public string? Dn { get; init; }

    /// <summary>Everyone, Anonymous, Guests or a group that has one of them nested.</summary>
    public bool IsAnyone { get; init; }

    /// <summary>A SID of another domain than the window's (it stays unnamed).</summary>
    public bool IsOtherDomain { get; init; }

    /// <summary>The class and flags only (never the SID, name or DN).</summary>
    public override string ToString() =>
        $"{nameof(DnsTrustee)}({Class}{(IsAnyone ? ", anyone" : string.Empty)}{(IsOtherDomain ? ", other domain" : string.Empty)})";
}

/// <summary><c>*</c>, <c>wpad</c> or <c>@</c> of one zone.</summary>
public sealed record DnsSensitiveRecord
{
    /// <summary>The node name: <c>*</c>, <c>wpad</c> or <c>@</c>.</summary>
    public required string Name { get; init; }

    /// <summary>It has a record that is not a tombstone.</summary>
    public bool IsLive { get; init; }

    /// <summary>It has no record and no tombstone: what it answers could not be checked.</summary>
    public bool IsEmpty { get; init; }

    /// <summary>The types of the live records.</summary>
    public IReadOnlyList<DnsRecordType> Types { get; init; } = [];

    /// <summary>The owner of the node, when read.</summary>
    public string? OwnerSid { get; init; }

    /// <summary>The rights set on the node itself; null when its access list was not read.</summary>
    public IReadOnlyList<DnsRecordGrant>? Writers { get; init; }

    /// <summary>
    /// Every right the node's own access list gives on it, inherited entries included (none are there when inheritance is
    /// turned off); null when the list was not read.
    /// </summary>
    public IReadOnlyList<DnsRecordGrant>? AllWriters { get; init; }

    /// <summary>State and counts only (the name is <c>*</c>, <c>wpad</c> or <c>@</c>).</summary>
    public override string ToString() =>
        $"{nameof(DnsSensitiveRecord)}({Name}, {(IsLive ? "live" : IsEmpty ? "empty" : "not live")}, {Writers?.Count ?? -1} writers)";
}

/// <summary>The records of one zone (not <c>*</c>, <c>wpad</c> or <c>@</c>) that a broad trustee may change.</summary>
/// <param name="Count">How many records.</param>
/// <param name="Examples">Some of their names.</param>
/// <param name="Grants">What each broad trustee holds on any of them.</param>
public sealed record DnsRecordWriters(int Count, IReadOnlyList<string> Examples, IReadOnlyList<DnsRecordGrant> Grants)
{
    /// <summary>Counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(DnsRecordWriters)}({Count} records, {Grants.Count} trustees)");
}

/// <summary>What the review keeps of one zone: its settings, its access list and facts about its records.</summary>
public sealed record DnsZoneFacts
{
    public required string Dn { get; init; }

    public required string Name { get; init; }

    public required DnsZoneKind Kind { get; init; }

    /// <summary>The zone of a domain of the forest or <c>_msdcs.*</c>: what a weak setting there does is worse.</summary>
    public bool IsDomainZone { get; init; }

    /// <summary>Dynamic updates, null when the zone's property is missing.</summary>
    public DnsDynamicUpdate? DynamicUpdate { get; init; }

    public bool AgingEnabled { get; init; }

    /// <summary>The zone object's owner, null when not read.</summary>
    public string? OwnerSid { get; init; }

    /// <summary>What trustees hold on the zone and its records; null when the access list was not read.</summary>
    public IReadOnlyList<DnsZoneGrant>? Grants { get; init; }

    /// <summary>The records of a forward or reverse zone were read (all the record checks need it).</summary>
    public bool RecordsRead { get; init; }

    /// <summary><c>*</c>, <c>wpad</c> and <c>@</c> of the zone, as far as they exist.</summary>
    public IReadOnlyList<DnsSensitiveRecord> Sensitive { get; init; } = [];

    /// <summary>Records a broad trustee may change, null when none.</summary>
    public DnsRecordWriters? BroadWriters { get; init; }

    /// <summary>Dynamic records that look stale while aging is off.</summary>
    public int StaleRecords { get; init; }

    /// <summary>Some names of those records.</summary>
    public IReadOnlyList<string> StaleExamples { get; init; } = [];

    /// <summary>Kind and counts only (no directory data).</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(DnsZoneFacts)}({Kind}, {Grants?.Count ?? -1} grants, {Sensitive.Count} sensitive, {StaleRecords} stale)");
}

/// <summary>The groups whose members the review lists.</summary>
public enum DnsReviewGroup
{
    DnsAdmins,

    DnsUpdateProxy,
}

/// <summary>A member of <c>DnsAdmins</c> or <c>DnsUpdateProxy</c> (nested and primary group membership included).</summary>
/// <param name="Dn">Its DN.</param>
/// <param name="Name">Its name.</param>
/// <param name="Kind">User, computer, service account, foreign principal, or a broad group that is listed instead of its members.</param>
public sealed record DnsGroupMember(string Dn, string Name, ObjectKind Kind)
{
    public bool IsDisabled { get; init; }

    public bool IsDomainController { get; init; }

    /// <summary>It reaches Tier 0 through another membership than this group.</summary>
    public bool IsTier0Otherwise { get; init; }

    /// <summary>Everyone, Authenticated Users, Domain Users and the like: listed as the group, not its members.</summary>
    public bool IsBroad { get; init; }

    /// <summary>
    /// An account or group of another domain of the forest, known by its DN only: not expanded, never Tier 0, its kind
    /// <see cref="ObjectKind.Unknown"/>.
    /// </summary>
    public bool IsOtherDomain { get; init; }

    /// <summary>member → … → the group (shortest).</summary>
    public IReadOnlyList<PrivilegePathStep> Path { get; init; } = [];

    /// <summary>Kind and flags only (never the DN or name).</summary>
    public override string ToString() =>
        $"{nameof(DnsGroupMember)}({Kind}{(IsDisabled ? ", disabled" : string.Empty)}{(IsDomainController ? ", DC" : string.Empty)}"
        + $"{(IsTier0Otherwise ? ", Tier 0" : string.Empty)}{(IsBroad ? ", broad" : string.Empty)}{(IsOtherDomain ? ", other domain" : string.Empty)})";
}

/// <summary>The members of one of the two groups.</summary>
/// <param name="Group">Which group.</param>
/// <param name="Dn">Its DN.</param>
/// <param name="Name">Its name.</param>
/// <param name="MemberCount">How many members.</param>
/// <param name="Members">The first members (broad ones and the least privileged first), at most the example limit.</param>
public sealed record DnsGroupFacts(DnsReviewGroup Group, string Dn, string Name, int MemberCount, IReadOnlyList<DnsGroupMember> Members)
{
    /// <summary>A broad principal is a member.</summary>
    public bool HasBroadMember { get; init; }

    /// <summary>A domain controller is a member.</summary>
    public bool HasDomainController { get; init; }

    /// <summary>Every member is Tier 0 through another membership too.</summary>
    public bool AllMembersTier0 { get; init; }

    /// <summary>Members of other domains of the forest (in <see cref="MemberCount"/>), known by their DN only.</summary>
    public int OtherDomainMembers { get; init; }

    /// <summary>The group and counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(DnsGroupFacts)}({Group}, {MemberCount} members)");
}

/// <summary>Everything the analyzer judges: what <see cref="DnsReviewReader"/> read from the window's DC, in memory only.</summary>
public sealed record DnsReviewSnapshot
{
    public required IReadOnlyList<DnsZoneFacts> Zones { get; init; }

    /// <summary>Every trustee named by the zones, by SID (case-insensitive).</summary>
    public IReadOnlyDictionary<string, DnsTrustee> Trustees { get; init; } = new Dictionary<string, DnsTrustee>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The members of <c>DnsAdmins</c>, null when the group was not found or not read.</summary>
    public DnsGroupFacts? DnsAdmins { get; init; }

    /// <summary>The members of <c>DnsUpdateProxy</c>, null when the group was not found or not read.</summary>
    public DnsGroupFacts? DnsUpdateProxy { get; init; }

    /// <summary>What could not be checked.</summary>
    public IReadOnlyList<DnsReviewNotice> Notices { get; init; } = [];

    /// <summary>Records read (tombstones not counted).</summary>
    public int RecordsRead { get; init; }

    /// <summary>From how many stale-looking records a zone with aging off is a finding.</summary>
    public int StaleThreshold { get; init; } = 1;

    /// <summary>Counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(DnsReviewSnapshot)}({Zones.Count} zones, {RecordsRead} records, {Notices.Count} notices)");
}
