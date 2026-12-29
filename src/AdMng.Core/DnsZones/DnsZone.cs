using System.Globalization;
using AdMng.Core.Security;

namespace AdMng.Core.DnsZones;

/// <summary>What a zone object is.</summary>
public enum DnsZoneKind
{
    Forward,

    /// <summary>A zone below <c>in-addr.arpa</c> or <c>ip6.arpa</c>.</summary>
    Reverse,

    ConditionalForwarder,

    Stub,

    /// <summary><c>RootDNSServers</c>: the root hints.</summary>
    RootHints,

    /// <summary><c>..TrustAnchors</c>: the DNSSEC trust anchors.</summary>
    TrustAnchors,

    /// <summary><c>..Deleted-…</c>: a zone the DNS server is deleting.</summary>
    Deleted,
}

/// <summary>One AD-integrated zone.</summary>
public sealed record DnsZone
{
    /// <summary>The DN of the <c>dnsZone</c> object.</summary>
    public required string Dn { get; init; }

    /// <summary>The zone name (<c>name</c>) with control characters escaped.</summary>
    public required string Name { get; init; }

    public required DnsZoneKind Kind { get; init; }

    public required DnsPartition Partition { get; init; }

    public DnsZoneProperties Properties { get; init; } = DnsZoneProperties.Empty;

    /// <summary>The owner SID of the zone object, when the account may read it.</summary>
    public string? OwnerSid { get; init; }

    /// <summary>
    /// The DACL entries of the zone object when the caller asked for them (the security review); null when they were not
    /// asked for or no DACL came back, which never counts as "no rights".
    /// </summary>
    internal IReadOnlyList<SecurityDescriptorAce>? Aces { get; init; }

    /// <summary>Whether the zone's node names are full names (root hints, trust anchors) rather than relative ones.</summary>
    public bool HasFullNodeNames => Kind is DnsZoneKind.RootHints or DnsZoneKind.TrustAnchors;

    /// <summary>Kind from the zone name and type: special names first, then type, then the reverse suffixes.</summary>
    public static DnsZoneKind KindOf(string name, DnsZoneType? type)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Equals("RootDNSServers", StringComparison.OrdinalIgnoreCase))
        {
            return DnsZoneKind.RootHints;
        }

        if (name.Equals("..TrustAnchors", StringComparison.OrdinalIgnoreCase))
        {
            return DnsZoneKind.TrustAnchors;
        }

        if (name.StartsWith("..Deleted", StringComparison.OrdinalIgnoreCase))
        {
            return DnsZoneKind.Deleted;
        }

        return type switch
        {
            DnsZoneType.Forwarder => DnsZoneKind.ConditionalForwarder,
            DnsZoneType.Stub => DnsZoneKind.Stub,
            _ => IsReverseName(name) ? DnsZoneKind.Reverse : DnsZoneKind.Forward,
        };
    }

    /// <summary>The name is <c>in-addr.arpa</c>, <c>ip6.arpa</c> or below.</summary>
    public static bool IsReverseName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return IsOrEndsWith(name, "in-addr.arpa") || IsOrEndsWith(name, "ip6.arpa");

        static bool IsOrEndsWith(string value, string suffix) =>
            value.Equals(suffix, StringComparison.OrdinalIgnoreCase)
            || value.EndsWith("." + suffix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The kind only (no directory data).</summary>
    public override string ToString() => $"DnsZone({Kind})";
}

/// <summary>The zones of all partitions, and what happened reading each partition.</summary>
public sealed record DnsZoneCatalog(IReadOnlyList<DnsPartition> Partitions, IReadOnlyList<DnsZone> Zones)
{
    /// <summary>The DNS partitions whose zones are missing: not held by the DC, or not readable.</summary>
    public int DnsPartitionsNotRead => Partitions.Count(partition => partition.Status != DnsPartitionStatus.Read && partition.IsKnownDns);

    /// <summary>Counts only (no directory data).</summary>
    public override string ToString() => string.Create(
        CultureInfo.InvariantCulture,
        $"DnsZoneCatalog({Partitions.Count} partitions, {Zones.Count} zones)");
}
