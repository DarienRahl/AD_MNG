using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using AdMng.App.Infrastructure;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Ldap;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.App.UiTests.PowerShell;

/// <summary>
/// The pending change plan in the PowerShell window (track R, stage R2a; docs/dev/r2-powershell-writes.md 6), through the real window,
/// the real engine with the write commands and the fake directory: the commands fill the panel and write nothing, the panel names the
/// objects, their changes and what will be deleted or moved, <i>Preview</i> and <c>Invoke-AdmPlan</c> open the change plan preview
/// whose Execute no stray Enter presses, what was executed leaves the plan, and <i>Clear plan</i> empties it. And stage R2b
/// (docs/dev/r2b-powershell-create.md 6): new objects and password resets in the panel, which opens no new object, and the tab of
/// the preview that hands out the generated passwords.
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

    [Fact]
    public Task NewObjectsAndResetsAreInThePanel_AndANewObjectIsNotOpened() => WpfTestHost.RunAsync(async () =>
    {
        var (context, dialogs, _, window) = await PowerShellUiSupport.OpenAsync();
        await using var _c = context;
        var vm = window.ViewModel;

        await PowerShellUiSupport.RunAsync(window, NewUser(context));
        await PowerShellUiSupport.RunAsync(
            window, $"New-AdmOrganizationalUnit 'Projekty' -Path '{context.Company.CompanyOu}' -ProtectedFromAccidentalDeletion $false");
        await PowerShellUiSupport.RunAsync(window, "Set-AdmAccountPassword jan.kowalski -GeneratePassword");
        await UiWait.UntilAsync(() => vm.PendingPlan.ObjectCount == 3, "the plan has the three objects");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);

        Assert.Empty(context.Directory.Session.Writes);
        Assert.Equal(
            ["Create user, Generated password, Enable account", "Create organizational unit", "Reset password (generated)"],
            vm.PendingPlan.Items.Select(item => item.Changes));
        Assert.Equal([true, true, false], vm.PendingPlan.Items.Select(item => item.IsNew));
        Assert.Equal(["The plan sets 2 passwords. The preview window shows the generated ones after the execution."], vm.PendingPlan.Warnings);
        Assert.Equal(Visibility.Visible, window.PlanWarnings.Visibility);

        // A new object does not exist yet: the menu item is disabled, and neither a double click nor Enter opens anything.
        window.Plan.UpdateLayout();
        var newRow = (ListViewItem)window.Plan.ItemContainerGenerator.ContainerFromIndex(0);
        window.Plan.SelectedIndex = 0;
        Assert.False(window.PlanOpenMenu.IsEnabled);
        newRow.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Control.MouseDoubleClickEvent });
        window.Activate();
        Keyboard.Focus(newRow);
        await UiWait.UntilAsync(() => window.Plan.IsKeyboardFocusWithin, "the focus in the plan");
        newRow.RaiseEvent(
            new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(newRow)!, 0, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Empty(dialogs.OpenedProperties);

        // The row of the reset is an object that exists.
        window.Plan.SelectedIndex = 2;
        Assert.True(window.PlanOpenMenu.IsEnabled);
        var existing = (ListViewItem)window.Plan.ItemContainerGenerator.ContainerFromIndex(2);
        existing.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Control.MouseDoubleClickEvent });
        await UiWait.UntilAsync(() => dialogs.OpenedProperties.Count == 1, "the properties of the reset account");
        Assert.Equal(context.Company.JanKowalski, dialogs.OpenedProperties[0], ignoreCase: true);
        Assert.Empty(context.Directory.Session.Writes);
        context.AssertHealthy();
    });

    [Fact]
    public Task AfterTheExecution_ThePreviewHandsOutTheGeneratedPasswords() => WpfTestHost.RunAsync(async () =>
    {
        var clipboard = new RecordingClipboard();
        var (context, dialogs, files, window) = await PowerShellUiSupport.OpenAsync(
            services => services.Replace(ServiceDescriptor.Singleton<IClipboardService>(clipboard)));
        await using var _c = context;
        var directory = context.Directory.Session;
        var vm = window.ViewModel;
        var path = PowerShellUiSupport.TempFile("passwords.csv");
        files.NextSavePath = path;

        await PowerShellUiSupport.RunAsync(window, NewUser(context));
        await PowerShellUiSupport.RunAsync(window, "Set-AdmAccountPassword jan.kowalski -GeneratePassword");
        await UiWait.UntilAsync(() => vm.PendingPlan.ObjectCount == 2, "the plan has the two objects");

        var opened = false;
        var drive = UiWait.DriveModalAsync<ChangePlanPreviewWindow>(async preview =>
        {
            opened = true;
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            Assert.False(preview.ExecuteButton.IsDefault);
            Assert.Equal(Visibility.Collapsed, preview.PasswordsTab.Visibility);

            await preview.ViewModel.ExecuteCommand.ExecuteAsync(null);
            await UiWait.UntilAsync(() => preview.ViewModel.Step == PlanPreviewStep.Results, "the results");
            await UiTestSupport.WaitForIdleAsync(rounds: 2);

            // The results tab says where the passwords are; the tab of the passwords is there now.
            Assert.Same(preview.ResultsTab, preview.PreviewTabs.SelectedItem);
            Assert.Equal(Visibility.Visible, preview.PasswordsNote.Visibility);
            Assert.Equal(Visibility.Visible, preview.PasswordsTab.Visibility);
            Assert.Equal("Passwords", preview.PasswordsTab.Header);
            var rows = preview.ViewModel.GeneratedPasswords;
            Assert.Equal(2, rows.Count);
            var created = directory.PasswordResets.Single(r => DistinguishedName.AreEqual(r.DistinguishedName, rows[0].Dn)).Password;
            var reset = directory.PasswordResets.Single(r => DistinguishedName.AreEqual(r.DistinguishedName, rows[1].Dn)).Password;
            Assert.DoesNotContain(created, preview.ViewModel.PowerShellScript, StringComparison.Ordinal);

            // Closing before a password was taken asks first; "No" keeps the window.
            dialogs.ConfirmAnswer = false;
            preview.ViewModel.CloseCommand.Execute(null);
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            Assert.True(preview.IsVisible);
            Assert.Contains(dialogs.Confirmations, message => message.Contains("generated passwords", StringComparison.Ordinal));
            dialogs.ConfirmAnswer = true;

            preview.PreviewTabs.SelectedItem = preview.PasswordsTab;
            await UiWait.UntilAsync(
                () => preview.PasswordsList.ItemContainerGenerator.ContainerFromIndex(1) is not null, "the rows of the passwords");
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            Assert.True(preview.ExportPasswordsButton.IsVisible);
            Assert.True(preview.ExportPasswordsButton.IsEnabled);
            var first = (ListViewItem)preview.PasswordsList.ItemContainerGenerator.ContainerFromIndex(0);
            var second = (ListViewItem)preview.PasswordsList.ItemContainerGenerator.ContainerFromIndex(1);
            Assert.Equal("Anna Testowa", AutomationProperties.GetName(first));
            Assert.Contains(UiWait.Descendants<TextBlock>(first), text => text.Text == "••••••••");
            Assert.DoesNotContain(UiWait.Descendants<TextBlock>(first), text => text.Text == created);

            // Shown: the eye of the row. Copied: through the protected clipboard.
            var reveal = Assert.Single(UiWait.Descendants<ToggleButton>(first));
            Assert.Equal("Show password", AutomationProperties.GetName(reveal));
            reveal.IsChecked = true;
            await UiTestSupport.WaitForIdleAsync(rounds: 1);
            Assert.Contains(UiWait.Descendants<TextBlock>(first), text => text.Text == created);
            var copy = Assert.Single(UiWait.Descendants<Button>(second), button => AutomationProperties.GetName(button) == "Copy");
            ControlHost.Press(copy);
            await UiWait.UntilAsync(() => clipboard.Secret == reset, "the password on the clipboard");

            // Exported after the warning (answered Yes): the file holds both passwords.
            await preview.ViewModel.ExportPasswordsCommand.ExecuteAsync(null);
            Assert.Contains(dialogs.Confirmations, message => message.Contains("Include them in the file", StringComparison.Ordinal));
            var text = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
            Assert.Contains(created.Replace("\"", "\"\"", StringComparison.Ordinal), text, StringComparison.Ordinal);
            Assert.Contains(reset.Replace("\"", "\"\"", StringComparison.Ordinal), text, StringComparison.Ordinal);

            // Everything was taken: closing asks nothing.
            var asked = dialogs.Confirmations.Count;
            preview.ViewModel.CloseCommand.Execute(null);
            await UiWait.UntilAsync(() => !preview.IsVisible, "the preview closed");
            Assert.Equal(asked, dialogs.Confirmations.Count);
        });
        try
        {
            ControlHost.Press(window.PlanPreviewButton);
            await drive;

            Assert.True(opened, "Preview did not open the preview window.");
            await UiWait.UntilAsync(() => vm.PendingPlan.ObjectCount == 0, "the executed changes left the plan");
            context.AssertHealthy();
        }
        finally
        {
            File.Delete(path);
        }
    });

    /// <summary><c>New-AdmUser</c> with a generated password, for the IT unit of the sample company.</summary>
    private static string NewUser(UiTestContext context) =>
        $"New-AdmUser 'Anna Testowa' -SamAccountName atestowa -Path '{context.Company.ItOu}' -GeneratePassword -Enabled $true";

    private sealed class RecordingClipboard : IClipboardService
    {
        public string? Secret { get; private set; }

        public bool SetText(string text) => true;

        public bool SetSecret(string secret)
        {
            Secret = secret;
            return true;
        }
    }
}
