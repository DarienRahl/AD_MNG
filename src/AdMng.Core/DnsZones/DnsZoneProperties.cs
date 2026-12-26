using System.Buffers.Binary;
using System.Globalization;
using System.Net;

namespace AdMng.Core.DnsZones;

/// <summary>Zone type of <c>dNSProperty</c> 0x01.</summary>
public enum DnsZoneType : uint
{
    Cache = 0,
    Primary = 1,
    Secondary = 2,
    Stub = 3,
    Forwarder = 4,
    SecondaryCache = 5,
}

/// <summary>Dynamic updates of <c>dNSProperty</c> 0x02.</summary>
public enum DnsDynamicUpdate : uint
{
    None = 0,
    NonsecureAndSecure = 1,
    SecureOnly = 2,
}

/// <summary>A property the program does not read: its number and bytes.</summary>
public sealed class DnsZoneProperty(uint id, ReadOnlyMemory<byte> data)
{
    public uint Id { get; } = id;

    public ReadOnlyMemory<byte> Data { get; } = data;

    /// <summary>The number only (no directory data).</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"DnsZoneProperty(0x{Id:X})");
}

/// <summary>
/// The parsed <c>dNSProperty</c> values of a zone (<c>MS-DNSP</c> 2.3.2.1; docs/dev/n-dns-dhcp.md 3.2). Empty and short
/// values are ignored; numbers not read are kept in <see cref="OtherProperties"/>. It holds directory data.
/// </summary>
public sealed class DnsZoneProperties
{
    private const int HeaderLength = 20;

    /// <summary>Interval hours are capped (a zone never uses anything near this; the value is untrusted).</summary>
    private const uint MaxIntervalHours = 1_000_000;

    private const ushort AddressFamilyIPv4 = 2;
    private const ushort AddressFamilyIPv6 = 23;

    /// <summary>No property.</summary>
    public static DnsZoneProperties Empty { get; } = new();

    /// <summary>The zone type, or null when the zone has none.</summary>
    public DnsZoneType? ZoneType { get; private init; }

    public DnsDynamicUpdate? DynamicUpdate { get; private init; }

    /// <summary>No-refresh interval of aging, or null when absent.</summary>
    public TimeSpan? NoRefreshInterval { get; private init; }

    /// <summary>Refresh interval of aging, or null when absent.</summary>
    public TimeSpan? RefreshInterval { get; private init; }

    /// <summary>Aging (scavenging of stale records) is switched on for the zone.</summary>
    public bool AgingEnabled { get; private init; }

    /// <summary>"The zone can be scavenged after": nothing is removed before this time.</summary>
    public DateTimeOffset? ScavengeableAfter { get; private init; }

    /// <summary>Servers allowed to scavenge the zone (empty = every server).</summary>
    public IReadOnlyList<IPAddress> ScavengingServers { get; private init; } = [];

    /// <summary>The master servers: for a conditional forwarder or stub zone, where queries go.</summary>
    public IReadOnlyList<IPAddress> MasterServers { get; private init; } = [];

    /// <summary>The properties the program does not read.</summary>
    public IReadOnlyList<DnsZoneProperty> OtherProperties { get; private init; } = [];

    /// <summary>Parses the values of <c>dNSProperty</c>.</summary>
    public static DnsZoneProperties Parse(IEnumerable<ReadOnlyMemory<byte>> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        DnsZoneType? zoneType = null;
        DnsDynamicUpdate? update = null;
        TimeSpan? noRefresh = null;
        TimeSpan? refresh = null;
        var aging = false;
        DateTimeOffset? scavengeableAfter = null;
        List<IPAddress> scavenging = [];
        List<IPAddress> scavengingDa = [];
        List<IPAddress> masters = [];
        List<IPAddress> mastersDa = [];
        var others = new List<DnsZoneProperty>();
        foreach (var value in values)
        {
            var bytes = value.Span;
            if (bytes.Length < HeaderLength)
            {
                continue;
            }

            var length = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
            var id = BinaryPrimitives.ReadUInt32LittleEndian(bytes[16..]);
            if (length == 0 || length > (uint)(bytes.Length - HeaderLength))
            {
                continue;
            }

            var data = bytes.Slice(HeaderLength, (int)length);
            var number = Number(data);
            switch (id)
            {
                case 0x01 when number is { } type:
                    zoneType = (DnsZoneType)type;
                    break;
                case 0x02 when number is { } allowed:
                    update = (DnsDynamicUpdate)allowed;
                    break;
                case 0x10 when number is { } hours:
                    noRefresh = TimeSpan.FromHours(Math.Min(hours, MaxIntervalHours));
                    break;
                case 0x20 when number is { } hours:
                    refresh = TimeSpan.FromHours(Math.Min(hours, MaxIntervalHours));
                    break;
                case 0x40 when number is { } state:
                    aging = state != 0;
                    break;
                case 0x12 when number is { } hours:
                    scavengeableAfter = DnsTime.FromHours(hours);
                    break;
                case 0x11:
                    scavenging = Ip4Array(data);
                    break;
                case 0x90:
                    scavengingDa = AddressArray(data);
                    break;
                case 0x81:
                    masters = Ip4Array(data);
                    break;
                case 0x91:
                    mastersDa = AddressArray(data);
                    break;
                default:
                    others.Add(new DnsZoneProperty(id, data.ToArray()));
                    break;
            }
        }

        return new DnsZoneProperties
        {
            ZoneType = zoneType,
            DynamicUpdate = update,
            NoRefreshInterval = noRefresh,
            RefreshInterval = refresh,
            AgingEnabled = aging,
            ScavengeableAfter = scavengeableAfter,
            // The newer form (DNS_ADDR_ARRAY, with IPv6) wins over the IPv4 list.
            ScavengingServers = scavengingDa.Count > 0 ? scavengingDa : scavenging,
            MasterServers = mastersDa.Count > 0 ? mastersDa : masters,
            OtherProperties = others,
        };
    }

    /// <summary>The type and counts only (no directory data).</summary>
    public override string ToString() => string.Create(
        CultureInfo.InvariantCulture,
        $"DnsZoneProperties({ZoneType}, {MasterServers.Count} masters, {OtherProperties.Count} other)");

    /// <summary>A DWORD, or the one byte of the dynamic update property.</summary>
    private static uint? Number(ReadOnlySpan<byte> data) => data.Length switch
    {
        1 => data[0],
        >= 4 => BinaryPrimitives.ReadUInt32LittleEndian(data),
        _ => null,
    };

    /// <summary><c>IP4_ARRAY</c>: a count and that many IPv4 addresses in network byte order.</summary>
    private static List<IPAddress> Ip4Array(ReadOnlySpan<byte> data)
    {
        var result = new List<IPAddress>();
        if (data.Length < 4)
        {
            return result;
        }

        var count = BinaryPrimitives.ReadUInt32LittleEndian(data);
        for (var offset = 4; count > 0 && offset + 4 <= data.Length; offset += 4, count--)
        {
            result.Add(new IPAddress(data.Slice(offset, 4)));
        }

        return result;
    }

    /// <summary>
    /// <c>DNS_ADDR_ARRAY</c>: a 32-byte header (maximum count, count, tag, family, reserved, flags …) and entries of 64 bytes,
    /// each a socket address (family, port, IPv4 at 4 or IPv6 at 8) and 32 bytes for the server's own use.
    /// </summary>
    private static List<IPAddress> AddressArray(ReadOnlySpan<byte> data)
    {
        const int arrayHeader = 32;
        const int entryLength = 64;
        var result = new List<IPAddress>();
        if (data.Length < arrayHeader)
        {
            return result;
        }

        var count = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        for (var offset = arrayHeader; count > 0 && offset + entryLength <= data.Length; offset += entryLength, count--)
        {
            var entry = data.Slice(offset, entryLength);
            var family = BinaryPrimitives.ReadUInt16LittleEndian(entry);
            if (family == AddressFamilyIPv4)
            {
                result.Add(new IPAddress(entry.Slice(4, 4)));
            }
            else if (family == AddressFamilyIPv6)
            {
                result.Add(new IPAddress(entry.Slice(8, 16)));
            }
        }

        return result;
    }
}
