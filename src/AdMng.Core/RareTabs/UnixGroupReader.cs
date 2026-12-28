using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.RareTabs;

/// <summary>A group and its <c>gidNumber</c> (null when it has none).</summary>
public sealed record UnixGroup(string DistinguishedName, string Name, int? GidNumber)
{
    /// <summary>Names and DNs are not printed.</summary>
    public override string ToString() => $"{nameof(UnixGroup)} {{ GidNumber = {GidNumber} }}";
}

/// <summary>
/// The group reads of the UNIX Attributes tab (docs/dev/p6-aduc-tabs.md 3.2), all from the session's DC and its domain.
/// </summary>
public static class UnixGroupReader
{
    /// <summary>The most groups <see cref="FindByGidAsync"/> returns (a GID is normally held by one).</summary>
    public const int MaxGroupsByGid = 10;

    private static readonly string[] Attributes = [Attr.Name, Attr.GidNumber];

    /// <summary>The groups whose <c>gidNumber</c> is <paramref name="gidNumber"/> (at most <see cref="MaxGroupsByGid"/>), by name.</summary>
    public static async Task<IReadOnlyList<UnixGroup>> FindByGidAsync(IDirectoryReader reader, int gidNumber, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var search = new DirectorySearch
        {
            BaseDn = reader.Info.DefaultNamingContext,
            Filter = LdapFilter.And(LdapFilter.Equal(Attr.ObjectCategory, ObjectClasses.Group), LdapFilter.Equal(Attr.GidNumber, gidNumber)),
            Attributes = Attributes,
            SizeLimit = MaxGroupsByGid,
            PageSize = MaxGroupsByGid,
        };
        var groups = new List<UnixGroup>();
        await foreach (var found in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            groups.Add(From(found));
        }

        return Sorted(groups);
    }

    /// <summary>The group picked by the operator (its GID is null when it has none), or null when it does not exist.</summary>
    public static async Task<UnixGroup?> ReadAsync(IDirectoryReader reader, string groupDn, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentException.ThrowIfNullOrWhiteSpace(groupDn);
        var group = await reader.GetAsync(groupDn, Attributes, cancellationToken).ConfigureAwait(false);
        return group is null ? null : From(group);
    }

    /// <summary>
    /// The groups of <paramref name="groupDns"/> (an account's <c>memberOf</c>) that have a GID, by name. Read in batches of
    /// <see cref="DistinguishedNameBatch.Size"/>; DNs of other domains are not found.
    /// </summary>
    public static async Task<IReadOnlyList<UnixGroup>> ReadWithGidAsync(IDirectoryReader reader, IEnumerable<string> groupDns, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(groupDns);
        var groups = new List<UnixGroup>();
        foreach (var chunk in groupDns.Chunk(DistinguishedNameBatch.Size))
        {
            var search = DistinguishedNameBatch.Search(reader, chunk, Attributes);
            await foreach (var found in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
            {
                if (From(found) is { GidNumber: not null } group)
                {
                    groups.Add(group);
                }
            }
        }

        return Sorted(groups);
    }

    private static UnixGroup From(DirectoryObject group) => new(group.DistinguishedName, group.Name, group.GetInt32(Attr.GidNumber));

    private static IReadOnlyList<UnixGroup> Sorted(IEnumerable<UnixGroup> groups) =>
        [.. groups.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)];
}
