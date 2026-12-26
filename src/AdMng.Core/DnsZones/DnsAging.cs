namespace AdMng.Core.DnsZones;

/// <summary>Whether a record is stale and when scavenging may remove it.</summary>
/// <param name="IsStale">Aging is on for the zone and the record's time stamp is older than the intervals allow.</param>
/// <param name="ScavengeableAt">From when on the record is stale; null when it never is (static, aging off, tombstone).</param>
public readonly record struct DnsAgingState(bool IsStale, DateTimeOffset? ScavengeableAt);

/// <summary>
/// The stale records rule of the DNS server (docs/dev/n-dns-dhcp.md 3.3): with aging on for the zone, a dynamic record is
/// stale once the time is past <i>time stamp + no-refresh + refresh</i> and past the zone's "can be scavenged after" time.
/// </summary>
public static class DnsAging
{
    /// <summary>The interval of a zone without the property (7 days).</summary>
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromHours(168);

    /// <summary>Evaluates <paramref name="record"/> of a zone with <paramref name="zone"/> properties at <paramref name="now"/>.</summary>
    public static DnsAgingState Evaluate(DnsRecord record, DnsZoneProperties zone, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(zone);
        if (!zone.AgingEnabled || record.Type == DnsRecordType.Tombstone || record.Timestamp is not { } stamp)
        {
            return default;
        }

        var wait = (zone.NoRefreshInterval ?? DefaultInterval) + (zone.RefreshInterval ?? DefaultInterval);
        var date = stamp > DateTimeOffset.MaxValue - wait ? DateTimeOffset.MaxValue : stamp + wait;
        if (zone.ScavengeableAfter is { } after && after > date)
        {
            date = after;
        }

        return new DnsAgingState(now > date, date);
    }
}
