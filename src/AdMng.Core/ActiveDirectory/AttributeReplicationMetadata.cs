namespace AdMng.Core.ActiveDirectory;

/// <summary>
/// One value of the constructed attribute <c>msDS-ReplAttributeMetaData</c>: who wrote an attribute last (the originating
/// DC's NTDS Settings object), when and in which version. Directory metadata only, kept in memory.
/// </summary>
/// <param name="AttributeName">The attribute (<c>pszAttributeName</c>).</param>
/// <param name="Version">The attribute's version (<c>dwVersion</c>).</param>
/// <param name="LastOriginatingChange">When the last originating write happened (<c>ftimeLastOriginatingChange</c>, UTC).</param>
/// <param name="OriginatingDsaDn">The NTDS Settings object of the DC that made the write (<c>pszLastOriginatingDsaDN</c>), null
/// when the value does not name it (the DC was demoted, or the attribute was never written).</param>
public sealed record AttributeReplicationEntry(string AttributeName, int Version, DateTimeOffset LastOriginatingChange, string? OriginatingDsaDn)
{
    /// <summary>The invocation ID of the DC that made the write (<c>uuidLastOriginatingDsaInvocationID</c>), null when the value
    /// does not name it. It identifies the DC even when its NTDS Settings object is not named.</summary>
    public Guid? InvocationId { get; init; }

    /// <summary>The DN of the originating DC's server object (the parent of its NTDS Settings object), null when not known.</summary>
    public string? OriginatingServerDn => ReplicationMetadataXml.ServerDnOf(OriginatingDsaDn);

    /// <summary>The attribute name only.</summary>
    public override string ToString() => AttributeName;
}

/// <summary>
/// Parser of <c>msDS-ReplAttributeMetaData</c> (one <c>&lt;DS_REPL_ATTR_META_DATA&gt;</c> XML document per attribute), for
/// "which DC wrote lockoutTime" of the lockout source (design note e-event-logs.md 4.1) and the history of an object
/// (p5-helpdesk.md). Windows may append a NUL character and leaves <c>&amp;</c> in DNs unescaped – both are repaired before
/// parsing with a hardened <see cref="System.Xml.XmlReader"/> (no DTD, no resolver, size limit). Never throws for malformed
/// values (the Watchdog service has its own parser of the same format with the USNs it needs).
/// </summary>
public static class AttributeReplicationMetadata
{
    /// <summary>The constructed attribute (read it explicitly; it is not returned for <c>*</c>).</summary>
    public const string AttributeName = "msDS-ReplAttributeMetaData";

    /// <summary>The longest value accepted.</summary>
    public const int MaxValueLength = 64 * 1024;

    /// <summary>Parses one value; false (and null) for an empty, oversized or malformed value or one without a name, version or time.</summary>
    public static bool TryParse(string? value, out AttributeReplicationEntry? entry)
    {
        entry = null;
        if (ReplicationMetadataXml.Read(value, MaxValueLength) is not { } fields
            || ReplicationMetadataXml.Text(fields, "pszAttributeName") is not { } name
            || ReplicationMetadataXml.Number(fields, "dwVersion") is not { } version
            || ReplicationMetadataXml.Time(fields, "ftimeLastOriginatingChange") is not { } time)
        {
            return false;
        }

        entry = new AttributeReplicationEntry(name, version, time, ReplicationMetadataXml.Text(fields, "pszLastOriginatingDsaDN"))
        {
            InvocationId = ReplicationMetadataXml.InvocationId(fields),
        };
        return true;
    }

    /// <summary>The entries of every value that parses, in the order given; <paramref name="rejected"/> counts the others.</summary>
    public static IReadOnlyList<AttributeReplicationEntry> ParseAll(IEnumerable<string> values, out int rejected)
    {
        ArgumentNullException.ThrowIfNull(values);
        rejected = 0;
        var entries = new List<AttributeReplicationEntry>();
        foreach (var value in values)
        {
            if (TryParse(value, out var entry))
            {
                entries.Add(entry!);
            }
            else
            {
                rejected++;
            }
        }

        return entries;
    }

    /// <summary>The entry of <paramref name="attribute"/> (case-insensitive) among <paramref name="values"/>, null when none parses.</summary>
    public static AttributeReplicationEntry? Find(IEnumerable<string> values, string attribute)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentException.ThrowIfNullOrWhiteSpace(attribute);
        foreach (var value in values)
        {
            if (TryParse(value, out var entry) && string.Equals(entry!.AttributeName, attribute, StringComparison.OrdinalIgnoreCase))
            {
                return entry;
            }
        }

        return null;
    }
}
