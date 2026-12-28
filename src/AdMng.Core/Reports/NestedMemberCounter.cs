using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.PasteList;

namespace AdMng.Core.Reports;

/// <summary>The nested members of one group per kind. <paramref name="Other"/> is any other object (a foreign security principal).</summary>
public sealed record NestedMemberCounts(int Users, int Computers, int Groups, int Contacts, int Other)
{
    public int Total => Users + Computers + Groups + Contacts + Other;
}

/// <summary>
/// Counts the members of one group through all its nested groups, including the accounts whose primary group is the group
/// or one of the nested groups (docs/dev/p4-reports.md 3.1). Objects of other domains of the forest are not in the domain
/// partition and are not counted.
/// </summary>
public static class NestedMemberCounter
{
    /// <summary>The nested member counts of <paramref name="group"/>; the group itself is not counted (a cycle would reach it).</summary>
    /// <param name="reader">The session.</param>
    /// <param name="group">A group of the <see cref="LargeGroupsReader"/>.</param>
    /// <param name="primaryCounts">The primary group members of the domain.</param>
    /// <param name="pageSize">LDAP page size.</param>
    /// <param name="cancellationToken">Stops the read; there is no result then.</param>
    /// <exception cref="DirectoryException">A read failed.</exception>
    public static async Task<NestedMemberCounts> CountAsync(
        IDirectoryReader reader, GroupSize group, PrimaryGroupCounts primaryCounts, int pageSize, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(primaryCounts);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        var domain = reader.Info.DefaultNamingContext;
        var inChain = LdapFilter.InChain(Attr.MemberOf, group.DistinguishedName);

        // The primary groups that matter: this group and its nested groups, and only those that are somebody's primary group.
        var rids = new SortedSet<uint>();
        AddRid(group.Rid);
        var nested = new DirectorySearch
        {
            BaseDn = domain,
            Scope = SearchScope.Subtree,
            Filter = LdapFilter.And(ObjectKind.Group.ToLdapFilter(), inChain),
            Attributes = [Attr.ObjectSid],
            PageSize = pageSize,
        };
        await foreach (var inner in reader.SearchAsync(nested, cancellationToken).ConfigureAwait(false))
        {
            AddRid(primaryCounts.RidOf(inner.ObjectSid));
        }

        var members = new DirectorySearch
        {
            BaseDn = domain,
            Scope = SearchScope.Subtree,
            Filter = LdapFilter.Or(rids.Select(r => LdapFilter.Equal(Attr.PrimaryGroupId, r)).Prepend(inChain)),
            Attributes = [Attr.ObjectClass],
            PageSize = pageSize,
        };
        var self = DistinguishedName.KeyOf(group.DistinguishedName);
        var tally = default(ObjectTally);
        var other = 0;
        await foreach (var member in reader.SearchAsync(members, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (DistinguishedName.KeyOf(member.DistinguishedName) == self)
            {
                continue;
            }

            var type = BasketItem.TypeOf(member.Kind);
            if (type == ExtractionObjectTypes.None)
            {
                other++;
            }
            else
            {
                tally = tally.With(type);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new NestedMemberCounts(tally.Users, tally.Computers, tally.Groups, tally.Contacts, other);

        void AddRid(uint? rid)
        {
            if (rid is { } value && primaryCounts.Of(value) > 0)
            {
                rids.Add(value);
            }
        }
    }
}
