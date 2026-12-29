using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.PrivilegedAccess;

namespace AdMng.Core.Batch.Copying;

/// <summary>The groups of one account as <see cref="GroupMembershipReader"/> read them (memory only).</summary>
/// <param name="Groups">The direct memberships (<c>memberOf</c>) without Domain Users and the primary group, by name.</param>
/// <param name="Primary">The primary group; null when it could not be read.</param>
/// <param name="DomainUsers">The domain's Domain Users; null when it could not be read.</param>
/// <param name="IsDomainUsersMember">The account is a member of Domain Users by <c>memberOf</c> (its primary group is another one).</param>
/// <param name="Unread">Memberships that could not be read (another domain, no right).</param>
internal sealed record GroupMemberships(
    IReadOnlyList<UserCopyGroup> Groups, UserCopyGroup? Primary, UserCopyGroup? DomainUsers, bool IsDomainUsersMember, int Unread)
{
    public override string ToString() => $"Memberships ({Groups.Count} groups, {Unread} unread)";
}

/// <summary>
/// The groups of one account, for <em>copy user</em> and <em>copy memberships</em>: the ranged <c>memberOf</c>, the groups
/// in batches (by DN) and the primary group and Domain Users by SID. Privileged groups are those of the
/// <see cref="PrivilegedGroupCatalog"/> or <c>adminCount = 1</c>. Stateless.
/// </summary>
internal static class GroupMembershipReader
{
    private static readonly string[] GroupAttributes = [Attr.Name, Attr.SamAccountName, Attr.ObjectSid, Attr.GroupType, Attr.AdminCount];

    /// <param name="reader">The session.</param>
    /// <param name="account">The account, read with <c>objectSid</c> and <c>primaryGroupID</c>.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <exception cref="DirectoryException">A read failed.</exception>
    public static async Task<GroupMemberships> ReadAsync(IDirectoryReader reader, DirectoryObject account, CancellationToken cancellationToken)
    {
        var memberOf = new List<string>();
        await foreach (var dn in reader.GetAllValuesAsync(account.DistinguishedName, Attr.MemberOf, cancellationToken).ConfigureAwait(false))
        {
            memberOf.Add(dn);
        }

        var domainSid = DomainSidOf(account.ObjectSid);
        var primaryRid = account.GetInt64(Attr.PrimaryGroupId) is { } rid and > 0 and <= uint.MaxValue ? (uint?)rid : null;
        var domainUsers = domainSid is null ? null : await FindBySidAsync(reader, domainSid, WellKnownRids.DomainUsers, cancellationToken).ConfigureAwait(false);
        var primary = primaryRid == WellKnownRids.DomainUsers
            ? domainUsers
            : domainSid is null || primaryRid is not { } other
                ? null
                : await FindBySidAsync(reader, domainSid, other, cancellationToken).ConfigureAwait(false);

        var isMember = domainUsers is not null && memberOf.Any(m => Ldap.DistinguishedName.AreEqual(m, domainUsers.DistinguishedName));
        var wanted = memberOf
            .Where(m => !IsSame(m, domainUsers?.DistinguishedName) && !IsSame(m, primary?.DistinguishedName))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var groups = new List<UserCopyGroup>();
        foreach (var chunk in wanted.Chunk(DistinguishedNameBatch.Size))
        {
            await foreach (var group in reader.SearchAsync(DistinguishedNameBatch.Search(reader, chunk, GroupAttributes), cancellationToken).ConfigureAwait(false))
            {
                groups.Add(ToGroup(group, domainSid));
            }
        }

        var unread = wanted.Count - groups.Count;
        groups.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
        return new GroupMemberships(groups, primary is null ? null : primary with { IsPrimary = true }, domainUsers, isMember, unread);
    }

    /// <summary>The domain part of an account's SID; null without one.</summary>
    public static string? DomainSidOf(string? sid) => sid is not null && sid.LastIndexOf('-') is var dash and > 0 ? sid[..dash] : null;

    private static async Task<UserCopyGroup?> FindBySidAsync(IDirectoryReader reader, string domainSid, uint rid, CancellationToken cancellationToken)
    {
        var search = new DirectorySearch
        {
            BaseDn = reader.Info.DefaultNamingContext,
            Scope = SearchScope.Subtree,
            Filter = LdapFilter.EqualBinary(Attr.ObjectSid, AdConvert.SidToBytes(string.Create(CultureInfo.InvariantCulture, $"{domainSid}-{rid}"))),
            Attributes = GroupAttributes,
        };
        await foreach (var group in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            return ToGroup(group, domainSid);
        }

        return null;
    }

    private static UserCopyGroup ToGroup(DirectoryObject entry, string? domainSid)
    {
        var sam = entry.GetString(Attr.SamAccountName);
        var sid = entry.ObjectSid;
        return new UserCopyGroup
        {
            DistinguishedName = entry.DistinguishedName,
            Name = sam ?? entry.Dn.Name,
            Sid = sid,
            IsPrivileged = PrivilegedGroupCatalog.Match(sid, sam, domainSid, rootDomainSid: null) is not null || entry.GetInt32(Attr.AdminCount) == 1,
        };
    }

    private static bool IsSame(string dn, string? other) => other is not null && Ldap.DistinguishedName.AreEqual(dn, other);
}
