using AdMng.Core.ActiveDirectory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.PrivilegedAccess;

/// <summary>
/// The searches that tell which accounts are privileged: the protected and high groups of the domain by SID, and the
/// accounts that hold <c>adminCount = 1</c> or are (nested) members of one of them. One form of these filters, used by the
/// account review (U2) and the inactive accounts wizard (docs/dev/p3-inactive-wizard.md 3).
/// </summary>
public static class PrivilegedMemberFilters
{
    /// <summary>
    /// Well-known SIDs of the protected built-in groups (AdminSDHolder): Administrators and the operators - from the
    /// catalogue shared with the "Uprawnienia" tab (U4) and Sternik Watchdog.
    /// </summary>
    public static IReadOnlyList<string> BuiltinProtectedGroupSids { get; } =
        [.. PrivilegedGroupCatalog.ProtectedOrHigh.Where(g => g.BuiltinSid is not null).Select(g => g.BuiltinSid!)];

    /// <summary>RIDs of the protected and Tier 0 / high groups of the domain (Domain Admins … Enterprise Key Admins).</summary>
    public static IReadOnlyList<uint> ProtectedGroupRids { get; } =
        [.. PrivilegedGroupCatalog.ProtectedOrHigh.Where(g => g.Rid is not null).Select(g => g.Rid!.Value)];

    /// <summary>The protected groups by objectSid (needs the domain SID for the domain groups).</summary>
    public static string ProtectedGroupsFilter(string? domainSid)
    {
        var sids = BuiltinProtectedGroupSids.ToList();
        if (!string.IsNullOrWhiteSpace(domainSid) && domainSid.StartsWith("S-1-5-21-", StringComparison.OrdinalIgnoreCase))
        {
            sids.AddRange(ProtectedGroupRids.Select(rid => $"{domainSid}-{rid}"));
        }

        return LdapFilter.And(ObjectKind.Group.ToLdapFilter(), LdapFilter.Or(sids.Select(s => LdapFilter.Equal(Attr.ObjectSid, s))));
    }

    /// <summary>
    /// The groups nested (at any depth) in one of the groups. Their RIDs belong to <see cref="PrivilegedFilter"/>: an account
    /// whose primary group is one of them is a member without appearing in <c>memberOf</c>.
    /// </summary>
    /// <exception cref="ArgumentException">No group was given.</exception>
    public static string NestedGroupsFilter(IEnumerable<string> protectedGroupDns)
    {
        ArgumentNullException.ThrowIfNull(protectedGroupDns);
        return LdapFilter.And(
            ObjectKind.Group.ToLdapFilter(),
            LdapFilter.Or(protectedGroupDns.Select(dn => LdapFilter.InChain(Attr.MemberOf, dn))));
    }

    /// <summary>adminCount = 1 or a nested member (LDAP_MATCHING_RULE_IN_CHAIN on memberOf) of one of the groups.</summary>
    /// <param name="protectedGroupDns">The groups (<see cref="ProtectedGroupsFilter"/>).</param>
    /// <param name="primaryGroupRids">
    /// RIDs matched against <c>primaryGroupID</c> too (the primary group is not listed in <c>memberOf</c>); null or empty =
    /// not asked for.
    /// </param>
    public static string PrivilegedFilter(IEnumerable<string> protectedGroupDns, IEnumerable<uint>? primaryGroupRids = null)
    {
        ArgumentNullException.ThrowIfNull(protectedGroupDns);
        return LdapFilter.Or(
        [
            LdapFilter.Equal(Attr.AdminCount, 1),
            .. protectedGroupDns.Select(dn => LdapFilter.InChain(Attr.MemberOf, dn)),
            .. (primaryGroupRids ?? []).Distinct().Select(rid => LdapFilter.Equal(Attr.PrimaryGroupId, rid)),
        ]);
    }
}
