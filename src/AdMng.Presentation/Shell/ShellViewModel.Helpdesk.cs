using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Shell;

/// <summary>
/// The two helpdesk windows (design note docs/dev/p5-helpdesk.md): <c>tools.bitlockerSearch</c> (find a BitLocker
/// recovery key by its ID) and <c>tools.passwordPolicies</c> (the domain policy and the fine-grained ones) - category
/// Tools, no shortcut, enabled when connected; also in the menu of the domain node of the tree.
/// </summary>
public sealed partial class ShellViewModel
{
    /// <summary>The descriptors of the two windows (spliced into the palette with the other tool windows).</summary>
    private IEnumerable<CommandDescriptor> HelpdeskCommandDescriptors() =>
    [
        new("tools.bitlockerSearch", L.Helpdesk.BitLockerSearchCommand, L.CommandCategories.Tools, string.Empty, ShowBitLockerSearchCommand)
        {
            DisabledReason = _ => IsConnected ? null : Localizer[L.Errors.NotConnected],
        },
        new("tools.passwordPolicies", L.Helpdesk.PoliciesCommand, L.CommandCategories.Tools, string.Empty, ShowPasswordPoliciesCommand)
        {
            DisabledReason = _ => IsConnected ? null : Localizer[L.Errors.NotConnected],
        },
    ];

    /// <summary>The commands above, re-evaluated when the connection changes.</summary>
    private IRelayCommand[] HelpdeskStateCommands => [ShowBitLockerSearchCommand, ShowPasswordPoliciesCommand];

    /// <summary><em>Find BitLocker recovery key…</em>: the search window of this connection (an open one is activated).</summary>
    [RelayCommand(CanExecute = nameof(IsConnected))]
    private Task ShowBitLockerSearchAsync() => IsConnected ? _dialogs.ShowBitLockerSearchAsync() : Task.CompletedTask;

    /// <summary><em>Password policies…</em>: the policies of the connected domain (an open window is activated).</summary>
    [RelayCommand(CanExecute = nameof(IsConnected))]
    private Task ShowPasswordPoliciesAsync() => IsConnected ? _dialogs.ShowPasswordPoliciesAsync() : Task.CompletedTask;
}
