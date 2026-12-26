using System.Collections.Frozen;
using AdMng.Core.PrivilegedAccess;
using AdMng.Core.Security;

namespace AdMng.Core.DnsZones.Review;

/// <summary>
/// The rights that count in the DNS review (docs/dev/n1b-dns-security.md 3.1), on a zone or on a record.
/// <see cref="FullControl"/> stands alone: it covers all the others.
/// </summary>
[Flags]
public enum DnsRight
{
    None = 0,

    /// <summary>Create child of any class or of <c>dnsNode</c> (zones only): new names.</summary>
    CreateRecords = 1,

    /// <summary>Delete the object, or (on a zone) its records and subtree.</summary>
    Delete = 2,

    /// <summary>Write all properties, <c>dnsRecord</c>, <c>dNSTombstoned</c>, <c>dNSProperty</c> or an unknown object type.</summary>
    WriteProperties = 4,

    /// <summary>WRITE_OWNER.</summary>
    WriteOwner = 8,

    /// <summary>WRITE_DAC.</summary>
    WriteDacl = 16,

    /// <summary>Every right.</summary>
    FullControl = 32,
}

/// <summary>What one trustee holds on a zone object and, through inheritance, on its records.</summary>
/// <param name="Sid">The trustee.</param>
/// <param name="OnZone">The rights on the zone object itself.</param>
/// <param name="OnRecords">The rights the zone's access list gives on every record.</param>
public sealed record DnsZoneGrant(string Sid, DnsRight OnZone, DnsRight OnRecords)
{
    /// <summary>Both, as one set (full control alone when it is held).</summary>
    public DnsRight All => DnsAclEvaluator.Combine(OnZone, OnRecords);

    /// <summary>The rights only (never the SID).</summary>
    public override string ToString() => $"{nameof(DnsZoneGrant)}({OnZone} / {OnRecords})";
}

/// <summary>What one trustee holds on one record through an entry set on the record itself.</summary>
/// <param name="Sid">The trustee.</param>
/// <param name="Rights">The rights.</param>
public sealed record DnsRecordGrant(string Sid, DnsRight Rights)
{
    /// <summary>The rights only (never the SID).</summary>
    public override string ToString() => $"{nameof(DnsRecordGrant)}({Rights})";
}

/// <summary>
/// Turns the access entries of zones and records into <see cref="DnsRight"/> sets (pure; the parser is the U4 engine's
/// <see cref="SecurityDescriptorSummary"/>). Only allow entries count, as in U4b. Entries for placeholders no account ever
/// holds in a token (CREATOR OWNER / GROUP, OWNER RIGHTS, SELF) are left out.
/// </summary>
public static class DnsAclEvaluator
{
    private static readonly FrozenSet<string> Placeholders =
        new[] { "S-1-3-0", "S-1-3-1", "S-1-3-2", "S-1-3-3", "S-1-3-4", "S-1-5-10" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private static readonly string[] RecordAttributes = [DnsAttributes.DnsRecord, DnsAttributes.DnsTombstoned, DnsAttributes.DnsProperty];

    /// <summary>
    /// The rights per trustee of a zone's access list: on the zone object (every entry that applies to it) and on its
    /// records (the inheritable entries that reach <c>dnsNode</c>).
    /// </summary>
    public static IReadOnlyList<DnsZoneGrant> EvaluateZone(IReadOnlyList<SecurityDescriptorAce> aces, AclObjectTypes types)
    {
        ArgumentNullException.ThrowIfNull(aces);
        ArgumentNullException.ThrowIfNull(types);
        var grants = new Dictionary<string, (DnsRight Zone, DnsRight Records)>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        foreach (var ace in aces)
        {
            if (!ace.IsAllow || Placeholders.Contains(ace.Sid))
            {
                continue;
            }

            var zone = ace.IsInheritOnly ? DnsRight.None : RightsOf(ace, types, record: false);
            var records = ReachesRecords(ace, types) ? RightsOf(ace, types, record: true) : DnsRight.None;
            if (zone == DnsRight.None && records == DnsRight.None)
            {
                continue;
            }

            if (!grants.TryGetValue(ace.Sid, out var held))
            {
                order.Add(ace.Sid);
            }

            grants[ace.Sid] = (Combine(held.Zone, zone), Combine(held.Records, records));
        }

        return [.. order.Select(sid => new DnsZoneGrant(sid, grants[sid].Zone, grants[sid].Records))];
    }

    /// <summary>
    /// The rights per trustee set on a record itself: inherited entries (they are reported on the zone) and inherit-only
    /// entries are left out. The record's owner is the account that registered it and is not a right of this list.
    /// </summary>
    public static IReadOnlyList<DnsRecordGrant> EvaluateRecord(IReadOnlyList<SecurityDescriptorAce> aces, AclObjectTypes types) =>
        RecordGrants(aces, types, inherited: false);

    /// <summary>
    /// The rights per trustee that a record's access list gives on the record, inherited entries included: who may write it,
    /// whether or not it inherits from its zone. Inherit-only entries are left out.
    /// </summary>
    public static IReadOnlyList<DnsRecordGrant> EvaluateRecordEffective(IReadOnlyList<SecurityDescriptorAce> aces, AclObjectTypes types) =>
        RecordGrants(aces, types, inherited: true);

    private static IReadOnlyList<DnsRecordGrant> RecordGrants(IReadOnlyList<SecurityDescriptorAce> aces, AclObjectTypes types, bool inherited)
    {
        ArgumentNullException.ThrowIfNull(aces);
        ArgumentNullException.ThrowIfNull(types);
        Dictionary<string, DnsRight>? grants = null;
        List<string>? order = null;
        foreach (var ace in aces)
        {
            if (!ace.IsAllow || (ace.IsInherited && !inherited) || ace.IsInheritOnly || Placeholders.Contains(ace.Sid))
            {
                continue;
            }

            var rights = RightsOf(ace, types, record: true);
            if (rights == DnsRight.None)
            {
                continue;
            }

            grants ??= new Dictionary<string, DnsRight>(StringComparer.OrdinalIgnoreCase);
            order ??= [];
            if (!grants.TryGetValue(ace.Sid, out var held))
            {
                order.Add(ace.Sid);
            }

            grants[ace.Sid] = Combine(held, rights);
        }

        return order is null ? [] : [.. order.Select(sid => new DnsRecordGrant(sid, grants![sid]))];
    }

    /// <summary>The union of two sets; full control swallows the others.</summary>
    public static DnsRight Combine(DnsRight a, DnsRight b)
    {
        var all = a | b;
        return (all & DnsRight.FullControl) != 0 ? DnsRight.FullControl : all;
    }

    /// <summary>The single rights of a set, the most dangerous first.</summary>
    public static IReadOnlyList<DnsRight> Split(DnsRight rights) =>
        [.. Enum.GetValues<DnsRight>().Where(r => r != DnsRight.None && (rights & r) == r).OrderByDescending(r => (int)r)];

    private static DnsRight RightsOf(SecurityDescriptorAce ace, AclObjectTypes types, bool record)
    {
        var mask = DirectoryAccessMask.Normalize(ace.Mask);
        var objectType = ace.ObjectType;
        if (objectType is null && (mask & DirectoryAccessMask.FullControl) == DirectoryAccessMask.FullControl)
        {
            return DnsRight.FullControl;
        }

        var rights = DnsRight.None;

        // The standard rights apply whatever the object type (as the DC's access check does for allow entries).
        if ((mask & DirectoryAccessMask.WriteDacl) != 0)
        {
            rights |= DnsRight.WriteDacl;
        }

        if ((mask & DirectoryAccessMask.WriteOwner) != 0)
        {
            rights |= DnsRight.WriteOwner;
        }

        if ((mask & (DirectoryAccessMask.Delete | DirectoryAccessMask.DeleteTree)) != 0)
        {
            rights |= DnsRight.Delete;
        }

        if ((mask & DirectoryAccessMask.WriteProperty) != 0 && CoversRecordData(objectType, types))
        {
            rights |= DnsRight.WriteProperties;
        }

        if (!record && CoversNodes(objectType, types))
        {
            // Records are the children of the zone: a node has none.
            if ((mask & DirectoryAccessMask.CreateChild) != 0)
            {
                rights |= DnsRight.CreateRecords;
            }

            if ((mask & DirectoryAccessMask.DeleteChild) != 0)
            {
                rights |= DnsRight.Delete;
            }
        }

        return rights;
    }

    private static bool ReachesRecords(SecurityDescriptorAce ace, AclObjectTypes types) =>
        ace.IsContainerInherit
        && (ace.InheritedObjectType is not { } inherited || types.IsClass(inherited, DnsAttributes.DnsNodeClass) || IsUnknown(inherited, types));

    private static bool CoversRecordData(Guid? objectType, AclObjectTypes types) =>
        objectType is not { } guid
        || IsUnknown(guid, types)
        || RecordAttributes.Any(attribute => types.Covers(guid, attribute));

    private static bool CoversNodes(Guid? objectType, AclObjectTypes types) =>
        objectType is not { } guid || IsUnknown(guid, types) || types.IsClass(guid, DnsAttributes.DnsNodeClass);

    /// <summary>A GUID nothing can name counts (no false negative).</summary>
    private static bool IsUnknown(Guid guid, AclObjectTypes types) => string.Equals(types.Describe(guid), guid.ToString("D"), StringComparison.Ordinal);
}
