using AdMng.Core.ActiveDirectory;

namespace AdMng.Core.Ldap;

/// <summary>
/// The members of a group as one search filter: <c>memberOf</c> (direct, or nested with LDAP_MATCHING_RULE_IN_CHAIN) and
/// the accounts whose primary group it is (they are not listed in <c>member</c>, they point at it with <c>primaryGroupID</c>).
/// Members of other domains of the forest are not in the domain partition and are not found. The one form of this filter:
/// the account review, the computer review, the correspondence recipients and the value extraction build it here.
/// </summary>
public static class GroupMemberFilter
{
    /// <summary>The filter of the members of <paramref name="groupDn"/>.</summary>
    /// <param name="groupDn">The group.</param>
    /// <param name="groupRid">RID of the group (from its objectSid), null when unknown: primary group members are then not matched.</param>
    /// <param name="nested">
    /// True: members of nested groups too. False: the direct members only (the nested groups themselves are among them).
    /// </param>
    public static string Build(string groupDn, uint? groupRid, bool nested = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupDn);
        var memberOf = nested ? LdapFilter.InChain(Attr.MemberOf, groupDn) : LdapFilter.Equal(Attr.MemberOf, groupDn);
        return groupRid is { } rid ? LdapFilter.Or(memberOf, LdapFilter.Equal(Attr.PrimaryGroupId, rid)) : memberOf;
    }
}
