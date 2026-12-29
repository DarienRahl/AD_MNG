using AdMng.Presentation.Delegation;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Shell;

/// <summary>
/// Delegation of control of an OU or the domain (design note docs/dev/p6-delegation.md 7): <c>object.delegateControl</c> (the
/// Delegate Control wizard) and <c>object.delegationReview</c> (the review), category Object, no shortcut. Both need a
/// connection, a host with the dialogs (<see cref="IDelegationDialogs"/>) and a target: the parameter (a DN, a container node
/// or a container row), else the one selected OU or domain row, else the current list's container, else the selected tree
/// container, when it is the domain head or an OU of the session's domain (the order of the Group Policy commands, without
/// sites).
/// </summary>
public sealed partial class ShellViewModel
{
    /// <summary>The descriptors of the two commands (spliced into the palette with the other object commands).</summary>
    private IEnumerable<CommandDescriptor> DelegationCommandDescriptors() =>
    [
        new("object.delegateControl", L.Delegation.DelegateControlCommand, L.CommandCategories.Object, string.Empty, ShowDelegateControlCommand),
        new("object.delegationReview", L.Delegation.ReviewCommand, L.CommandCategories.Object, string.Empty, ShowDelegationReviewCommand),
    ];

    /// <summary>The commands above, re-evaluated when the target changes.</summary>
    private IRelayCommand[] DelegationStateCommands => [ShowDelegateControlCommand, ShowDelegationReviewCommand];

    /// <summary><em>Delegate Control…</em> of the target (modal).</summary>
    [RelayCommand(CanExecute = nameof(CanDelegate))]
    private Task ShowDelegateControlAsync(object? parameter) =>
        _dialogs is IDelegationDialogs dialogs && DelegationTarget(parameter) is { } dn
            ? dialogs.ShowDelegateControlAsync(dn)
            : Task.CompletedTask;

    /// <summary><em>Delegation review…</em> with the target as its root (nothing is read until the window's Review).</summary>
    [RelayCommand(CanExecute = nameof(CanDelegate))]
    private Task ShowDelegationReviewAsync(object? parameter) =>
        _dialogs is IDelegationDialogs dialogs && DelegationTarget(parameter) is { } dn
            ? dialogs.ShowDelegationReviewAsync(dn)
            : Task.CompletedTask;

    private bool CanDelegate(object? parameter) => _dialogs is IDelegationDialogs && DelegationTarget(parameter) is not null;

    private string? DelegationTarget(object? parameter) => GroupPolicyTarget(parameter) is { IsSite: false } target ? target.Dn : null;
}
