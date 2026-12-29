using System.Buffers;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace AdMng.Core.DnsZones.Changes;

/// <summary>
/// The data of one record of a type that can be written (A, AAAA, CNAME, PTR, TXT, MX, SRV): what
/// <see cref="DnsRecordEncoder"/> writes (docs/dev/n2-dns-writes.md 3.1). Names are full names with the trailing dot. It
/// holds directory data: <see cref="ToString"/> shows the type only.
/// </summary>
public abstract class DnsRecordSpec
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private protected DnsRecordSpec()
    {
    }

    /// <summary>The record type this data is written as.</summary>
    public abstract DnsRecordType Type { get; }

    /// <summary>
    /// Whether two specs are the same record: names compare without case (as DNS does), texts, addresses and numbers
    /// exactly.
    /// </summary>
    public bool SameData(DnsRecordSpec other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Type == other.Type && SameDataCore(other);
    }

    private protected abstract bool SameDataCore(DnsRecordSpec other);

    /// <summary>The type only (no directory data).</summary>
    public sealed override string ToString() => $"DnsRecordSpec({DnsRecordTypes.Name(Type)})";

    /// <summary>
    /// The spec of a parsed record, or null when the record cannot be written back exactly: another type, malformed data, a
    /// label with <c>.</c>, <c>\</c> or unprintable characters, a string that is not UTF-8 or has control characters, header
    /// bytes this program does not keep. Such a record can be deleted (by its bytes) but not changed.
    /// </summary>
    public static DnsRecordSpec? TryDecode(DnsRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var raw = record.Raw.Span;
        if (record.IsMalformed || raw.Length < DnsRecord.HeaderLength || raw.Slice(16, 4).ContainsAnyExcept((byte)0))
        {
            return null;
        }

        var data = raw[DnsRecord.HeaderLength..];
        DnsRecordSpec? spec = record.Type switch
        {
            DnsRecordType.A when data.Length == 4 => new DnsAddressSpec(new IPAddress(data)),
            DnsRecordType.AAAA when data.Length == 16 => new DnsAddressSpec(new IPAddress(data)),
            DnsRecordType.CNAME or DnsRecordType.PTR => DecodeHost(record.Type, data),
            DnsRecordType.MX => DecodeMx(data),
            DnsRecordType.SRV => DecodeSrv(data),
            DnsRecordType.TXT => DecodeText(data),
            _ => null,
        };

        // The proof that nothing is lost: written again, the record has the same bytes.
        return spec is not null && DnsRecordEncoder.Encode(spec, DnsRecordHeader.Of(record)).AsSpan().SequenceEqual(raw)
            ? spec
            : null;
    }

    private static DnsHostSpec? DecodeHost(DnsRecordType type, ReadOnlySpan<byte> data)
    {
        var reader = new DnsDataReader(data);
        var name = reader.Name();
        return reader.Complete && IsPlainName(name) ? new DnsHostSpec(type, name) : null;
    }

    private static DnsMxSpec? DecodeMx(ReadOnlySpan<byte> data)
    {
        var reader = new DnsDataReader(data);
        var preference = reader.UInt16();
        var name = reader.Name();
        return reader.Complete && IsPlainName(name) ? new DnsMxSpec(preference, name) : null;
    }

    private static DnsSrvSpec? DecodeSrv(ReadOnlySpan<byte> data)
    {
        var reader = new DnsDataReader(data);
        var priority = reader.UInt16();
        var weight = reader.UInt16();
        var port = reader.UInt16();
        var name = reader.Name();
        return reader.Complete && IsPlainName(name) ? new DnsSrvSpec(priority, weight, port, name) : null;
    }

    private static DnsTextSpec? DecodeText(ReadOnlySpan<byte> data)
    {
        var reader = new DnsDataReader(data);
        var strings = new List<string>();
        while (!reader.AtEnd && !reader.Failed)
        {
            var bytes = reader.CharacterString();
            string text;
            try
            {
                text = StrictUtf8.GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                return null;
            }

            if (!IsPlainText(text))
            {
                return null;
            }

            strings.Add(text);
        }

        return reader.Failed || strings.Count == 0 ? null : new DnsTextSpec(strings);
    }

    /// <summary>A name the parser did not have to escape: no <c>.</c> or <c>\</c> inside a label, nothing unprintable.</summary>
    private static bool IsPlainName(string name) => !name.Contains('\\', StringComparison.Ordinal);

    /// <summary>No control or formatting characters.</summary>
    internal static bool IsPlainText(string text)
    {
        var rest = text.AsSpan();
        while (!rest.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(rest, out var rune, out var consumed) != OperationStatus.Done || DnsText.IsUnsafe(rune))
            {
                return false;
            }

            rest = rest[consumed..];
        }

        return true;
    }
}

/// <summary>The address of an <c>A</c> or <c>AAAA</c> record (the address family decides which).</summary>
public sealed class DnsAddressSpec : DnsRecordSpec
{
    public DnsAddressSpec(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        Address = address;
    }

    public IPAddress Address { get; }

    public override DnsRecordType Type => Address.AddressFamily == AddressFamily.InterNetwork ? DnsRecordType.A : DnsRecordType.AAAA;

    private protected override bool SameDataCore(DnsRecordSpec other) =>
        Address.GetAddressBytes().AsSpan().SequenceEqual(((DnsAddressSpec)other).Address.GetAddressBytes());
}

/// <summary>The target of a <c>CNAME</c> or <c>PTR</c> record.</summary>
public sealed class DnsHostSpec : DnsRecordSpec
{
    public DnsHostSpec(DnsRecordType type, string target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (type is not (DnsRecordType.CNAME or DnsRecordType.PTR))
        {
            throw new ArgumentOutOfRangeException(nameof(type), "A host record is a CNAME or a PTR record.");
        }

        Type = type;
        Target = target;
    }

    public override DnsRecordType Type { get; }

    /// <summary>The full name with the trailing dot.</summary>
    public string Target { get; }

    private protected override bool SameDataCore(DnsRecordSpec other) =>
        string.Equals(Target, ((DnsHostSpec)other).Target, StringComparison.OrdinalIgnoreCase);
}

/// <summary>An <c>MX</c> record.</summary>
public sealed class DnsMxSpec : DnsRecordSpec
{
    public DnsMxSpec(ushort preference, string exchange)
    {
        ArgumentNullException.ThrowIfNull(exchange);
        Preference = preference;
        Exchange = exchange;
    }

    public override DnsRecordType Type => DnsRecordType.MX;

    public ushort Preference { get; }

    /// <summary>The mail server, the full name with the trailing dot.</summary>
    public string Exchange { get; }

    private protected override bool SameDataCore(DnsRecordSpec other) =>
        Preference == ((DnsMxSpec)other).Preference
        && string.Equals(Exchange, ((DnsMxSpec)other).Exchange, StringComparison.OrdinalIgnoreCase);
}

/// <summary>An <c>SRV</c> record.</summary>
public sealed class DnsSrvSpec : DnsRecordSpec
{
    public DnsSrvSpec(ushort priority, ushort weight, ushort port, string target)
    {
        ArgumentNullException.ThrowIfNull(target);
        Priority = priority;
        Weight = weight;
        Port = port;
        Target = target;
    }

    public override DnsRecordType Type => DnsRecordType.SRV;

    public ushort Priority { get; }

    public ushort Weight { get; }

    public ushort Port { get; }

    /// <summary>The target host, the full name with the trailing dot; <c>.</c> means "no service".</summary>
    public string Target { get; }

    private protected override bool SameDataCore(DnsRecordSpec other)
    {
        var srv = (DnsSrvSpec)other;
        return (Priority, Weight, Port) == (srv.Priority, srv.Weight, srv.Port)
            && string.Equals(Target, srv.Target, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>A <c>TXT</c> record: one or more strings.</summary>
public sealed class DnsTextSpec : DnsRecordSpec
{
    public DnsTextSpec(IReadOnlyList<string> strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        Strings = [.. strings.Select(s => s ?? throw new ArgumentException("A string is null.", nameof(strings)))];
    }

    public override DnsRecordType Type => DnsRecordType.TXT;

    public IReadOnlyList<string> Strings { get; }

    private protected override bool SameDataCore(DnsRecordSpec other) =>
        Strings.SequenceEqual(((DnsTextSpec)other).Strings, StringComparer.Ordinal);
}
