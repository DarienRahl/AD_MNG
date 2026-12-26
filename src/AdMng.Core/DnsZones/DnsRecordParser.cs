using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Text;

namespace AdMng.Core.DnsZones;

/// <summary>
/// Decodes a value of the <c>dnsRecord</c> attribute (docs/dev/n-dns-dhcp.md 3.1). It never throws on bad input: what it
/// cannot decode it keeps byte for byte (<see cref="DnsRawData"/>, <see cref="DnsRecord.IsMalformed"/>).
/// </summary>
public static class DnsRecordParser
{
    /// <summary>Reads one value of <c>dnsRecord</c>.</summary>
    public static DnsRecord Parse(ReadOnlySpan<byte> value)
    {
        var raw = value.ToArray();
        if (raw.Length < DnsRecord.HeaderLength)
        {
            return new DnsRecord
            {
                Type = DnsRecordType.Unreadable,
                Raw = raw,
                Data = new DnsRawData(raw),
                IsMalformed = true,
            };
        }

        // The header is little-endian except the TTL.
        var header = raw.AsSpan(0, DnsRecord.HeaderLength);
        var declared = BinaryPrimitives.ReadUInt16LittleEndian(header);
        var type = (DnsRecordType)BinaryPrimitives.ReadUInt16LittleEndian(header[2..]);
        var available = raw.Length - DnsRecord.HeaderLength;
        var data = raw.AsMemory(DnsRecord.HeaderLength, Math.Min(declared, available));
        var truncated = declared > available;
        var decoded = truncated ? null : Decode(type, data.Span);
        return new DnsRecord
        {
            Type = type,
            Version = header[4],
            Rank = header[5],
            Flags = BinaryPrimitives.ReadUInt16LittleEndian(header[6..]),
            Serial = BinaryPrimitives.ReadUInt32LittleEndian(header[8..]),
            TtlSeconds = BinaryPrimitives.ReadUInt32BigEndian(header[12..]),
            TimestampHours = BinaryPrimitives.ReadUInt32LittleEndian(header[20..]),
            Raw = raw,
            Data = decoded ?? new DnsRawData(data),
            IsMalformed = truncated || (decoded is null && HasTextForm(type)),
        };
    }

    private static bool HasTextForm(DnsRecordType type) => type is DnsRecordType.Tombstone or DnsRecordType.A or DnsRecordType.AAAA
        or DnsRecordType.NS or DnsRecordType.CNAME or DnsRecordType.PTR or DnsRecordType.DNAME or DnsRecordType.MD or DnsRecordType.MF
        or DnsRecordType.MB or DnsRecordType.MG or DnsRecordType.MR or DnsRecordType.SOA or DnsRecordType.MX or DnsRecordType.AFSDB
        or DnsRecordType.RT or DnsRecordType.SRV or DnsRecordType.TXT or DnsRecordType.HINFO or DnsRecordType.X25
        or DnsRecordType.ISDN or DnsRecordType.MINFO or DnsRecordType.RP or DnsRecordType.NAPTR or DnsRecordType.DS
        or DnsRecordType.DNSKEY or DnsRecordType.RRSIG or DnsRecordType.NSEC or DnsRecordType.NSEC3 or DnsRecordType.NSEC3PARAM
        or DnsRecordType.TLSA or DnsRecordType.DHCID;

    private static DnsRecordData? Decode(DnsRecordType type, ReadOnlySpan<byte> data)
    {
        switch (type)
        {
            case DnsRecordType.A:
                return data.Length == 4 ? new DnsAddressData(new IPAddress(data)) : null;
            case DnsRecordType.AAAA:
                return data.Length == 16 ? new DnsAddressData(new IPAddress(data)) : null;
            case DnsRecordType.Tombstone:
                return data.Length == 8 ? new DnsTombstoneData(DnsTime.FromFileTime(BinaryPrimitives.ReadInt64LittleEndian(data))) : null;
        }

        var reader = new DnsDataReader(data);
        switch (type)
        {
            case DnsRecordType.NS or DnsRecordType.CNAME or DnsRecordType.PTR or DnsRecordType.DNAME or DnsRecordType.MD
                or DnsRecordType.MF or DnsRecordType.MB or DnsRecordType.MG or DnsRecordType.MR:
                {
                    var name = reader.Name();
                    return reader.Complete ? new DnsNameData(name) : null;
                }

            case DnsRecordType.SOA:
                {
                    var serial = reader.UInt32();
                    var refresh = reader.UInt32();
                    var retry = reader.UInt32();
                    var expire = reader.UInt32();
                    var minimum = reader.UInt32();
                    var primary = reader.Name();
                    var responsible = reader.Name();
                    return reader.Complete
                        ? new DnsSoaData
                        {
                            Serial = serial,
                            Refresh = refresh,
                            Retry = retry,
                            Expire = expire,
                            MinimumTtl = minimum,
                            PrimaryServer = primary,
                            Responsible = responsible,
                        }
                        : null;
                }

            case DnsRecordType.SRV:
                {
                    var priority = reader.UInt16();
                    var weight = reader.UInt16();
                    var port = reader.UInt16();
                    var target = reader.Name();
                    return reader.Complete ? new DnsSrvData(priority, weight, port, target) : null;
                }

            case DnsRecordType.MX or DnsRecordType.AFSDB or DnsRecordType.RT:
                {
                    var preference = reader.UInt16();
                    var name = reader.Name();
                    return reader.Complete ? Text($"{preference} {name}") : null;
                }

            case DnsRecordType.MINFO or DnsRecordType.RP:
                {
                    var mailbox = reader.Name();
                    var second = reader.Name();
                    return reader.Complete ? Text($"{mailbox} {second}") : null;
                }

            case DnsRecordType.TXT:
                return Strings(ref reader, 1, int.MaxValue);
            case DnsRecordType.HINFO:
                return Strings(ref reader, 2, 2);
            case DnsRecordType.ISDN:
                return Strings(ref reader, 1, 2);
            case DnsRecordType.X25:
                return Strings(ref reader, 1, 1);
            case DnsRecordType.NAPTR:
                {
                    var order = reader.UInt16();
                    var preference = reader.UInt16();
                    var flags = DnsText.Quoted(reader.CharacterString());
                    var services = DnsText.Quoted(reader.CharacterString());
                    var expression = DnsText.Quoted(reader.CharacterString());
                    var replacement = reader.Name();
                    return reader.Complete ? Text($"{order} {preference} {flags} {services} {expression} {replacement}") : null;
                }

            case DnsRecordType.DS:
                {
                    var keyTag = reader.UInt16();
                    var algorithm = reader.Byte();
                    var digestType = reader.Byte();
                    var digest = Convert.ToHexString(reader.Rest());
                    return reader.Complete ? Text($"{keyTag} {algorithm} {digestType} {digest}") : null;
                }

            case DnsRecordType.DNSKEY:
                {
                    var flags = reader.UInt16();
                    var protocol = reader.Byte();
                    var algorithm = reader.Byte();
                    var key = Convert.ToBase64String(reader.Rest());
                    return reader.Complete ? Text($"{flags} {protocol} {algorithm} {key}") : null;
                }

            case DnsRecordType.RRSIG:
                return Signature(ref reader);
            case DnsRecordType.NSEC:
                {
                    var next = reader.Name();
                    var types = TypeBitmaps(ref reader);
                    return types is not null ? Text($"{next}{types}") : null;
                }

            case DnsRecordType.NSEC3:
                return HashedNext(ref reader);
            case DnsRecordType.NSEC3PARAM:
                {
                    var algorithm = reader.Byte();
                    var flags = reader.Byte();
                    var iterations = reader.UInt16();
                    var salt = reader.CharacterString();
                    return reader.Complete ? Text($"{algorithm} {flags} {iterations} {Salt(salt)}") : null;
                }

            case DnsRecordType.TLSA:
                {
                    var usage = reader.Byte();
                    var selector = reader.Byte();
                    var matching = reader.Byte();
                    var association = Convert.ToHexString(reader.Rest());
                    return reader.Complete ? Text($"{usage} {selector} {matching} {association}") : null;
                }

            case DnsRecordType.DHCID:
                {
                    var identifier = Convert.ToBase64String(reader.Rest());
                    return reader.Complete ? new DnsTextData(identifier) : null;
                }

            default:
                return null;
        }
    }

    private static DnsTextData Text(FormattableString text) => new(text.ToString(CultureInfo.InvariantCulture));

    private static DnsTextData? Strings(ref DnsDataReader reader, int minimum, int maximum)
    {
        var builder = new StringBuilder();
        var count = 0;
        while (!reader.AtEnd && !reader.Failed)
        {
            var value = reader.CharacterString();
            if (count++ > 0)
            {
                builder.Append(' ');
            }

            builder.Append(DnsText.Quoted(value));
        }

        return !reader.Failed && count >= minimum && count <= maximum ? new DnsTextData(builder.ToString()) : null;
    }

    /// <summary><c>RRSIG</c> (RFC 4034 3.2): the times are seconds since 1970, shown as <c>yyyyMMddHHmmss</c>.</summary>
    private static DnsTextData? Signature(ref DnsDataReader reader)
    {
        var covered = (DnsRecordType)reader.UInt16();
        var algorithm = reader.Byte();
        var labels = reader.Byte();
        var ttl = reader.UInt32();
        var expiration = Stamp(reader.UInt32());
        var inception = Stamp(reader.UInt32());
        var keyTag = reader.UInt16();
        var signer = reader.Name();
        var signature = Convert.ToBase64String(reader.Rest());
        return reader.Complete
            ? Text($"{DnsRecordTypes.Name(covered)} {algorithm} {labels} {ttl} {expiration} {inception} {keyTag} {signer} {signature}")
            : null;

        static string Stamp(uint seconds) =>
            DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// <c>NSEC3</c> as <c>MS-DNSP</c> stores it: algorithm, flags, iterations, the salt length and the hash length, then the
    /// salt, the next hashed owner and the type bit maps. Only SHA-1 (algorithm 1, the one defined) is decoded.
    /// </summary>
    private static DnsTextData? HashedNext(ref DnsDataReader reader)
    {
        var algorithm = reader.Byte();
        var flags = reader.Byte();
        var iterations = reader.UInt16();
        var saltLength = reader.Byte();
        var hashLength = reader.Byte();
        var salt = reader.Bytes(saltLength);
        var hash = reader.Bytes(hashLength);
        if (reader.Failed || algorithm != 1 || hashLength != 20)
        {
            return null;
        }

        var saltText = Salt(salt);
        var hashText = Base32Hex(hash);
        var types = TypeBitmaps(ref reader);
        return types is not null ? Text($"{algorithm} {flags} {iterations} {saltText} {hashText}{types}") : null;
    }

    /// <summary>The type bit maps of RFC 4034 4.1.2 as <c> A NS SOA</c> (with the leading space), or null when broken.</summary>
    private static string? TypeBitmaps(ref DnsDataReader reader)
    {
        var builder = new StringBuilder();
        var previous = -1;
        while (!reader.AtEnd && !reader.Failed)
        {
            int window = reader.Byte();
            int length = reader.Byte();
            var bitmap = reader.Bytes(length);
            if (reader.Failed || window <= previous || length is < 1 or > 32)
            {
                return null;
            }

            previous = window;
            for (var i = 0; i < bitmap.Length; i++)
            {
                for (var bit = 0; bit < 8; bit++)
                {
                    if ((bitmap[i] & (0x80 >> bit)) != 0)
                    {
                        builder.Append(' ').Append(DnsRecordTypes.Name((DnsRecordType)((window << 8) | (i * 8) | bit)));
                    }
                }
            }
        }

        return reader.Failed ? null : builder.ToString();
    }

    private static string Salt(ReadOnlySpan<byte> salt) => salt.IsEmpty ? "-" : Convert.ToHexString(salt);

    /// <summary>RFC 4648 "base32hex" without padding, as zone files write <c>NSEC3</c> hashes.</summary>
    private static string Base32Hex(ReadOnlySpan<byte> data)
    {
        const string alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUV";
        var builder = new StringBuilder((data.Length * 8 / 5) + 1);
        var buffer = 0;
        var bits = 0;
        foreach (var value in data)
        {
            buffer = (buffer << 8) | value;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                builder.Append(alphabet[(buffer >> bits) & 0x1F]);
            }

            buffer &= (1 << bits) - 1;
        }

        if (bits > 0)
        {
            builder.Append(alphabet[(buffer << (5 - bits)) & 0x1F]);
        }

        return builder.ToString();
    }
}
