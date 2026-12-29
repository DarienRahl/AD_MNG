using AdMng.Core.Batch.Copying;
using AdMng.Core.Model;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Wizards;

// The rows of the "copy memberships" window (docs/dev/p3-wizards.md 9). They hold directory values in memory only (rule 1);
// every ToString prints flags only.

/// <summary>An account to add to the groups.</summary>
public sealed partial class MembershipTargetRow : ObservableObject
{
    internal MembershipTargetRow(MembershipTarget target)
    {
        Target = target;
        Path = Core.Ldap.DistinguishedName.TryParse(target.DistinguishedName, out var dn) && dn.Parent is { } parent
            ? AddressResolver.ToDisplayPath(parent.ToString())
            : string.Empty;
        Name = target.Name.Length > 0 ? target.Name : dn.IsRoot ? target.DistinguishedName : dn.Leaf.Value;
    }

    /// <summary>The account as read.</summary>
    internal MembershipTarget Target { get; }

    public string DistinguishedName => Target.DistinguishedName;

    public string Name { get; }

    public string? SamAccountName => Target.SamAccountName;

    /// <summary>The container ("contoso.test/Firma/IT").</summary>
    public string Path { get; }

    public ObjectKind Kind => Target.Kind;

    /// <summary>The account can get memberships.</summary>
    public bool CanReceive => Target.CanReceive;

    /// <summary>"User", "Computer".</summary>
    [ObservableProperty]
    public partial string KindText { get; private set; } = string.Empty;

    /// <summary>Why the account gets nothing, or null.</summary>
    [ObservableProperty]
    public partial string? Note { get; private set; }

    internal void RefreshTexts(ILocalizer localizer, Func<Core.Batch.ValidationIssue, string> translate)
    {
        KindText = CanReceive ? localizer.ObjectKindName(Kind) : string.Empty;
        Note = Target.Issues.Count == 0 ? null : string.Join(" ", Target.Issues.Select(translate));
    }

    /// <summary>The kind and whether it can receive; no name or DN.</summary>
    public override string ToString() => $"Membership target row ({Kind}, can receive={CanReceive})";
}

/// <summary>A group of the source that can be copied.</summary>
public sealed partial class MembershipGroupRow : ObservableObject
{
    // Null until the row is set up: the first state is not a change.
    private readonly Action? _changed;

    internal MembershipGroupRow(UserCopyGroup group, Action changed)
    {
        Group = group;
        Path = Core.Ldap.DistinguishedName.TryParse(group.DistinguishedName, out var dn) && dn.Parent is { } parent
            ? AddressResolver.ToDisplayPath(parent.ToString())
            : string.Empty;
        IsSelected = group.SelectedByDefault;
        _changed = changed;
    }

    internal UserCopyGroup Group { get; }

    public string DistinguishedName => Group.DistinguishedName;

    public string Name => Group.Name;

    /// <summary>The container of the group ("contoso.test/Firma/Grupy").</summary>
    public string Path { get; }

    public bool IsPrivileged => Group.IsPrivileged;

    /// <summary>The group is added to the accounts; privileged groups start unchecked.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>How many of the accounts to add are in the group already.</summary>
    [ObservableProperty]
    public partial int AlreadyInCount { get; private set; }

    /// <summary>"Already a member: 1 of 3"; empty without accounts.</summary>
    [ObservableProperty]
    public partial string AlreadyText { get; private set; } = string.Empty;

    /// <summary>A warning about the group (privileged), or null.</summary>
    [ObservableProperty]
    public partial string? Note { get; private set; }

    internal void Update(ILocalizer localizer, IReadOnlyList<MembershipTarget> accounts)
    {
        AlreadyInCount = accounts.Count(a => a.IsMemberOf(Group));
        AlreadyText = accounts.Count == 0 ? string.Empty : localizer.Format(L.Wizards.MembershipsAlreadyIn, AlreadyInCount, accounts.Count);
        Note = IsPrivileged ? localizer[L.Wizards.MembershipsPrivileged] : null;
    }

    partial void OnIsSelectedChanged(bool value) => _changed?.Invoke();

    public override string ToString() => $"Membership group row (selected={IsSelected}, privileged={IsPrivileged}, already={AlreadyInCount})";
}

/// <summary>A group the accounts are not added to: the source's primary group or Domain Users.</summary>
public sealed partial class MembershipNotCopiedRow : ObservableObject
{
    internal MembershipNotCopiedRow(UserCopyGroup group) => Group = group;

    internal UserCopyGroup Group { get; }

    public string Name => Group.Name;

    /// <summary>Why it is not copied.</summary>
    [ObservableProperty]
    public partial string Reason { get; private set; } = string.Empty;

    internal void RefreshTexts(ILocalizer localizer) =>
        Reason = localizer[Group.IsPrimary ? L.Wizards.MembershipsPrimaryGroup : L.Wizards.MembershipsDomainUsers];

    public override string ToString() => $"Membership group not copied (primary={Group.IsPrimary})";
}
