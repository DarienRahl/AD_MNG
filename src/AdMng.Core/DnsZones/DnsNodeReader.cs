using System.Runtime.CompilerServices;
using System.Text;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.DnsZones;

/// <summary>
/// Streams the nodes of one zone over LDAP from the session's DC, page by page (docs/dev/n-dns-dhcp.md 2.3). Nothing is
/// kept: each node is handed to the caller as it arrives.
/// </summary>
public static class DnsNodeReader
{
    private static readonly string[] NodeAttributes =
        [Attr.Name, DnsAttributes.DnsRecord, DnsAttributes.DnsTombstoned, Attr.NtSecurityDescriptor];

    /// <summary>
    /// Reads the nodes of <paramref name="zone"/>. With <paramref name="nameText"/> only nodes whose full name contains it
    /// (case-insensitive): the server narrows by the first label of the text, the whole name is checked here. Nodes without
    /// records are only counted (<paramref name="counters"/>).
    /// </summary>
    public static IAsyncEnumerable<DnsNode> ReadAsync(
        IDirectoryReader reader,
        DnsZone zone,
        string? nameText,
        int pageSize,
        DnsNodeCounters? counters,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        var text = NormalizeName(nameText);
        var filter = text is null ? null : NameFilter(zone, text);
        return ReadCoreAsync(reader, zone, filter, text, pageSize, counters, SecurityDescriptorRights.Owner, includeEmpty: false, cancellationToken);
    }

    /// <summary>The node called <paramref name="name"/> (the reverse record of an address), if the zone has it.</summary>
    internal static IAsyncEnumerable<DnsNode> ReadNamedAsync(
        IDirectoryReader reader,
        DnsZone zone,
        string name,
        string? nameText,
        int pageSize,
        DnsNodeCounters? counters,
        CancellationToken cancellationToken) =>
        ReadCoreAsync(
            reader, zone, LdapFilter.Equal(Attr.Name, name), NormalizeName(nameText), pageSize, counters,
            SecurityDescriptorRights.Owner, includeEmpty: false, cancellationToken);

    /// <summary>
    /// Every node of the zone with its owner and DACL (the security review), also those without records: their access list
    /// counts too.
    /// </summary>
    internal static IAsyncEnumerable<DnsNode> ReadWithAccessAsync(
        IDirectoryReader reader,
        DnsZone zone,
        int pageSize,
        CancellationToken cancellationToken) =>
        ReadCoreAsync(
            reader, zone, null, null, pageSize, null,
            SecurityDescriptorRights.Owner | SecurityDescriptorRights.Dacl, includeEmpty: true, cancellationToken);

    /// <summary>Trimmed, without the trailing dot; null when nothing is left.</summary>
    internal static string? NormalizeName(string? text)
    {
        var value = text?.Trim().TrimEnd('.');
        return string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>
    /// The filter on <c>name</c> that keeps every node whose full name contains <paramref name="text"/>: none when the zone
    /// part alone contains it (then every node does) or the first label is empty, else <c>name</c> contains the first
    /// label – a match that starts in the node name has its first label inside it.
    /// </summary>
    internal static string? NameFilter(DnsZone zone, string text)
    {
        if (!zone.HasFullNodeNames && ("." + zone.Name).Contains(text, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var dot = text.IndexOf('.', StringComparison.Ordinal);
        var label = dot < 0 ? text : text[..dot];
        return label.Length == 0 ? null : LdapFilter.Contains(Attr.Name, label);
    }

    private static async IAsyncEnumerable<DnsNode> ReadCoreAsync(
        IDirectoryReader reader,
        DnsZone zone,
        string? nameFilter,
        string? nameText,
        int pageSize,
        DnsNodeCounters? counters,
        SecurityDescriptorRights securityParts,
        bool includeEmpty,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var search = new DirectorySearch
        {
            BaseDn = zone.Dn,
            Scope = SearchScope.OneLevel,
            Filter = LdapFilter.And(LdapFilter.Equal(Attr.ObjectClass, DnsAttributes.DnsNodeClass), nameFilter),
            Attributes = NodeAttributes,
            PageSize = pageSize,
            ReadSecurityDescriptor = true,
            SecurityDescriptorParts = securityParts,
        };
        await foreach (var obj in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var node = ToNode(obj, zone);
            if (nameText is not null && !node.FullName.Contains(nameText, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (node.Records.Count == 0 && !node.IsTombstoned)
            {
                counters?.AddEmpty();
                if (includeEmpty)
                {
                    yield return node;
                }

                continue;
            }

            counters?.Add(node);
            yield return node;
        }
    }

    private static DnsNode ToNode(DirectoryObject obj, DnsZone zone)
    {
        var name = obj.GetString(Attr.Name) ?? obj.Dn.Name;
        var records = new List<DnsRecord>();
        var truncated = false;
        if (obj.TryGet(DnsAttributes.DnsRecord, out var values))
        {
            // A ranged answer ("dnsRecord;range=0-1499") is not the whole attribute; "…;range=0-*" is.
            truncated = values.Name.Contains(";range=", StringComparison.OrdinalIgnoreCase)
                && !values.Name.EndsWith("-*", StringComparison.Ordinal);
            foreach (var value in values)
            {
                records.Add(DnsRecordParser.Parse(value as byte[] ?? Encoding.UTF8.GetBytes((string)value)));
            }
        }

        var (owner, aces) = DnsOwner.Read(obj);
        var printable = DnsText.Printable(name);
        var fullName = zone.HasFullNodeNames
            ? (name == "@" ? "." : printable)
            : (name == "@" ? zone.Name : $"{printable}.{zone.Name}");
        return new DnsNode
        {
            Dn = obj.DistinguishedName,
            Name = printable,
            FullName = fullName,
            Records = records,
            IsTombstoned = obj.GetBoolean(DnsAttributes.DnsTombstoned) == true
                || (records.Count > 0 && records.TrueForAll(record => record.Type == DnsRecordType.Tombstone)),
            IsTruncated = truncated,
            OwnerSid = owner,
            Aces = aces,
        };
    }
}
