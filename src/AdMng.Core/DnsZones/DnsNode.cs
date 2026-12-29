using System.Globalization;
using AdMng.Core.Security;

namespace AdMng.Core.DnsZones;

/// <summary>One <c>dnsNode</c> of a zone: a name and its records. It holds directory data.</summary>
public sealed record DnsNode
{
    /// <summary>The DN of the node.</summary>
    public required string Dn { get; init; }

    /// <summary>The node name as stored (<c>www</c>, <c>_ldap._tcp.dc</c>, <c>@</c>), control characters escaped.</summary>
    public required string Name { get; init; }

    /// <summary>The name with the zone (<c>www.contoso.test</c>; <c>@</c> is the zone itself), without the trailing dot.</summary>
    public required string FullName { get; init; }

    /// <summary>The records, in the order of the values.</summary>
    public required IReadOnlyList<DnsRecord> Records { get; init; }

    /// <summary>The DNS server deleted the node's records (<c>dNSTombstoned</c>, or only tombstone records).</summary>
    public bool IsTombstoned { get; init; }

    /// <summary>The server returned only the first range of the values (more than 1 500); the rest is not read.</summary>
    public bool IsTruncated { get; init; }

    /// <summary>The owner SID of the node, when the account may read it.</summary>
    public string? OwnerSid { get; init; }

    /// <summary>
    /// The DACL entries of the node when the caller asked for them (the security review); null when they were not asked for
    /// or no DACL came back, which never counts as "no rights".
    /// </summary>
    internal IReadOnlyList<SecurityDescriptorAce>? Aces { get; init; }

    /// <summary>The number of records only (no directory data).</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"DnsNode({Records.Count} records)");
}

/// <summary>What <see cref="DnsNodeReader"/> read, counted while it streams (safe to read from another thread).</summary>
public sealed class DnsNodeCounters
{
    private int _listed;
    private int _empty;
    private int _truncated;

    /// <summary>Nodes returned.</summary>
    public int Listed => Volatile.Read(ref _listed);

    /// <summary>
    /// Nodes with no record and no tombstone (placeholders of deeper names, or records the account may not read); they are
    /// not returned.
    /// </summary>
    public int Empty => Volatile.Read(ref _empty);

    /// <summary>Returned nodes of which only a part of the records was read.</summary>
    public int Truncated => Volatile.Read(ref _truncated);

    internal void AddEmpty() => Interlocked.Increment(ref _empty);

    internal void Add(DnsNode node)
    {
        Interlocked.Increment(ref _listed);
        if (node.IsTruncated)
        {
            Interlocked.Increment(ref _truncated);
        }
    }

    /// <summary>Counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"DnsNodeCounters({Listed} listed, {Empty} empty)");
}
