using System.Globalization;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using AdMng.App.Behaviors;
using AdMng.App.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.ActiveDirectory;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Services;
using AdMng.Presentation.Views;
using AdMng.Presentation.Wizards;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests;

/// <summary>
/// "Delete quarantined accounts" (docs/dev/p3-inactive-delete.md 8) through the real window over the fake directory:
/// nothing before "Find", the warning without the AD Recycle Bin, the rows with their boxes and reasons, the child object
/// switch, the plan with the typed count and no "Undo", and the entry points. The binding-error listener of the host is part
/// of every assertion; the logic is covered by the view model tests.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class QuarantineDeleteWindowTests
{
    [Fact]
    public Task TheWindow_ReadsOnFind_AndShowsBoxesReasonsAndTotals() => WpfTestHost.RunAsync(async () =>
    {
        var (created, dialogs, quarantine) = await CreateAsync();
        await using var context = created;
        var window = await OpenAsync(context);
        var viewModel = window.ViewModel;
        var line = window.PageStatus;

        // One status line, the Details step, nothing read: the status line says what to do.
        Assert.Same(line, Assert.Single(UiWait.Descendants<StatusLine>(window)));
        Assert.Same(viewModel.Status.Current, line.Status);
        Assert.Equal("Delete quarantined accounts – contoso.test", window.Title);
        Assert.True(window.DetailsPanel.IsVisible);
        Assert.False(window.PreviewPanel.IsVisible);
        Assert.Equal("Choose the quarantine OU and press Find.", viewModel.Status.Current.Message);
        Assert.Empty(window.AccountsList.Items);
        Assert.False(window.NoAccounts.IsVisible);
        Assert.False(window.ErrorNote.IsVisible);
        Assert.False(window.RecycleBinNote.IsVisible);
        Assert.Equal("(not chosen)", window.QuarantineText.Text);
        Assert.Equal("90", window.DaysBox.Text);
        Assert.False(window.DeleteChildrenBox.IsChecked);
        Assert.Same(viewModel.ReadAgainCommand, window.FindButton.Command);
        Assert.Same(viewModel.Status.CancelCommand, window.FindButton.CancelCommand);
        Assert.Same(viewModel.NextCommand, window.NextButton.Command);
        Assert.Same(viewModel.Status.CancelCommand, window.NextButton.CancelCommand);
        Assert.True(window.FindButton.IsDefault);
        Assert.False(window.NextButton.IsDefault);
        Assert.False(window.NextButton.IsEnabled);
        Assert.True(window.CloseButton.IsCancel);
        Assert.False(window.BackButton.IsVisible);
        Assert.False(window.ExecuteButton.IsVisible);
        Assert.False(window.SelectEligibleButton.IsEnabled);
        Assert.False(window.ClearButton.IsEnabled);
        Assert.False(window.PropertiesButton.IsEnabled);

        // Find without an OU says why, next to the fields.
        ControlHost.Press(window.FindButton);
        await UiWait.UntilAsync(() => window.ErrorNote.IsVisible, "the reason");
        Assert.Equal("Choose the quarantine OU.", window.ErrorText.Text);
        Assert.Empty(window.AccountsList.Items);

        dialogs.PickedContainers.Enqueue(quarantine);
        ControlHost.Press(window.ChooseQuarantineButton);
        await UiWait.UntilAsync(() => viewModel.QuarantineDn is not null, "the OU is chosen");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal("contoso.test/Firma/Kwarantanna", window.QuarantineText.Text);
        Assert.False(window.ErrorNote.IsVisible);

        ControlHost.Press(window.FindButton);
        await UiWait.UntilAsync(() => viewModel.IsComplete && window.AccountsList.Items.Count == 5, "the accounts are listed");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        // Nothing is checked; Next is what Enter does once the accounts are listed, but it has nothing to do yet.
        Assert.False(window.FindButton.IsDefault);
        Assert.True(window.NextButton.IsDefault);
        Assert.False(window.NextButton.IsEnabled);
        Assert.Equal("Listed: 5. Checked: 0. Not deleted here: 1.", viewModel.Status.Current.Message);
        Assert.True(Box(window, "Jan Zwykły").IsEnabled);
        Assert.False(Box(window, "Jan Zwykły").IsChecked);
        Assert.False(Box(window, "Adam Admin").IsEnabled);
        Assert.True(Box(window, "Usługa Sieci").IsEnabled);
        Assert.False(Box(window, "WAW-BITLOCKER").IsEnabled);
        var texts = UiWait.Descendants<TextBlock>(window.AccountsList).Select(t => t.Text).ToList();
        Assert.Contains("Privileged account", texts);
        Assert.Contains("Service account: check it by hand", texts);
        Assert.Contains("BitLocker Recovery Information: 1", texts);
        Assert.Contains("Has child objects: switch on “Also delete child objects”", texts);
        Assert.Contains("contoso.test/Firma/Kwarantanna", texts);
        Assert.False(window.NoAccounts.IsVisible);
        Assert.True(window.SelectEligibleButton.IsEnabled);

        // The switch gives the computer with a recovery key a box; it is not checked by itself.
        window.DeleteChildrenBox.IsChecked = true;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(Box(window, "WAW-BITLOCKER").IsEnabled);
        Assert.False(Box(window, "WAW-BITLOCKER").IsChecked);

        // "Select all eligible" leaves the rows with a remark, "Clear" everything.
        ControlHost.Press(window.SelectEligibleButton);
        await UiWait.UntilAsync(() => viewModel.IncludedCount == 2, "the eligible accounts");
        Assert.True(Box(window, "Jan Zwykły").IsChecked);
        Assert.True(Box(window, "WAW-PUSTY").IsChecked);
        Assert.True(window.NextButton.IsEnabled);
        ControlHost.Press(window.ClearButton);
        await UiWait.UntilAsync(() => viewModel.IncludedCount == 0, "nothing is checked");
        Assert.False(window.NextButton.IsEnabled);
        Box(window, "Jan Zwykły").IsChecked = true;
        Assert.Equal(1, viewModel.IncludedCount);

        // The row under the mouse or the keyboard: its properties.
        dialogs.RecordPropertiesOnly = true;
        window.AccountsList.SelectedItem = viewModel.Rows.Single(r => r.Name == "Jan Zwykły");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(window.PropertiesButton.IsEnabled);
        ControlHost.Press(window.PropertiesButton);
        await UiWait.UntilAsync(() => dialogs.OpenedProperties.Count == 1, "the properties of the row");
        Assert.Equal($"CN=Jan Zwykły,{quarantine}", dialogs.OpenedProperties[0]);

        // A column header sorts: ascending, descending, then the order of the search again.
        var byName = viewModel.Rows.Select(r => r.Name).ToList();
        window.Sort(window.ChildrenColumn);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal("WAW-BITLOCKER", Shown(window)[^1]);
        Assert.NotNull(window.ChildrenColumn.HeaderTemplate);
        window.Sort(window.ChildrenColumn);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal("WAW-BITLOCKER", Shown(window)[0]);
        window.Sort(window.ChildrenColumn);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal(byName, Shown(window));
        Assert.Null(window.ChildrenColumn.HeaderTemplate);
        window.Sort(window.IncludeColumn);
        Assert.Equal(byName, Shown(window));

        // Another number of days: the list is dropped and Find is Enter again.
        window.DaysBox.Text = "30";
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Empty(window.AccountsList.Items);
        Assert.False(window.NextButton.IsEnabled);
        Assert.True(window.FindButton.IsDefault);
        context.AssertHealthy();

        window.Close();
        await UiTestSupport.WaitForIdleAsync();
        context.AssertHealthy();
    });

    [Fact]
    public Task WithoutTheRecycleBin_TheWindowWarns_ExecuteAsksTwice_DeletesAndOffersNoUndo() => WpfTestHost.RunAsync(async () =>
    {
        var (created, dialogs, quarantine) = await CreateAsync(recycleBin: false);
        await using var context = created;
        var session = context.Directory.Session;
        var jan = $"CN=Jan Zwykły,{quarantine}";
        var window = await OpenAsync(context);
        var viewModel = window.ViewModel;
        var line = window.PageStatus;

        // The bar is there before anything is read.
        Assert.True(window.RecycleBinNote.IsVisible);
        Assert.StartsWith("Warning: the AD Recycle Bin is not enabled", window.RecycleBinText.Text, StringComparison.Ordinal);

        dialogs.PickedContainers.Enqueue(quarantine);
        ControlHost.Press(window.ChooseQuarantineButton);
        await UiWait.UntilAsync(() => viewModel.QuarantineDn is not null, "the OU is chosen");
        ControlHost.Press(window.FindButton);
        await UiWait.UntilAsync(() => viewModel.IsComplete, "the accounts are listed");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Box(window, "Jan Zwykły").IsChecked = true;

        ControlHost.Press(window.NextButton);
        await UiWait.UntilAsync(() => viewModel.IsPreviewStep && window.PreviewBody.RowsList.Items.Count > 0, "the plan is shown");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var preview = Assert.IsType<ChangePlanPreviewViewModel>(viewModel.Preview);
        Assert.False(window.DetailsPanel.IsVisible);
        Assert.True(window.PreviewPanel.IsVisible);
        Assert.False(window.RecycleBinNote.IsVisible);
        Assert.StartsWith("Warning: the AD Recycle Bin is not enabled", preview.Notes[0], StringComparison.Ordinal);
        Assert.Equal("Delete quarantined accounts (1)", window.ChangeTitleText.Text);
        Assert.Same(line, Assert.Single(UiWait.Descendants<StatusLine>(window)));
        Assert.Same(preview.Status.Current, line.Status);
        Assert.False(window.NextButton.IsVisible);
        Assert.False(window.NextButton.IsDefault);
        Assert.False(window.ExecuteButton.IsDefault);
        Assert.True(window.BackButton.IsVisible);
        Assert.Same(preview.ExecuteCommand, window.ExecuteButton.Command);
        Assert.Same(preview.Status.CancelCommand, window.ExecuteButton.CancelCommand);
        // The Cancel of the last read of the accounts too, which runs while the preview is still shown.
        Assert.Equal("Status.IsWorking", BindingOperations.GetBinding(window.ExecuteButton, ActionButton.IsRunningProperty)!.Path.Path);
        Assert.False(window.ExecuteButton.IsRunning);
        Assert.Equal("Close", window.CloseButton.Content);

        // Execute asks for the count and, without the Recycle Bin, once more; there is no Undo.
        ControlHost.Press(window.ExecuteButton);
        await UiWait.UntilAsync(() => preview.IsResultsStep, "the account was deleted");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(2, dialogs.Confirmations.Count);
        Assert.StartsWith("Warning: the AD Recycle Bin is not enabled", dialogs.Confirmations[0], StringComparison.Ordinal);
        Assert.StartsWith("The AD Recycle Bin is not enabled. The accounts (1)", dialogs.Confirmations[1], StringComparison.Ordinal);
        Assert.False(session.Exists(jan));
        Assert.Same(window.PreviewBody.ResultsTab, window.PreviewBody.PreviewTabs.SelectedItem);
        Assert.DoesNotContain(UiWait.Descendants<Button>(window), b => ReferenceEquals(b.Command, preview.UndoCommand));
        Assert.False(preview.UndoCommand.CanExecute(null));
        Assert.False(window.BackButton.IsEnabled);
        Assert.Equal(PageStatusKind.Done, line.Kind);

        var closed = false;
        window.Closed += (_, _) => closed = true;
        ControlHost.Press(window.CloseButton);
        await UiWait.UntilAsync(() => closed, "the window closed");
        context.AssertHealthy();
    });

    [Fact]
    public Task TheCommand_IsInTheToolsMenuAndThePalette_AndOpensTheWindow() => WpfTestHost.RunAsync(async () =>
    {
        var (created, _, quarantine) = await CreateAsync();
        await using var context = created;
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        await main.Shell.InitializeAsync();
        var shell = main.Shell;

        // Tools offers it right under the inactive accounts wizard, the palette has it.
        var tools = main.MainMenu.Items.OfType<MenuItem>()
            .Select(m => m.Items.OfType<MenuItem>().ToList())
            .Single(items => items.Any(i => CommandMenu.GetId(i) == "tools.inactiveAccounts"));
        var item = tools.Single(i => CommandMenu.GetId(i) == "tools.quarantineDelete");
        Assert.Equal(tools.FindIndex(i => CommandMenu.GetId(i) == "tools.inactiveAccounts") + 1, tools.IndexOf(item));
        Assert.True(CommandMenu.Apply(item, shell));
        Assert.Same(shell.ShowQuarantineDeleteCommand, item.Command);
        Assert.Equal("Delete quarantined accounts…", item.Header);
        Assert.Contains(shell.CommandPalette.Commands, c => c.Id == "tools.quarantineDelete");

        // The tree does not: the window chooses its OU.
        var views = context.Services.GetRequiredService<ViewLibrary>();
        var dialogs = context.Services.GetRequiredService<IDialogService>();
        var node = await shell.Tree.ExpandToAsync(quarantine, select: false);
        Assert.DoesNotContain(
            TreeMenu.Create(node!, shell, views, dialogs).OfType<MenuItem>(),
            i => ReferenceEquals(i.Command, shell.ShowQuarantineDeleteCommand));

        var opened = false;
        var drive = UiWait.DriveModalAsync<QuarantineDeleteWindow>(async window =>
        {
            opened = true;
            await UiWait.InitializedAsync(window.Initialization);
            Assert.Null(window.ViewModel.QuarantineDn);
            window.Close();
        });
        item.Command.Execute(item.CommandParameter);
        await drive;
        Assert.True(opened, "the menu item opened no window");
        context.AssertHealthy();
    });

    // ---- Helpers ------------------------------------------------------------------------------------------------

    /// <summary>
    /// The sample company with the OU <em>Kwarantanna</em>: disabled accounts noted 120 days ago (Jan Zwykły, the
    /// privileged Adam Admin, the service account Usługa Sieci, the computers WAW-PUSTY and WAW-BITLOCKER with a recovery
    /// key); every object has the default DACL of its class. Connects the default window.
    /// </summary>
    private static async Task<(UiTestContext Context, TestDialogService Dialogs, string Quarantine)> CreateAsync(bool recycleBin = true)
    {
        // Questions are scripted: no modal question can block a test.
        var (context, dialogs) = await TestDialogService.CreateContextAsync();
        var builder = context.Directory;
        builder.AddPermissionOptionSample(context.Company);
        var quarantine = builder.AddOu("Kwarantanna", context.Company.CompanyOu);
        builder.SetDefaultDacls(quarantine, builder.DomainControllersDn);
        var now = DateTimeOffset.UtcNow;
        var note = "[Sternik AD quarantine "
            + DateOnly.FromDateTime(DateTime.Now).AddDays(-120).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            + "]";

        Dictionary<string, object?> Noted(int userAccountControl, params (string Attribute, object? Value)[] values)
        {
            var result = new Dictionary<string, object?>
            {
                [Attr.WhenCreated] = now.AddDays(-800),
                [Attr.PwdLastSet] = now.AddDays(-500),
                [Attr.LastLogonTimestamp] = now.AddDays(-200),
                [Attr.UserAccountControl] = userAccountControl,
                [Attr.Description] = note,
            };
            foreach (var (attribute, value) in values)
            {
                result[attribute] = value;
            }

            return result;
        }

        var bitlocker = builder.AddComputer("WAW-BITLOCKER", quarantine, Noted(0x1002));
        builder.SetDefaultDacls(
            builder.AddUser("Jan", "Zwykły", quarantine, Noted(0x202)),
            builder.AddUser("Adam", "Admin", quarantine, Noted(0x202, (Attr.AdminCount, 1))),
            builder.AddUser("Usługa", "Sieci", quarantine, Noted(0x202, (Attr.ServicePrincipalName, "host/usluga"))),
            builder.AddComputer("WAW-PUSTY", quarantine, Noted(0x1002)),
            bitlocker,
            builder.AddBitLockerKey(bitlocker, Guid.NewGuid(), "111111-222222-333333", now.AddDays(-300)));
        context.Directory.Session.Info = context.Directory.Session.Info with { RecycleBinEnabled = recycleBin };
        await context.ConnectAsync();
        return (context, dialogs, quarantine);
    }

    private static async Task<QuarantineDeleteWindow> OpenAsync(UiTestContext context)
    {
        var viewModel = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateQuarantineDelete();
        var window = (QuarantineDeleteWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(viewModel);
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        return window;
    }

    private static CheckBox Box(QuarantineDeleteWindow window, string name) => UiWait.Descendants<CheckBox>(window.AccountsList)
        .Single(b => AutomationProperties.GetName(b) == $"Delete {name}");

    // The names in the order the list shows them (the sorting is the view's).
    private static List<string> Shown(QuarantineDeleteWindow window) =>
        [.. CollectionViewSource.GetDefaultView(window.AccountsList.ItemsSource).Cast<QuarantineDeleteRow>().Select(r => r.Name)];
}
