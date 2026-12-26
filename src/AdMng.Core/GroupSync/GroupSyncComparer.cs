using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.PasteList;
using Dn = AdMng.Core.Ldap.DistinguishedName;

namespace AdMng.Core.GroupSync;

/// <summary>Whether members may be removed (docs/dev/p3-group-sync.md 7).</summary>
public enum GroupSyncRemovalState
{
    /// <summary>The source is incomplete or gave no object: nothing is removed. Adding still works.</summary>
    Blocked,

    /// <summary>Something of the source is unresolved or was left out: the operator has to acknowledge it.</summary>
    NeedsAcknowledgement,

    Available,
}

/// <summary>
/// The difference between the current members and the wanted ones, made by <see cref="GroupSyncComparer"/> only, so that a
/// member that must not be removed is never among <see cref="Remove"/>. It holds directory values, so <see cref="ToString"/>
/// counts only.
/// </summary>
public sealed class GroupSyncComparison
{
    internal GroupSyncComparison(
        GroupSyncTarget target,
        IReadOnlyList<BasketItem> add,
        IReadOnlyList<GroupSyncMember> keep,
        IReadOnlyList<GroupSyncMember> remove,
        IReadOnlyList<GroupSyncMember> leftAlone,
        GroupSyncGaps gaps,
        GroupSyncRemovalState removal,
        bool removesAllOfChosenTypes)
    {
        Target = target;
        Add = add;
        Keep = keep;
        Remove = remove;
        LeftAlone = leftAlone;
        Gaps = gaps;
        Removal = removal;
        RemovesAllOfChosenTypes = removesAllOfChosenTypes;
    }

    /// <summary>The group.</summary>
    public GroupSyncTarget Target { get; }

    /// <summary>Wanted and not a member.</summary>
    public IReadOnlyList<BasketItem> Add { get; }

    /// <summary>Wanted and a member, direct or through its primary group.</summary>
    public IReadOnlyList<GroupSyncMember> Keep { get; }

    /// <summary>Direct members that are not wanted and have no reason to stay.</summary>
    public IReadOnlyList<GroupSyncMember> Remove { get; }

    /// <summary>Members that are not wanted but are never removed, each with its <see cref="GroupSyncMember.KeepReason"/>.</summary>
    public IReadOnlyList<GroupSyncMember> LeftAlone { get; }

    public GroupSyncGaps Gaps { get; }

    public GroupSyncRemovalState Removal { get; }

    /// <summary>
    /// The removals take out every member of the chosen types the group has (the execution then asks for the group's name).
    /// </summary>
    public bool RemovesAllOfChosenTypes { get; }

    public override string ToString() =>
        $"GroupSyncComparison(add {Add.Count}, keep {Keep.Count}, remove {Remove.Count}, leave {LeftAlone.Count}, {Removal})";
}

/// <summary>Compares the current members of a group with the wanted ones (docs/dev/p3-group-sync.md 6 and 7). Pure.</summary>
public static class GroupSyncComparer
{
    /// <summary>
    /// The difference. An object is a current member when its <c>objectGUID</c> is that of a member or its DN is a member's. The
    /// group itself is never wanted.
    /// </summary>
    /// <param name="target">The group.</param>
    /// <param name="members">Its current members (<see cref="GroupSyncReader.ReadMembersAsync"/>).</param>
    /// <param name="desired">The wanted members.</param>
    /// <param name="types">The object types of the source: members of other types are never removed.</param>
    /// <param name="info">The session: the signed-in account is never removed.</param>
    /// <exception cref="ArgumentException">No object type, or an unknown one.</exception>
    public static GroupSyncComparison Compare(
        GroupSyncTarget target,
        IReadOnlyList<GroupSyncMember> members,
        GroupSyncDesired desired,
        ExtractionObjectTypes types,
        SessionInfo info)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(desired);
        ArgumentNullException.ThrowIfNull(info);
        if (types == ExtractionObjectTypes.None || (types & ~ListLookupOptions.AllTypes) != 0)
        {
            throw new ArgumentException("At least one known object type is required.", nameof(types));
        }

        var targetKey = Dn.KeyOf(target.DistinguishedName);
        var wanted = desired.Wanted.Where(w => w.Id != target.ObjectGuid && Dn.KeyOf(w.DistinguishedName) != targetKey).ToList();
        var wantedById = wanted.ToDictionary(w => w.Id);
        var wantedByDn = new Dictionary<string, BasketItem>(StringComparer.Ordinal);
        foreach (var item in wanted)
        {
            wantedByDn.TryAdd(Dn.KeyOf(item.DistinguishedName), item);
        }

        var undecidedIds = desired.Undecided.Select(u => u.Id).ToHashSet();
        var undecidedDns = desired.Undecided.Select(u => Dn.KeyOf(u.DistinguishedName)).ToHashSet(StringComparer.Ordinal);
        var presentIds = new HashSet<Guid>();
        var presentDns = new HashSet<string>(StringComparer.Ordinal);
        var keep = new List<GroupSyncMember>();
        var remove = new List<GroupSyncMember>();
        var leftAlone = new List<GroupSyncMember>();
        foreach (var member in members)
        {
            var key = Dn.KeyOf(member.DistinguishedName);
            presentDns.Add(key);
            BasketItem? match = null;
            if (member.Item is { } read)
            {
                presentIds.Add(read.Id);
                wantedById.TryGetValue(read.Id, out match);
            }

            match ??= wantedByDn.GetValueOrDefault(key);
            if (match is not null)
            {
                keep.Add(member with { Item = member.Item ?? match, KeepReason = null });
                continue;
            }

            var reason = ReasonToKeep(member, types, undecidedIds.Contains(member.Item?.Id ?? Guid.Empty) || undecidedDns.Contains(key), info);
            (reason is null ? remove : leftAlone).Add(member with { KeepReason = reason });
        }

        var add = wanted.Where(w => !presentIds.Contains(w.Id) && !presentDns.Contains(Dn.KeyOf(w.DistinguishedName))).ToList();
        var state = !desired.IsComplete || wanted.Count == 0 ? GroupSyncRemovalState.Blocked
            : desired.Gaps.Any ? GroupSyncRemovalState.NeedsAcknowledgement
            : GroupSyncRemovalState.Available;
        var removesAll = remove.Count > 0 && !keep.Concat(leftAlone).Any(m => m.Item is { } item && (item.ObjectType & types) != 0);
        return new GroupSyncComparison(target, add, keep, remove, leftAlone, desired.Gaps, state, removesAll);
    }

    /// <summary>Why a member that is not wanted is left alone; null when it can be removed.</summary>
    private static GroupSyncKeepReason? ReasonToKeep(GroupSyncMember member, ExtractionObjectTypes types, bool undecided, SessionInfo info)
    {
        if (member.ThroughPrimaryGroup)
        {
            return GroupSyncKeepReason.PrimaryGroup;
        }

        if (member.KeepReason is GroupSyncKeepReason.PrimaryGroup or GroupSyncKeepReason.OtherDomain
            or GroupSyncKeepReason.ForeignSecurityPrincipal or GroupSyncKeepReason.Unreadable)
        {
            return member.KeepReason;
        }

        if (member.Item is not { } item)
        {
            return GroupSyncKeepReason.Unreadable;
        }

        if ((item.ObjectType & types) == 0)
        {
            return GroupSyncKeepReason.TypeNotSelected;
        }

        if (member.KeepReason == GroupSyncKeepReason.Protected || IsSignedIn(member, info))
        {
            return GroupSyncKeepReason.Protected;
        }

        return undecided ? GroupSyncKeepReason.AmbiguousCandidate : null;
    }

    /// <summary>The member is the account the session is bound as: by its DN, else by the bound identity.</summary>
    private static bool IsSignedIn(GroupSyncMember member, SessionInfo info)
    {
        if (!string.IsNullOrEmpty(info.BoundUserDn))
        {
            return Dn.AreEqual(info.BoundUserDn, member.DistinguishedName);
        }

        // "DOMAIN\logon" or a user principal name, when the DN of the account was not resolved.
        var identity = info.BoundIdentity;
        var slash = identity.IndexOf('\\', StringComparison.Ordinal);
        return slash >= 0
            ? identity.AsSpan(0, slash).Equals(info.DomainNetBiosName, StringComparison.OrdinalIgnoreCase)
                && string.Equals(member.Item?.LogonName, identity[(slash + 1)..], StringComparison.OrdinalIgnoreCase)
            : string.Equals(member.Item?.Upn, identity, StringComparison.OrdinalIgnoreCase);
    }
}
