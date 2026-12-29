using AdMng.Core.ActiveDirectory;

namespace AdMng.Core.Helpdesk;

/// <summary>
/// One value of the constructed attribute <c>msDS-ReplValueMetaData</c>: the replication metadata of one linked value (a
/// group member, the manager) - when and on which DC it was last written, and when it was removed. AD keeps no author and no
/// old value. Directory metadata only, kept in memory.
/// </summary>
/// <param name="AttributeName">The attribute (<c>pszAttributeName</c>).</param>
/// <param name="ObjectDn">The linked object (<c>pszObjectDn</c>).</param>
/// <param name="Version">The value's version (<c>dwVersion</c>).</param>
/// <param name="LastOriginatingChange">When the last originating write happened (UTC).</param>
/// <param name="OriginatingDsaDn">The NTDS Settings object of the DC that made the write, null when not named.</param>
public sealed record LinkValueReplicationEntry(
    string AttributeName,
    string ObjectDn,
    int Version,
    DateTimeOffset LastOriginatingChange,
    string? OriginatingDsaDn)
{
    /// <summary>The invocation ID of the originating DC, null when the value does not name it.</summary>
    public Guid? InvocationId { get; init; }

    /// <summary>When the value was first added (<c>ftimeCreated</c>), null when not named.</summary>
    public DateTimeOffset? Created { get; init; }

    /// <summary>When the value was removed (<c>ftimeDeleted</c>), null when it still exists.</summary>
    public DateTimeOffset? Deleted { get; init; }

    public bool IsRemoved => Deleted is not null;

    /// <summary>The attribute name only (the linked DN is directory data).</summary>
    public override string ToString() => IsRemoved ? $"{AttributeName} (removed)" : AttributeName;
}

/// <summary>
/// Parser of <c>msDS-ReplValueMetaData</c> (one <c>&lt;DS_REPL_VALUE_META_DATA&gt;</c> XML document per linked value). The
/// binary part of a DN-binary value (<c>pbData</c>) is never read. Never throws for malformed values.
/// </summary>
public static class LinkValueReplicationMetadata
{
    /// <summary>The constructed attribute (read with ranged retrieval).</summary>
    public const string AttributeName = "msDS-ReplValueMetaData";

    /// <summary>The longest value accepted (a DN-binary value carries its data).</summary>
    public const int MaxValueLength = 256 * 1024;

    /// <summary>Parses one value; false for an empty, oversized or malformed one or one without a name, DN, version or time.</summary>
    public static bool TryParse(string? value, out LinkValueReplicationEntry? entry)
    {
        entry = null;
        if (ReplicationMetadataXml.Read(value, MaxValueLength) is not { } fields
            || ReplicationMetadataXml.Text(fields, "pszAttributeName") is not { } name
            || ReplicationMetadataXml.Text(fields, "pszObjectDn") is not { } objectDn
            || ReplicationMetadataXml.Number(fields, "dwVersion") is not { } version
            || ReplicationMetadataXml.Time(fields, "ftimeLastOriginatingChange") is not { } time)
        {
            return false;
        }

        entry = new LinkValueReplicationEntry(name, objectDn, version, time, ReplicationMetadataXml.Text(fields, "pszLastOriginatingDsaDN"))
        {
            InvocationId = ReplicationMetadataXml.InvocationId(fields),
            Created = ReplicationMetadataXml.TimeOrNever(fields, "ftimeCreated"),
            Deleted = ReplicationMetadataXml.TimeOrNever(fields, "ftimeDeleted"),
        };
        return true;
    }
}
