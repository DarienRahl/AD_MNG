using AdMng.Core.Ldap;

namespace AdMng.Core.DnsZones.Changes;

/// <summary>What is asked for.</summary>
public enum DnsRecordOperation
{
    Add,
    Change,
    Delete,
}

/// <summary>
/// One record to add, change or delete (<see cref="DnsRecordPlanner"/>). Build it with <see cref="Add"/>,
/// <see cref="Change"/> or <see cref="Delete"/>. It holds directory data: <see cref="ToString"/> shows the operation and the
/// type only.
/// </summary>
public sealed record DnsRecordRequest
{
    public required DnsRecordOperation Operation { get; init; }

    /// <summary>The DN of the <c>dnsZone</c> object.</summary>
    public required string ZoneDn { get; init; }

    /// <summary>
    /// The node name relative to the zone (<c>@</c> = the zone itself) as <see cref="DnsRecordRules.TryNormalizeName"/>
    /// gives it for a new record, or the RDN value of an existing node.
    /// </summary>
    public required string NodeName { get; init; }

    /// <summary>The new data (add and change).</summary>
    public DnsRecordSpec? Spec { get; init; }

    /// <summary>The TTL in seconds; null takes the proposal (the zone's minimum TTL for a new record, else the old one).</summary>
    public uint? TtlSeconds { get; init; }

    /// <summary>The bytes of the value to change or delete, as read.</summary>
    public ReadOnlyMemory<byte> OldValue { get; init; }

    /// <summary>The localized title of the change (<see cref="Batch.ChangePlan.Title"/>).</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>A new record at <paramref name="nodeName"/>.</summary>
    public static DnsRecordRequest Add(string zoneDn, string nodeName, DnsRecordSpec spec, uint? ttlSeconds = null) => new()
    {
        Operation = DnsRecordOperation.Add,
        ZoneDn = zoneDn ?? throw new ArgumentNullException(nameof(zoneDn)),
        NodeName = nodeName ?? throw new ArgumentNullException(nameof(nodeName)),
        Spec = spec ?? throw new ArgumentNullException(nameof(spec)),
        TtlSeconds = ttlSeconds,
    };

    /// <summary>The record <paramref name="oldValue"/> of the node <paramref name="nodeDn"/> gets new data.</summary>
    public static DnsRecordRequest Change(string zoneDn, string nodeDn, ReadOnlyMemory<byte> oldValue, DnsRecordSpec spec, uint? ttlSeconds = null) => new()
    {
        Operation = DnsRecordOperation.Change,
        ZoneDn = zoneDn ?? throw new ArgumentNullException(nameof(zoneDn)),
        NodeName = NameOf(zoneDn, nodeDn),
        Spec = spec ?? throw new ArgumentNullException(nameof(spec)),
        TtlSeconds = ttlSeconds,
        OldValue = oldValue,
    };

    /// <summary>The record <paramref name="oldValue"/> of the node <paramref name="nodeDn"/> is deleted.</summary>
    public static DnsRecordRequest Delete(string zoneDn, string nodeDn, ReadOnlyMemory<byte> oldValue) => new()
    {
        Operation = DnsRecordOperation.Delete,
        ZoneDn = zoneDn ?? throw new ArgumentNullException(nameof(zoneDn)),
        NodeName = NameOf(zoneDn, nodeDn),
        OldValue = oldValue,
    };

    public override string ToString() => $"DnsRecordRequest({Operation}, {(Spec is null ? "-" : DnsRecordTypes.Name(Spec.Type))})";

    private static string NameOf(string zoneDn, string nodeDn)
    {
        ArgumentNullException.ThrowIfNull(nodeDn);
        var node = DistinguishedName.Parse(nodeDn);
        return !node.IsRoot && node.Parent is { } parent && parent.Equals(DistinguishedName.Parse(zoneDn))
            ? node.Leaf.Value
            : throw new ArgumentException("The node is not in the zone.", nameof(nodeDn));
    }
}
