using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.Views;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.GroupSync;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App;

/// <summary>"Synchronise group members" (docs/dev/p3-group-sync.md) in the smoke test.</summary>
internal static partial class SmokeTest
{
    /// <summary>
    /// Disconnected: the window without a group and the one opened for a group, both of which say "not connected", with each
    /// source shown in turn and a list typed into the hosted list (rows "not checked"). Comparing and the plan need a
    /// directory: the UI tests render them over the fake one.
    /// </summary>
    private static async Task RenderGroupSyncAsync(MainWindow main, IServiceProvider services)
    {
        if (main.Shell.ShowGroupSyncCommand.CanExecute(null) || main.Shell.SynchronizeMembersCommand.CanExecute(null))
        {
            throw new InvalidOperationException("The group synchronisation commands of a disconnected window should wait for a connection.");
        }

        var windows = services.GetRequiredService<IWindowService>();
        var factory = services.GetRequiredService<IDialogViewModelFactory>();
        var choose = factory.CreateGroupSync();
        var chooseWindow = (GroupSyncWindow)windows.CreateWindow(choose);
        UiTestSupport.ShowOffScreen(chooseWindow);
        choose.List.Text = "sAMAccountName\tsn\njan.kowalski\tKowalski\nzaneta.szymanska\tSzymańska";

        // The list is read off the UI thread.
        for (var attempt = 0; attempt < 50 && choose.List.Rows.Count == 0; attempt++)
        {
            await UiTestSupport.WaitForIdleAsync(rounds: 1).ConfigureAwait(true);
        }

        var forGroup = factory.CreateGroupSync("CN=GG_IT,OU=Grupy,OU=Firma,DC=contoso,DC=test");
        var groupWindow = (GroupSyncWindow)windows.CreateWindow(forGroup);
        UiTestSupport.ShowOffScreen(groupWindow);
        foreach (var source in new[] { GroupSyncSourceKind.Container, GroupSyncSourceKind.SavedView, GroupSyncSourceKind.List })
        {
            forGroup.SourceKind = source;
            await UiTestSupport.WaitForIdleAsync(rounds: 2).ConfigureAwait(true);
        }

        if (choose.List.Rows.Count != 2 || choose.PickGroupCommand.CanExecute(null) || choose.CompareCommand.CanExecute(null)
            || forGroup.HasGroup || !forGroup.IsSetupStep)
        {
            throw new InvalidOperationException("A group synchronisation window without a session should only show the setup.");
        }
    }
}
