using AdMng.Core.PrivilegedAccess;

namespace AdMng.Core.GroupSync;

/// <summary>How careful a change of the group's members has to be (docs/dev/p3-group-sync.md 8).</summary>
public enum GroupSyncPrivilegeLevel
{
    /// <summary>Not a privileged group, and in none.</summary>
    None,

    /// <summary>An elevated or a minor right: a warning.</summary>
    Sensitive,

    /// <summary>Tier 0 or high, or <c>adminCount = 1</c>: a warning, and the group's name is typed before the execution.</summary>
    Privileged,
}

/// <summary>
/// Whether the group gives privileges, itself or through a group that contains it. It holds the name of that group, so
/// <see cref="ToString"/> names the level, the catalogue id and <c>adminCount</c> only.
/// </summary>
public sealed record GroupSyncPrivilege
{
    /// <summary>No privilege.</summary>
    public static GroupSyncPrivilege None { get; } = new();

    public GroupSyncPrivilegeLevel Level { get; init; }

    /// <summary>
    /// The id of the <see cref="PrivilegedGroupCatalog"/> entry behind the level; null when there is none (only
    /// <see cref="AdminCount"/>).
    /// </summary>
    public string? CatalogId { get; init; }

    /// <summary>
    /// The name of the group that contains the target and gives the right; null when the target is that group itself, or there is
    /// no catalogue entry.
    /// </summary>
    public string? ThroughGroup { get; init; }

    /// <summary>The target has <c>adminCount = 1</c> (AdminSDHolder protects it, or once did).</summary>
    public bool AdminCount { get; init; }

    public override string ToString() => $"GroupSyncPrivilege({Level}, {CatalogId ?? "-"}, adminCount={AdminCount})";
}

/// <summary>The group whose members are synchronised. It holds directory values, so <see cref="ToString"/> names the level only.</summary>
public sealed record GroupSyncTarget
{
    public required string DistinguishedName { get; init; }

    /// <summary><c>objectGUID</c>: the group is never a wanted member of itself, whatever a list or a query says.</summary>
    public required Guid ObjectGuid { get; init; }

    public required string Name { get; init; }

    public string? LogonName { get; init; }

    public string? Sid { get; init; }

    public GroupSyncPrivilege Privilege { get; init; } = GroupSyncPrivilege.None;

    public override string ToString() => $"GroupSyncTarget({Privilege.Level})";
}
