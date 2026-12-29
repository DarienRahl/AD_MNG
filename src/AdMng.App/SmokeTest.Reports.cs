using AdMng.App.Infrastructure;
using AdMng.App.Reports;
using AdMng.App.Services;
using AdMng.App.Views;
using AdMng.Presentation.Dialogs;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App;

/// <summary>The read-only report windows of phase 4 (docs/dev/p4-reports.md) in the smoke test.</summary>
internal static partial class SmokeTest
{
    /// <summary>
    /// Disconnected: the large groups, object counts and membership report windows - "not connected", nothing to read. The
    /// rows need a directory: the UI tests render them over the fake one.
    /// </summary>
    private static async Task RenderReportsAsync(MainWindow main, IServiceProvider services)
    {
        if (main.Shell.ShowLargeGroupsCommand.CanExecute(null)
            || main.Shell.ShowContainerCountsCommand.CanExecute(null)
            || main.Shell.ShowSelectedContainerCountsCommand.CanExecute(null)
            || main.Shell.ShowMembershipReportCommand.CanExecute(null)
            || main.Shell.ShowSelectedMembershipReportCommand.CanExecute(null))
        {
            throw new InvalidOperationException("The report windows of a disconnected window should wait for a connection.");
        }

        var windows = services.GetRequiredService<IWindowService>();
        var factory = services.GetRequiredService<IDialogViewModelFactory>();
        var largeWindow = (LargeGroupsWindow)windows.CreateWindow(factory.CreateLargeGroups());
        UiTestSupport.ShowOffScreen(largeWindow);
        var countsWindow = (ContainerCountsWindow)windows.CreateWindow(factory.CreateContainerCounts());
        UiTestSupport.ShowOffScreen(countsWindow);
        var membershipWindow = (MembershipReportWindow)windows.CreateWindow(
            factory.CreateMembershipReport(Presentation.Reports.MembershipReportStart.Empty));
        UiTestSupport.ShowOffScreen(membershipWindow);
        await UiTestSupport.WaitForIdleAsync(rounds: 2).ConfigureAwait(true);

        // Both tabs, so that the list of the second one is loaded too.
        membershipWindow.Tabs.SelectedItem = membershipWindow.ListTab;
        await UiTestSupport.WaitForIdleAsync(rounds: 2).ConfigureAwait(true);
        if (largeWindow.ViewModel.ReadCommand.CanExecute(null) || countsWindow.ViewModel.ReadCommand.CanExecute(null)
            || membershipWindow.ViewModel.ReadCommand.CanExecute(null))
        {
            throw new InvalidOperationException("A report window without a session should only say so.");
        }
    }
}
