using AdMng.Presentation.Localization;
using AdMng.Presentation.Wizards;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Shell;

// "Inactive accounts" (docs/dev/p3-inactive-wizard.md 9) and "Delete quarantined accounts" (docs/dev/p3-inactive-delete.md
// 8): the entry points of the two windows. Nothing here reads or writes: a window reads when the operator presses "Find",
// and every write goes through its change plan.
public sealed partial class ShellViewModel
{
    private IRelayCommand[] InactiveAccountsStateCommands => [ShowInactiveAccountsCommand, ShowQuarantineDeleteCommand];

    private bool CanShowInactiveAccounts() => IsConnected;

    /// <summary>
    /// <em>Inactive accounts…</em>: the window for the whole domain (Tools and the palette), or for the container whose DN is
    /// <paramref name="target"/> (the tree's context menu).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanShowInactiveAccounts))]
    private Task ShowInactiveAccountsAsync(object? target) => CanShowInactiveAccounts()
        ? _dialogs.ShowInactiveAccountsAsync(new InactiveAccountsStart(target as string))
        : Task.CompletedTask;

    /// <summary>
    /// <em>Delete quarantined accounts…</em> (Tools and the palette only): stage 2 of the wizard, the window that deletes what
    /// stayed in the quarantine OU (docs/dev/p3-inactive-delete.md). No tree menu item: the OU is chosen in the window.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanShowInactiveAccounts))]
    private Task ShowQuarantineDeleteAsync() => CanShowInactiveAccounts() ? _dialogs.ShowQuarantineDeleteAsync() : Task.CompletedTask;

    /// <summary>The descriptors of the commands of the Tools menu (spliced into the palette after the computer review).</summary>
    private IEnumerable<CommandDescriptor> InactiveAccountsCommandDescriptors()
    {
        yield return new("tools.inactiveAccounts", L.Quarantine.Command, L.CommandCategories.Tools, string.Empty, ShowInactiveAccountsCommand)
        {
            DisabledReason = _ => IsConnected ? null : Localizer[L.Errors.NotConnected],
        };
        yield return new("tools.quarantineDelete", L.Quarantine.Delete.Command, L.CommandCategories.Tools, string.Empty, ShowQuarantineDeleteCommand)
        {
            DisabledReason = _ => IsConnected ? null : Localizer[L.Errors.NotConnected],
        };
    }
}
