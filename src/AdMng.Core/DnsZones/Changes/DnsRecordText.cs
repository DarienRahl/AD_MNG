using System.Globalization;

namespace AdMng.Core.DnsZones.Changes;

/// <summary>
/// A value of <c>dnsRecord</c> as readable text for the audit log and the CSV report (not localized, never hex): the type,
/// the data, the TTL and whether the record is static. Control characters are escaped. It holds directory data.
/// </summary>
public static class DnsRecordText
{
    /// <summary><c>A 192.0.2.10 TTL=3600 static</c>, <c>TOMBSTONE 2026-12-20 12:00:00Z</c>.</summary>
    public static string Describe(ReadOnlyMemory<byte> value)
    {
        var record = DnsRecordParser.Parse(value.Span);
        if (record.Type == DnsRecordType.Tombstone && record.Data is DnsTombstoneData tombstone)
        {
            return $"{record.TypeName} {tombstone.Text}".TrimEnd();
        }

        var data = record.Data is DnsRawData raw
            ? string.Create(CultureInfo.InvariantCulture, $"({raw.Data.Length} bytes)")
            : record.Data.Text;
        var age = record.Timestamp is { } stamp
            ? string.Create(CultureInfo.InvariantCulture, $"dynamic {stamp.UtcDateTime:yyyy-MM-dd HH:mm}Z")
            : "static";
        return string.Create(CultureInfo.InvariantCulture, $"{record.TypeName} {data} TTL={record.TtlSeconds} {age}");
    }

    /// <summary>The values joined with <c>"; "</c>, or null when there are none.</summary>
    public static string? Describe(IReadOnlyList<ReadOnlyMemory<byte>> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return values.Count == 0 ? null : string.Join("; ", values.Select(Describe));
    }
}
