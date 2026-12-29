namespace AdMng.Core.DnsZones;

/// <summary>LDAP names of the DNS objects and attributes (<c>MS-DNSP</c>, <c>MS-ADTS</c>).</summary>
internal static class DnsAttributes
{
    public const string DnsZoneClass = "dnsZone";
    public const string DnsNodeClass = "dnsNode";
    public const string CrossRefClass = "crossRef";

    public const string DnsRecord = "dnsRecord";
    public const string DnsProperty = "dNSProperty";
    public const string DnsTombstoned = "dNSTombstoned";
    public const string NamingContext = "nCName";
    public const string ReplicaLocations = "msDS-NC-Replica-Locations";

    /// <summary>The container of the zones below a partition head.</summary>
    public const string MicrosoftDns = "MicrosoftDNS";
}
