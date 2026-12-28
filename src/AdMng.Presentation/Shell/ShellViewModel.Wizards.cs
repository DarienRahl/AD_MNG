using AdMng.Core.Model;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Wizards;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Shell;

// The guided operations (docs/dev/p3-wizards.md 9): surname change and copying memberships of one account, and the UPN suffix
// change of many. Nothing here reads or writes: each window reads its accounts itself, every write goes through its change
// plan, and the lists follow the change notification of the executor.
public sealed partial class ShellViewModel
{
    private IRelayCommand[] WizardStateCommands =>
        [ChangeSurnameCommand, CopyMembershipsCommand, ChangeUpnSuffixCommand, ChangeMemberUpnSuffixCommand];

    // Accounts that have memberships of their own and can get them: users, inetOrgPerson and computers. The window refuses
    // an account that turns out to be none of these (a trust account).
    private static bool IsMembershipAccount(ObjectKind kind) => IsPasswordAccount(kind) || kind == ObjectKind.Computer;

    // Exactly one selected object: rows that are selected but still loading count too.
    private bool CanChangeSurname() =>
        IsConnected && CurrentSelection is [var row] && IsPasswordAccount(row.Kind) && SelectedRowsStillLoading() == 0;

    private bool CanCopyMemberships() =>
        IsConnected && CurrentSelection is [var row] && IsMembershipAccount(row.Kind) && SelectedRowsStillLoading() == 0;

    /// <summary><em>Zmień nazwisko…</em>: the window for the one user or inetOrgPerson selected.</summary>
    [RelayCommand(CanExecute = nameof(CanChangeSurname))]
    private Task ChangeSurnameAsync() => CanChangeSurname() && CurrentSelection is [var row]
        ? _dialogs.ShowSurnameChangeAsync(row.Dn)
        : Task.CompletedTask;

    /// <summary><em>Kopiuj członkostwa…</em>: the window with the one account selected as the source.</summary>
    [RelayCommand(CanExecute = nameof(CanCopyMemberships))]
    private Task CopyMembershipsAsync() => CanCopyMemberships() && CurrentSelection is [var row]
        ? _dialogs.ShowCopyMembershipsAsync(row.Dn)
        : Task.CompletedTask;

    // As the mail addresses: a container, the container shown, or a selection with at least one account that has a UPN suffix
    // to change (a user or inetOrgPerson). A selection of only "Loading…" rows holds no object, and it is not "nothing
    // selected" either.
    private bool CanChangeUpnSuffix(object? target) => IsConnected && (target is string || CurrentSelection switch
    {
        [] => SelectedRowsStillLoading() == 0 && ShownContainerDn is not null,
        [{ IsContainer: true }] when SelectedRowsStillLoading() == 0 => true,
        var selection => selection.Any(r => IsPasswordAccount(r.Kind)),
    });

    private bool CanChangeMemberUpnSuffix() =>
        IsConnected && CurrentSelection is [{ Kind: ObjectKind.Group }] && SelectedRowsStillLoading() == 0;

    /// <summary>
    /// <em>Zmień sufiks UPN…</em>: the window for the accounts of the place it was asked for. <paramref name="target"/> is the
    /// DN of a container (the tree's context menu); without one (menus and palette) a single container selected stands for
    /// itself (with its sub-OUs), a selection with users is the list of its objects, and with nothing selected it is the
    /// container shown. Selected rows that are still loading are left out, with a warning. A saved view is not a source (its
    /// filter would be lost): its rows are chosen as a selection.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanChangeUpnSuffix))]
    private async Task ChangeUpnSuffixAsync(object? target)
    {
        if (Sessions.Current is null)
        {
            return;
        }

        var start = target is string dn ? UpnSuffixStart.ForContainer(dn) : UpnSuffixStartHere();
        if (start is not null)
        {
            await _dialogs.ShowUpnSuffixChangeAsync(start).ConfigureAwait(true);
        }
    }

    /// <summary><em>Zmień sufiks UPN członków…</em>: the members of the one group selected.</summary>
    [RelayCommand(CanExecute = nameof(CanChangeMemberUpnSuffix))]
    private Task ChangeMemberUpnSuffixAsync() => CurrentSelection is [{ Kind: ObjectKind.Group } row]
        ? _dialogs.ShowUpnSuffixChangeAsync(UpnSuffixStart.ForGroup(row.Dn))
        : Task.CompletedTask;

    private UpnSuffixStart? UpnSuffixStartHere()
    {
        var loading = SelectedRowsStillLoading();
        switch (CurrentSelection)
        {
            case [] when loading == 0:
                return ShownContainerDn is { } shown ? UpnSuffixStart.ForContainer(shown) : null;

            case [{ IsContainer: true } container] when loading == 0:
                return UpnSuffixStart.ForContainer(container.Dn);

            case var selection when selection.Any(r => IsPasswordAccount(r.Kind)):
                if (loading > 0)
                {
                    _notifications.Show(NotificationSeverity.Warning, Localizer.Format(L.Wizards.UpnSkippedLoading, loading));
                }

                return UpnSuffixStart.ForSelection(OrderedSelection().Select(r => r.Dn));

            default:
                return null;
        }
    }

    private IEnumerable<CommandDescriptor> SurnameCommandDescriptors()
    {
        yield return new("object.changeSurname", L.Wizards.SurnameCommand, L.CommandCategories.Object, string.Empty, ChangeSurnameCommand);
    }

    private IEnumerable<CommandDescriptor> CopyMembershipsCommandDescriptors()
    {
        yield return new("object.copyMemberships", L.Wizards.MembershipsCommand, L.CommandCategories.Object, string.Empty, CopyMembershipsCommand);
    }

    private IEnumerable<CommandDescriptor> UpnSuffixCommandDescriptors()
    {
        const string obj = L.CommandCategories.Object;
        yield return new("object.changeUpnSuffix", L.Wizards.UpnCommand, obj, string.Empty, ChangeUpnSuffixCommand);
        yield return new("object.changeMemberUpnSuffix", L.Wizards.UpnMembersCommand, obj, string.Empty, ChangeMemberUpnSuffixCommand)
        {
            MenuTitleKey = L.Wizards.UpnMembersMenuCommand,
        };
    }
}
