using System.Windows.Automation;
using System.Windows.Controls;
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
using AdMng.Presentation.Lists;
using AdMng.Presentation.Wizards;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests;

/// <summary>
/// "Copy memberships" (docs/dev/p3-wizards.md 5, 9) through the real window over the fake directory: the source, its groups
/// and the accounts to add, the change plan executed and undone in the window, an account that cannot be copied and the
/// entry points. The object picker is scripted. The binding-error listener of the host is part of every assertion; the
/// logic is covered by the view model tests.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class CopyMembershipsWindowTests
{
    private const string Project = "GG_Projekt_Żółw";

    private const string Protected = "GG_Admini_Serwerów";

    [Fact]
    public Task TheWindow_ShowsTheSourceAndItsGroups_AndTheAccountsAreAddedAndRemoved() => WpfTestHost.RunAsync(async () =>
    {
        var (created, dialogs) = await CreateAsync();
        await using var context = created;
        var jan = context.Company.JanKowalski;
        var window = await OpenAsync(context, Anna(context));
        var viewModel = window.ViewModel;
        var line = window.PageStatus;

        // One status line over the status of the window; the Details step is shown and the preview is not.
        Assert.Same(line, Assert.Single(UiWait.Descendants<StatusLine>(window)));
        Assert.Same(viewModel.Status.Current, line.Status);
        Assert.Equal("Copy memberships: Anna Kowalska – contoso.test", window.Title);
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
        Assert.Equal("Anna Kowalska", window.SourceNameText.Text);
        Assert.Equal("anna.kowalska", window.SourceLogonText.Text);
        Assert.Equal("contoso.test/Firma/Pracownicy/IT", window.SourcePathText.Text);

        // The groups with a box each (the protected one unchecked), and what is not copied.
        Assert.Equal(3, window.GroupsList.Items.Count);
        var boxes = UiWait.Descendants<CheckBox>(window.GroupsList).ToList();
        Assert.Equal(3, boxes.Count);
        Assert.False(boxes.Single(b => AutomationProperties.GetName(b) == Protected).IsChecked);
        Assert.True(boxes.Single(b => AutomationProperties.GetName(b) == Project).IsChecked);
        Assert.True(window.NotCopiedPanel.IsVisible);
        Assert.Contains(viewModel.NotCopied, r => r.Name == "Domain Users");
        Assert.Equal(viewModel.NotCopied.Count, window.NotCopiedList.Items.Count);
        Assert.Empty(window.MessagesList.Items);

        // No account yet: an empty state with the action, and nothing to plan.
        Assert.True(window.NoTargets.IsVisible);
        Assert.Same(viewModel.AddTargetsCommand, window.NoTargets.ActionCommand);
        Assert.Same(viewModel.AddTargetsCommand, window.AddTargetsButton.Command);
        Assert.False(window.NextButton.IsEnabled);

        dialogs.PickedObjects.Enqueue([jan, context.Company.Computer1]);
        ControlHost.Press(window.AddTargetsButton);
        await UiWait.UntilAsync(() => window.TargetsList.Items.Count == 2, "the accounts were added");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.False(window.NoTargets.IsVisible);
        Assert.True(window.NextButton.IsEnabled);
        Assert.Contains(UiWait.Descendants<TextBlock>(window.TargetsList), t => t.Text == "Jan Kowalski");
        Assert.Contains(UiWait.Descendants<TextBlock>(window.TargetsList), t => t.Text == "User");
        Assert.Contains(UiWait.Descendants<TextBlock>(window.GroupsList), t => t.Text == "Already a member: 1 of 2");

        // A box leaves a group out.
        boxes.Single(b => AutomationProperties.GetName(b) == Project).IsChecked = false;
        Assert.False(viewModel.Groups.Single(g => g.Name == Project).IsSelected);

        // Each account can be removed again.
        var remove = UiWait.Descendants<Button>(window.TargetsList)
            .Single(b => b.Name == "RemoveButton" && ((MembershipTargetRow)b.DataContext).Name == "Jan Kowalski");
        Assert.Equal("Remove from the list: Jan Kowalski", AutomationProperties.GetName(remove));
        ControlHost.Press(remove);
        await UiWait.UntilAsync(() => window.TargetsList.Items.Count == 1, "the account was removed");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal([context.Company.Computer1], viewModel.Targets.Select(t => t.DistinguishedName));
        context.AssertHealthy();

        window.Close();
        await UiTestSupport.WaitForIdleAsync();
        context.AssertHealthy();
    });

    [Fact]
    public Task Next_ShowsThePlanInTheWindow_ExecuteAddsTheMemberships_UndoRemovesThem() => WpfTestHost.RunAsync(async () =>
    {
        var (created, _) = await CreateAsync();
        await using var context = created;
        var jan = context.Company.JanKowalski;
        var computer = context.Company.Computer1;
        var project = $"CN={Project},{context.Company.GroupsOu}";
        var session = context.Directory.Session;
        var before = session.GetValues(project, Attr.Member).ToArray();
        var window = await OpenAsync(context, Anna(context), jan, computer);
        var viewModel = window.ViewModel;
        var line = window.PageStatus;

        ControlHost.Press(window.NextButton);
        await UiWait.UntilAsync(() => viewModel.IsPreviewStep && window.PreviewBody.RowsList.Items.Count > 0, "the plan is shown");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var preview = Assert.IsType<ChangePlanPreviewViewModel>(viewModel.Preview);

        Assert.False(window.DetailsPanel.IsVisible);
        Assert.True(window.PreviewPanel.IsVisible);
        Assert.Same(line, Assert.Single(UiWait.Descendants<StatusLine>(window)));
        Assert.Same(preview.Status.Current, line.Status);
        Assert.Equal(preview.ChangeTitle, window.ChangeTitleText.Text);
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
        Assert.Equal(2, window.TargetsList.Items.Count);
        ControlHost.Press(window.NextButton);
        await UiWait.UntilAsync(() => viewModel.IsPreviewStep && window.PreviewBody.RowsList.Items.Count > 0, "the plan again");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        preview = Assert.IsType<ChangePlanPreviewViewModel>(viewModel.Preview);

        ControlHost.Press(window.ExecuteButton);
        await UiWait.UntilAsync(() => preview.IsResultsStep, "the accounts were added");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Contains(jan, session.GetValues(project, Attr.Member));
        Assert.Contains(computer, session.GetValues(project, Attr.Member));
        Assert.Same(window.PreviewBody.ResultsTab, window.PreviewBody.PreviewTabs.SelectedItem);
        Assert.True(window.UndoButton.IsVisible);
        Assert.False(window.BackButton.IsEnabled);
        Assert.Equal(PageStatusKind.Done, line.Kind);

        ControlHost.Press(window.UndoButton);
        await UiWait.UntilAsync(() => preview.IsRollbackPreview && preview.IsPreviewStep, "the undo plan is shown");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        ControlHost.Press(window.ExecuteButton);
        await UiWait.UntilAsync(() => preview.IsResultsStep && window.BackButton.IsEnabled, "the memberships were removed again");
        Assert.Equal(before, session.GetValues(project, Attr.Member).ToArray());

        var closed = false;
        window.Closed += (_, _) => closed = true;
        ControlHost.Press(window.CloseButton);
        await UiWait.UntilAsync(() => closed, "the window closed");
        context.AssertHealthy();
    });

    [Fact]
    public Task AnAccountThatCannotBeCopied_IsSaid_AndNothingCanBeChosen() => WpfTestHost.RunAsync(async () =>
    {
        var (created, _) = await CreateAsync();
        await using var context = created;
        var window = await OpenAsync(context, context.Company.GroupIt);

        Assert.Equal(PageStatusKind.Error, window.PageStatus.Kind);
        Assert.False(window.AddTargetsButton.IsEnabled);
        Assert.False(window.GroupsList.IsEnabled);
        Assert.False(window.NoTargets.IsVisible);
        Assert.False(window.NextButton.IsEnabled);
        Assert.True(window.CloseButton.IsEnabled);
        context.AssertHealthy();

        window.Close();
        await UiTestSupport.WaitForIdleAsync();
    });

    [Fact]
    public Task TheCommand_IsInTheMenus_ForAccounts_AndOpensTheWindowForTheSource() => WpfTestHost.RunAsync(async () =>
    {
        var (created, _) = await CreateAsync();
        await using var context = created;
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        await main.Shell.InitializeAsync();
        await main.Shell.NavigateAsync(ListLocation.ForContainer(context.Company.ItOu));
        await UiTestSupport.WaitForIdleAsync();
        var shell = main.Shell;
        var document = shell.SelectedDocument!;
        document.SelectedItem = document.Items.Single(r => r.Dn == Anna(context));

        // The context menu of the list and the Action menu have it, under "Add to a group...".
        var list = main.SelectedListView!.ListControl;
        var menu = list.ContextMenu!;
        menu.PlacementTarget = list;
        menu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync();
        var item = Assert.Single(menu.Items.OfType<MenuItem>(), i => CommandMenu.GetId(i) == "object.copyMemberships");
        Assert.Same(shell.CopyMembershipsCommand, item.Command);
        Assert.Equal("Copy memberships...", item.Header);
        Assert.True(item.IsEnabled);
        var ids = menu.Items.OfType<MenuItem>().Select(CommandMenu.GetId).ToList();
        Assert.Equal(ids.IndexOf("object.addToGroup") + 1, ids.IndexOf("object.copyMemberships"));
        menu.IsOpen = false;

        // Asked through its command: while its submenu is closed, WPF reports the item as enabled.
        var action = Assert.Single(AllMenuItems(main.MainMenu), i => CommandMenu.GetId(i) == "object.copyMemberships");
        Assert.Same(shell.CopyMembershipsCommand, action.Command);

        var opened = false;
        var drive = UiWait.DriveModalAsync<CopyMembershipsWindow>(async window =>
        {
            opened = true;
            await UiWait.InitializedAsync(window.Initialization);
            Assert.Equal("Anna Kowalska", window.ViewModel.SourceName);
            window.Close();
        });
        await shell.CopyMembershipsCommand.ExecuteAsync(null);
        await drive;
        Assert.True(opened, "the command opened no window");
        context.AssertHealthy();
    });

    // ---- Helpers ------------------------------------------------------------------------------------------------

    private static string Anna(UiTestContext context) => $"CN=Anna Kowalska,{context.Company.ItOu}";

    /// <summary>
    /// The sample company with <em>Anna Kowalska</em> of OU IT, a member of GG_IT (with Jan), of an open project group and of
    /// a protected one. Connects the default window.
    /// </summary>
    private static async Task<(UiTestContext Context, TestDialogService Dialogs)> CreateAsync()
    {
        var (context, dialogs) = await TestDialogService.CreateContextAsync();
        var builder = context.Directory;
        var company = context.Company;
        var anna = builder.AddUser("Anna", "Kowalska", company.ItOu);
        var project = builder.AddGroup(Project, company.GroupsOu);
        var protectedGroup = builder.AddGroup(Protected, company.GroupsOu, attributes: new Dictionary<string, object?> { [Attr.AdminCount] = 1 });
        builder.AddMembers(company.GroupIt, anna);
        builder.AddMembers(project, anna);
        builder.AddMembers(protectedGroup, anna);
        await context.ConnectAsync();
        return (context, dialogs);
    }

    private static async Task<CopyMembershipsWindow> OpenAsync(UiTestContext context, string source, params string[] targets)
    {
        var viewModel = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateCopyMemberships(source, targets);
        var window = (CopyMembershipsWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(viewModel);
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        return window;
    }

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
