using System.Buffers.Binary;
using System.Text;

namespace AdMng.Core.DnsZones.Changes;

/// <summary>The header of a <c>dnsRecord</c> value (<c>MS-DNSP</c> 2.3.2.2) without the data length and the type.</summary>
public sealed record DnsRecordHeader
{
    /// <summary>The version every record in Active Directory has.</summary>
    public const byte CurrentVersion = 5;

    /// <summary>Authoritative zone data.</summary>
    public const byte ZoneRank = 0xF0;

    public byte Version { get; init; } = CurrentVersion;

    public byte Rank { get; init; } = ZoneRank;

    public ushort Flags { get; init; }

    /// <summary>The zone serial number at the change.</summary>
    public uint Serial { get; init; }

    public uint TtlSeconds { get; init; }

    /// <summary>Hours since 1601-01-01 UTC; 0 = a static record that scavenging never removes.</summary>
    public uint TimestampHours { get; init; }

    /// <summary>The header of a parsed record.</summary>
    public static DnsRecordHeader Of(DnsRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return new DnsRecordHeader
        {
            Version = record.Version,
            Rank = record.Rank,
            Flags = record.Flags,
            Serial = record.Serial,
            TtlSeconds = record.TtlSeconds,
            TimestampHours = record.TimestampHours,
        };
    }
}

/// <summary>
/// Writes values of the <c>dnsRecord</c> attribute: the exact inverse of <see cref="DnsRecordParser"/> for A, AAAA, CNAME,
/// PTR, TXT, MX, SRV and for the tombstone (docs/dev/n2-dns-writes.md 3). The header is little-endian except the TTL;
/// numbers in the data are big-endian and names are <c>DNS_COUNT_NAME</c>.
/// </summary>
public static class DnsRecordEncoder
{
    /// <summary>The reserved bytes of the header, always zero.</summary>
    private const int ReservedOffset = 16;

    /// <summary>The value of a record.</summary>
    /// <exception cref="ArgumentException">
    /// A part does not fit: an empty label, a label or character string over 255 bytes, a name over 255 bytes or data over
    /// 65 535 bytes (<see cref="DnsRecordRules.IsValid"/> says so before).
    /// </exception>
    public static byte[] Encode(DnsRecordSpec spec, DnsRecordHeader header)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(header);
        return Value(spec.Type, Data(spec), header);
    }

    /// <summary>
    /// The value the DNS server leaves behind when it deletes the last record of a name: the time of the deletion; rank,
    /// serial, TTL and time stamp are 0.
    /// </summary>
    public static byte[] Tombstone(DateTimeOffset deletedAt)
    {
        var data = new byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(data, deletedAt.UtcDateTime.ToFileTimeUtc());
        return Value(DnsRecordType.Tombstone, data, new DnsRecordHeader { Rank = 0 });
    }

    private static byte[] Value(DnsRecordType type, ReadOnlySpan<byte> data, DnsRecordHeader header)
    {
        if (data.Length > ushort.MaxValue)
        {
            throw new ArgumentException("The record data is too long.");
        }

        var value = new byte[DnsRecord.HeaderLength + data.Length];
        var span = value.AsSpan();
        BinaryPrimitives.WriteUInt16LittleEndian(span, (ushort)data.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(span[2..], (ushort)type);
        span[4] = header.Version;
        span[5] = header.Rank;
        BinaryPrimitives.WriteUInt16LittleEndian(span[6..], header.Flags);
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], header.Serial);
        BinaryPrimitives.WriteUInt32BigEndian(span[12..], header.TtlSeconds);
        span.Slice(ReservedOffset, 4).Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(span[20..], header.TimestampHours);
        data.CopyTo(span[DnsRecord.HeaderLength..]);
        return value;
    }

    private static byte[] Data(DnsRecordSpec spec) => spec switch
    {
        DnsAddressSpec address => address.Address.GetAddressBytes(),
        DnsHostSpec host => CountName(host.Target),
        DnsMxSpec mx => [.. Number(mx.Preference), .. CountName(mx.Exchange)],
        DnsSrvSpec srv => [.. Number(srv.Priority), .. Number(srv.Weight), .. Number(srv.Port), .. CountName(srv.Target)],
        DnsTextSpec text => [.. text.Strings.SelectMany(CharacterString)],
        _ => throw new ArgumentOutOfRangeException(nameof(spec), "Unsupported record data."),
    };

    private static byte[] Number(ushort value) => [(byte)(value >> 8), (byte)value];

    private static byte[] CharacterString(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        return bytes.Length <= byte.MaxValue ? [(byte)bytes.Length, .. bytes] : throw new ArgumentException("A string is too long.");
    }

    /// <summary>
    /// <c>DNS_COUNT_NAME</c>: the length of what follows the label count, the label count, the labels (length byte and
    /// bytes) and a zero byte. <c>.</c> is the root (no label).
    /// </summary>
    private static byte[] CountName(string name)
    {
        var labels = name == "."
            ? []
            : (name.EndsWith('.') ? name[..^1] : name).Split('.');
        var raw = new List<byte>();
        foreach (var label in labels)
        {
            if (label.Length == 0)
            {
                throw new ArgumentException("A name has an empty label.");
            }

            raw.AddRange(CharacterString(label));
        }

        raw.Add(0);
        return raw.Count <= byte.MaxValue && labels.Length <= byte.MaxValue
            ? [(byte)raw.Count, (byte)labels.Length, .. raw]
            : throw new ArgumentException("A name is too long.");
    }
}
