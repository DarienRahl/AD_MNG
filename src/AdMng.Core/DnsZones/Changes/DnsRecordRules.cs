using System.Buffers;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace AdMng.Core.DnsZones.Changes;

/// <summary>
/// What may be written (docs/dev/n2-dns-writes.md 1.1 and 3.3): which zones and types, the syntax of names, targets,
/// addresses, strings and TTLs. Used by the planner and, for live validation, by the editor.
/// </summary>
public static class DnsRecordRules
{
    /// <summary>The TTL proposed when the zone has no readable SOA record.</summary>
    public const uint DefaultTtlSeconds = 3600;

    /// <summary>The largest TTL (RFC 2181 8).</summary>
    public const uint MaxTtlSeconds = int.MaxValue;

    public const int MaxLabelBytes = 63;

    /// <summary>The longest full name, without the trailing dot.</summary>
    public const int MaxNameBytes = 253;

    public const int MaxStringBytes = 255;

    public const int MaxDataBytes = 65_535;

    /// <summary>The types that can be added and changed, in the order the editor offers them.</summary>
    public static IReadOnlyList<DnsRecordType> EditableTypes { get; } =
    [
        DnsRecordType.A, DnsRecordType.AAAA, DnsRecordType.CNAME, DnsRecordType.PTR, DnsRecordType.TXT, DnsRecordType.MX,
        DnsRecordType.SRV,
    ];

    public static bool IsEditableType(DnsRecordType type) => EditableTypes.Contains(type);

    /// <summary>Forward and reverse primary zones only.</summary>
    public static bool CanEdit(DnsZone zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        return zone.Kind is DnsZoneKind.Forward or DnsZoneKind.Reverse && zone.Properties.ZoneType == DnsZoneType.Primary;
    }

    /// <summary>The full name of a node of a zone (<c>@</c> is the zone itself).</summary>
    public static string FullName(string nodeName, string zoneName)
    {
        ArgumentNullException.ThrowIfNull(nodeName);
        ArgumentNullException.ThrowIfNull(zoneName);
        return nodeName == "@" ? zoneName : $"{nodeName}.{zoneName}";
    }

    /// <summary>
    /// The node name of what the operator typed, relative to <paramref name="zone"/>: empty, <c>@</c> and the zone name are
    /// the apex; a trailing zone name is cut off; in a reverse zone an IP address becomes its reverse name. False when the
    /// result is not a valid name of the zone (an absolute name outside it included).
    /// </summary>
    public static bool TryNormalizeName(DnsZone zone, string? typed, out string name)
    {
        ArgumentNullException.ThrowIfNull(zone);
        name = string.Empty;
        var text = Composed(typed);
        if (text is "" or "@")
        {
            name = "@";
            return true;
        }

        if (zone.Kind == DnsZoneKind.Reverse && DnsSearchQuery.TryParseAddress(text, out var address))
        {
            text = DnsSearchQuery.ReverseName(address) + ".";
        }

        var absolute = text.EndsWith('.');
        if (absolute)
        {
            text = text[..^1];
        }

        if (text.Equals(zone.Name, StringComparison.OrdinalIgnoreCase))
        {
            name = "@";
            return true;
        }

        if (text.EndsWith("." + zone.Name, StringComparison.OrdinalIgnoreCase))
        {
            text = text[..^(zone.Name.Length + 1)];
        }
        else if (absolute)
        {
            return false;
        }

        if (!IsValidNodeName(text, zone.Name))
        {
            return false;
        }

        name = text;
        return true;
    }

    /// <summary>
    /// A relative node name: labels of 1 to 63 UTF-8 bytes made of letters (any alphabet), digits, <c>-</c> and <c>_</c>, no
    /// <c>-</c> first or last, <c>*</c> only as the whole first label; the full name at most 253 bytes. <c>@</c> is the apex.
    /// </summary>
    public static bool IsValidNodeName(string name, string zoneName)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(zoneName);
        if (name == "@")
        {
            return true;
        }

        var labels = name.Split('.');
        for (var i = 0; i < labels.Length; i++)
        {
            if (!(i == 0 && labels[i] == "*") && !IsValidLabel(labels[i]))
            {
                return false;
            }
        }

        return Encoding.UTF8.GetByteCount(FullName(name, zoneName)) <= MaxNameBytes;
    }

    /// <summary>
    /// A target of CNAME, PTR, MX or SRV as the operator typed it: a full name (the dot is added, the zone is not appended).
    /// An IP address is not a name. <c>.</c> only with <paramref name="allowRoot"/> (SRV: "no service").
    /// </summary>
    public static bool TryNormalizeTarget(string? typed, bool allowRoot, out string target)
    {
        target = string.Empty;
        var text = Composed(typed);
        if (text == ".")
        {
            target = text;
            return allowRoot;
        }

        if (text.EndsWith('.'))
        {
            text = text[..^1];
        }

        if (text.Length == 0 || DnsSearchQuery.TryParseAddress(text, out _) || !IsValidTargetName(text))
        {
            return false;
        }

        target = text + ".";
        return true;
    }

    /// <summary>Four decimal numbers (no shorthand or octal forms).</summary>
    public static bool TryParseIPv4(string? typed, out IPAddress address) =>
        DnsSearchQuery.TryParseAddress(typed, out address) && address.AddressFamily == AddressFamily.InterNetwork;

    /// <summary>An IPv6 address without a zone index or brackets.</summary>
    public static bool TryParseIPv6(string? typed, out IPAddress address)
    {
        address = IPAddress.None;
        var text = typed?.Trim() ?? string.Empty;
        return !text.Contains('%', StringComparison.Ordinal)
            && !text.Contains('[', StringComparison.Ordinal)
            && DnsSearchQuery.TryParseAddress(text, out address)
            && address.AddressFamily == AddressFamily.InterNetworkV6;
    }

    public static bool IsValidTtl(uint seconds) => seconds <= MaxTtlSeconds;

    /// <summary>
    /// At least one string, each at most 255 UTF-8 bytes and without control characters; with their length bytes at most
    /// 65 535 bytes.
    /// </summary>
    public static bool AreValidStrings(IReadOnlyList<string> strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        var total = 0L;
        foreach (var value in strings)
        {
            var length = Encoding.UTF8.GetByteCount(value);
            if (length > MaxStringBytes || !DnsRecordSpec.IsPlainText(value))
            {
                return false;
            }

            total += length + 1;
        }

        return strings.Count > 0 && total <= MaxDataBytes;
    }

    /// <summary>The data of a record is well formed: what the planner accepts.</summary>
    public static bool IsValid(DnsRecordSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return spec switch
        {
            DnsAddressSpec address => address.Address.AddressFamily == AddressFamily.InterNetwork || address.Address.ScopeId == 0,
            DnsHostSpec host => IsNormalizedTarget(host.Target, allowRoot: false),
            DnsMxSpec mx => IsNormalizedTarget(mx.Exchange, allowRoot: false),
            DnsSrvSpec srv => IsNormalizedTarget(srv.Target, allowRoot: true),
            DnsTextSpec text => AreValidStrings(text.Strings),
            _ => false,
        };
    }

    /// <summary>A target of one label (<c>serwer.</c>): most likely the domain was forgotten.</summary>
    public static bool IsSingleLabel(string target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var text = target.EndsWith('.') ? target[..^1] : target;
        return text.Length > 0 && !text.Contains('.', StringComparison.Ordinal);
    }

    /// <summary>The TTL proposed for a new record: the minimum TTL of the SOA record of the apex, else 3600.</summary>
    public static uint ProposedTtl(IEnumerable<DnsRecord> apexRecords)
    {
        ArgumentNullException.ThrowIfNull(apexRecords);
        var soa = apexRecords.Select(record => record.Data).OfType<DnsSoaData>().FirstOrDefault();
        return soa is { } data && IsValidTtl(data.MinimumTtl) ? data.MinimumTtl : DefaultTtlSeconds;
    }

    /// <summary>Trimmed and in composed form (NFC), so that one letter has one spelling.</summary>
    private static string Composed(string? typed)
    {
        var text = typed?.Trim() ?? string.Empty;
        try
        {
            return text.Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            // Unpaired surrogates: the syntax checks refuse them.
            return text;
        }
    }

    /// <summary>A target that is already in the form <see cref="TryNormalizeTarget"/> gives.</summary>
    private static bool IsNormalizedTarget(string target, bool allowRoot) =>
        TryNormalizeTarget(target, allowRoot, out var normalized) && string.Equals(normalized, target, StringComparison.Ordinal);

    private static bool IsValidTargetName(string text) =>
        text.Split('.').All(IsValidLabel) && Encoding.UTF8.GetByteCount(text) <= MaxNameBytes;

    private static bool IsValidLabel(string label)
    {
        if (label.Length == 0 || label[0] == '-' || label[^1] == '-' || Encoding.UTF8.GetByteCount(label) > MaxLabelBytes)
        {
            return false;
        }

        var rest = label.AsSpan();
        var first = true;
        while (!rest.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(rest, out var rune, out var consumed) != OperationStatus.Done || !IsLabelCharacter(rune, first))
            {
                return false;
            }

            rest = rest[consumed..];
            first = false;
        }

        return true;
    }

    private static bool IsLabelCharacter(Rune rune, bool first) =>
        rune.Value is '-' or '_'
        || Rune.IsLetter(rune)
        || Rune.IsDigit(rune)
        || (!first && Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark);
}
