using AdMng.Core.ActiveDirectory;

namespace AdMng.Core.Comparison;

/// <summary>The groups of the checklist of the OU comparison (docs/dev/p4-compare.md 3.3).</summary>
public enum OuComparisonAttributeGroup
{
    /// <summary>Account and group options.</summary>
    AccountOptions,

    /// <summary>Memberships (<c>memberOf</c>, the primary group, the members of a group).</summary>
    Memberships,

    /// <summary>Description and organisation.</summary>
    Organization,

    /// <summary>Profile and logon script.</summary>
    Profile,
}

/// <summary>One attribute of the checklist of the OU comparison.</summary>
/// <param name="Name">LDAP display name.</param>
/// <param name="Group">The group it is listed under.</param>
/// <param name="IsDefault">Checked until the operator chooses otherwise.</param>
public sealed record OuComparisonAttribute(string Name, OuComparisonAttributeGroup Group, bool IsDefault);

/// <summary>
/// The fixed checklist of attributes that the comparison of two OUs can look at, and the only ones it reads besides
/// <c>objectClass</c> (none of them is secret). The settings remember the checked ones by name.
/// </summary>
public static class OuComparisonAttributes
{
    /// <summary>The whole list, group by group, in the order of the checklist.</summary>
    public static IReadOnlyList<OuComparisonAttribute> All { get; } =
    [
        .. Of(OuComparisonAttributeGroup.AccountOptions, true,
            Attr.UserAccountControl, Attr.AccountExpires, Attr.UserWorkstations, Attr.GroupType),
        .. Of(OuComparisonAttributeGroup.Memberships, true, Attr.MemberOf, Attr.PrimaryGroupId, Attr.Member),
        .. Of(OuComparisonAttributeGroup.Organization, true,
            Attr.Description, Attr.DisplayName, Attr.Title, Attr.Department, Attr.Company, Attr.Office, Attr.Manager, Attr.ManagedBy),
        .. Of(OuComparisonAttributeGroup.Profile, false, Attr.ScriptPath, Attr.ProfilePath, Attr.HomeDirectory, Attr.HomeDrive),
    ];

    /// <summary>The names checked at first, in the order of <see cref="All"/>.</summary>
    public static IReadOnlyList<string> Defaults { get; } = [.. All.Where(a => a.IsDefault).Select(a => a.Name)];

    /// <summary>True for a name of the list, in any letter case.</summary>
    public static bool IsKnown(string? name) => All.Any(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The known names among <paramref name="names"/> (a remembered choice), each once, spelled and ordered as in
    /// <see cref="All"/>; unknown names are dropped.
    /// </summary>
    public static IReadOnlyList<string> Normalize(IEnumerable<string?> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        var chosen = new HashSet<string>(names.Where(n => n is not null).Select(n => n!), StringComparer.OrdinalIgnoreCase);
        return [.. All.Where(a => chosen.Contains(a.Name)).Select(a => a.Name)];
    }

    private static IEnumerable<OuComparisonAttribute> Of(OuComparisonAttributeGroup group, bool isDefault, params string[] names) =>
        names.Select(n => new OuComparisonAttribute(n, group, isDefault));
}
