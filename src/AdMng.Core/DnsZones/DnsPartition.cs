using AdMng.Core.Ldap;

namespace AdMng.Core.DnsZones;

/// <summary>Where a DNS partition (or container) lives.</summary>
public enum DnsPartitionKind
{
    /// <summary><c>DomainDnsZones</c>: replicated to the DNS servers of one domain.</summary>
    Domain,

    /// <summary><c>ForestDnsZones</c>: replicated to the DNS servers of the forest.</summary>
    Forest,

    /// <summary>A custom application partition with a <c>CN=MicrosoftDNS</c> container.</summary>
    Custom,

    /// <summary>The older <c>CN=MicrosoftDNS,CN=System</c> container of the domain partition.</summary>
    System,
}

/// <summary>What happened reading a partition.</summary>
public enum DnsPartitionStatus
{
    /// <summary>The zones were read.</summary>
    Read,

    /// <summary>The window's DC does not hold the partition (see <see cref="DnsPartition.ReplicaServers"/>).</summary>
    NotHeld,

    /// <summary>The account may not read it.</summary>
    AccessDenied,
}

/// <summary>An application partition that holds zones (or the <c>CN=System</c> container), with its read state.</summary>
public sealed record DnsPartition
{
    /// <summary>The naming context (of the <see cref="DnsPartitionKind.System"/> container: the domain's).</summary>
    public required string NamingContextDn { get; init; }

    public required DnsPartitionKind Kind { get; init; }

    public required DnsPartitionStatus Status { get; init; }

    /// <summary>The <c>CN=MicrosoftDNS</c> container that holds the zones; null when the partition was not read.</summary>
    public string? ContainerDn { get; init; }

    /// <summary>The <c>CN=MicrosoftDNS</c> container was seen (also when its zones could not be read afterwards).</summary>
    public bool HasDnsContainer { get; init; }

    /// <summary>
    /// The partition is known to be one of DNS: by its name (<c>DomainDnsZones</c>, <c>ForestDnsZones</c>, the <c>CN=System</c>
    /// container) or because its container was seen. A custom partition the DC does not hold, or may not read, can hold
    /// anything (telephony, an application's own data).
    /// </summary>
    public bool IsKnownDns => Kind != DnsPartitionKind.Custom || HasDnsContainer;

    /// <summary>The domain controllers that hold the partition (the names of <c>msDS-NC-Replica-Locations</c>).</summary>
    public IReadOnlyList<string> ReplicaServers { get; init; } = [];

    /// <summary>The DNS name of the naming context: <c>DomainDnsZones.contoso.test</c>.</summary>
    public string Name => DistinguishedName.TryParse(NamingContextDn, out var dn) ? dn.DnsDomain : NamingContextDn;

    /// <summary>Kind and state only (no directory data).</summary>
    public override string ToString() => $"DnsPartition({Kind}, {Status})";
}
