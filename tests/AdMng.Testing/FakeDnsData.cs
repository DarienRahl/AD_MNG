using System.Buffers.Binary;
using System.Net;
using System.Text;

namespace AdMng.Testing;

/// <summary>
/// Builds <c>dnsRecord</c> and <c>dNSProperty</c> values as <c>MS-DNSP</c> lays them out (for sample zones and tests; the
/// parser tests also check it against bytes made by Samba's own packer). Names are written as <c>DNS_COUNT_NAME</c>.
/// </summary>
public static class FakeDnsData
{
    private static readonly DateTimeOffset Epoch = new(1601, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>The time stamp of a time: hours since 1601-01-01 UTC.</summary>
    public static uint Hours(DateTimeOffset time) => (uint)(time - Epoch).TotalHours;

    /// <summary>A value of <c>dnsRecord</c>: the 24-byte header and the data. Timestamp 0 = static.</summary>
    public static byte[] Record(ushort type, byte[] data, uint ttl = 3600, uint timestamp = 0, uint serial = 1)
    {
        ArgumentNullException.ThrowIfNull(data);
        var value = new byte[24 + data.Length];
        var span = value.AsSpan();
        BinaryPrimitives.WriteUInt16LittleEndian(span, (ushort)data.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(span[2..], type);
        span[4] = 5;
        span[5] = 0xF0;
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], serial);
        BinaryPrimitives.WriteUInt32BigEndian(span[12..], ttl);
        BinaryPrimitives.WriteUInt32LittleEndian(span[20..], timestamp);
        data.CopyTo(span[24..]);
        return value;
    }

    public static byte[] A(string address, uint ttl = 3600, uint timestamp = 0) =>
        Record(1, IPAddress.Parse(address).GetAddressBytes(), ttl, timestamp);

    public static byte[] Aaaa(string address, uint ttl = 3600, uint timestamp = 0) =>
        Record(28, IPAddress.Parse(address).GetAddressBytes(), ttl, timestamp);

    public static byte[] Ns(string name) => Record(2, CountName(name));

    public static byte[] Cname(string name, uint timestamp = 0) => Record(5, CountName(name), timestamp: timestamp);

    public static byte[] Ptr(string name, uint timestamp = 0) => Record(12, CountName(name), timestamp: timestamp);

    public static byte[] Mx(ushort preference, string name) => Record(15, [.. BigEndian(preference), .. CountName(name)]);

    public static byte[] Srv(ushort priority, ushort weight, ushort port, string target, uint timestamp = 0) =>
        Record(33, [.. BigEndian(priority), .. BigEndian(weight), .. BigEndian(port), .. CountName(target)], 600, timestamp);

    public static byte[] Soa(string primaryServer, string responsible, uint serial = 1) =>
        Record(6, [
            .. BigEndian32(serial), .. BigEndian32(900), .. BigEndian32(600), .. BigEndian32(86400), .. BigEndian32(3600),
            .. CountName(primaryServer), .. CountName(responsible)]);

    public static byte[] Txt(params IEnumerable<string> strings) => Record(16, [.. strings.SelectMany(CharacterString)]);

    /// <summary>A tombstone: the time of the deletion (FILETIME, little-endian).</summary>
    public static byte[] Tombstone(DateTimeOffset deletedAt)
    {
        var data = new byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(data, deletedAt.UtcDateTime.ToFileTimeUtc());
        return Record(0, data, ttl: 0);
    }

    /// <summary><c>DNS_COUNT_NAME</c>: length, label count, labels, zero.</summary>
    public static byte[] CountName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var labels = name.TrimEnd('.').Split('.', StringSplitOptions.RemoveEmptyEntries);
        var raw = labels.SelectMany(CharacterString).Append((byte)0).ToArray();
        return [(byte)raw.Length, (byte)labels.Length, .. raw];
    }

    /// <summary>A length byte and the UTF-8 bytes of <paramref name="value"/>.</summary>
    public static byte[] CharacterString(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        return [(byte)bytes.Length, .. bytes];
    }

    /// <summary>A value of <c>dNSProperty</c> (the name field that follows the data is 4 zero bytes, as Samba writes it).</summary>
    public static byte[] Property(uint id, byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var value = new byte[20 + data.Length + 4];
        var span = value.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, (uint)data.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(span[12..], 1);
        BinaryPrimitives.WriteUInt32LittleEndian(span[16..], id);
        data.CopyTo(span[20..]);
        return value;
    }

    /// <summary>A DWORD property.</summary>
    public static byte[] Property(uint id, uint number)
    {
        var data = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(data, number);
        return Property(id, data);
    }

    /// <summary><c>IP4_ARRAY</c>.</summary>
    public static byte[] Ip4Array(params IReadOnlyList<string> addresses)
    {
        var count = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(count, (uint)addresses.Count);
        return [.. count, .. addresses.SelectMany(a => IPAddress.Parse(a).GetAddressBytes())];
    }

    /// <summary><c>DNS_ADDR_ARRAY</c>: the 32-byte header and one 64-byte socket address per entry.</summary>
    public static byte[] AddressArray(params IReadOnlyList<string> addresses)
    {
        var header = new byte[32];
        BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)addresses.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), (uint)addresses.Count);
        var result = new List<byte>(header);
        foreach (var text in addresses)
        {
            var address = IPAddress.Parse(text);
            var entry = new byte[64];
            var bytes = address.GetAddressBytes();
            var v4 = bytes.Length == 4;
            BinaryPrimitives.WriteUInt16LittleEndian(entry, v4 ? (ushort)2 : (ushort)23);
            BinaryPrimitives.WriteUInt16BigEndian(entry.AsSpan(2), 53);
            bytes.CopyTo(entry, v4 ? 4 : 8);
            result.AddRange(entry);
        }

        return [.. result];
    }

    private static byte[] BigEndian(ushort number) => [(byte)(number >> 8), (byte)number];

    private static byte[] BigEndian32(uint number)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, number);
        return bytes;
    }
}
