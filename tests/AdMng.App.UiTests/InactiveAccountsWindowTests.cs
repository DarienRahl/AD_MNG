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
/// "Inactive accounts" (docs/dev/p3-inactive-wizard.md 9) through the real window over the fake directory: nothing before
/// "Find", the accounts with their boxes and reasons, the switches, the sorting, the quarantine OU, the change plan executed
/// and undone in the window, and the entry points. The binding-error listener of the host is part of every assertion; the
/// logic is covered by the view model tests.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class InactiveAccountsWindowTests
{
    [Fact]
    public Task TheWindow_ReadsOnFind_AndShowsBoxesReasonsAndTotals() => WpfTestHost.RunAsync(async () =>
    {
        var (created, dialogs, ou) = await CreateAsync();
        await using var context = created;
        var window = await OpenAsync(context, new InactiveAccountsStart(ou.Accounts));
        var viewModel = window.ViewModel;
        var line = window.PageStatus;

        // One status line, the Details step, nothing read: the status line says what to do.
        Assert.Same(line, Assert.Single(UiWait.Descendants<StatusLine>(window)));
        Assert.Same(viewModel.Status.Current, line.Status);
        Assert.Equal("Inactive accounts – contoso.test", window.Title);
        Assert.True(window.DetailsPanel.IsVisible);
        Assert.False(window.PreviewPanel.IsVisible);
        Assert.Equal("Choose what to search and press Find.", viewModel.Status.Current.Message);
        Assert.Empty(window.AccountsList.Items);
        Assert.False(window.NoAccounts.IsVisible);
        Assert.False(window.ErrorNote.IsVisible);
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
        Assert.False(window.SelectSuggestedButton.IsEnabled);
        Assert.False(window.ClearButton.IsEnabled);
        Assert.False(window.CheckDomainControllersButton.IsEnabled);
        Assert.False(window.PropertiesButton.IsEnabled);
        Assert.Equal("contoso.test/Firma/Stare", window.ScopeText.Text);
        Assert.Equal("90", window.InactiveDaysBox.Text);
        Assert.Equal("180", window.RecentlyCreatedDaysBox.Text);
        Assert.Equal("(not chosen)", window.QuarantineText.Text);
        Assert.Equal("Disabled: inactive account", window.NoteBox.Text);

        ControlHost.Press(window.FindButton);
        await UiWait.UntilAsync(() => viewModel.IsComplete && window.AccountsList.Items.Count == 4, "the accounts are listed");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        Assert.False(window.FindButton.IsDefault);
        Assert.True(window.NextButton.IsDefault);
        Assert.Equal("Listed: 4. Checked: 2. Privileged: 1.", viewModel.Status.Current.Message);
        Assert.True(Box(window, "Jan Zwykły").IsChecked);
        Assert.True(Box(window, "WAW-STARY").IsChecked);
        Assert.False(Box(window, "Adam Admin").IsChecked);
        Assert.True(Box(window, "Adam Admin").IsEnabled);
        Assert.False(Box(window, "Usługa Sieci").IsChecked);
        Assert.Contains(UiWait.Descendants<TextBlock>(window.AccountsList), t => t.Text == "Service account");
        Assert.Contains(UiWait.Descendants<TextBlock>(window.AccountsList), t => t.Text == "Privileged account");
        Assert.Contains(UiWait.Descendants<TextBlock>(window.AccountsList), t => t.Text == "contoso.test/Firma/Stare");
        Assert.False(window.NoAccounts.IsVisible);
        Assert.True(window.NextButton.IsEnabled);
        Assert.True(window.SelectSuggestedButton.IsEnabled);
        Assert.True(window.CheckDomainControllersButton.IsEnabled);

        // A box, and the buttons for all of them.
        Box(window, "Jan Zwykły").IsChecked = false;
        Assert.Equal(1, viewModel.IncludedCount);
        ControlHost.Press(window.ClearButton);
        await UiWait.UntilAsync(() => viewModel.IncludedCount == 0, "nothing is checked");
        Assert.False(window.NextButton.IsEnabled);
        ControlHost.Press(window.SelectSuggestedButton);
        await UiWait.UntilAsync(() => viewModel.IncludedCount == 2, "the suggested accounts");
        Assert.True(Box(window, "Jan Zwykły").IsChecked);

        // A switch changes the boxes; nothing is read again.
        window.ServiceAccountsBox.IsChecked = false;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(Box(window, "Usługa Sieci").IsChecked);
        Assert.Equal(4, window.AccountsList.Items.Count);

        // The row under the mouse or the keyboard: its properties.
        dialogs.RecordPropertiesOnly = true;
        window.AccountsList.SelectedItem = viewModel.Rows.Single(r => r.Name == "Jan Zwykły");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(window.PropertiesButton.IsEnabled);
        ControlHost.Press(window.PropertiesButton);
        await UiWait.UntilAsync(() => dialogs.OpenedProperties.Count == 1, "the properties of the row");
        Assert.Equal($"CN=Jan Zwykły,{ou.Accounts}", dialogs.OpenedProperties[0]);

        // A column header sorts: ascending, descending, then the order of the search again.
        var byName = viewModel.Rows.Select(r => r.Name).ToList();
        window.Sort(window.LastLogonColumn);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal(["Usługa Sieci", "Adam Admin", "WAW-STARY", "Jan Zwykły"], Shown(window));
        Assert.NotNull(window.LastLogonColumn.HeaderTemplate);
        window.Sort(window.LastLogonColumn);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal(["Jan Zwykły", "WAW-STARY", "Adam Admin", "Usługa Sieci"], Shown(window));
        window.Sort(window.LastLogonColumn);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal(byName, Shown(window));
        Assert.Null(window.LastLogonColumn.HeaderTemplate);
        window.Sort(window.IncludeColumn);
        Assert.Equal(byName, Shown(window));

        // What is searched changed: the list is dropped and Find is Enter again.
        window.ComputersBox.IsChecked = false;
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
    public Task Next_AsksForTheQuarantineOu_ShowsThePlan_ExecutesAndUndoes() => WpfTestHost.RunAsync(async () =>
    {
        var (created, dialogs, ou) = await CreateAsync();
        await using var context = created;
        var session = context.Directory.Session;
        var jan = $"CN=Jan Zwykły,{ou.Accounts}";
        var moved = $"CN=Jan Zwykły,{ou.Quarantine}";
        var window = await OpenAsync(context, new InactiveAccountsStart(ou.Accounts));
        var viewModel = window.ViewModel;
        var line = window.PageStatus;
        ControlHost.Press(window.FindButton);
        await UiWait.UntilAsync(() => viewModel.IsComplete, "the accounts are listed");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        // Next without a quarantine OU says why, next to the fields.
        ControlHost.Press(window.NextButton);
        await UiWait.UntilAsync(() => window.ErrorNote.IsVisible, "the reason");
        Assert.Equal("Choose the quarantine OU.", window.ErrorText.Text);
        Assert.True(viewModel.IsDetailsStep);

        dialogs.PickedContainers.Enqueue(ou.Quarantine);
        ControlHost.Press(window.ChooseQuarantineButton);
        await UiWait.UntilAsync(() => viewModel.QuarantineDn is not null, "the OU is chosen");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal("contoso.test/Firma/Kwarantanna", window.QuarantineText.Text);
        Assert.False(window.ErrorNote.IsVisible);

        ControlHost.Press(window.NextButton);
        await UiWait.UntilAsync(() => viewModel.IsPreviewStep && window.PreviewBody.RowsList.Items.Count > 0, "the plan is shown");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var preview = Assert.IsType<ChangePlanPreviewViewModel>(viewModel.Preview);
        Assert.False(window.DetailsPanel.IsVisible);
        Assert.True(window.PreviewPanel.IsVisible);
        Assert.Same(line, Assert.Single(UiWait.Descendants<StatusLine>(window)));
        Assert.Same(preview.Status.Current, line.Status);
        Assert.Equal("Disable and move inactive accounts (2)", window.ChangeTitleText.Text);
        Assert.False(window.NextButton.IsVisible);
        Assert.False(window.NextButton.IsDefault);
        Assert.False(window.ExecuteButton.IsDefault);
        Assert.True(window.BackButton.IsVisible);
        Assert.Same(preview.ExecuteCommand, window.ExecuteButton.Command);
        Assert.Equal("Close", window.CloseButton.Content);

        // Execution asks for the number of objects (they are moved), writes, and can be undone.
        ControlHost.Press(window.ExecuteButton);
        await UiWait.UntilAsync(() => preview.IsResultsStep, "the accounts were moved");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.NotEmpty(dialogs.Confirmations);
        Assert.False(session.Exists(jan));
        Assert.True(session.Exists(moved));
        Assert.Contains("[Sternik AD quarantine", Assert.Single(session.GetValues(moved, Attr.Description).OfType<string>()), StringComparison.Ordinal);
        Assert.Same(window.PreviewBody.ResultsTab, window.PreviewBody.PreviewTabs.SelectedItem);
        Assert.True(window.UndoButton.IsVisible);
        Assert.False(window.BackButton.IsEnabled);
        Assert.Equal(PageStatusKind.Done, line.Kind);

        ControlHost.Press(window.UndoButton);
        await UiWait.UntilAsync(() => preview.IsRollbackPreview && preview.IsPreviewStep, "the undo plan is shown");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        ControlHost.Press(window.ExecuteButton);
        await UiWait.UntilAsync(() => preview.IsResultsStep && window.BackButton.IsEnabled, "the accounts are back");
        Assert.True(session.Exists(jan));
        Assert.Empty(session.GetValues(jan, Attr.Description));

        var closed = false;
        window.Closed += (_, _) => closed = true;
        ControlHost.Press(window.CloseButton);
        await UiWait.UntilAsync(() => closed, "the window closed");
        context.AssertHealthy();
    });

    [Fact]
    public Task TheCommands_AreInTheToolsMenuThePaletteAndTheTree_AndOpenTheWindow() => WpfTestHost.RunAsync(async () =>
    {
        var (created, _, ou) = await CreateAsync();
        await using var context = created;
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        await main.Shell.InitializeAsync();
        var shell = main.Shell;

        // Tools offers it right under the computer review, the palette has it.
        var tools = main.MainMenu.Items.OfType<MenuItem>()
            .Select(m => m.Items.OfType<MenuItem>().ToList())
            .Single(items => items.Any(i => CommandMenu.GetId(i) == "tools.computerReview"));
        var item = tools.Single(i => CommandMenu.GetId(i) == "tools.inactiveAccounts");
        Assert.Equal(tools.FindIndex(i => CommandMenu.GetId(i) == "tools.computerReview") + 1, tools.IndexOf(item));
        Assert.True(CommandMenu.Apply(item, shell));
        Assert.Same(shell.ShowInactiveAccountsCommand, item.Command);
        Assert.Null(item.CommandParameter);
        Assert.Equal("Inactive accounts…", item.Header);
        Assert.Contains(shell.CommandPalette.Commands, c => c.Id == "tools.inactiveAccounts");

        // The tree: a domain, an OU or a container is its own scope.
        var views = context.Services.GetRequiredService<ViewLibrary>();
        var dialogs = context.Services.GetRequiredService<IDialogService>();
        var node = await shell.Tree.ExpandToAsync(ou.Accounts, select: false);
        var tree = TreeMenu.Create(node!, shell, views, dialogs).OfType<MenuItem>()
            .Single(i => ReferenceEquals(i.Command, shell.ShowInactiveAccountsCommand));
        Assert.Equal(ou.Accounts, tree.CommandParameter);
        Assert.True(tree.Command.CanExecute(tree.CommandParameter));

        var opened = false;
        var drive = UiWait.DriveModalAsync<InactiveAccountsWindow>(async window =>
        {
            opened = true;
            await UiWait.InitializedAsync(window.Initialization);
            Assert.Equal("contoso.test/Firma/Stare", window.ViewModel.ScopeText);
            window.Close();
        });
        tree.Command.Execute(tree.CommandParameter);
        await drive;
        Assert.True(opened, "the tree's command opened no window");
        context.AssertHealthy();
    });

    // ---- Helpers ------------------------------------------------------------------------------------------------

    private sealed record Ous(string Accounts, string Quarantine);

    /// <summary>
    /// The sample company with the OU <em>Stare</em> (Jan Zwykły, the privileged Adam Admin, the service account Usługa
    /// Sieci and the computer WAW-STARY, all inactive) and an empty OU <em>Kwarantanna</em>; every object has the default
    /// DACL of its class. Connects the default window.
    /// </summary>
    private static async Task<(UiTestContext Context, TestDialogService Dialogs, Ous Ous)> CreateAsync()
    {
        // Questions are scripted: no modal question can block a test.
        var (context, dialogs) = await TestDialogService.CreateContextAsync();
        var builder = context.Directory;
        builder.AddPermissionOptionSample(context.Company);
        var accounts = builder.AddOu("Stare", context.Company.CompanyOu);
        var quarantine = builder.AddOu("Kwarantanna", context.Company.CompanyOu);
        builder.SetDefaultDacls(accounts, quarantine, builder.DomainControllersDn);
        var now = DateTimeOffset.UtcNow;

        Dictionary<string, object?> Inactive(int logonDaysAgo, params (string Attribute, object? Value)[] values)
        {
            var result = new Dictionary<string, object?>
            {
                [Attr.WhenCreated] = now.AddDays(-800),
                [Attr.PwdLastSet] = now.AddDays(-500),
                [Attr.LastLogonTimestamp] = now.AddDays(-logonDaysAgo),
            };
            foreach (var (attribute, value) in values)
            {
                result[attribute] = value;
            }

            return result;
        }

        builder.SetDefaultDacls(
            builder.AddUser("Jan", "Zwykły", accounts, Inactive(200)),
            builder.AddUser("Adam", "Admin", accounts, Inactive(300, (Attr.AdminCount, 1))),
            builder.AddUser("Usługa", "Sieci", accounts, Inactive(400, (Attr.ServicePrincipalName, "host/usluga"))),
            builder.AddComputer("WAW-STARY", accounts, Inactive(250)));
        await context.ConnectAsync();
        return (context, dialogs, new Ous(accounts, quarantine));
    }

    private static async Task<InactiveAccountsWindow> OpenAsync(UiTestContext context, InactiveAccountsStart start)
    {
        var viewModel = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateInactiveAccounts(start);
        var window = (InactiveAccountsWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(viewModel);
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        return window;
    }

    private static CheckBox Box(InactiveAccountsWindow window, string name) => UiWait.Descendants<CheckBox>(window.AccountsList)
        .Single(b => AutomationProperties.GetName(b) == $"Disable {name}");

    // The names in the order the list shows them (the sorting is the view's).
    private static List<string> Shown(InactiveAccountsWindow window) =>
        [.. CollectionViewSource.GetDefaultView(window.AccountsList.ItemsSource).Cast<InactiveAccountRow>().Select(r => r.Name)];
}
