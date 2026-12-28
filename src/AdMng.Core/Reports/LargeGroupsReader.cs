using System.Runtime.CompilerServices;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Model;

namespace AdMng.Core.Reports;

/// <summary>
/// Every group of the domain (or of one container) with its number of direct members, streamed as the pages arrive
/// (docs/dev/p4-reports.md 3.1). The member values come with each group and are only counted; a ranged answer is counted
/// to the end with ranged retrieval. No member DN is kept and nothing is written.
/// </summary>
public static class LargeGroupsReader
{
    /// <summary>The page size cap of the group search: the member values come with each entry.</summary>
    public const int MaxPageSize = 100;

    /// <summary>The groups under <paramref name="baseDn"/>, in the order of the server (not sorted).</summary>
    /// <param name="reader">The session.</param>
    /// <param name="baseDn">The domain or a container of it.</param>
    /// <param name="primaryCounts">The primary group members, read before (<see cref="PrimaryGroupCounts.ReadAsync"/>), so that every row is complete.</param>
    /// <param name="pageSize">LDAP page size, capped at <see cref="MaxPageSize"/>.</param>
    /// <param name="cancellationToken">Stops the read: it throws and the rows returned before stay correct.</param>
    /// <exception cref="ArgumentException">Refused before any search: the base is not in the domain of the connection.</exception>
    /// <exception cref="DirectoryException">A read failed.</exception>
    public static IAsyncEnumerable<GroupSize> ReadAsync(
        IDirectoryReader reader, string baseDn, PrimaryGroupCounts primaryCounts, int pageSize, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(primaryCounts);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        ReportReads.CheckBase(reader, baseDn);
        return ReadCoreAsync(reader, baseDn, primaryCounts, Math.Min(pageSize, MaxPageSize), cancellationToken);
    }

    private static async IAsyncEnumerable<GroupSize> ReadCoreAsync(
        IDirectoryReader reader,
        string baseDn,
        PrimaryGroupCounts primaryCounts,
        int pageSize,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var search = new DirectorySearch
        {
            BaseDn = baseDn,
            Scope = SearchScope.Subtree,
            Filter = ObjectKind.Group.ToLdapFilter(),
            Attributes = [Attr.Name, Attr.SamAccountName, Attr.ObjectSid, Attr.GroupType, Attr.Member],
            PageSize = pageSize,
        };
        await foreach (var group in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await CountMemberValuesAsync(reader, group, cancellationToken).ConfigureAwait(false) is not { } values)
            {
                // Deleted while the report ran.
                continue;
            }

            var rid = primaryCounts.RidOf(group.ObjectSid);
            yield return new GroupSize
            {
                DistinguishedName = group.DistinguishedName,
                Name = group.Name,
                SamAccountName = group.GetString(Attr.SamAccountName),
                GroupType = group.GetInt32(Attr.GroupType) ?? 0,
                Rid = rid,
                MemberValues = values,
                PrimaryMembers = rid is { } primary ? primaryCounts.Of(primary) : 0,
            };
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>The number of <c>member</c> values; null when the group is gone by the time its range is read.</summary>
    private static async Task<int?> CountMemberValuesAsync(IDirectoryReader reader, DirectoryObject group, CancellationToken cancellationToken)
    {
        if (!group.TryGet(Attr.Member, out var values))
        {
            return 0;
        }

        if (!ReportReads.IsPartial(values))
        {
            return values.Count;
        }

        try
        {
            var count = 0;
            await foreach (var _ in reader.GetAllValuesAsync(group.DistinguishedName, Attr.Member, cancellationToken).ConfigureAwait(false))
            {
                count++;
            }

            return count;
        }
        catch (DirectoryException ex) when (ex.Kind == DirectoryErrorKind.NoSuchObject)
        {
            return null;
        }
    }
}
