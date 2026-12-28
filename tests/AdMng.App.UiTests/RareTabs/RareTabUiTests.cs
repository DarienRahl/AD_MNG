using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.ActiveDirectory;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PropertySheets;
using AdMng.Presentation.Services;
using AdMng.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.App.UiTests.RareTabs;

/// <summary>
/// The rarer ADUC property tabs in the views (design note docs/dev/p6-aduc-tabs.md) over the rare tab sample of the fake
/// directory: the Dial-in tab of a user and a computer, the UNIX tab of a user and a group, and the password replication
/// policy of a read-only domain controller. Every test ends without a binding error.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class RareTabUiTests
{
    private const string Jozef = "linux-użytkownicy";
    private const string Admins = "linux-administratorzy";

    private static async Task<(UiTestContext Context, RareTabsSample Sample, TestDialogService Dialogs)> CreateContextAsync(
        string language, RecordingClipboard? clipboard = null)
    {
        var context = await UiTestContext.CreateAsync(
            language,
            services =>
            {
                services.Replace(ServiceDescriptor.Scoped<IDialogService>(sp => new TestDialogService(sp.GetRequiredService<DialogService>())));
                if (clipboard is not null)
                {
                    services.Replace(ServiceDescriptor.Singleton<IClipboardService>(clipboard));
                }
            },
            FakeSchema.CreateWithRareTabs());
        var sample = context.Directory.AddRareTabsSample();
        await context.ConnectAsync();
        return (context, sample, (TestDialogService)context.Services.GetRequiredService<IDialogService>());
    }

    [Theory]
    [InlineData("en")]
    [InlineData("pl")]
    public Task DialInTab_ShowsTheSettings_AndAppliesTheChanges(string language) => WpfTestHost.RunAsync(async () =>
    {
        var (context, sample, _) = await CreateContextAsync(language);
        await using var disposal = context;
        var localizer = context.Services.GetRequiredService<ILocalizer>();
        var window = await OpenSheetAsync(context, sample.DialInUser);
        await ShowAsync<FieldsPageViewModel>(window, L.Pages.DialIn);

        var allow = await ElementAsync<RadioButton>(window, "DialInAllow");
        var deny = await ElementAsync<RadioButton>(window, "DialInDeny");
        Assert.Equal(localizer[L.RareTabs.AccessAllow], allow.Content);
        Assert.True(allow.IsChecked);
        Assert.False(deny.IsChecked);
        Assert.True((await ElementAsync<RadioButton>(window, "CallbackAlways")).IsChecked);
        var number = await ElementAsync<TextBox>(window, "CallbackNumberBox");
        Assert.Equal("+48 22 000 00 00", number.Text);
        Assert.True(number.IsEnabled);
        Assert.True((await ElementAsync<CheckBox>(window, "AssignAddressBox")).IsChecked);
        Assert.Equal("192.168.1.1", (await ElementAsync<TextBox>(window, "StaticAddressBox")).Text);
        var routes = await ElementAsync<ListView>(window, "RouteList");
        Assert.Equal(2, routes.Items.Count);
        Assert.False(window.ViewModel.HasChanges);

        deny.IsChecked = true;
        (await ElementAsync<RadioButton>(window, "CallbackNone")).IsChecked = true;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.False(allow.IsChecked);
        Assert.False(number.IsEnabled);
        Assert.True(window.ViewModel.HasChanges);

        // A route from its four parts, then an address that is none, then Remove of the first route.
        var destination = await ElementAsync<TextBox>(window, "RouteDestinationBox");
        var add = await ElementAsync<Button>(window, "RouteAddButton");
        destination.Text = "10.30.0.0";
        (await ElementAsync<TextBox>(window, "RoutePrefixBox")).Text = "24";
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Press(add);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal(3, routes.Items.Count);
        Assert.Equal(string.Empty, destination.Text);
        destination.Text = "trzydzieści";
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Press(add);
        var error = await ElementAsync<TextBlock>(window, "RouteErrorText");
        await UiWait.UntilAsync(() => error.Visibility == Visibility.Visible, "why the route was not added");
        Assert.Equal(localizer[L.RareTabs.RouteInvalidDestination], error.Text);
        routes.SelectedIndex = 0;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Press(await ElementAsync<Button>(window, "RouteRemoveButton"));
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal(2, routes.Items.Count);

        Assert.True(await window.ViewModel.ApplyChangesAsync());
        await UiTestSupport.WaitForIdleAsync();

        var session = context.Directory.Session;
        Assert.Equal(["FALSE"], session.GetValues(sample.DialInUser, Attr.AllowDialin));
        Assert.Empty(session.GetValues(sample.DialInUser, Attr.RadiusCallbackNumber));
        Assert.Contains("10.30.0.0/24 0.0.0.0 1", session.GetValues(sample.DialInUser, Attr.RadiusFramedRoute));
        Assert.False(window.ViewModel.HasChanges);
        window.Close();

        // A computer that has none of the values: access through the policy, no callback, no address, no routes.
        var computer = await OpenSheetAsync(context, sample.CachedComputer);
        await ShowAsync<FieldsPageViewModel>(computer, L.Pages.DialIn);
        Assert.True((await ElementAsync<RadioButton>(computer, "DialInPolicy")).IsChecked);
        Assert.True((await ElementAsync<RadioButton>(computer, "CallbackNone")).IsChecked);
        Assert.False((await ElementAsync<CheckBox>(computer, "AssignAddressBox")).IsChecked);
        Assert.Empty((await ElementAsync<ListView>(computer, "RouteList")).Items);
        Assert.False(computer.ViewModel.HasChanges);
        context.AssertHealthy();
    });

    [Theory]
    [InlineData("en")]
    [InlineData("pl")]
    public Task UnixTab_ShowsTheGroups_ChoosesAGroup_AndOpensOne(string language) => WpfTestHost.RunAsync(async () =>
    {
        var (context, sample, dialogs) = await CreateContextAsync(language);
        await using var disposal = context;
        var window = await OpenSheetAsync(context, sample.UnixUser);
        await ShowAsync<FieldsPageViewModel>(window, L.Pages.UnixAttributes);

        Assert.Equal("20001", (await ElementAsync<TextBox>(window, "UnixNumberBox")).Text);
        var gid = await ElementAsync<TextBox>(window, "UnixGidBox");
        Assert.Equal("10000", gid.Text);
        var name = await ElementAsync<TextBlock>(window, "GroupNameText");
        await UiWait.UntilAsync(() => name.Text == Jozef, "the group of the GID");
        var groups = await ElementAsync<ListView>(window, "UnixGroupList");
        await UiWait.UntilAsync(() => groups.Items.Count == 2, "the groups with a GID");
        Assert.Equal(
            [Admins, Jozef],
            groups.Items.Cast<UnixGroupRowViewModel>().Select(r => r.Name).Order(StringComparer.Ordinal));

        // A group without a GID is refused, a group with one gives its number.
        var choose = await ElementAsync<Button>(window, "ChooseGroupButton");
        var refused = await ElementAsync<TextBlock>(window, "ChooseErrorText");
        dialogs.PickedObjects.Enqueue([sample.GroupWithoutGid]);
        Press(choose);
        await UiWait.UntilAsync(() => refused.Visibility == Visibility.Visible && choose.IsEnabled, "the group without a GID refused");
        Assert.Equal("10000", gid.Text);
        dialogs.PickedObjects.Enqueue([sample.UnixAdminsGroup]);
        Press(choose);
        await UiWait.UntilAsync(() => gid.Text == "10001" && name.Text == Admins, "the GID of the picked group");
        Assert.Equal(Visibility.Collapsed, refused.Visibility);
        Assert.True(window.ViewModel.HasChanges);

        // A double click on a row and the Properties button open the group.
        dialogs.RecordPropertiesOnly = true;
        groups.UpdateLayout();
        var first = (ListViewItem)groups.ItemContainerGenerator.ContainerFromIndex(0);
        groups.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
        {
            RoutedEvent = Control.MouseDoubleClickEvent,
            Source = first,
        });
        Assert.Equal([((UnixGroupRowViewModel)first.DataContext).Dn], dialogs.OpenedProperties);
        groups.SelectedIndex = 1;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Press(await ElementAsync<Button>(window, "UnixGroupPropertiesButton"));
        await UiWait.UntilAsync(() => dialogs.OpenedProperties.Count == 2, "the group's properties");
        Assert.Equal(((UnixGroupRowViewModel)groups.SelectedItem).Dn, dialogs.OpenedProperties[1]);
        window.Close();

        // A group has its GID only.
        var group = await OpenSheetAsync(context, sample.UnixUsersGroup);
        await ShowAsync<FieldsPageViewModel>(group, L.Pages.UnixAttributes);
        Assert.Equal("10000", (await ElementAsync<TextBox>(group, "UnixNumberBox")).Text);
        Assert.DoesNotContain(UiWait.Descendants<TextBox>(group), t => t.Name == "UnixGidBox");
        context.AssertHealthy();
    });

    [Theory]
    [InlineData("en")]
    [InlineData("pl")]
    public Task ReplicationTab_StagesChanges_ReadsTheAccounts_AndApplies(string language) => WpfTestHost.RunAsync(async () =>
    {
        var clipboard = new RecordingClipboard();
        var (context, sample, dialogs) = await CreateContextAsync(language, clipboard);
        await using var disposal = context;
        var window = await OpenSheetAsync(context, sample.Rodc);
        var page = await ShowAsync<PasswordReplicationPageViewModel>(window, L.Pages.PasswordReplication);

        var allowed = await ElementAsync<ListView>(window, "AllowedList");
        var denied = await ElementAsync<ListView>(window, "DeniedList");
        await UiWait.UntilAsync(() => allowed.Items.Count == 1 && denied.Items.Count == 5, "both lists");
        Assert.Equal(page.Explanation, (await ElementAsync<TextBlock>(window, "ReplicationExplanation")).Text);
        Assert.Equal(Visibility.Collapsed, (await ElementAsync<DockPanel>(window, "AllowedReadOnly")).Visibility);

        // A default entry of the deny list asks before it is staged.
        denied.SelectedItem = page.Denied.Single(r => r.Name == "Administrators");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Press(await ElementAsync<Button>(window, "DeniedRemoveButton"));
        await UiWait.UntilAsync(() => page.Denied.Any(r => r.IsPendingRemove), "the removal staged");
        Assert.Single(dialogs.Confirmations);
        dialogs.PickedObjects.Enqueue([sample.CachedUser]);
        Press(await ElementAsync<Button>(window, "AllowedAddButton"));
        await UiWait.UntilAsync(() => allowed.Items.Count == 2, "the addition staged");
        Assert.True(window.ViewModel.HasChanges);

        // The accounts on the controller are read when their part is shown.
        var parts = await ElementAsync<TabControl>(window, "ReplicationTabs");
        Assert.False(page.IsRevealedLoaded);
        parts.SelectedIndex = PasswordReplicationPageViewModel.RevealedListIndex;
        await UiWait.UntilAsync(() => page.IsRevealedLoaded, "the accounts on the controller");
        var revealed = await ElementAsync<ListView>(window, "RevealedList");
        await UiWait.UntilAsync(() => revealed.Items.Count == 2, "the two accounts");
        Assert.Equal(Visibility.Collapsed, (await ElementAsync<TextBlock>(window, "RevealedEmptyText")).Visibility);
        var copy = await ElementAsync<Button>(window, "RevealedCopyButton");
        Assert.False(copy.IsEnabled);
        revealed.SelectAll();
        await UiWait.UntilAsync(() => copy.IsEnabled, "the selection reaches the page");
        Press(copy);
        await UiWait.UntilAsync(() => clipboard.Text is not null, "the names copied");
        Assert.Contains("Grażyna Kąkol", clipboard.Text, StringComparison.Ordinal);
        Assert.Contains("FIL-PC01", clipboard.Text, StringComparison.Ordinal);

        parts.SelectedIndex = 0;
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(await window.ViewModel.ApplyChangesAsync());
        await UiTestSupport.WaitForIdleAsync();

        var session = context.Directory.Session;
        Assert.Contains(sample.CachedUser, session.GetValues(sample.Rodc, Attr.RevealOnDemandGroup));
        Assert.DoesNotContain(sample.Administrators, session.GetValues(sample.Rodc, Attr.NeverRevealGroup));
        context.AssertHealthy();
    });

    // ---- Helpers ------------------------------------------------------------------------------------------------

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

    private static async Task<TPage> ShowAsync<TPage>(PropertiesWindow window, string key)
        where TPage : PropertyPageViewModel
    {
        var page = Assert.IsType<TPage>(Assert.Single(window.ViewModel.Pages, p => p.Key == key));
        window.ViewModel.SelectedPage = page;
        await UiTestSupport.WaitForIdleAsync();
        return page;
    }

    /// <summary>The one element of that name, once the layout pass built the view of the selected page.</summary>
    private static async Task<T> ElementAsync<T>(DependencyObject root, string name)
        where T : FrameworkElement
    {
        await UiWait.UntilAsync(() => UiWait.Descendants<T>(root).Any(e => e.Name == name), name);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        return Assert.Single(UiWait.Descendants<T>(root), e => e.Name == name);
    }

    /// <summary>Presses the button as the operator does (its click and command).</summary>
    private static void Press(Button button) =>
        ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke();

    private sealed class RecordingClipboard : IClipboardService
    {
        public string? Text { get; private set; }

        public bool SetText(string text)
        {
            Text = text;
            return true;
        }

        public bool SetSecret(string secret) => true;
    }
}
