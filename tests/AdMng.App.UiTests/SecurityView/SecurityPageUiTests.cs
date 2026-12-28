using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using AdMng.App.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.SecurityView;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Model;
using AdMng.Core.Security;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.SecurityView;
using AdMng.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests.SecurityView;

/// <summary>
/// The Security tab of the property sheets (design note docs/dev/p5-security-view.md) over the sample company with class
/// default DACLs: the owner, the notes, the permission options, the entries with their risk marks, the filters, the grouping
/// by principal, Stop in the status line and the CSV button. Every test ends without a binding error.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class SecurityPageUiTests
{
    private const string Everyone = "S-1-1-0";
    private const string AuthenticatedUsers = "S-1-5-11";

    /// <summary>
    /// The OU Firma gives GG_IT the right to reset the passwords of users below it; Jan Kowalski holds that entry, a deny of
    /// the deletion for Everyone and a write of every property for Authenticated Users.
    /// </summary>
    private static async Task<UiTestContext> CreateContextAsync(string language = "en")
    {
        var context = await UiTestContext.CreateAsync(language);
        var directory = context.Directory;
        var company = context.Company;
        directory.AddPermissionOptionSample(company);
        directory.AddAclDefinitions();

        var admins = $"{directory.DomainSid}-{WellKnownRids.DomainAdmins}";
        var group = directory.Session.GetValues(company.GroupIt, Attr.ObjectSid).Single();
        var reset = new FakeAce(
            FakeAce.AccessAllowedObject, SecurityDescriptorAce.ContainerInheritFlag, 0x100, group,
            ExtendedRightIds.ResetPassword, FakeDirectoryBuilder.AclGuids.User);
        directory.SetSecurityDescriptor(company.CompanyOu, admins, [reset, .. directory.DefaultDacl(ObjectKind.OrganizationalUnit)]);
        directory.SetSecurityDescriptor(company.JanKowalski, admins,
        [
            new FakeAce(FakeAce.AccessDenied, 0, 0x10040, Everyone),
            reset with { Flags = (byte)(reset.Flags | SecurityDescriptorAce.InheritedFlag) },
            new FakeAce(FakeAce.AccessAllowed, 0, 0x20, AuthenticatedUsers),
            .. directory.DefaultDacl(ObjectKind.User),
        ]);
        await context.ConnectAsync();
        return context;
    }

    [Theory]
    [InlineData("en")]
    [InlineData("pl")]
    public Task TheTab_FollowsTheObjectTab_AndShowsOwnerEntriesMarksAndSettings(string language) => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateContextAsync(language);
        var localizer = context.Services.GetRequiredService<ILocalizer>();
        var window = await OpenSheetAsync(context, context.Company.JanKowalski);

        var pages = window.ViewModel.Pages.ToList();
        var page = pages.OfType<SecurityPageViewModel>().Single();
        Assert.Equal(pages.FindIndex(p => p.Key == L.Pages.Object) + 1, pages.IndexOf(page));
        Assert.Equal(localizer[L.SecurityView.Page], page.Title);
        Assert.Empty(page.Rows);

        await ShowAsync(window, page);
        var list = Named<ListView>(window, "SecurityEntries");
        Assert.Equal(page.Rows.Count, list.Items.Count);
        Assert.True(page.Rows.Count > 3);
        Assert.Equal(page.Status.Current.Message, window.PageStatus.Message);
        Assert.Equal(page.OwnerName, Named<TextBox>(window, "OwnerText").Text);
        Assert.Equal(page.InheritanceText, Named<TextBlock>(window, "InheritanceText").Text);
        Assert.Equal(Visibility.Collapsed, Named<ContentControl>(window, "OwnerRiskNote").Visibility);
        Assert.Equal(2, page.Settings.Count);
        Assert.Equal(2, Named<ItemsControl>(window, "SecuritySettings").Items.Count);
        Assert.Empty(Named<ItemsControl>(window, "SecurityNotes").Items);
        Assert.Same(page.ExportCommand, Named<Button>(window, "SecurityExportButton").Command);
        Assert.True(Named<Button>(window, "SecurityExportButton").IsEnabled);
        Assert.Same(page.RefreshCommand, Named<Button>(window, "SecurityRefreshButton").Command);
        Assert.Equal(string.Empty, Named<EmptyState>(window, "SecurityEmpty").Message);

        // The broad principal that may write everything is marked by a word and a picture, and its row says it all.
        var risky = page.Rows[2];
        var riskyRow = await RowAsync(list, risky);
        Assert.Equal(risky.AccessibleName, AutomationProperties.GetName(riskyRow));
        Assert.Contains(risky.RiskText, AutomationProperties.GetName(riskyRow), StringComparison.Ordinal);
        var pill = Assert.Single(UiWait.Descendants<StatusPill>(riskyRow), p => p.IsVisible);
        Assert.Equal(StatusPillKind.Error, pill.Kind);
        Assert.Equal(localizer[L.SecurityView.RiskHigh], pill.Text);
        Assert.Equal(pill.Text, AutomationProperties.GetName(pill));

        // At the default size of the sheet the mark is in view: nobody has to scroll sideways to find it.
        Assert.Equal(0, UiWait.Descendants<ScrollViewer>(list).First().HorizontalOffset);
        var right = pill.TranslatePoint(new Point(pill.ActualWidth, 0), list).X;
        Assert.InRange(right, pill.ActualWidth, list.ActualWidth - SystemParameters.VerticalScrollBarWidth);

        var deny = await RowAsync(list, page.Rows[0]);
        Assert.DoesNotContain(UiWait.Descendants<StatusPill>(deny), p => p.IsVisible);
        Assert.Contains(page.Rows[0].AccessText, Texts(deny));
        context.AssertHealthy();
    });

    [Fact]
    public Task TheFilters_AndTheGroupingByPrincipal() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateContextAsync();
        var localizer = context.Services.GetRequiredService<ILocalizer>();
        var window = await OpenSheetAsync(context, context.Company.JanKowalski);
        var page = window.ViewModel.Pages.OfType<SecurityPageViewModel>().Single();
        await ShowAsync(window, page);
        var list = Named<ListView>(window, "SecurityEntries");
        var all = page.Rows.Count;

        var filter = Named<TextBox>(window, "SecurityFilterBox");
        filter.Text = "gg_it";
        await UiWait.UntilAsync(() => page.Rows.Count == 1, "the text filter");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Single(list.Items.Cast<object>());
        filter.Text = string.Empty;
        await UiWait.UntilAsync(() => page.Rows.Count == all, "every entry again");

        // Enter in the filter box moves to the list instead of pressing the sheet's OK button.
        window.Activate();
        await UiWait.UntilAsync(() => window.IsActive, "the sheet to be active");
        Keyboard.Focus(filter);
        await UiWait.UntilAsync(() => filter.IsKeyboardFocused, "the keyboard focus in the filter box");
        var enter = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(filter)!, 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent };
        filter.RaiseEvent(enter);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(enter.Handled);
        Assert.IsType<ListViewItem>(Keyboard.FocusedElement);
        Assert.True(window.IsVisible);

        var access = Named<ComboBox>(window, "AccessBox");
        Assert.Equal(page.AccessChoices[1].Text, await ItemNameAsync(access, 1));
        access.SelectedValue = SecurityAccessFilter.Deny;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal(SecurityAccessFilter.Deny, page.AccessFilter);
        Assert.All(page.Rows, r => Assert.True(r.IsDeny));
        access.SelectedValue = SecurityAccessFilter.All;

        var principal = Named<ComboBox>(window, "PrincipalBox");
        Assert.Equal(page.PrincipalChoices.Count, principal.Items.Count);
        Assert.Equal(page.PrincipalChoices[1].Name, await ItemNameAsync(principal, 1));
        principal.SelectedItem = page.PrincipalChoices.Single(c => c.Sid == Everyone);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal(Everyone, page.PrincipalSid);
        Assert.Equal(2, list.Items.Count);
        principal.SelectedItem = page.PrincipalChoices[0];
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Null(page.PrincipalSid);
        Assert.Equal(all, list.Items.Count);

        Named<CheckBox>(window, "RiskyOnlyBox").IsChecked = true;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal([AuthenticatedUsers], page.Rows.Select(r => r.Sid));
        Named<CheckBox>(window, "RiskyOnlyBox").IsChecked = false;
        Named<CheckBox>(window, "ShowInheritedBox").IsChecked = false;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.DoesNotContain(page.Rows, r => r.IsInherited);
        Named<CheckBox>(window, "ShowInheritedBox").IsChecked = true;

        var grouped = Named<CheckBox>(window, "GroupByPrincipalBox");
        grouped.IsChecked = true;
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(page.IsGroupedByPrincipal);
        var groups = list.Items.Groups!.Cast<CollectionViewGroup>().ToList();
        Assert.Equal(page.Groups, groups.Select(g => g.Name));
        Assert.Equal(all, groups.Sum(g => g.ItemCount));
        Assert.NotEmpty(UiWait.Descendants<GroupItem>(list));
        var header = UiWait.Descendants<Expander>(list).First();
        Assert.Equal(page.Groups[0].AccessibleName, AutomationProperties.GetName(header));
        Assert.Contains(page.Groups[0].Name, Texts(header));
        Assert.Contains(page.Groups[0].Summary, Texts(header));

        // Filtering while grouped keeps the groups of what is shown only.
        filter.Text = "gg_it";
        await UiWait.UntilAsync(() => page.Rows.Count == 1, "the text filter, grouped");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Single(list.Items.Groups!.Cast<object>());

        // Nothing matches: the list says so and offers to clear the filters.
        filter.Text = "nie-ma-takiego";
        await UiWait.UntilAsync(() => page.Rows.Count == 0, "no entry");
        await UiTestSupport.WaitForIdleAsync();
        var empty = Named<EmptyState>(window, "SecurityEmpty");
        Assert.Equal(localizer[L.SecurityView.EmptyFiltered], empty.Message);
        var clear = Assert.Single(UiWait.Descendants<Button>(empty));
        Press(clear);
        await UiWait.UntilAsync(() => page.Rows.Count == all, "the filters cleared");
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(string.Empty, filter.Text);
        Assert.Equal(string.Empty, empty.Message);
        Assert.Equal(page.Groups.Count, list.Items.Groups!.Count);

        grouped.IsChecked = false;
        await UiTestSupport.WaitForIdleAsync();
        Assert.Empty(list.Items.Groups ?? (System.Collections.IList)Array.Empty<object>());
        Assert.Equal(all, list.Items.Count);
        context.AssertHealthy();
    });

    [Fact]
    public Task WhileTheNamesAreRead_TheListShowsSids_AndStopKeepsItWithANote() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateContextAsync();
        var window = await OpenSheetAsync(context, context.Company.JanKowalski);
        var page = window.ViewModel.Pages.OfType<SecurityPageViewModel>().Single();
        var session = context.Directory.Session;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        session.BeforeOperationAsync = op =>
            op.Search?.Filter.Contains("objectSid", StringComparison.Ordinal) == true ? gate.Task : Task.CompletedTask;
        try
        {
            window.ViewModel.SelectedPage = page;
            await UiWait.UntilAsync(() => page.Status.Current.Message.StartsWith("Reading the names", StringComparison.Ordinal), "the names being read");
            await UiTestSupport.WaitForIdleAsync();
            var list = Named<ListView>(window, "SecurityEntries");
            Assert.True(page.IsLoading);
            Assert.Equal(page.Rows.Count, list.Items.Count);
            Assert.True(list.Items.Count > 0);
            Assert.Equal(page.Status.Current.Message, window.PageStatus.Message);
            Assert.False(Named<Button>(window, "SecurityExportButton").IsEnabled);

            page.Status.CancelCommand.Execute(null);
            gate.SetResult();
            await UiWait.UntilAsync(() => !page.IsLoading, "the read stopped");
            await UiTestSupport.WaitForIdleAsync();
        }
        finally
        {
            gate.TrySetResult();
        }

        Assert.Single(Named<ItemsControl>(window, "SecurityNotes").Items.Cast<object>());
        Assert.True(Named<Button>(window, "SecurityExportButton").IsEnabled);
        context.AssertHealthy();
    });

    [Fact]
    public Task APrincipalChosenBySid_StaysSelected_WhenItsNameArrivesAndAfterARefresh() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateContextAsync();
        var sid = context.Directory.Session.GetValues(context.Company.GroupIt, Attr.ObjectSid).Single();
        var window = await OpenSheetAsync(context, context.Company.JanKowalski);
        var page = window.ViewModel.Pages.OfType<SecurityPageViewModel>().Single();
        var session = context.Directory.Session;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        session.BeforeOperationAsync = op =>
            op.Search?.Filter.Contains("objectSid", StringComparison.Ordinal) == true ? gate.Task : Task.CompletedTask;
        ComboBox principal;
        try
        {
            window.ViewModel.SelectedPage = page;
            await UiWait.UntilAsync(() => page.Status.Current.Message.StartsWith("Reading the names", StringComparison.Ordinal), "the names being read");
            await UiTestSupport.WaitForIdleAsync();
            principal = Named<ComboBox>(window, "PrincipalBox");
            principal.SelectedItem = page.PrincipalChoices.Single(c => c.Sid == sid);
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            gate.SetResult();
            await UiWait.UntilAsync(() => !page.IsLoading, "the names");
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
        finally
        {
            gate.TrySetResult();
        }

        AssertSelected("CONTOSO\\GG_IT");

        // A re-read shows the SIDs first and the names again afterwards.
        page.RefreshCommand.Execute(null);
        await UiWait.UntilAsync(() => !page.IsLoading, "read again");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        AssertSelected("CONTOSO\\GG_IT");
        context.AssertHealthy();

        void AssertSelected(string name)
        {
            var chosen = Assert.IsType<SecurityPrincipalChoice>(principal.SelectedItem);
            Assert.Equal((sid, name), (chosen.Sid, chosen.Name));
            Assert.Equal(sid, page.PrincipalSid);
        }
    });

    [Fact]
    public Task AtTheMinimumHeightOfTheSheet_ThePageScrolls_AndKeepsTheListAndTheExportButton() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateContextAsync();
        var window = await OpenSheetAsync(context, context.Company.JanKowalski);
        var page = window.ViewModel.Pages.OfType<SecurityPageViewModel>().Single();
        await ShowAsync(window, page);
        var scroll = Named<ScrollViewer>(window, "SecurityScroll");
        var content = Named<Border>(window, "SecurityPage");

        // The page is as high as its place in the sheet, or as its parts need when that is more.
        Assert.Equal(Math.Max(scroll.ViewportHeight, content.MinHeight), content.ActualHeight, 1.0);

        window.Height = window.MinHeight;
        await UiWait.UntilAsync(() => scroll.ScrollableHeight > 0, "the page scrolling");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(Named<ListView>(window, "SecurityEntries").ActualHeight >= 110);
        scroll.ScrollToEnd();
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        var export = Named<Button>(window, "SecurityExportButton");
        var bottom = export.TranslatePoint(new Point(0, export.ActualHeight), scroll).Y;
        Assert.InRange(bottom, export.ActualHeight, scroll.ViewportHeight);
        context.AssertHealthy();
    });

    [Fact]
    public Task EveryKindOfObject_HasTheTab() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateContextAsync();
        var company = context.Company;
        foreach (var dn in new[] { company.GroupIt, company.ItOu, company.Computer1, company.CompanyOu, context.Directory.DomainDn })
        {
            var window = await OpenSheetAsync(context, dn);
            var page = window.ViewModel.Pages.OfType<SecurityPageViewModel>().Single();
            await ShowAsync(window, page);
            Assert.Equal(page.Rows.Count, Named<ListView>(window, "SecurityEntries").Items.Count);
            Assert.Null(page.Error);
            window.Close();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }

        context.AssertHealthy();
    });

    // ---- Helpers ------------------------------------------------------------------------------------------------

    private static async Task ShowAsync(PropertiesWindow window, SecurityPageViewModel page)
    {
        window.ViewModel.SelectedPage = page;
        await UiWait.UntilAsync(() => !page.IsLoading && page.Rows.Count > 0, "the permissions of the object");
        await UiTestSupport.WaitForIdleAsync();
        Assert.Single(UiWait.Descendants<SecurityPageView>(window));
    }

    private static async Task<ListViewItem> RowAsync(ListView list, PermissionEntryRowViewModel row)
    {
        list.ScrollIntoView(row);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        return Assert.IsType<ListViewItem>(list.ItemContainerGenerator.ContainerFromItem(row));
    }

    /// <summary>Opens the drop-down, so that its items get their containers and styles, and reads the name of one.</summary>
    private static async Task<string> ItemNameAsync(ComboBox box, int index)
    {
        box.IsDropDownOpen = true;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        var name = AutomationProperties.GetName(Assert.IsType<ComboBoxItem>(box.ItemContainerGenerator.ContainerFromIndex(index)));
        box.IsDropDownOpen = false;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        return name;
    }

    private static IEnumerable<string> Texts(DependencyObject root) => UiWait.Descendants<TextBlock>(root).Select(t => t.Text).ToList();

    private static async Task<PropertiesWindow> OpenSheetAsync(UiTestContext context, string distinguishedName)
    {
        var factory = context.Services.GetRequiredService<IDialogViewModelFactory>();
        var window = (PropertiesWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(factory.CreatePropertySheet(distinguishedName));
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Null(window.ViewModel.LoadError);
        return window;
    }

    private static T Named<T>(DependencyObject root, string name)
        where T : FrameworkElement =>
        Assert.Single(UiWait.Descendants<T>(root), e => e.Name == name);

    /// <summary>Presses the button as the operator does (its click and command).</summary>
    private static void Press(Button button) =>
        ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke();
}
