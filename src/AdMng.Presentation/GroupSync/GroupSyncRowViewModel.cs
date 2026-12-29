using AdMng.Core.GroupSync;
using AdMng.Core.PasteList;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PasteList;
using CommunityToolkit.Mvvm.ComponentModel;
using Dn = AdMng.Core.Ldap.DistinguishedName;

namespace AdMng.Presentation.GroupSync;

/// <summary>What became of one row of the comparison (docs/dev/p3-group-sync.md 6); the order is the order the rows are shown.</summary>
public enum GroupSyncRowResult
{
    /// <summary>Wanted and not a member.</summary>
    Add,

    /// <summary>A direct member that is not wanted and has no reason to stay: removed only when the operator chooses it.</summary>
    Remove,

    /// <summary>Wanted and a member.</summary>
    Keep,

    /// <summary>A member that is not wanted and is never removed, with its reason.</summary>
    LeftAlone,

    /// <summary>An entry of the list without an object: not found, not valid, of another domain, not checked or ambiguous.</summary>
    Unresolved,
}

/// <summary>
/// One row of the comparison: an object to add, a member, or an entry of the list that was not resolved. It holds directory
/// values and what the operator typed, so <see cref="ToString"/> names the result and the reason only.
/// </summary>
public sealed class GroupSyncRowViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private readonly PasteListRowState? _entryState;
    private readonly bool _throughPrimaryGroup;

    private GroupSyncRowViewModel(
        ILocalizer localizer,
        GroupSyncRowResult result,
        string name,
        BasketItem? item,
        string? distinguishedName,
        GroupSyncKeepReason? reason = null,
        bool throughPrimaryGroup = false,
        PasteListRowState? entryState = null)
    {
        _localizer = localizer;
        _throughPrimaryGroup = throughPrimaryGroup;
        _entryState = entryState;
        Result = result;
        Name = name;
        Item = item;
        DistinguishedName = distinguishedName;
        Reason = reason;
    }

    public GroupSyncRowResult Result { get; }

    /// <summary>Why a member is left alone; null on every other row.</summary>
    public GroupSyncKeepReason? Reason { get; }

    /// <summary>The object, when it was read (null: an unreadable or foreign member, or an unresolved entry).</summary>
    public BasketItem? Item { get; }

    /// <summary>The DN of the object or the member; null for an unresolved entry.</summary>
    public string? DistinguishedName { get; }

    /// <summary>The name of the object, the leaf of a member that was not read, or the entry as typed.</summary>
    public string Name { get; }

    public string ResultText => _localizer[ResultKey(Result)];

    /// <summary>Why the member stays, why the entry is unresolved; empty when there is nothing to say.</summary>
    public string ReasonText => Reason is { } reason
        ? _localizer[ReasonKey(reason)]
        : _entryState is { } state ? _localizer[PasteListRowViewModel.StateKey(state)]
        : _throughPrimaryGroup ? _localizer[L.GroupSync.ReasonThroughPrimaryGroup]
        : string.Empty;

    public string TypeText => Item is { } item ? _localizer.ObjectKindName(item.Kind) : string.Empty;

    public string LogonName => Item?.LogonName ?? string.Empty;

    /// <summary>Where the object lies (the canonical path of its container).</summary>
    public string Location => DistinguishedName is { } dn ? PasteListText.Location(dn) : string.Empty;

    public bool IsDisabled => Item?.IsDisabled == true;

    /// <summary>The result and the reason only: no name or DN.</summary>
    public override string ToString() => $"GroupSyncRow({Result}, {Reason?.ToString() ?? "-"})";

    internal static GroupSyncRowViewModel Added(BasketItem item, ILocalizer localizer) =>
        new(localizer, GroupSyncRowResult.Add, item.Name, item, item.DistinguishedName);

    internal static GroupSyncRowViewModel Member(GroupSyncRowResult result, GroupSyncMember member, ILocalizer localizer) => new(
        localizer,
        result,
        member.Item?.Name ?? LeafName(member.DistinguishedName),
        member.Item,
        member.DistinguishedName,
        member.KeepReason,
        member.ThroughPrimaryGroup);

    internal static GroupSyncRowViewModel Unresolved(PasteListRowViewModel row, ILocalizer localizer) =>
        new(localizer, GroupSyncRowResult.Unresolved, row.EntryText, null, null, entryState: row.State);

    internal static string ResultKey(GroupSyncRowResult result) => result switch
    {
        GroupSyncRowResult.Add => L.GroupSync.ResultAdd,
        GroupSyncRowResult.Remove => L.GroupSync.ResultRemove,
        GroupSyncRowResult.Keep => L.GroupSync.ResultKeep,
        GroupSyncRowResult.LeftAlone => L.GroupSync.ResultLeftAlone,
        _ => L.GroupSync.ResultUnresolved,
    };

    internal static string ReasonKey(GroupSyncKeepReason reason) => reason switch
    {
        GroupSyncKeepReason.PrimaryGroup => L.GroupSync.ReasonPrimaryGroup,
        GroupSyncKeepReason.OtherDomain => L.GroupSync.ReasonOtherDomain,
        GroupSyncKeepReason.ForeignSecurityPrincipal => L.GroupSync.ReasonForeignSecurityPrincipal,
        GroupSyncKeepReason.Unreadable => L.GroupSync.ReasonUnreadable,
        GroupSyncKeepReason.TypeNotSelected => L.GroupSync.ReasonTypeNotSelected,
        GroupSyncKeepReason.Protected => L.GroupSync.ReasonProtected,
        _ => L.GroupSync.ReasonAmbiguousCandidate,
    };

    internal void RefreshTexts()
    {
        OnPropertyChanged(nameof(ResultText));
        OnPropertyChanged(nameof(ReasonText));
        OnPropertyChanged(nameof(TypeText));
    }

    private static string LeafName(string distinguishedName) =>
        Dn.TryParse(distinguishedName, out var dn) && !dn.IsRoot ? dn.Name : distinguishedName;
}
