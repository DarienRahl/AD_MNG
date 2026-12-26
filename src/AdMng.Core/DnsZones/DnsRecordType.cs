using System.Collections.Frozen;
using System.Globalization;

namespace AdMng.Core.DnsZones;

/// <summary>
/// Record type numbers of the <c>dnsRecord</c> attribute (IANA DNS types, plus <see cref="Tombstone"/>, <see cref="Wins"/>
/// and <see cref="WinsReverse"/> of <c>MS-DNSP</c>). Any other number is a valid value of this enumeration too.
/// </summary>
public enum DnsRecordType : ushort
{
    /// <summary>A record left behind by a deletion (<c>DNS_TYPE_ZERO</c>): the data is the time of the deletion.</summary>
    Tombstone = 0,
    A = 1,
    NS = 2,
    MD = 3,
    MF = 4,
    CNAME = 5,
    SOA = 6,
    MB = 7,
    MG = 8,
    MR = 9,
    NULL = 10,
    WKS = 11,
    PTR = 12,
    HINFO = 13,
    MINFO = 14,
    MX = 15,
    TXT = 16,
    RP = 17,
    AFSDB = 18,
    X25 = 19,
    ISDN = 20,
    RT = 21,
    SIG = 24,
    KEY = 25,
    AAAA = 28,
    LOC = 29,
    NXT = 30,
    SRV = 33,
    ATMA = 34,
    NAPTR = 35,
    CERT = 37,
    DNAME = 39,
    DS = 43,
    SSHFP = 44,
    RRSIG = 46,
    NSEC = 47,
    DNSKEY = 48,
    DHCID = 49,
    NSEC3 = 50,
    NSEC3PARAM = 51,
    TLSA = 52,
    SVCB = 64,
    HTTPS = 65,
    CAA = 257,
    Wins = 0xFF01,
    WinsReverse = 0xFF02,

    /// <summary>Not a type of the wire: the value is shorter than the record header, so it has no type.</summary>
    Unreadable = 0xFFFF,
}

/// <summary>The names of <see cref="DnsRecordType"/> as zone files and the DNS console write them.</summary>
public static class DnsRecordTypes
{
    private static readonly FrozenDictionary<DnsRecordType, string> Names = Enum.GetValues<DnsRecordType>()
        .ToFrozenDictionary(type => type, type => type switch
        {
            DnsRecordType.Tombstone => "TOMBSTONE",
            DnsRecordType.Wins => "WINS",
            DnsRecordType.WinsReverse => "WINSR",
            DnsRecordType.Unreadable => "?",
            _ => type.ToString(),
        });

    private static readonly FrozenDictionary<string, DnsRecordType> ByName = Names
        .Where(pair => pair.Key != DnsRecordType.Unreadable)
        .ToFrozenDictionary(pair => pair.Value, pair => pair.Key, StringComparer.OrdinalIgnoreCase);

    /// <summary><c>A</c>, <c>SRV</c>, …; <c>TYPE&lt;n&gt;</c> for a number without a name (RFC 3597).</summary>
    public static string Name(DnsRecordType type) =>
        Names.TryGetValue(type, out var name) ? name : string.Create(CultureInfo.InvariantCulture, $"TYPE{(ushort)type}");

    /// <summary>Reads <c>A</c>, <c>srv</c>, <c>TYPE65280</c>.</summary>
    public static bool TryParse(string? text, out DnsRecordType type)
    {
        type = default;
        if (text is null)
        {
            return false;
        }

        var name = text.Trim();
        if (ByName.TryGetValue(name, out type))
        {
            return true;
        }

        if (name.StartsWith("TYPE", StringComparison.OrdinalIgnoreCase)
            && ushort.TryParse(name.AsSpan(4), NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            type = (DnsRecordType)number;
            return true;
        }

        return false;
    }
}
