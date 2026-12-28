using AdMng.Core.Model;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Shell;

// "Synchronise group members" (docs/dev/p3-group-sync.md): the entry points of the window. Nothing here reads or writes: the
// window reads the group and the source itself, and every write goes through its change plan.
public sealed partial class ShellViewModel
{
    private IRelayCommand[] GroupSyncStateCommands => [SynchronizeMembersCommand, ShowGroupSyncCommand];

    // One group, and no selected row that is still loading (it might be another group, or none).
    private bool CanSynchronizeMembers() =>
        IsConnected && CurrentSelection is [{ Kind: ObjectKind.Group }] && SelectedRowsStillLoading() == 0;

    private bool CanShowGroupSync() => IsConnected;

    /// <summary><em>Synchronise members…</em>: the window for the one group selected.</summary>
    [RelayCommand(CanExecute = nameof(CanSynchronizeMembers))]
    private Task SynchronizeMembersAsync() => CurrentSelection is [{ Kind: ObjectKind.Group } row]
        ? _dialogs.ShowGroupSyncAsync(row.Dn)
        : Task.CompletedTask;

    /// <summary><em>Synchronise group members…</em> (Tools): the window without a group; the operator chooses it there.</summary>
    [RelayCommand(CanExecute = nameof(CanShowGroupSync))]
    private Task ShowGroupSyncAsync() => CanShowGroupSync() ? _dialogs.ShowGroupSyncAsync(null) : Task.CompletedTask;

    /// <summary>The descriptor of the command of a group (spliced into the palette with the object commands).</summary>
    private IEnumerable<CommandDescriptor> GroupSyncObjectCommandDescriptors()
    {
        yield return new("object.syncMembers", L.GroupSync.Command, L.CommandCategories.Object, string.Empty, SynchronizeMembersCommand);
    }

    /// <summary>The descriptor of the command of the Tools menu (spliced into the palette with the tool windows).</summary>
    private IEnumerable<CommandDescriptor> GroupSyncToolCommandDescriptors()
    {
        yield return new("tools.groupSync", L.GroupSync.ToolsCommand, L.CommandCategories.Tools, string.Empty, ShowGroupSyncCommand)
        {
            DisabledReason = _ => IsConnected ? null : Localizer[L.Errors.NotConnected],
        };
    }
}
