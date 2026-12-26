using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using AdMng.App.Behaviors;
using AdMng.App.Helpdesk;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Helpdesk;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Helpdesk;
using AdMng.Presentation.Services;
using AdMng.Presentation.Views;
using AdMng.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.App.UiTests.Helpdesk;

/// <summary>
/// The helpdesk views of phase 5 (design note docs/dev/p5-helpdesk.md) over the sample company: the History, LAPS,
/// BitLocker and Password policy tabs of the property sheets (secrets masked until "Show"), the BitLocker key search and
/// the password policies window, and their commands. Every test ends without a binding error.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class HelpdeskUiTests
{
    private const string Mask = "••••••••";
    private const string LapsPassword = "Zażółć-gęślą#42";
    private const string LegacyPassword = "Stare!Hasło-7";
    private const string RecoveryPassword = "111111-222222-333333-444444-555555-666666-777777-888888";
    private const string KeyIdText = "4A1B2C3D-1111-2222-3333-444455556666";

    private static readonly Guid KeyId = new(KeyIdText);
    private static readonly Guid Invocation = new("11111111-2222-3333-4444-555555555555");

    /// <summary>The sample company with the helpdesk schema, LAPS passwords and a recovery key on the first computer.</summary>
    private static async Task<UiTestContext> CreateContextAsync(string language = "en", Action<IServiceCollection>? configure = null)
    {
        var context = await UiTestContext.CreateAsync(language, configure, FakeSchema.Create(helpdesk: true));
        var directory = context.Directory.AddWatchdogInfrastructure();
        var session = directory.Session;
        var computer = context.Company.Computer1;
        var now = DateTimeOffset.UtcNow;
        session.SetValues(computer, LapsAttributes.WindowsPassword, FakeDirectoryBuilder.LapsJson("Administrator", LapsPassword, now.AddDays(-3)));
        session.SetValues(computer, LapsAttributes.WindowsExpiration, FileTime(now.AddDays(27)));
        session.SetValues(computer, LapsAttributes.LegacyPassword, LegacyPassword);
        session.SetValues(computer, LapsAttributes.LegacyExpiration, FileTime(now.AddDays(-2)));
        directory.AddBitLockerKey(computer, KeyId, RecoveryPassword, now.AddDays(-10));
        await context.ConnectAsync();
        return context;
    }

    private static string FileTime(DateTimeOffset time) => AdConvert.ToFileTime(time).ToString(CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("en", "Show", "Hide")]
    [InlineData("pl", "Pokaż", "Ukryj")]
    public Task ComputerSheet_ShowsLapsAndBitLocker_MaskedUntilShow(string language, string show, string hide) => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateContextAsync(language);
        var window = await OpenSheetAsync(context, context.Company.Computer1);

        var laps = window.ViewModel.Pages.OfType<LapsPageViewModel>().Single();
        window.ViewModel.SelectedPage = laps;
        await UiWait.UntilAsync(() => !laps.IsLoading && laps.Entries.Count == 2, "both LAPS of the computer");
        await UiTestSupport.WaitForIdleAsync();

        var secrets = UiWait.Descendants<SecretValueView>(window).ToList();
        Assert.Equal(2, secrets.Count);
        var windows = secrets[0];
        Assert.Equal(Mask, windows.SecretText.Text);
        Assert.Equal(show, windows.ShowButton.Content);
        Assert.Same(laps.Entries[0].Password.CopyCommand, windows.CopyButton.Command);

        Press(windows.ShowButton);
        await UiWait.UntilAsync(() => windows.SecretText.Text == LapsPassword, "the Windows LAPS password shown");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal(hide, windows.ShowButton.Content);
        Assert.Equal(Mask, secrets[1].SecretText.Text);

        Press(windows.ShowButton);
        await UiWait.UntilAsync(() => windows.SecretText.Text == Mask, "the password masked again");
        Assert.True(Named<Button>(window, "ExpireNowButton").IsEnabled);

        var bitLocker = window.ViewModel.Pages.OfType<BitLockerPageViewModel>().Single();
        window.ViewModel.SelectedPage = bitLocker;
        await UiWait.UntilAsync(() => !bitLocker.IsLoading && bitLocker.Keys.Count == 1, "the recovery key");
        await UiTestSupport.WaitForIdleAsync();

        var key = Assert.Single(UiWait.Descendants<BitLockerKeyView>(window));
        Assert.Equal(KeyIdText, key.KeyIdText.Text);
        Assert.Equal(Mask, key.Password.SecretText.Text);
        Press(key.Password.ShowButton);
        await UiWait.UntilAsync(() => key.Password.SecretText.Text == RecoveryPassword, "the recovery password shown");

        var history = window.ViewModel.Pages.OfType<ObjectHistoryPageViewModel>().Single();
        window.ViewModel.SelectedPage = history;
        await UiWait.UntilAsync(() => !history.IsLoading && history.Attributes.Count > 0, "the history of the computer");
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(history.Attributes.Count, Named<ListView>(window, "HistoryAttributeList").Items.Count);
        context.AssertHealthy();
    });

    // A button that disables itself loses the keyboard focus, and Enter then presses the default button of the sheet (OK).
    [Fact]
    public Task ShowAndCopy_KeepTheKeyboard_WhileThePasswordIsRead() => WpfTestHost.RunAsync(async () =>
    {
        var clipboard = new RecordingClipboard();
        await using var context = await CreateContextAsync(
            configure: services => services.Replace(ServiceDescriptor.Singleton<IClipboardService>(clipboard)));
        var window = await OpenSheetAsync(context, context.Company.Computer1);
        var laps = window.ViewModel.Pages.OfType<LapsPageViewModel>().Single();
        window.ViewModel.SelectedPage = laps;
        await UiWait.UntilAsync(() => !laps.IsLoading && laps.Entries.Count == 2, "both LAPS of the computer");
        await UiTestSupport.WaitForIdleAsync();
        var secret = UiWait.Descendants<SecretValueView>(window).First();
        window.Activate();
        await UiWait.UntilAsync(() => window.IsActive, "the sheet to be active");

        // Each read waits for the test.
        var session = context.Directory.Session;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        session.BeforeOperationAsync = _ => gate.Task;
        try
        {
            Keyboard.Focus(secret.ShowButton);
            await UiWait.UntilAsync(() => secret.ShowButton.IsKeyboardFocused, "the keyboard focus on Show");
            Press(secret.ShowButton);
            await UiWait.UntilAsync(() => laps.Status.IsWorking, "the password being read");
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            Assert.Equal(Mask, secret.SecretText.Text);
            Assert.True(secret.ShowButton.IsEnabled);
            Assert.True(secret.ShowButton.IsKeyboardFocused);
            gate.SetResult();
            await UiWait.UntilAsync(() => secret.SecretText.Text == LapsPassword, "the password shown");
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            Assert.True(secret.ShowButton.IsKeyboardFocused);

            Press(secret.ShowButton);
            await UiWait.UntilAsync(() => secret.SecretText.Text == Mask, "the password masked again");
            gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Keyboard.Focus(secret.CopyButton);
            await UiWait.UntilAsync(() => secret.CopyButton.IsKeyboardFocused, "the keyboard focus on Copy");
            Press(secret.CopyButton);
            await UiWait.UntilAsync(() => laps.Status.IsWorking, "the password being read for the copy");
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            Assert.Null(clipboard.Secret);
            Assert.True(secret.CopyButton.IsEnabled);
            Assert.True(secret.CopyButton.IsKeyboardFocused);
            gate.SetResult();
            await UiWait.UntilAsync(() => clipboard.Secret == LapsPassword, "the password copied");
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            Assert.True(secret.CopyButton.IsKeyboardFocused);
        }
        finally
        {
            gate.TrySetResult();
        }

        context.AssertHealthy();
    });

    [Fact]
    public Task UserAndGroupSheets_ShowThePasswordPolicyAndTheHistory() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateContextAsync();
        var directory = context.Directory;
        var jan = context.Company.JanKowalski;
        var group = context.Company.GroupIt;
        directory.Session.SetResultantPso(jan, directory.AddPasswordSettings("Administratorzy", 10, TimeSpan.FromHours(2), [jan]));
        var dsa = directory.AddDomainController("dc02.contoso.test", Invocation);
        var changed = new DateTimeOffset(2026, 9, 3, 7, 34, 1, TimeSpan.Zero);
        directory.Session.SetValues(
            group,
            LinkValueReplicationMetadata.AttributeName,
            FakeDirectoryBuilder.LinkValueMetadataXml("member", jan, 1, changed, dsa, Invocation),
            FakeDirectoryBuilder.LinkValueMetadataXml("member", context.Company.LukaszWisniewski, 2, changed.AddDays(1), dsa, deleted: changed.AddDays(1)));

        var user = await OpenSheetAsync(context, jan);
        var policy = user.ViewModel.Pages.OfType<PasswordPolicyPageViewModel>().Single();
        user.ViewModel.SelectedPage = policy;
        await UiWait.UntilAsync(() => !policy.IsLoading && policy.Settings.Count > 0, "the password policy");
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(policy.SourceText, Named<TextBlock>(user, "PolicySourceText").Text);
        Assert.Contains("Administratorzy", policy.SourceText, StringComparison.Ordinal);
        Assert.Equal(policy.Settings.Count, Assert.Single(UiWait.Descendants<PolicySettingsView>(user)).Settings.Items.Count);
        user.Close();

        var sheet = await OpenSheetAsync(context, group);
        var history = sheet.ViewModel.Pages.OfType<ObjectHistoryPageViewModel>().Single();
        sheet.ViewModel.SelectedPage = history;
        await UiWait.UntilAsync(() => !history.IsLoading && history.LinkedValues.Count == 2, "the linked values");
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(2, Named<ListView>(sheet, "HistoryLinkList").Items.Count);
        Assert.Equal(Visibility.Collapsed, Named<ContentControl>(sheet, "HistoryNotAvailableNote").Visibility);
        context.AssertHealthy();
    });

    [Fact]
    public Task TheCommands_OpenTheKeySearchAndThePolicies_OneWindowEach() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateContextAsync();
        context.Directory.AddPasswordSettings("Zarząd", 5, TimeSpan.FromMinutes(15), [context.Company.PawelLewandowski]);
        context.Directory.AddPasswordSettings("Archiwum", 10, TimeSpan.FromMinutes(15));
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        await main.Shell.InitializeAsync();
        var dialogs = context.Services.GetRequiredService<IDialogService>();
        var windows = context.Services.GetRequiredService<IWindowService>();
        Assert.True(windows.IsRegistered(typeof(BitLockerSearchViewModel)));
        Assert.True(windows.IsRegistered(typeof(PasswordPoliciesViewModel)));

        // The domain node of the tree offers both.
        var menu = TreeMenu.Create(main.Shell.Tree.DomainNode!, main.Shell, context.Services.GetRequiredService<ViewLibrary>(), dialogs);
        Assert.Equal(
            ["tools.passwordPolicies", "tools.bitlockerSearch"],
            menu.OfType<MenuItem>().Select(CommandMenu.GetId).Where(id => id is "tools.passwordPolicies" or "tools.bitlockerSearch"));

        Assert.True(main.Shell.ShowBitLockerSearchCommand.CanExecute(null));
        await main.Shell.ShowBitLockerSearchCommand.ExecuteAsync(null);
        await main.Shell.ShowBitLockerSearchCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync();
        var search = Assert.Single(Application.Current.Windows.OfType<BitLockerSearchWindow>());
        Assert.Same(search, windows.FindOpen(ToolWindows.BitLockerSearchKey));

        search.KeyIdBox.Text = "4a1b2c3d";
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal("4a1b2c3d", search.ViewModel.KeyIdText);
        Press(search.SearchButton);
        await UiWait.UntilAsync(() => search.ViewModel.Results.Count == 1, "the key found");
        await UiTestSupport.WaitForIdleAsync();

        var result = Assert.Single(UiWait.Descendants<BitLockerKeyView>(search));
        Assert.Equal(KeyIdText, result.KeyIdText.Text);
        var open = Named<Button>(search, "OpenComputerButton");
        Assert.Same(search.ViewModel.OpenComputerCommand, open.Command);
        Assert.Same(search.ViewModel.Results[0], open.CommandParameter);
        Press(result.Password.ShowButton);
        await UiWait.UntilAsync(() => result.Password.SecretText.Text == RecoveryPassword, "the recovery password shown");

        await main.Shell.ShowPasswordPoliciesCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync();
        var policies = Assert.Single(Application.Current.Windows.OfType<PasswordPoliciesWindow>());
        await UiWait.InitializedAsync(policies.Initialization);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(2, policies.PolicyList.Items.Count);
        Assert.Equal(policies.ViewModel.DomainSettings.Count, policies.DomainSettings.Settings.Items.Count);
        Assert.Equal(Visibility.Visible, policies.PolicyDetails.Visibility);
        Assert.Single(policies.AppliesToList.Items);
        Assert.Equal(policies.ViewModel.SelectedPolicy!.Settings.Count, policies.PolicySettings.Settings.Items.Count);

        policies.ViewModel.SelectedPolicy = policies.ViewModel.Policies[1];
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Empty(policies.AppliesToList.Items);

        search.Close();
        policies.Close();
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        context.AssertHealthy();
    });

    [Fact]
    public Task WithoutASession_TheWindowsSaySo() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        var factory = context.Services.GetRequiredService<IDialogViewModelFactory>();
        var windows = context.Services.GetRequiredService<IWindowService>();
        var search = (BitLockerSearchWindow)windows.CreateWindow(factory.CreateBitLockerSearch());
        UiTestSupport.ShowOffScreen(search);
        var policies = (PasswordPoliciesWindow)windows.CreateWindow(factory.CreatePasswordPolicies());
        UiTestSupport.ShowOffScreen(policies);
        await UiTestSupport.WaitForIdleAsync();

        Assert.Equal(search.ViewModel.Status.Current.Message, search.PageStatus.Message);
        Assert.False(search.SearchButton.IsEnabled);
        Assert.Equal(policies.ViewModel.Status.Current.Message, policies.PageStatus.Message);
        Assert.False(policies.RefreshButton.IsEnabled);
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

    private static T Named<T>(DependencyObject root, string name)
        where T : FrameworkElement =>
        Assert.Single(UiWait.Descendants<T>(root), e => e.Name == name);

    /// <summary>Presses the button as the operator does (its click and command).</summary>
    private static void Press(Button button) =>
        ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke();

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
