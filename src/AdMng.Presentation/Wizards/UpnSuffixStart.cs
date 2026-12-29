using AdMng.Core.Directory;
using AdMng.Core.Extraction;

namespace AdMng.Presentation.Wizards;

/// <summary>
/// How the UPN suffix change is opened (docs/dev/p3-wizards.md 4, 9): where the accounts come from. The source holds DNs,
/// which live only here and in the window. Users and inetOrgPerson only.
/// </summary>
public sealed record UpnSuffixStart
{
    public UpnSuffixStart(ExtractionSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        Source = source;
    }

    public ExtractionSource Source { get; }

    /// <summary>The selected objects of a list; other kinds are left out.</summary>
    public static UpnSuffixStart ForSelection(IEnumerable<string> distinguishedNames) =>
        new(new ExtractionSource.Objects(distinguishedNames));

    /// <summary>The accounts of a container, with all sub-OUs unless asked otherwise.</summary>
    public static UpnSuffixStart ForContainer(string containerDn, SearchScope scope = SearchScope.Subtree)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(containerDn);
        return new(new ExtractionSource.Query(containerDn, scope));
    }

    /// <summary>The members of a group, of nested groups too unless asked otherwise.</summary>
    public static UpnSuffixStart ForGroup(string groupDn, bool nested = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupDn);
        return new(new ExtractionSource.GroupMembers(groupDn, nested));
    }

    /// <summary>The kind of source and a count; no DN.</summary>
    public override string ToString() => $"UpnSuffixStart({Source})";
}
