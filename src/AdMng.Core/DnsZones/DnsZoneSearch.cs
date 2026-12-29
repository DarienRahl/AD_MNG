using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using AdMng.Core.Directory;

namespace AdMng.Core.DnsZones;

/// <summary>
/// What to look for: records whose full name contains <see cref="Text"/>, that point at <see cref="Address"/>, and of
/// <see cref="Type"/>. Every part given must match. It holds what the operator typed.
/// </summary>
public sealed record DnsSearchQuery
{
    /// <summary>Part of the full name (<c>www.contoso</c>), case-insensitive; a trailing dot is ignored.</summary>
    public string? Text { get; init; }

    /// <summary><c>A</c> / <c>AAAA</c> data, or the <c>PTR</c> record of this address in a reverse zone.</summary>
    public IPAddress? Address { get; init; }

    public DnsRecordType? Type { get; init; }

    /// <summary>Nothing to look for.</summary>
    public bool IsEmpty => DnsNodeReader.NormalizeName(Text) is null && Address is null && Type is null;

    /// <summary>
    /// Whether <paramref name="record"/> of <paramref name="node"/> matches; a null record stands for a node without values
    /// (a tombstoned node).
    /// </summary>
    public bool Matches(DnsNode node, DnsRecord? record)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (DnsNodeReader.NormalizeName(Text) is { } text && !node.FullName.Contains(text, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (record is null)
        {
            return Address is null && Type is null or DnsRecordType.Tombstone;
        }

        if (Type is { } type && record.Type != type)
        {
            return false;
        }

        if (Address is not { } address)
        {
            return true;
        }

        if (record.Data is DnsAddressData data)
        {
            return SameAddress(data.Address, address);
        }

        return record.Type == DnsRecordType.PTR && node.FullName.Equals(ReverseName(address), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The name of the reverse record: <c>10.2.0.192.in-addr.arpa</c>, or 32 nibbles below <c>ip6.arpa</c>.</summary>
    public static string ReverseName(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        var value = Unmapped(address);
        var bytes = value.GetAddressBytes();
        var builder = new StringBuilder();
        if (value.AddressFamily == AddressFamily.InterNetwork)
        {
            for (var i = bytes.Length - 1; i >= 0; i--)
            {
                builder.Append(bytes[i].ToString(CultureInfo.InvariantCulture)).Append('.');
            }

            return builder.Append("in-addr.arpa").ToString();
        }

        for (var i = bytes.Length - 1; i >= 0; i--)
        {
            builder.Append((bytes[i] & 0xF).ToString("x", CultureInfo.InvariantCulture)).Append('.')
                .Append((bytes[i] >> 4).ToString("x", CultureInfo.InvariantCulture)).Append('.');
        }

        return builder.Append("ip6.arpa").ToString();
    }

    /// <summary>
    /// Reads an address the way people write it: four decimal numbers (<c>10.0.0.1</c>, not the shorthand or octal forms of
    /// <see cref="IPAddress.TryParse(string, out IPAddress)"/>) or an IPv6 address.
    /// </summary>
    public static bool TryParseAddress(string? text, out IPAddress address)
    {
        address = IPAddress.None;
        var value = text?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        if (value.Contains(':', StringComparison.Ordinal))
        {
            if (IPAddress.TryParse(value, out var parsed) && parsed.AddressFamily == AddressFamily.InterNetworkV6)
            {
                address = parsed;
                return true;
            }

            return false;
        }

        var parts = value.Split('.');
        if (parts.Length != 4)
        {
            return false;
        }

        var bytes = new byte[4];
        for (var i = 0; i < 4; i++)
        {
            if (parts[i].Length is 0 or > 3
                || !byte.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out bytes[i]))
            {
                return false;
            }
        }

        address = new IPAddress(bytes);
        return true;
    }

    /// <summary>The number of criteria only (no directory data).</summary>
    public override string ToString() => string.Create(
        CultureInfo.InvariantCulture,
        $"DnsSearchQuery({(DnsNodeReader.NormalizeName(Text) is null ? 0 : 1) + (Address is null ? 0 : 1) + (Type is null ? 0 : 1)} criteria)");

    private static IPAddress Unmapped(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

    /// <summary>The same bytes (an IPv6 zone index does not count; IPv4-mapped addresses equal their IPv4 form).</summary>
    private static bool SameAddress(IPAddress left, IPAddress right)
    {
        var a = Unmapped(left);
        var b = Unmapped(right);
        return a.AddressFamily == b.AddressFamily && a.GetAddressBytes().AsSpan().SequenceEqual(b.GetAddressBytes());
    }
}

/// <summary>One record found by <see cref="DnsZoneSearch"/> (null record: a tombstoned node without values).</summary>
public sealed record DnsSearchHit(DnsZone Zone, DnsNode Node, DnsRecord? Record)
{
    /// <summary>The record type only (no directory data).</summary>
    public override string ToString() => $"DnsSearchHit({Record?.TypeName ?? "-"})";
}

/// <summary>How far <see cref="DnsZoneSearch"/> is.</summary>
/// <param name="ZonesSearched">Zones finished, the failed ones included.</param>
/// <param name="ZoneCount">Zones to search.</param>
/// <param name="Nodes">Nodes read so far.</param>
/// <param name="Hits">Records found so far.</param>
/// <param name="ZonesFailed">Zones that could not be read (access denied, deleted meanwhile).</param>
/// <param name="EmptyNodes">Nodes read that have no record the account can see (<see cref="DnsNodeCounters.Empty"/>).</param>
/// <param name="TruncatedNodes">Nodes read of which only the first range of records came, whether they match or not.</param>
public sealed record DnsSearchProgress(
    int ZonesSearched, int ZoneCount, int Nodes, int Hits, int ZonesFailed, int EmptyNodes, int TruncatedNodes)
{
    /// <summary>Counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{ZonesSearched}/{ZoneCount} zones, {Hits} hits");
}

/// <summary>Searches the records of several zones, one zone after another, streaming the hits.</summary>
public static class DnsZoneSearch
{
    /// <summary>
    /// Searches <paramref name="zones"/>. Names are narrowed on the server, addresses and types are checked here (they are
    /// inside the binary values). A zone that cannot be read is counted in the progress and skipped.
    /// </summary>
    public static IAsyncEnumerable<DnsSearchHit> SearchAsync(
        IDirectoryReader reader,
        IReadOnlyList<DnsZone> zones,
        DnsSearchQuery query,
        int pageSize,
        IProgress<DnsSearchProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(zones);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        return SearchCoreAsync(reader, zones, query, pageSize, progress, cancellationToken);
    }

    private static async IAsyncEnumerable<DnsSearchHit> SearchCoreAsync(
        IDirectoryReader reader,
        IReadOnlyList<DnsZone> zones,
        DnsSearchQuery query,
        int pageSize,
        IProgress<DnsSearchProgress>? progress,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var counters = new DnsNodeCounters();
        var hits = 0;
        var failed = 0;
        var searched = 0;
        var reported = 0;
        Report();
        foreach (var zone in zones)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var nodes = NodesOf(reader, zone, query, pageSize, counters, cancellationToken)?.GetAsyncEnumerator(cancellationToken);
            while (nodes is not null)
            {
                try
                {
                    if (!await nodes.MoveNextAsync().ConfigureAwait(false))
                    {
                        break;
                    }
                }
                catch (DirectoryException ex) when (ex.Kind is DirectoryErrorKind.AccessDenied
                    or DirectoryErrorKind.NoSuchObject or DirectoryErrorKind.Referral)
                {
                    failed++;
                    break;
                }

                var node = nodes.Current;
                if (node.Records.Count == 0)
                {
                    if (query.Matches(node, null))
                    {
                        hits++;
                        yield return new DnsSearchHit(zone, node, null);
                    }
                }
                else
                {
                    foreach (var record in node.Records)
                    {
                        if (query.Matches(node, record))
                        {
                            hits++;
                            yield return new DnsSearchHit(zone, node, record);
                        }
                    }
                }

                if (counters.Listed + counters.Empty - reported >= pageSize)
                {
                    Report();
                }
            }

            searched++;
            Report();
        }

        void Report()
        {
            reported = counters.Listed + counters.Empty;
            progress?.Report(new DnsSearchProgress(searched, zones.Count, reported, hits, failed, counters.Empty, counters.Truncated));
        }
    }

    /// <summary>
    /// The nodes of <paramref name="zone"/> worth looking at, or null when it cannot have a match: a search for the
    /// <c>PTR</c> record of an address reads only the reverse zones that cover it, and there only that node.
    /// </summary>
    private static IAsyncEnumerable<DnsNode>? NodesOf(
        IDirectoryReader reader,
        DnsZone zone,
        DnsSearchQuery query,
        int pageSize,
        DnsNodeCounters counters,
        CancellationToken cancellationToken)
    {
        if (query is not { Type: DnsRecordType.PTR, Address: { } address })
        {
            return DnsNodeReader.ReadAsync(reader, zone, query.Text, pageSize, counters, cancellationToken);
        }

        if (zone.HasFullNodeNames)
        {
            return null;
        }

        var reverse = DnsSearchQuery.ReverseName(address);
        string name;
        if (reverse.Equals(zone.Name, StringComparison.OrdinalIgnoreCase))
        {
            name = "@";
        }
        else if (reverse.EndsWith("." + zone.Name, StringComparison.OrdinalIgnoreCase))
        {
            name = reverse[..^(zone.Name.Length + 1)];
        }
        else
        {
            return null;
        }

        return DnsNodeReader.ReadNamedAsync(reader, zone, name, query.Text, pageSize, counters, cancellationToken);
    }
}
