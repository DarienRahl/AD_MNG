using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using AdMng.App.Behaviors;
using AdMng.App.Controls;
using AdMng.App.Delegation;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.Ldap;
using AdMng.Core.Security;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Delegation;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Views;
using AdMng.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests.Delegation;

/// <summary>
/// The delegation windows (docs/dev/p6-delegation.md 8) over the delegation sample: the entry points, the Delegate Control
/// wizard with its plan executed and undone in the window, and the delegation review with its filters, grouping and the
/// removal of an entry through the change plan preview. Every test ends without a binding error; the logic is covered by the
/// view model tests.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class DelegationUiTests
{
    [Fact]
    public Task TheCommands_AreInTheActionMenu_TheTreeAndThePalette_AndOpenTheWindows() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        var sample = await PrepareAsync(context);
        var (main, views, dialogs) = await ShowMainAsync(context);
        var shell = main.Shell;
        Assert.NotNull(sample);

        // The Action menu: after the permission options, one after the other.
        var ids = MenuIds(main.MainMenu);
        Assert.Equal(ids.IndexOf("object.permissionOptions") + 1, ids.IndexOf("object.delegateControl"));
        Assert.Equal(ids.IndexOf("object.delegateControl") + 1, ids.IndexOf("object.delegationReview"));
        Assert.NotNull(shell.CommandPalette.Find("object.delegateControl"));
        Assert.NotNull(shell.CommandPalette.Find("object.delegationReview"));

        // The tree: the domain offers both for itself.
        var domain = shell.Tree.DomainNode!;
        var menu = TreeMenu.Create(domain, shell, views, dialogs).OfType<MenuItem>().ToList();
        var control = Assert.Single(menu, i => ReferenceEquals(i.Command, shell.ShowDelegateControlCommand));
        var review = Assert.Single(menu, i => ReferenceEquals(i.Command, shell.ShowDelegationReviewCommand));
        Assert.Equal(domain.Dn, control.CommandParameter);
        Assert.Equal(domain.Dn, review.CommandParameter);
        Assert.True(control.Command.CanExecute(control.CommandParameter));
        Assert.True(review.Command.CanExecute(review.CommandParameter));

        // Delegate Control is modal over the main window.
        var opened = false;
        var drive = UiWait.DriveModalAsync<DelegateControlWindow>(async window =>
        {
            opened = true;
            await UiWait.InitializedAsync(window.Initialization);
            Assert.Same(main, window.Owner);
            Assert.Equal("Delegate Control – contoso.test", window.Title);
            window.Close();
        });
        await shell.ShowDelegateControlCommand.ExecuteAsync(domain.Dn);
        await drive;
        Assert.True(opened);

        // The review is modeless, one window; a second call gives it the root.
        await shell.ShowDelegationReviewCommand.ExecuteAsync(context.Company.ItOu);
        await UiWait.UntilAsync(() => Reviews().Count == 1, "the review window");
        var first = Reviews()[0];
        await UiWait.InitializedAsync(first.Initialization);
        Assert.Equal("contoso.test/Firma/Pracownicy/IT", first.RootText.Text);
        await shell.ShowDelegationReviewCommand.ExecuteAsync(context.Company.CompanyOu);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Same(first, Assert.Single(Reviews()));
        Assert.Equal("contoso.test/Firma", first.RootText.Text);
        first.Close();
        await UiTestSupport.WaitForIdleAsync();
        context.AssertHealthy();

        static List<DelegationReviewWindow> Reviews() => [.. Application.Current.Windows.OfType<DelegationReviewWindow>()];
    });

    [Fact]
    public Task TheWizard_ShowsTheEntries_ExecutesThePlanAndUndoesIt() => WpfTestHost.RunAsync(async () =>
    {
        var (created, dialogs) = await TestDialogService.CreateContextAsync();
        await using var context = created;
        var sample = await PrepareAsync(context);
        var localizer = context.Services.GetRequiredService<ILocalizer>();
        var factory = context.Services.GetRequiredService<IDialogViewModelFactory>();
        var windows = context.Services.GetRequiredService<IWindowService>();
        var target = context.Company.AccountingOu;
        var before = Explicit(context, target).Count;

        var window = (DelegateControlWindow)windows.CreateWindow(factory.CreateDelegateControl(target));
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync();
        var viewModel = window.ViewModel;
        var line = window.PageStatus;

        // One status line over the status of the window; the Details step is shown.
        Assert.Same(line, Assert.Single(UiWait.Descendants<StatusLine>(window)));
        Assert.Equal("Delegate Control – Księgowość – contoso.test", window.Title);
        Assert.Equal("Księgowość", window.TargetNameText.Text);
        Assert.Equal("contoso.test/Firma/Pracownicy/Księgowość", window.TargetPathText.Text);
        Assert.True(window.DetailsPanel.IsVisible);
        Assert.False(window.PreviewPanel.IsVisible);
        Assert.Same(viewModel.NextCommand, window.NextButton.Command);
        Assert.False(window.ExecuteButton.IsVisible);
        Assert.False(window.NextButton.IsEnabled);
        Assert.True(window.NoPrincipals.IsVisible);
        Assert.Equal(7, window.TasksList.Items.Count);
        Assert.Equal(localizer[L.Delegation.ControlEntriesEmpty], window.NoEntries.Message);

        dialogs.PickedObjects.Enqueue([sample.Helpdesk]);
        ControlHost.Press(window.AddPrincipalsButton);
        await UiWait.UntilAsync(() => window.PrincipalsList.Items.Count == 1, "the principal was added");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.False(window.NoPrincipals.IsVisible);
        var remove = Assert.Single(UiWait.Descendants<Button>(window.PrincipalsList), b => b.Name == "RemovePrincipalButton");
        Assert.Equal("Remove from the list: GG_Helpdesk", AutomationProperties.GetName(remove));
        Assert.Contains(UiWait.Descendants<TextBlock>(window.PrincipalsList), t => t.Text == @"CONTOSO\GG_Helpdesk");

        // The tasks have a box each; the entries follow the choice.
        var reset = TaskBox(window, localizer[L.Delegation.TaskResetPasswords]);
        reset.IsChecked = true;
        var links = TaskBox(window, localizer[L.Delegation.TaskLinkPolicies]);
        links.IsChecked = true;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(4, window.EntriesList.Items.Count);
        Assert.False(window.NoEntries.HasMessage);
        Assert.True(window.NextButton.IsEnabled);

        // A language change keeps the choices and re-texts the list.
        localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal("Deleguj kontrolę – Księgowość – contoso.test", window.Title);
        Assert.True(TaskBox(window, localizer[L.Delegation.TaskResetPasswords]).IsChecked);
        Assert.Equal(4, window.EntriesList.Items.Count);
        localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        ControlHost.Press(window.NextButton);
        await UiWait.UntilAsync(() => viewModel.IsPreviewStep && window.PreviewBody.RowsList.Items.Count > 0, "the plan is shown");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var preview = Assert.IsType<ChangePlanPreviewViewModel>(viewModel.Preview);
        Assert.False(window.DetailsPanel.IsVisible);
        Assert.True(window.PreviewPanel.IsVisible);
        Assert.Equal("Delegate control on Księgowość", window.ChangeTitleText.Text);
        Assert.False(window.ExecuteButton.IsDefault);
        Assert.False(window.NextButton.IsVisible);
        Assert.Equal(4, preview.Rows.Count);

        ControlHost.Press(window.ExecuteButton);
        await UiWait.UntilAsync(() => preview.Step == PlanPreviewStep.Results, "the results");
        Assert.Equal(before + 4, Explicit(context, target).Count);
        Assert.Empty(dialogs.Confirmations);

        ControlHost.Press(window.UndoButton);
        await UiWait.UntilAsync(() => preview.IsExecuteStep, "the undo plan");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        ControlHost.Press(window.ExecuteButton);
        await UiWait.UntilAsync(() => preview.Step == PlanPreviewStep.Results, "the undo results");
        Assert.Equal(before, Explicit(context, target).Count);
        context.AssertHealthy();

        window.Close();
        await UiTestSupport.WaitForIdleAsync();
        context.AssertHealthy();
    });

    [Fact]
    public Task TheReview_ListsFiltersGroupsAndRemovesThroughThePreview() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        var sample = await PrepareAsync(context);
        var (main, _, _) = await ShowMainAsync(context);
        var groups = context.Company.GroupsOu;
        var before = Explicit(context, context.Company.CompanyOu).Count;

        await main.Shell.ShowDelegationReviewCommand.ExecuteAsync(context.Directory.Session.Info.DefaultNamingContext);
        await UiWait.UntilAsync(() => Application.Current.Windows.OfType<DelegationReviewWindow>().Any(), "the review window");
        var window = Assert.Single(Application.Current.Windows.OfType<DelegationReviewWindow>());
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var viewModel = window.ViewModel;

        Assert.Same(window.PageStatus, Assert.Single(UiWait.Descendants<StatusLine>(window)));
        Assert.Equal("Delegation review – contoso.test", window.Title);
        Assert.Equal("contoso.test", window.RootText.Text);
        Assert.Empty(window.EntriesList.Items);
        Assert.True(window.EntriesEmpty.HasMessage);
        Assert.False(window.RemoveButton.IsEnabled);
        Assert.False(window.ExportButton.IsEnabled);

        ControlHost.Press(window.ReviewButton);
        await UiWait.UntilAsync(() => !viewModel.IsBusy && viewModel.HasResult && viewModel.Rows.Count > 0, "the review was read");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(viewModel.Rows.Count, window.EntriesList.Items.Count);
        Assert.False(window.EntriesEmpty.HasMessage);
        Assert.True(window.ExportButton.IsEnabled);
        Assert.NotEmpty(window.NotesList.Items); // containers of the sample without a descriptor are said

        // A row that cannot be removed has a disabled box that says why.
        viewModel.FilterText = "Firma/Pracownicy/IT";
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var owner = Assert.Single(viewModel.Rows, r => r.IsOwner);
        var ownerBox = Box(window, owner);
        Assert.False(ownerBox.IsEnabled);
        Assert.Equal(owner.BlockedReason, ownerBox.ToolTip);
        viewModel.FilterText = string.Empty;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        // Grouping by principal: one header per principal, and back.
        window.GroupByPrincipalBox.IsChecked = true;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(viewModel.Groups.Count, UiWait.Descendants<Expander>(window.EntriesList).Count(e => e.Name == "PrincipalExpander"));

        // A group the operator closes says so to the view model, which keeps it closed when the groups are built again.
        var header = UiWait.Descendants<Expander>(window.EntriesList).First(e => e.Name == "PrincipalExpander");
        header.IsExpanded = false;
        Assert.Single(viewModel.Groups, g => !g.IsExpanded);
        window.GroupByPrincipalBox.IsChecked = false;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(viewModel.Rows.Count, window.EntriesList.Items.Count);

        // A language change keeps the filters.
        viewModel.AccessFilter = DelegationAccessFilter.Deny;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var denied = viewModel.Rows.Count;
        var localizer = context.Services.GetRequiredService<ILocalizer>();
        localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal("Przegląd delegacji – contoso.test", window.Title);
        Assert.Equal(DelegationAccessFilter.Deny, viewModel.AccessFilter);
        Assert.Equal(denied, window.EntriesList.Items.Count);
        localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        viewModel.ClearFiltersCommand.Execute(null);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        // Removing the helpdesk's password reset on OU=Firma: the preview, then the objects are read again.
        var chosen = viewModel.Rows
            .Where(r => DistinguishedName.AreEqual(r.ObjectDn, context.Company.CompanyOu) && r.Sid == sample.HelpdeskSid)
            .ToList();
        Assert.Equal(2, chosen.Count);
        foreach (var row in chosen)
        {
            row.IsSelected = true;
        }

        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(window.RemoveButton.IsEnabled);
        Assert.Equal("Remove selected (2)…", window.RemoveButton.Content);

        var previewed = false;
        var drive = UiWait.DriveModalAsync<ChangePlanPreviewWindow>(async preview =>
        {
            previewed = true;
            await UiTestSupport.WaitForIdleAsync(rounds: 3);
            Assert.False(preview.ViewModel.IsExecuteDefault);
            Assert.Equal(2, preview.ViewModel.Rows.Count);
            await preview.ViewModel.ExecuteCommand.ExecuteAsync(null);
            await UiWait.UntilAsync(() => preview.ViewModel.Step == PlanPreviewStep.Results, "the results");
            preview.ViewModel.CloseCommand.Execute(null);
        });
        await viewModel.RemoveSelectedCommand.ExecuteAsync(null);
        await drive;
        await UiWait.UntilAsync(() => !viewModel.IsBusy, "the objects were read again");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        Assert.True(previewed);
        Assert.Equal(before - 2, Explicit(context, context.Company.CompanyOu).Count);
        Assert.DoesNotContain(viewModel.Rows, r => DistinguishedName.AreEqual(r.ObjectDn, context.Company.CompanyOu) && r.Sid == sample.HelpdeskSid);
        Assert.Contains(viewModel.Rows, r => DistinguishedName.AreEqual(r.ObjectDn, groups));
        Assert.False(window.RemoveButton.IsEnabled);
        context.AssertHealthy();

        window.Close();
        await UiTestSupport.WaitForIdleAsync();
        context.AssertHealthy();
    });

    // ---- Helpers ------------------------------------------------------------------------------------------------

    private static async Task<DelegationSample> PrepareAsync(UiTestContext context)
    {
        var sample = context.Directory.AddDelegationSample(context.Company);
        context.Directory.Session.ComputesTokenGroups = true;
        await context.ConnectAsync();
        return sample;
    }

    private static async Task<(MainWindow Main, ViewLibrary Views, IDialogService Dialogs)> ShowMainAsync(UiTestContext context)
    {
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        await main.Shell.InitializeAsync();
        await main.Shell.NavigateAsync(ListLocation.ForContainer(context.Company.ItOu));
        await UiWait.UntilAsync(() => main.Shell.SelectedDocument?.IsFullyLoaded == true, "the IT list");
        await UiTestSupport.WaitForIdleAsync();
        return (main, context.Services.GetRequiredService<ViewLibrary>(), context.Services.GetRequiredService<IDialogService>());
    }

    private static List<SecurityDescriptorAce> Explicit(UiTestContext context, string distinguishedName)
    {
        var descriptor = (byte[])context.Directory.Session.Snapshot(distinguishedName)!.Attributes[Core.ActiveDirectory.Attr.NtSecurityDescriptor][0];
        Assert.True(SecurityDescriptorSummary.TryParse(descriptor, out var summary));
        return [.. summary!.Aces.Where(a => !a.IsInherited)];
    }

    private static CheckBox TaskBox(DelegateControlWindow window, string name) =>
        Assert.Single(UiWait.Descendants<CheckBox>(window.TasksList), b => AutomationProperties.GetName(b) == name);

    private static CheckBox Box(DelegationReviewWindow window, DelegationEntryRowViewModel row) =>
        Assert.Single(UiWait.Descendants<CheckBox>(window.EntriesList), b => ReferenceEquals(b.DataContext, row));

    private static List<string> MenuIds(object? root) =>
        [.. LogicalDescendants(root).OfType<MenuItem>().Select(CommandMenu.GetId).OfType<string>()];

    private static IEnumerable<object> LogicalDescendants(object? root)
    {
        if (root is not DependencyObject element)
        {
            yield break;
        }

        foreach (var child in LogicalTreeHelper.GetChildren(element))
        {
            yield return child;
            foreach (var descendant in LogicalDescendants(child))
            {
                yield return descendant;
            }
        }
    }
}
