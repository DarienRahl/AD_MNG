using System.Windows.Automation;
using System.Windows.Controls;
using AdMng.App.Behaviors;
using AdMng.App.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.UpnSuffixes;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Services;
using AdMng.Presentation.Views;
using AdMng.Presentation.Wizards;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests;

/// <summary>
/// "UPN suffix change" (docs/dev/p3-wizards.md 4, 9) through the real window over the fake directory: the accounts of an OU
/// with their states and boxes, the suffix typed, picked from the list and kept while the list is read again, the change
/// plan executed and undone in the window, a source without accounts and the entry points. The binding-error listener of
/// the host is part of every assertion; the logic is covered by the view model tests.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class UpnSuffixWindowTests
{
    private const string Suffix = "firma.example";

    [Fact]
    public Task TheWindow_ShowsTheAccountsAndTheirStates_AndTheBoxesFollowTheSuffix() => WpfTestHost.RunAsync(async () =>
    {
        var (created, ou) = await CreateAsync();
        await using var context = created;
        var window = await OpenAsync(context, UpnSuffixStart.ForContainer(ou));
        var viewModel = window.ViewModel;
        var line = window.PageStatus;

        // One status line over the status of the window; the Details step is shown and the preview is not.
        Assert.Same(line, Assert.Single(UiWait.Descendants<StatusLine>(window)));
        Assert.Same(viewModel.Status.Current, line.Status);
        Assert.Equal("UPN suffix change – contoso.test", window.Title);
        Assert.True(window.DetailsPanel.IsVisible);
        Assert.False(window.PreviewPanel.IsVisible);
        Assert.Same(viewModel.NextCommand, window.NextButton.Command);
        Assert.Same(viewModel.Status.CancelCommand, window.NextButton.CancelCommand);
        Assert.True(window.NextButton.IsDefault);
        Assert.False(window.ExecuteButton.IsDefault);
        Assert.False(window.BackButton.IsVisible);
        Assert.False(window.ExecuteButton.IsVisible);
        Assert.True(window.CloseButton.IsCancel);
        Assert.False(window.ReadingRing.IsVisible);
        Assert.Equal("Source: contoso.test/Firma/UPN, with sub-OUs.", window.SourceNote.Text);
        Assert.False(window.NoAccounts.IsVisible);
        Assert.True(window.DependencyNote.IsVisible);
        Assert.False(window.ErrorNote.IsVisible);
        Assert.Equal(viewModel.SuffixChoices.Count, window.NewSuffixBox.Items.Count);
        Assert.Equal(viewModel.FromChoices.Count, window.FromSuffixBox.Items.Count);

        // Nothing is evaluated without a suffix: no box can be set, and nothing can be planned.
        Assert.Equal(4, window.AccountsList.Items.Count);
        var boxes = UiWait.Descendants<CheckBox>(window.AccountsList).ToList();
        Assert.Equal(4, boxes.Count);
        Assert.All(boxes, b => Assert.False(b.IsEnabled));
        Assert.False(window.NextButton.IsEnabled);

        // A typed suffix: the new logon names, and a box per account that can change.
        window.NewSuffixBox.Text = Suffix;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal(Suffix, viewModel.NewSuffix);
        Assert.Contains(UiWait.Descendants<TextBlock>(window.AccountsList), t => t.Text == "jan.nowak@firma.example");
        Assert.Contains(UiWait.Descendants<TextBlock>(window.AccountsList), t => t.Text == "Will change");
        Assert.True(Box(window, "Jan Nowak").IsChecked);
        Assert.True(Box(window, "Jan Nowak").IsEnabled);
        Assert.False(Box(window, "Adam Bąk").IsChecked);
        Assert.True(Box(window, "Adam Bąk").IsEnabled);
        Assert.False(Box(window, "Ewa Wójcik").IsEnabled);
        Assert.True(window.NextButton.IsEnabled);
        Assert.Equal(2, viewModel.IncludedCount);

        Box(window, "Jan Nowak").IsChecked = false;
        Assert.Equal(1, viewModel.IncludedCount);
        Box(window, "Jan Nowak").IsChecked = true;

        // The suffix to change from leaves the others out.
        window.FromSuffixBox.SelectedValue = "old.example";
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal("old.example", viewModel.FromSuffix);
        Assert.False(Box(window, "Jan Nowak").IsEnabled);
        Assert.True(Box(window, "Zofia Żak").IsChecked);

        // A suffix of the list, and reading again replaces the items of both boxes: what was chosen stays.
        window.NewSuffixBox.SelectedItem = viewModel.SuffixChoices.Single(c => c.Suffix == "contoso.test");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal("contoso.test", window.NewSuffixBox.Text);
        Assert.Equal("contoso.test", viewModel.NewSuffix);
        await viewModel.ReadAgainCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal("contoso.test", viewModel.NewSuffix);
        Assert.Equal("contoso.test", window.NewSuffixBox.Text);
        Assert.Equal("old.example", viewModel.FromSuffix);
        Assert.Equal("old.example", window.FromSuffixBox.SelectedValue);
        Assert.Equal(UpnAccountState.WillChange, viewModel.Rows.Single(r => r.Name == "Zofia Żak").State);
        Assert.True(Box(window, "Zofia Żak").IsChecked);

        // What is no suffix is said next to the fields, and nothing is planned.
        window.NewSuffixBox.Text = "not a suffix";
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(window.ErrorNote.IsVisible);
        Assert.False(window.NextButton.IsEnabled);
        context.AssertHealthy();

        window.Close();
        await UiTestSupport.WaitForIdleAsync();
        context.AssertHealthy();
    });

    [Fact]
    public Task Next_ShowsThePlanInTheWindow_ExecuteChangesTheSuffix_UndoRestoresIt() => WpfTestHost.RunAsync(async () =>
    {
        var (created, ou) = await CreateAsync();
        await using var context = created;
        var session = context.Directory.Session;
        var jan = $"CN=Jan Nowak,{ou}";
        var zofia = $"CN=Zofia Żak,{ou}";
        var window = await OpenAsync(context, UpnSuffixStart.ForContainer(ou));
        var viewModel = window.ViewModel;
        var line = window.PageStatus;
        window.NewSuffixBox.Text = Suffix;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);

        ControlHost.Press(window.NextButton);
        await UiWait.UntilAsync(() => viewModel.IsPreviewStep && window.PreviewBody.RowsList.Items.Count > 0, "the plan is shown");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var preview = Assert.IsType<ChangePlanPreviewViewModel>(viewModel.Preview);

        Assert.False(window.DetailsPanel.IsVisible);
        Assert.True(window.PreviewPanel.IsVisible);
        Assert.Same(line, Assert.Single(UiWait.Descendants<StatusLine>(window)));
        Assert.Same(preview.Status.Current, line.Status);
        Assert.Equal("UPN suffix change to @firma.example", window.ChangeTitleText.Text);
        Assert.Equal(preview.Rows.Count, window.PreviewBody.RowsList.Items.Count);
        Assert.False(window.NextButton.IsVisible);
        Assert.True(window.BackButton.IsVisible);
        Assert.False(window.ExecuteButton.IsDefault);
        Assert.False(window.NextButton.IsDefault);
        Assert.Same(preview.ExecuteCommand, window.ExecuteButton.Command);
        Assert.Equal("Close", window.CloseButton.Content);

        // Back keeps the choices.
        ControlHost.Press(window.BackButton);
        await UiWait.UntilAsync(() => viewModel.IsDetailsStep && window.DetailsPanel.IsVisible, "the choices again");
        Assert.Equal(Suffix, window.NewSuffixBox.Text);
        ControlHost.Press(window.NextButton);
        await UiWait.UntilAsync(() => viewModel.IsPreviewStep && window.PreviewBody.RowsList.Items.Count > 0, "the plan again");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        preview = Assert.IsType<ChangePlanPreviewViewModel>(viewModel.Preview);

        ControlHost.Press(window.ExecuteButton);
        await UiWait.UntilAsync(() => preview.IsResultsStep, "the logon names were changed");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal("jan.nowak@firma.example", Assert.Single(session.GetValues(jan, Attr.UserPrincipalName)));
        Assert.Equal("zofia.zak@firma.example", Assert.Single(session.GetValues(zofia, Attr.UserPrincipalName)));
        Assert.Same(window.PreviewBody.ResultsTab, window.PreviewBody.PreviewTabs.SelectedItem);
        Assert.True(window.UndoButton.IsVisible);
        Assert.False(window.BackButton.IsEnabled);
        Assert.Equal(PageStatusKind.Done, line.Kind);

        ControlHost.Press(window.UndoButton);
        await UiWait.UntilAsync(() => preview.IsRollbackPreview && preview.IsPreviewStep, "the undo plan is shown");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        ControlHost.Press(window.ExecuteButton);
        await UiWait.UntilAsync(() => preview.IsResultsStep && window.BackButton.IsEnabled, "the logon names were restored");
        Assert.Equal("jan.nowak@contoso.test", Assert.Single(session.GetValues(jan, Attr.UserPrincipalName)));
        Assert.Equal("zofia.zak@old.example", Assert.Single(session.GetValues(zofia, Attr.UserPrincipalName)));

        var closed = false;
        window.Closed += (_, _) => closed = true;
        ControlHost.Press(window.CloseButton);
        await UiWait.UntilAsync(() => closed, "the window closed");
        context.AssertHealthy();
    });

    [Fact]
    public Task ASourceWithoutAccounts_SaysSo_AndNothingCanBePlanned() => WpfTestHost.RunAsync(async () =>
    {
        var (created, _) = await CreateAsync();
        await using var context = created;
        var window = await OpenAsync(context, UpnSuffixStart.ForContainer(context.Company.ComputersOu));

        Assert.True(window.NoAccounts.IsVisible);
        Assert.Equal("There is no user or inetOrgPerson account to change.", window.NoAccounts.Message);
        window.NewSuffixBox.Text = Suffix;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.False(window.NextButton.IsEnabled);
        Assert.True(window.CloseButton.IsEnabled);
        context.AssertHealthy();

        window.Close();
        await UiTestSupport.WaitForIdleAsync();
        context.AssertHealthy();
    });

    [Fact]
    public Task TheCommands_AreInTheMenusAndTheTree_AndOpenTheWindowOverTheChoice() => WpfTestHost.RunAsync(async () =>
    {
        var (created, ou) = await CreateAsync();
        await using var context = created;
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        await main.Shell.InitializeAsync();
        await main.Shell.NavigateAsync(ListLocation.ForContainer(ou));
        await UiTestSupport.WaitForIdleAsync();
        var shell = main.Shell;
        var document = shell.SelectedDocument!;
        document.SelectedItem = document.Items.Single(r => r.Dn == $"CN=Jan Nowak,{ou}");

        // The context menu of the list and the Action menu have both commands; for a user only the first can run.
        var list = main.SelectedListView!.ListControl;
        var menu = list.ContextMenu!;
        menu.PlacementTarget = list;
        menu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync();
        var item = Assert.Single(menu.Items.OfType<MenuItem>(), i => CommandMenu.GetId(i) == "object.changeUpnSuffix");
        var members = Assert.Single(menu.Items.OfType<MenuItem>(), i => CommandMenu.GetId(i) == "object.changeMemberUpnSuffix");
        Assert.Same(shell.ChangeUpnSuffixCommand, item.Command);
        Assert.Same(shell.ChangeMemberUpnSuffixCommand, members.Command);
        Assert.Equal("Change UPN suffix...", item.Header);
        Assert.Equal("Change UPN suffix of members...", members.Header);
        Assert.True(item.IsEnabled);
        Assert.False(members.IsEnabled);
        menu.IsOpen = false;
        Assert.Contains(AllMenuItems(main.MainMenu), i => CommandMenu.GetId(i) == "object.changeUpnSuffix");
        Assert.Contains(AllMenuItems(main.MainMenu), i => CommandMenu.GetId(i) == "object.changeMemberUpnSuffix");

        // The tree: a container of the tree is its own source.
        var views = context.Services.GetRequiredService<ViewLibrary>();
        var dialogs = context.Services.GetRequiredService<IDialogService>();
        var tree = TreeMenu.Create(shell.Tree.DomainNode!, shell, views, dialogs).OfType<MenuItem>()
            .Single(i => ReferenceEquals(i.Command, shell.ChangeUpnSuffixCommand));
        Assert.Equal(shell.Tree.DomainNode!.Dn, tree.CommandParameter);
        Assert.True(tree.Command.CanExecute(tree.CommandParameter));

        var opened = false;
        var drive = UiWait.DriveModalAsync<UpnSuffixWindow>(async window =>
        {
            opened = true;
            await UiWait.InitializedAsync(window.Initialization);
            Assert.Equal("Source: the selection, objects: 1.", window.ViewModel.SourceText);
            Assert.Equal(["Jan Nowak"], window.ViewModel.Rows.Select(r => r.Name));
            window.Close();
        });
        await shell.ChangeUpnSuffixCommand.ExecuteAsync(null);
        await drive;
        Assert.True(opened, "the command opened no window");
        context.AssertHealthy();
    });

    // ---- Helpers ------------------------------------------------------------------------------------------------

    /// <summary>
    /// The sample company with a forest of one domain, two more UPN suffixes and the OU <em>UPN</em>: Jan Nowak (changes),
    /// Zofia Żak (disabled, another suffix), Adam Bąk (protected) and Ewa Wójcik (no logon name). Connects the default
    /// window.
    /// </summary>
    private static async Task<(UiTestContext Context, string Ou)> CreateAsync()
    {
        // Questions are scripted: no modal question can block a test.
        var (context, _) = await TestDialogService.CreateContextAsync();
        var builder = context.Directory;
        var configuration = builder.Session.Info.ConfigurationNamingContext;
        builder.AddContainer("Configuration", builder.DomainDn);
        builder.AddContainer("Partitions", configuration, new Dictionary<string, object?> { ["uPNSuffixes"] = new[] { Suffix, "contoso.example" } });
        builder.Session.Seed($"CN=CONTOSO,CN=Partitions,{configuration}", new Dictionary<string, object?>
        {
            [Attr.ObjectClass] = new[] { "top", "crossRef" },
            ["systemFlags"] = 3,
            ["dnsRoot"] = "contoso.test",
            ["nCName"] = builder.DomainDn,
        });
        var ou = builder.AddOu("UPN", context.Company.CompanyOu);
        builder.AddUser("Jan", "Nowak", ou);
        builder.AddUser("Zofia", "Żak", ou, new Dictionary<string, object?>
        {
            [Attr.UserPrincipalName] = "zofia.zak@old.example",
            [Attr.UserAccountControl] = 0x202,
        });
        builder.AddUser("Adam", "Bąk", ou, new Dictionary<string, object?> { [Attr.AdminCount] = 1 });
        builder.AddUser("Ewa", "Wójcik", ou, new Dictionary<string, object?> { [Attr.UserPrincipalName] = null });
        await context.ConnectAsync();
        return (context, ou);
    }

    private static async Task<UpnSuffixWindow> OpenAsync(UiTestContext context, UpnSuffixStart start)
    {
        var viewModel = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateUpnSuffixChange(start);
        var window = (UpnSuffixWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(viewModel);
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        return window;
    }

    private static CheckBox Box(UpnSuffixWindow window, string name) => UiWait.Descendants<CheckBox>(window.AccountsList)
        .Single(b => AutomationProperties.GetName(b) == $"Change the logon name of {name}");

    private static IEnumerable<MenuItem> AllMenuItems(ItemsControl root)
    {
        foreach (var item in root.Items.OfType<MenuItem>())
        {
            yield return item;
            foreach (var child in AllMenuItems(item))
            {
                yield return child;
            }
        }
    }
}
