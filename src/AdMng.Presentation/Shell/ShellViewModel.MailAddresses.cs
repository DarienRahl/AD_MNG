using AdMng.Core.Model;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.MailAddresses;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Shell;

// "Mail addresses" (docs/dev/p3-mail-addresses.md 9): the entry points of the window. Nothing here reads or writes: the
// window reads its recipients itself, every write goes through its change plan, and the lists follow the change
// notification of the executor.
public sealed partial class ShellViewModel
{
    private IRelayCommand[] MailAddressesStateCommands => [ShowMailAddressesCommand, ShowMemberMailAddressesCommand];

    // What has a mail address: users (inetOrgPerson included), groups and contacts - not computers or service accounts.
    private static bool IsMailRecipient(ObjectKind kind) =>
        kind is ObjectKind.User or ObjectKind.InetOrgPerson or ObjectKind.Group or ObjectKind.Contact;

    private bool CanShowMailAddresses(object? target) => IsConnected && (target is string || CurrentSelection switch
    {
        // A selection of only "Loading…" rows holds no object, and it is not "nothing selected" either.
        [] => SelectedRowsStillLoading() == 0 && ShownContainerDn is not null,
        [{ IsContainer: true }] when SelectedRowsStillLoading() == 0 => true,
        var selection => selection.Any(r => IsMailRecipient(r.Kind)),
    });

    private bool CanShowMemberMailAddresses() =>
        IsConnected && CurrentSelection is [{ Kind: ObjectKind.Group }] && SelectedRowsStillLoading() == 0;

    // The rows of the view's selection that a virtual list has not read yet. CurrentSelection leaves them out: their
    // objects are not known, so they cannot be part of a list of recipients.
    private int SelectedRowsStillLoading()
    {
        if (SelectedDocument is not { IsVirtual: true } document)
        {
            return 0;
        }

        return document.SelectedItems is { Count: > 0 } items
            ? items.OfType<ObjectRowViewModel>().Count(r => r.IsPlaceholder)
            : document.SelectedItem is { IsPlaceholder: true } ? 1 : 0;
    }

    // The container whose contents the current tab shows; a search, a view or a document has none.
    private string? ShownContainerDn =>
        SelectedDocument?.Location is { Kind: ListLocationKind.Container } location ? location.BaseDn : null;

    /// <summary>
    /// <em>Adresy e-mail…</em>: the window for the recipients of the place it was asked for. <paramref name="target"/> is the
    /// DN of a container (the tree's context menu); without one (menus and palette) a single container selected stands for
    /// itself (with its sub-OUs), a selection with users, groups or contacts is the list of its objects, and with nothing
    /// selected it is the container shown. Selected rows that are still loading are left out, with a warning.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanShowMailAddresses))]
    private async Task ShowMailAddressesAsync(object? target)
    {
        if (Sessions.Current is null)
        {
            return;
        }

        var start = target is string dn ? MailAddressesStart.ForContainer(dn) : MailAddressesStartHere();
        if (start is not null)
        {
            await _dialogs.ShowMailAddressesAsync(start).ConfigureAwait(true);
        }
    }

    /// <summary><em>Adresy e-mail członków…</em>: the members of the one group selected.</summary>
    [RelayCommand(CanExecute = nameof(CanShowMemberMailAddresses))]
    private Task ShowMemberMailAddressesAsync() => CurrentSelection is [{ Kind: ObjectKind.Group } row]
        ? _dialogs.ShowMailAddressesAsync(MailAddressesStart.ForGroup(row.Dn))
        : Task.CompletedTask;

    private MailAddressesStart? MailAddressesStartHere()
    {
        var loading = SelectedRowsStillLoading();
        switch (CurrentSelection)
        {
            case [] when loading == 0:
                return ShownContainerDn is { } shown ? MailAddressesStart.ForContainer(shown) : null;

            case [{ IsContainer: true } container] when loading == 0:
                return MailAddressesStart.ForContainer(container.Dn);

            case var selection when selection.Any(r => IsMailRecipient(r.Kind)):
                if (loading > 0)
                {
                    _notifications.Show(NotificationSeverity.Warning, Localizer.Format(L.MailAddresses.SkippedLoading, loading));
                }

                return MailAddressesStart.ForSelection(OrderedSelection().Select(r => r.Dn));

            default:
                return null;
        }
    }

    private IEnumerable<CommandDescriptor> MailAddressesCommandDescriptors()
    {
        const string obj = L.CommandCategories.Object;
        yield return new("object.mailAddresses", L.MailAddresses.Command, obj, string.Empty, ShowMailAddressesCommand);
        yield return new("object.memberMailAddresses", L.MailAddresses.MembersCommand, obj, string.Empty, ShowMemberMailAddressesCommand)
        {
            MenuTitleKey = L.MailAddresses.MembersMenuCommand,
        };
    }
}
