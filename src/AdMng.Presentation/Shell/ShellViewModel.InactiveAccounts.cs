using AdMng.Presentation.Localization;
using AdMng.Presentation.Wizards;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Shell;

// "Inactive accounts" (docs/dev/p3-inactive-wizard.md 9): the entry points of the window. Nothing here reads or writes: the
// window reads when the operator presses "Find", and every write goes through its change plan.
public sealed partial class ShellViewModel
{
    private IRelayCommand[] InactiveAccountsStateCommands => [ShowInactiveAccountsCommand];

    private bool CanShowInactiveAccounts() => IsConnected;

    /// <summary>
    /// <em>Inactive accounts…</em>: the window for the whole domain (Tools and the palette), or for the container whose DN is
    /// <paramref name="target"/> (the tree's context menu).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanShowInactiveAccounts))]
    private Task ShowInactiveAccountsAsync(object? target) => CanShowInactiveAccounts()
        ? _dialogs.ShowInactiveAccountsAsync(new InactiveAccountsStart(target as string))
        : Task.CompletedTask;

    /// <summary>The descriptor of the command of the Tools menu (spliced into the palette after the computer review).</summary>
    private IEnumerable<CommandDescriptor> InactiveAccountsCommandDescriptors()
    {
        yield return new("tools.inactiveAccounts", L.Quarantine.Command, L.CommandCategories.Tools, string.Empty, ShowInactiveAccountsCommand)
        {
            DisabledReason = _ => IsConnected ? null : Localizer[L.Errors.NotConnected],
        };
    }
}
