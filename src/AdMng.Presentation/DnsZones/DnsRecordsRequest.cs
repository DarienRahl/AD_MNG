using System.Diagnostics.CodeAnalysis;
using AdMng.Core.DnsZones;

namespace AdMng.Presentation.DnsZones;

/// <summary>
/// What a records document shows (docs/dev/n-dns-dhcp.md 5.2): the records of one zone, or the results of a search over all
/// zones. It holds a zone DN or what the operator typed; <see cref="ToString"/> shows the kind only.
/// </summary>
public sealed record DnsRecordsRequest
{
    private DnsRecordsRequest(string? zoneDn, string? zoneName, DnsSearchQuery? query)
    {
        ZoneDn = zoneDn;
        ZoneName = zoneName;
        Query = query;
    }

    /// <summary>The DN of the zone, or null for a search.</summary>
    public string? ZoneDn { get; }

    /// <summary>The name of the zone for the tab title before it is read, or null for a search.</summary>
    public string? ZoneName { get; }

    /// <summary>What a search looks for, or null for the records of one zone.</summary>
    public DnsSearchQuery? Query { get; }

    /// <summary>The request is a search over all zones.</summary>
    [MemberNotNullWhen(true, nameof(Query))]
    [MemberNotNullWhen(false, nameof(ZoneDn), nameof(ZoneName))]
    public bool IsSearch => Query is not null;

    /// <summary>The records of the zone <paramref name="zoneDn"/> called <paramref name="zoneName"/>.</summary>
    public static DnsRecordsRequest ForZone(string zoneDn, string zoneName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zoneDn);
        ArgumentNullException.ThrowIfNull(zoneName);
        return new DnsRecordsRequest(zoneDn, zoneName, null);
    }

    /// <summary>A search over all zones; <paramref name="query"/> must have something to look for.</summary>
    public static DnsRecordsRequest ForSearch(DnsSearchQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.IsEmpty)
        {
            throw new ArgumentException("A search needs a name, an address or a record type.", nameof(query));
        }

        return new DnsRecordsRequest(null, null, query);
    }

    /// <summary>The kind only (no directory data).</summary>
    public override string ToString() => IsSearch ? "DnsRecordsRequest(search)" : "DnsRecordsRequest(zone)";
}
