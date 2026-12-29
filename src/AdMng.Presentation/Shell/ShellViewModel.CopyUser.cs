using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Shell;

// "Copy user" (docs/dev/p3-copy-user.md): the entry point of the window; every write of it goes through its change plan.
public sealed partial class ShellViewModel
{
    private IRelayCommand[] CopyUserStateCommands => [CopyUserCommand];

    // One account, a user or inetOrgPerson: a computer, a managed service account or a contact cannot be the template.
    // Exactly one selected object: rows that are selected but still loading count too.
    private bool CanCopyUser() =>
        IsConnected && CurrentSelection is [var row] && IsPasswordAccount(row.Kind) && SelectedRowsStillLoading() == 0;

    /// <summary>
    /// <em>Kopiuj…</em>: the window of the new account, then that account selected - in the list as it is, or in its
    /// container when the operator chose another one.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCopyUser))]
    private async Task CopyUserAsync()
    {
        var session = Sessions.Current;
        if (session is null || !CanCopyUser() || CurrentSelection is not [var row])
        {
            return;
        }

        var created = await _dialogs.ShowCopyUserAsync(row.Dn).ConfigureAwait(true);

        // Not when the window closed or the session changed meanwhile: the account is of the domain it was made in.
        if (created is null || _disposed || !ReferenceEquals(session, Sessions.Current))
        {
            return;
        }

        await LocateAsync(created).ConfigureAwait(true);
    }

    private IEnumerable<CommandDescriptor> CopyUserCommandDescriptors()
    {
        yield return new("object.copyUser", L.CopyUser.Command, L.CommandCategories.Object, string.Empty, CopyUserCommand)
        {
            MenuTitleKey = L.CopyUser.MenuCommand,
        };
    }
}
