using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.PrivilegedAccess;

namespace AdMng.Core.Delegation;

/// <summary>
/// What the delegation windows treat as Tier 0 (docs/dev/p6-delegation.md 4.3 and 5.1): the domain head, the Domain
/// Controllers OU and what is in it, AdminSDHolder, domain controller accounts, objects with <c>adminCount = 1</c> and the
/// Tier 0 groups of <see cref="PrivilegedGroupCatalog"/>.
/// </summary>
public static class DelegationTier0
{
    /// <summary>The sAMAccountNames of the Tier 0 groups without a well-known SID (DnsAdmins, Exchange).</summary>
    public static IReadOnlyList<string> NamedGroups { get; } =
        [.. PrivilegedGroupCatalog.All.Where(g => g.DefaultLevel == PrivilegeLevel.Tier0).Select(g => g.SamAccountName).OfType<string>()];

    /// <summary>A Tier 0 group of the catalogue, by SID or RID, else by name.</summary>
    public static bool IsTier0Group(string? sid, string? samAccountName, DelegationDomain domain)
    {
        ArgumentNullException.ThrowIfNull(domain);
        return PrivilegedGroupCatalog.Match(sid, samAccountName, domain.DomainSid, domain.RootDomainSid)?.DefaultLevel == PrivilegeLevel.Tier0;
    }

    /// <summary>A domain controller's account (writable or read-only).</summary>
    public static bool IsDomainController(DirectoryObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        return obj.GetInt32(Attr.UserAccountControl) is { } uac
            && ((UserAccountControl)uac & (UserAccountControl.ServerTrustAccount | UserAccountControl.PartialSecretsAccount)) != 0;
    }

    /// <summary>The domain head, the Domain Controllers OU or AdminSDHolder, or an object below one of the two containers.</summary>
    public static bool IsTier0Location(string distinguishedName, DelegationDomain domain)
    {
        ArgumentNullException.ThrowIfNull(distinguishedName);
        ArgumentNullException.ThrowIfNull(domain);
        if (DistinguishedName.AreEqual(distinguishedName, domain.DomainDn))
        {
            return true;
        }

        return DistinguishedName.TryParse(distinguishedName, out var dn)
            && new[] { domain.DomainControllersDn, domain.AdminSdHolderDn }.Any(c =>
                DistinguishedName.TryParse(c, out var container) && (dn == container || dn.IsDescendantOf(container)));
    }

    /// <summary>
    /// The object is Tier 0: by its place (<see cref="IsTier0Location"/>), <c>adminCount = 1</c>, a domain controller's
    /// account or a Tier 0 group. Read objectClass, objectSid, sAMAccountName, adminCount and userAccountControl with it.
    /// </summary>
    public static bool IsTier0Object(DirectoryObject obj, DelegationDomain domain)
    {
        ArgumentNullException.ThrowIfNull(obj);
        ArgumentNullException.ThrowIfNull(domain);
        return IsTier0Location(obj.DistinguishedName, domain)
            || obj.GetInt32(Attr.AdminCount) == 1
            || IsDomainController(obj)
            || (obj.Kind == ObjectKind.Group && IsTier0Group(obj.ObjectSid, obj.GetString(Attr.SamAccountName), domain));
    }

    /// <summary>
    /// The subtree of <paramref name="targetDn"/> holds a Tier 0 object: a domain controller account, an object with
    /// <c>adminCount = 1</c>, a Tier 0 group by SID, or a member (nested) of a Tier 0 group that is found by name. One
    /// search with a size limit of 1, after one for the groups found by name.
    /// </summary>
    public static async Task<bool> HoldsTier0Async(
        IDirectoryReader reader, string targetDn, DelegationDomain domain, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(targetDn);
        ArgumentNullException.ThrowIfNull(domain);
        var filters = new List<string>
        {
            PrivilegedAccessScanner.DomainControllerFilter,
            LdapFilter.Equal(Attr.AdminCount, 1),
        };
        filters.AddRange(PrivilegedGroupCatalog.All
            .Where(g => g.DefaultLevel == PrivilegeLevel.Tier0)
            .Select(g => g.SidIn(domain.DomainSid, domain.RootDomainSid))
            .OfType<string>()
            .Select(sid => LdapFilter.Equal(Attr.ObjectSid, sid)));

        var named = new DirectorySearch
        {
            BaseDn = domain.DomainDn,
            Filter = NamedGroupFilter(),
            Attributes = [],
        };
        await foreach (var group in reader.SearchAsync(named, cancellationToken).ConfigureAwait(false))
        {
            filters.Add(LdapFilter.InChain(Attr.MemberOf, group.DistinguishedName));
        }

        var content = new DirectorySearch
        {
            BaseDn = targetDn,
            Filter = LdapFilter.Or(filters),
            Attributes = [],
            SizeLimit = 1,
        };
        await foreach (var _ in reader.SearchAsync(content, cancellationToken).ConfigureAwait(false))
        {
            return true;
        }

        return false;
    }

    /// <summary>The filter of the groups found by name.</summary>
    internal static string NamedGroupFilter() => LdapFilter.And(
        ObjectKind.Group.ToLdapFilter(),
        LdapFilter.Or(NamedGroups.Select(name => LdapFilter.Equal(Attr.SamAccountName, name))));

    /// <summary>The RID of the built-in Administrator or krbtgt of the domain.</summary>
    internal static bool IsBuiltInTier0Account(string? sid, DelegationDomain domain) =>
        domain.DomainSid is { } own && sid is not null
        && (string.Equals(sid, string.Create(CultureInfo.InvariantCulture, $"{own}-{WellKnownRids.Administrator}"), StringComparison.OrdinalIgnoreCase)
            || string.Equals(sid, string.Create(CultureInfo.InvariantCulture, $"{own}-{WellKnownRids.Krbtgt}"), StringComparison.OrdinalIgnoreCase));
}
