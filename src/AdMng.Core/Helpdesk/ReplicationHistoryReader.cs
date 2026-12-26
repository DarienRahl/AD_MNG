using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;

namespace AdMng.Core.Helpdesk;

/// <summary>
/// The replication metadata of one object: when and on which DC each attribute and each linked value was last written. AD
/// keeps no old values and no author. Directory data: memory only.
/// </summary>
public sealed class ObjectReplicationHistory
{
    private readonly IReadOnlyDictionary<Guid, OriginatingDc> _resolved;

    internal ObjectReplicationHistory(
        IReadOnlyList<AttributeReplicationEntry> attributes,
        IReadOnlyList<LinkValueReplicationEntry> linkedValues,
        bool linkedValuesTruncated,
        int unreadableValues,
        IReadOnlyDictionary<Guid, OriginatingDc> resolved)
    {
        Attributes = attributes;
        LinkedValues = linkedValues;
        LinkedValuesTruncated = linkedValuesTruncated;
        UnreadableValues = unreadableValues;
        _resolved = resolved;
    }

    /// <summary>
    /// False when the DC returned no metadata at all (Samba has no XML metadata, or the account may not read it): the history
    /// is not available, which is different from an empty one. Metadata that came back but could not be read counts as
    /// returned (<see cref="UnreadableValues"/> says so).
    /// </summary>
    public bool IsAvailable => Attributes.Count > 0 || LinkedValues.Count > 0 || UnreadableValues > 0;

    /// <summary>One entry per attribute that was written.</summary>
    public IReadOnlyList<AttributeReplicationEntry> Attributes { get; }

    /// <summary>One entry per linked value (also removed ones), at most <see cref="ReplicationHistoryReader.MaxLinkedValues"/>.</summary>
    public IReadOnlyList<LinkValueReplicationEntry> LinkedValues { get; }

    /// <summary>The object has more linked values than were read.</summary>
    public bool LinkedValuesTruncated { get; }

    /// <summary>Metadata values that could not be parsed and are not shown.</summary>
    public int UnreadableValues { get; }

    /// <summary>The DC that wrote the attribute last, null when it cannot be named.</summary>
    public OriginatingDc? DcOf(AttributeReplicationEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return DcOf(entry.OriginatingDsaDn, entry.InvocationId);
    }

    /// <summary>The DC that wrote the linked value last, null when it cannot be named.</summary>
    public OriginatingDc? DcOf(LinkValueReplicationEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return DcOf(entry.OriginatingDsaDn, entry.InvocationId);
    }

    /// <summary>The counts only.</summary>
    public override string ToString() => $"ObjectReplicationHistory {{ Attributes = {Attributes.Count}, LinkedValues = {LinkedValues.Count} }}";

    private OriginatingDc? DcOf(string? dsaDn, Guid? invocationId) =>
        OriginatingDcResolver.FromDsaDn(dsaDn)
        ?? (invocationId is { } id && _resolved.TryGetValue(id, out var dc) ? dc : null);
}

/// <summary>Reads the history of one object from the window's DC.</summary>
public static class ReplicationHistoryReader
{
    /// <summary>The linked values read at most; the rest is left on the DC and said so.</summary>
    public const int MaxLinkedValues = 10_000;

    /// <summary>
    /// The attribute metadata (a base read naming the attribute), the linked value metadata (ranged retrieval) and, only for
    /// writes whose DSA DN does not name the DC, one search for the DCs by invocation ID. A search that fails leaves those
    /// DCs unnamed.
    /// </summary>
    /// <exception cref="DirectoryException">The object does not exist or the metadata cannot be read.</exception>
    public static async Task<ObjectReplicationHistory> ReadAsync(
        IDirectoryReader reader,
        string distinguishedName,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentException.ThrowIfNullOrWhiteSpace(distinguishedName);
        var target = await reader.GetAsync(distinguishedName, [AttributeReplicationMetadata.AttributeName], cancellationToken).ConfigureAwait(false)
            ?? throw new DirectoryException(DirectoryErrorKind.NoSuchObject, "The object does not exist.") { DistinguishedName = distinguishedName };
        var attributes = AttributeReplicationMetadata.ParseAll(target.GetStrings(AttributeReplicationMetadata.AttributeName), out var unreadable);

        var linked = new List<LinkValueReplicationEntry>();
        var read = 0;
        var truncated = false;
        await foreach (var value in reader.GetAllValuesAsync(distinguishedName, LinkValueReplicationMetadata.AttributeName, cancellationToken).ConfigureAwait(false))
        {
            if (read == MaxLinkedValues)
            {
                truncated = true;
                break;
            }

            read++;
            if (LinkValueReplicationMetadata.TryParse(value, out var entry))
            {
                linked.Add(entry!);
            }
            else
            {
                unreadable++;
            }
        }

        var unnamed = attributes.Select(e => (e.OriginatingDsaDn, e.InvocationId))
            .Concat(linked.Select(e => (e.OriginatingDsaDn, e.InvocationId)))
            .Where(c => c.InvocationId is not null && OriginatingDcResolver.FromDsaDn(c.OriginatingDsaDn) is null)
            .Select(c => c.InvocationId!.Value)
            .ToList();
        IReadOnlyDictionary<Guid, OriginatingDc> resolved = new Dictionary<Guid, OriginatingDc>();
        try
        {
            resolved = await OriginatingDcResolver.ResolveAsync(reader, unnamed, cancellationToken).ConfigureAwait(false);
        }
        catch (DirectoryException)
        {
            // The names of DCs are decoration: the history is shown without them.
        }

        return new ObjectReplicationHistory(attributes, linked, truncated, unreadable, resolved);
    }
}
