using System.Globalization;
using System.Net;

namespace AdMng.Core.DnsZones;

/// <summary>
/// One value of the <c>dnsRecord</c> attribute of a <c>dnsNode</c> (<c>MS-DNSP</c> 2.3.2.2), decoded by
/// <see cref="DnsRecordParser"/>. It holds directory data: it lives in memory only and <see cref="ToString"/> shows the
/// type only.
/// </summary>
public sealed class DnsRecord
{
    /// <summary>Length of the header in front of the record data.</summary>
    public const int HeaderLength = 24;

    /// <summary>The record type (<see cref="DnsRecordType.Unreadable"/> when the value is shorter than the header).</summary>
    public required DnsRecordType Type { get; init; }

    /// <summary>The version byte of the header (5 in Active Directory).</summary>
    public byte Version { get; init; }

    /// <summary>The rank byte (0xF0 = authoritative zone data).</summary>
    public byte Rank { get; init; }

    /// <summary>The record flags of the header.</summary>
    public ushort Flags { get; init; }

    /// <summary>The zone serial number at the last change of the record.</summary>
    public uint Serial { get; init; }

    /// <summary>Time to live in seconds.</summary>
    public uint TtlSeconds { get; init; }

    /// <summary>The time stamp in hours since 1601-01-01 UTC; 0 = a static record.</summary>
    public uint TimestampHours { get; init; }

    /// <summary>The whole attribute value, byte for byte.</summary>
    public required ReadOnlyMemory<byte> Raw { get; init; }

    /// <summary>The decoded data.</summary>
    public required DnsRecordData Data { get; init; }

    /// <summary>
    /// The value could not be decoded: the header is short, the declared data length exceeds the value, or the data does not
    /// have the layout of its type. <see cref="Data"/> is then <see cref="DnsRawData"/>.
    /// </summary>
    public bool IsMalformed { get; init; }

    /// <summary>A record without a time stamp: nobody refreshes it and scavenging never removes it.</summary>
    public bool IsStatic => TimestampHours == 0;

    /// <summary>The time stamp of a dynamic record, or null for a static record.</summary>
    public DateTimeOffset? Timestamp => DnsTime.FromHours(TimestampHours);

    /// <summary>Time to live.</summary>
    public TimeSpan Ttl => TimeSpan.FromSeconds(TtlSeconds);

    /// <summary>The name of <see cref="Type"/> (<c>A</c>, <c>TYPE65280</c>).</summary>
    public string TypeName => DnsRecordTypes.Name(Type);

    /// <summary>The type only (no directory data).</summary>
    public override string ToString() => $"DnsRecord({TypeName})";
}

/// <summary>The data of a <see cref="DnsRecord"/>. <see cref="ToString"/> never shows it.</summary>
public abstract class DnsRecordData
{
    /// <summary>The data in zone file notation; control characters are escaped as <c>\DDD</c>.</summary>
    public abstract string Text { get; }

    /// <summary>The kind only (no directory data).</summary>
    public sealed override string ToString() => GetType().Name;
}

/// <summary>An <c>A</c> or <c>AAAA</c> record.</summary>
public sealed class DnsAddressData(IPAddress address) : DnsRecordData
{
    public IPAddress Address { get; } = address ?? throw new ArgumentNullException(nameof(address));

    public override string Text => Address.ToString();
}

/// <summary>
/// A record whose data is one domain name: <c>NS</c>, <c>CNAME</c>, <c>PTR</c>, <c>DNAME</c>, <c>MD</c>, <c>MF</c>,
/// <c>MB</c>, <c>MG</c>, <c>MR</c>. The name is fully qualified, with the trailing dot.
/// </summary>
public sealed class DnsNameData(string name) : DnsRecordData
{
    public string Name { get; } = name ?? throw new ArgumentNullException(nameof(name));

    public override string Text => Name;
}

/// <summary>An <c>SRV</c> record.</summary>
public sealed class DnsSrvData(ushort priority, ushort weight, ushort port, string target) : DnsRecordData
{
    public ushort Priority { get; } = priority;

    public ushort Weight { get; } = weight;

    public ushort Port { get; } = port;

    /// <summary>The target host, fully qualified with the trailing dot.</summary>
    public string Target { get; } = target ?? throw new ArgumentNullException(nameof(target));

    public override string Text => string.Create(CultureInfo.InvariantCulture, $"{Priority} {Weight} {Port} {Target}");
}

/// <summary>An <c>SOA</c> record. The intervals are in seconds.</summary>
public sealed class DnsSoaData : DnsRecordData
{
    public required uint Serial { get; init; }

    public required uint Refresh { get; init; }

    public required uint Retry { get; init; }

    public required uint Expire { get; init; }

    public required uint MinimumTtl { get; init; }

    /// <summary>The primary server, fully qualified.</summary>
    public required string PrimaryServer { get; init; }

    /// <summary>The mailbox of the person responsible, written as a domain name.</summary>
    public required string Responsible { get; init; }

    public override string Text => string.Create(
        CultureInfo.InvariantCulture,
        $"{PrimaryServer} {Responsible} {Serial} {Refresh} {Retry} {Expire} {MinimumTtl}");
}

/// <summary>A <see cref="DnsRecordType.Tombstone"/> record.</summary>
public sealed class DnsTombstoneData(DateTimeOffset? deletedAt) : DnsRecordData
{
    /// <summary>When the record was deleted (null when the value is not a time).</summary>
    public DateTimeOffset? DeletedAt { get; } = deletedAt;

    public override string Text => DeletedAt?.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss'Z'", CultureInfo.InvariantCulture) ?? string.Empty;
}

/// <summary>The other types that have a text form (<c>MX</c>, <c>TXT</c>, <c>DS</c>, …).</summary>
public sealed class DnsTextData(string text) : DnsRecordData
{
    private readonly string _text = text ?? throw new ArgumentNullException(nameof(text));

    public override string Text => _text;
}

/// <summary>Data that is kept as bytes: a type without a text form, or data that does not decode.</summary>
public sealed class DnsRawData(ReadOnlyMemory<byte> data) : DnsRecordData
{
    public ReadOnlyMemory<byte> Data { get; } = data;

    /// <summary><c>\# &lt;length&gt; &lt;hex&gt;</c> (RFC 3597).</summary>
    public override string Text => Data.IsEmpty
        ? @"\# 0"
        : string.Create(CultureInfo.InvariantCulture, $@"\# {Data.Length} {Convert.ToHexStringLower(Data.Span)}");
}
