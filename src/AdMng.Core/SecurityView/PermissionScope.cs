using AdMng.Core.Security;

namespace AdMng.Core.SecurityView;

/// <summary>Which objects below the object an entry applies to.</summary>
public enum PermissionDescendants
{
    /// <summary>None of them.</summary>
    None,

    /// <summary>The direct children only (CONTAINER_INHERIT with NO_PROPAGATE_INHERIT).</summary>
    Children,

    /// <summary>The whole subtree (CONTAINER_INHERIT).</summary>
    All,
}

/// <summary>
/// What an entry applies to (docs/dev/p5-security-view.md section 3), a pure function of its flags and inherited object type.
/// OBJECT_INHERIT means nothing in Active Directory and is ignored.
/// </summary>
/// <param name="ThisObject">The entry applies to the object itself (it is not INHERIT_ONLY).</param>
/// <param name="Descendants">Which objects below it (CONTAINER_INHERIT and NO_PROPAGATE_INHERIT).</param>
/// <param name="ClassType">The class (schemaIDGUID) the descendants are restricted to; null without one or without descendants.</param>
public readonly record struct PermissionScope(bool ThisObject, PermissionDescendants Descendants, Guid? ClassType)
{
    /// <summary>The entry applies to no object at all (INHERIT_ONLY without CONTAINER_INHERIT).</summary>
    public bool AppliesToNothing => !ThisObject && Descendants == PermissionDescendants.None;

    /// <summary>The scope of an entry with these flags and this inherited object type.</summary>
    public static PermissionScope Of(byte flags, Guid? inheritedObjectType)
    {
        var descendants = (flags & SecurityDescriptorAce.ContainerInheritFlag) == 0
            ? PermissionDescendants.None
            : (flags & SecurityDescriptorAce.NoPropagateInheritFlag) != 0 ? PermissionDescendants.Children : PermissionDescendants.All;
        return new PermissionScope(
            (flags & SecurityDescriptorAce.InheritOnlyFlag) == 0,
            descendants,
            descendants == PermissionDescendants.None ? null : inheritedObjectType);
    }

    /// <summary>The scope of an ACE.</summary>
    public static PermissionScope Of(SecurityDescriptorAce ace)
    {
        ArgumentNullException.ThrowIfNull(ace);
        return Of(ace.Flags, ace.InheritedObjectType);
    }
}
