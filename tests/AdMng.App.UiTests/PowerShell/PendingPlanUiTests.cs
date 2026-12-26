using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.ActiveDirectory;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Feedback;

namespace AdMng.App.UiTests.PowerShell;

/// <summary>
/// The pending change plan in the PowerShell window (track R, stage R2a; docs/dev/r2-powershell-writes.md 6), through the real window,
/// the real engine with the write commands and the fake directory: the commands fill the panel and write nothing, the panel names the
/// objects, their changes and what will be deleted or moved, <i>Preview</i> and <c>Invoke-AdmPlan</c> open the change plan preview
/// whose Execute no stray Enter presses, what was executed leaves the plan, and <i>Clear plan</i> empties it.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class PendingPlanUiTests
{
    [Fact]
    public Task TheWriteCommandsFillThePanel_NothingIsWritten_PreviewExecutesAndEmptiesThePlan() => WpfTestHost.RunAsync(async () =>
    {
        var (context, _, _, window) = await PowerShellUiSupport.OpenAsync();
        await using var _c = context;
        var directory = context.Directory.Session;
        var jan = context.Company.JanKowalski;
        var vm = window.ViewModel;
        Assert.Equal(Visibility.Collapsed, window.PendingPlanArea.Visibility);
        Assert.Contains(PowerShellUiSupport.Lines(window), text => text.StartsWith("Commands that change objects", StringComparison.Ordinal));

        await PowerShellUiSupport.RunAsync(window, "Set-AdmObject jan.kowalski -Description 'Serwerownia (Łódź)'");
        await PowerShellUiSupport.RunAsync(window, "Disable-AdmAccount jan.kowalski");

        await UiWait.UntilAsync(() => window.PendingPlanArea.Visibility == Visibility.Visible, "the panel of the plan");
        Assert.Empty(directory.Writes);
        Assert.Equal("Pending plan: 2 changes, 1 object.", window.PlanSummaryText.Text);
        var item = Assert.Single(vm.PendingPlan.Items);
        Assert.Equal("Jan Kowalski", item.Name);
        Assert.Equal(jan, item.DistinguishedName);
        Assert.Equal("Set description, Disable account", item.Changes);
        Assert.Empty(vm.PendingPlan.Warnings);
        Assert.Equal(Visibility.Collapsed, window.PlanWarnings.Visibility);
        Assert.Equal("Preview…", window.PlanPreviewButton.Content);
        Assert.Equal("Clear plan", window.PlanClearButton.Content);
        Assert.Equal("Objects of the pending plan", AutomationProperties.GetName(window.Plan));

        // The row says its name and its changes to a screen reader, and the columns are bound (a binding error fails the test).
        window.Plan.UpdateLayout();
        var row = (DependencyObject)window.Plan.ItemContainerGenerator.ContainerFromItem(item);
        Assert.Equal("Jan Kowalski: Set description, Disable account", AutomationProperties.GetName(row));
        Assert.Contains(UiWait.Descendants<TextBlock>(row), text => text.Text == "Jan Kowalski");

        var drive = UiWait.DriveModalAsync<ChangePlanPreviewWindow>(async preview =>
        {
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            Assert.Equal("PowerShell change plan", preview.ViewModel.ChangeTitle);
            Assert.NotEmpty(preview.RowsList.Items);
            // A disable is the userAccountControl flag in the exported script, not a cmdlet of its own (512 becomes 514).
            Assert.Contains("Set-ADObject -Identity $dn", preview.ViewModel.PowerShellScript, StringComparison.Ordinal);
            Assert.Contains("userAccountControl=514", preview.ViewModel.PowerShellScript, StringComparison.Ordinal);

            // A command can open this preview while the operator types: Enter must not execute it.
            Assert.False(preview.ExecuteButton.IsDefault);
            Assert.Empty(directory.Writes);
            await preview.ViewModel.ExecuteCommand.ExecuteAsync(null);
            await UiWait.UntilAsync(() => preview.ViewModel.Step == PlanPreviewStep.Results, "the results");
            Assert.True(preview.ViewModel.Status.Current.Kind == PageStatusKind.Done, preview.ViewModel.Status.Current.Message);
            preview.ViewModel.CloseCommand.Execute(null);
        });
        ControlHost.Press(window.PlanPreviewButton);
        await drive;

        await UiWait.UntilAsync(() => vm.PendingPlan.ObjectCount == 0, "the executed changes left the plan");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal(Visibility.Collapsed, window.PendingPlanArea.Visibility);
        Assert.Equal(["Serwerownia (Łódź)"], directory.GetValues(jan, Attr.Description));
        context.AssertHealthy();
    });

    [Fact]
    public Task DeletesAndMovesAreSaid_InvokeAdmPlanOpensThePreview_ClosingItKeepsThePlan_AndClearEmptiesIt() => WpfTestHost.RunAsync(async () =>
    {
        var (context, dialogs, _, window) = await PowerShellUiSupport.OpenAsync();
        await using var _c = context;
        var vm = window.ViewModel;

        await PowerShellUiSupport.RunAsync(window, $"Move-AdmObject lukasz.wisniewski -TargetPath '{context.Company.SalesOu}'");
        await PowerShellUiSupport.RunAsync(window, "Remove-AdmObject zaneta.szymanska");
        await UiWait.UntilAsync(() => vm.PendingPlan.ObjectCount == 2, "both objects are in the plan");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);

        Assert.Equal(["The plan deletes 1 object.", "The plan moves 1 object."], vm.PendingPlan.Warnings);
        Assert.Equal(Visibility.Visible, window.PlanWarnings.Visibility);
        Assert.Contains(UiWait.Descendants<TextBlock>(window.PlanWarnings), text => text.Text == "The plan deletes 1 object.");
        Assert.Equal("Move to Sprzedaż", vm.PendingPlan.Items[0].Changes);
        Assert.Equal("Delete", vm.PendingPlan.Items[1].Changes);

        var opened = false;
        var drive = UiWait.DriveModalAsync<ChangePlanPreviewWindow>(async preview =>
        {
            opened = true;
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            Assert.False(preview.ExecuteButton.IsDefault);
            preview.ViewModel.CloseCommand.Execute(null);
        });
        await PowerShellUiSupport.RunAsync(window, "Invoke-AdmPlan");
        await drive;

        // The driver gives up without a failure when no window appears.
        Assert.True(opened, "Invoke-AdmPlan did not open the preview.");
        Assert.Empty(context.Directory.Session.Writes);
        Assert.Equal(2, vm.PendingPlan.ObjectCount);
        Assert.Empty(dialogs.Errors);

        // A row of the plan opens its object, like a distinguished name of the output.
        window.Plan.SelectedIndex = 0;
        window.PlanOpenMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await UiWait.UntilAsync(() => dialogs.OpenedProperties.Count == 1, "the properties of the selected object");
        Assert.Equal(vm.PendingPlan.Items[0].DistinguishedName, dialogs.OpenedProperties[0]);

        ControlHost.Press(window.PlanClearButton);
        await UiWait.UntilAsync(() => vm.PendingPlan.ObjectCount == 0, "the plan is empty");
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(Visibility.Collapsed, window.PendingPlanArea.Visibility);
        Assert.Empty(context.Directory.Session.Writes);
        context.AssertHealthy();
    });

    [Fact]
    public Task ThePanelFollowsThePolishLanguage() => WpfTestHost.RunAsync(async () =>
    {
        var (context, _, _, window) = await PowerShellUiSupport.OpenAsync(language: "pl");
        await using var _c = context;

        await PowerShellUiSupport.RunAsync(window, "Disable-AdmAccount jan.kowalski");
        await UiWait.UntilAsync(() => window.PendingPlanArea.Visibility == Visibility.Visible, "the panel of the plan");

        Assert.Equal("Plan zmian: 1 zmiana, 1 obiekt.", window.PlanSummaryText.Text);
        Assert.Equal("Podgląd…", window.PlanPreviewButton.Content);
        Assert.Equal("Wyczyść plan", window.PlanClearButton.Content);
        Assert.Equal("Wyłączenie konta", Assert.Single(window.ViewModel.PendingPlan.Items).Changes);
        Assert.Empty(context.Directory.Session.Writes);
        context.AssertHealthy();
    });
}
