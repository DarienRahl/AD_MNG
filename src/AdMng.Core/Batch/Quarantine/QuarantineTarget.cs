using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.Batch.Quarantine;

/// <summary>
/// Which object can take the quarantined accounts (docs/dev/p3-inactive-wizard.md 6): an organizational unit or container of
/// the domain partition, not the domain head and not inside <c>OU=Domain Controllers</c>. The window and the planner use
/// this one rule.
/// </summary>
public static class QuarantineTarget
{
    /// <summary>The part of the rule that the DN alone decides; nothing is read.</summary>
    public static bool IsAllowedDn(string? targetDn, SessionInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        return DistinguishedName.TryParse(targetDn, out var target) && !target.IsRoot
            && DistinguishedName.TryParse(info.DefaultNamingContext, out var domain)
            && target.IsDescendantOf(domain) && target.DomainComponent.Equals(domain)
            && !IsWithin(target, info.ConfigurationNamingContext)
            && !IsWithin(target, domain.Child("OU", "Domain Controllers").ToString());
    }

    /// <summary>
    /// The whole rule: the DN, and the object is there and is an organizational unit or a container (not, say,
    /// <c>CN=Builtin</c> or <c>CN=LostAndFound</c>). The object is read only when the DN passes.
    /// </summary>
    /// <exception cref="DirectoryException">The object could not be read.</exception>
    public static async Task<bool> IsAllowedAsync(IDirectoryReader reader, string? targetDn, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (!IsAllowedDn(targetDn, reader.Info))
        {
            return false;
        }

        var found = await reader.GetAsync(targetDn!, [Attr.ObjectClass], cancellationToken).ConfigureAwait(false);
        return found?.Kind is ObjectKind.OrganizationalUnit or ObjectKind.Container;
    }

    private static bool IsWithin(DistinguishedName dn, string? containerDn) =>
        DistinguishedName.TryParse(containerDn, out var container) && !container.IsRoot
        && (dn == container || dn.IsDescendantOf(container));
}
