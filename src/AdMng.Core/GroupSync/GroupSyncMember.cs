using AdMng.Core.PasteList;

namespace AdMng.Core.GroupSync;

/// <summary>
/// Why a member that is not wanted is left in the group: it is never removed (docs/dev/p3-group-sync.md 6). The order is the
/// order of precedence, the first that applies is given.
/// </summary>
public enum GroupSyncKeepReason
{
    /// <summary>A member through its primary group: it is not listed in <c>member</c>.</summary>
    PrimaryGroup,

    /// <summary>A DN of another domain.</summary>
    OtherDomain,

    ForeignSecurityPrincipal,

    /// <summary>A member of the group that could not be read.</summary>
    Unreadable,

    /// <summary>Its object type is not among the chosen types, so it was not asked for.</summary>
    TypeNotSelected,

    /// <summary>
    /// A critical system object, the built-in Administrator or krbtgt, a domain controller's account or the signed-in account.
    /// </summary>
    Protected,

    /// <summary>A candidate of an ambiguous entry of the list that the operator has not decided.</summary>
    AmbiguousCandidate,
}

/// <summary>
/// One current member of the group. It holds directory values, so <see cref="ToString"/> names the kind and the reason only.
/// </summary>
public sealed record GroupSyncMember
{
    public required string DistinguishedName { get; init; }

    /// <summary>What was read of the object; null when it was not (another domain, unreadable).</summary>
    public BasketItem? Item { get; init; }

    /// <summary>A member through its primary group.</summary>
    public bool ThroughPrimaryGroup { get; init; }

    /// <summary>
    /// As read by <see cref="GroupSyncReader"/>: the reason that holds whatever is wanted
    /// (<see cref="GroupSyncKeepReason.PrimaryGroup"/>, <see cref="GroupSyncKeepReason.OtherDomain"/>,
    /// <see cref="GroupSyncKeepReason.ForeignSecurityPrincipal"/>, <see cref="GroupSyncKeepReason.Unreadable"/>,
    /// <see cref="GroupSyncKeepReason.Protected"/>) or null. In a <see cref="GroupSyncComparison"/>: the reason of a member that
    /// is left alone, null on a member that stays because it is wanted or that is removed.
    /// </summary>
    public GroupSyncKeepReason? KeepReason { get; init; }

    public override string ToString() => $"GroupSyncMember({Item?.Kind.ToString() ?? "unread"}, {KeepReason?.ToString() ?? "-"})";
}
