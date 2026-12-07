using System.Windows;
using System.Windows.Controls;
using AdMng.App.Connections;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.App.UiTests;

[Collection(UiTestCollection.Name)]
public sealed class ToolWindowTests
{
    [Fact]
    public Task AppHost_RegistersTheBatchAndToolWindows() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        var windows = context.Services.GetRequiredService<IWindowService>();

        Assert.True(windows.IsRegistered(typeof(BatchEditorViewModel)));
        Assert.True(windows.IsRegistered(typeof(SessionLogViewModel)));
        Assert.True(windows.IsRegistered(typeof(PowerShellHistoryViewModel)));
        Assert.True(windows.IsRegistered(typeof(SettingsViewModel)));
        Assert.NotNull(context.Services.GetRequiredService<ToolWindows>());
        context.AssertHealthy();
    });

    [Fact]
    public Task SessionLog_ShowsAChangeLive_AndFilters() => WpfTestHost.RunAsync(async () =>
    {
        var dialogs = new ScriptedDialogService { ConfirmAnswer = true };
        await using var context = await UiTestContext.CreateAsync(
            configure: services => services.Replace(ServiceDescriptor.Singleton<IDialogService>(dialogs)));
        await context.ConnectAsync();
        var log = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateSessionLog();
        var window = (SessionLogWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(log);
        UiTestSupport.ShowOffScreen(window);
        await window.Initialization;
        await UiTestSupport.WaitForIdleAsync();
        Assert.Empty(window.EntriesList.Items);

        // A change made while the window is open appears without a refresh.
        await ApplyAsync(context, context.Company.MalgorzataWojcik, Attr.Title, "Dyrektor finansowa");
        await UiTestSupport.WaitForIdleAsync();
        var entry = Assert.Single(log.Entries);
        Assert.Equal("Główna księgowa", entry.OldValue);
        Assert.Equal("Dyrektor finansowa", entry.NewValue);
        Assert.True(entry.Succeeded);
        Assert.Single(window.EntriesList.Items);
        Assert.Equal("Entries: 1 of 1", log.CountText);
        Assert.Equal(log.CountText, window.PageStatus.Message);

        log.FilterText = "nie ma takiego wpisu";
        await UiTestSupport.WaitForIdleAsync();
        Assert.Empty(window.EntriesList.Items);
        log.FilterText = "dyrektor";
        await UiTestSupport.WaitForIdleAsync();
        Assert.Single(window.EntriesList.Items);
        log.ShowFailuresOnly = true;
        await UiTestSupport.WaitForIdleAsync();
        Assert.Empty(window.EntriesList.Items);
        log.ShowFailuresOnly = false;

        // Enter / double-click open the object's properties.
        log.SelectedEntry = log.Entries[0];
        await log.OpenCommand.ExecuteAsync(null);
        log.CloseCommand.Execute(null);
        await UiTestSupport.WaitForIdleAsync();
        Assert.False(window.IsVisible);
        Assert.True(log.IsDisposed);
        context.AssertHealthy();
    });

    [Fact]
    public Task PowerShellHistory_ShowsTheScriptOfEachChange_AndCopiesIt() => WpfTestHost.RunAsync(async () =>
    {
        var clipboard = new RecordingClipboard();
        await using var context = await UiTestContext.CreateAsync(
            language: "pl",
            configure: services => services.Replace(ServiceDescriptor.Singleton<IClipboardService>(clipboard)));
        await context.ConnectAsync();
        await ApplyAsync(context, context.Company.GrazynaDabrowska, Attr.Department, "Finanse");

        var history = context.Services.GetRequiredService<IDialogViewModelFactory>().CreatePowerShellHistory();
        var window = (PowerShellHistoryWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(history);
        UiTestSupport.ShowOffScreen(window);
        await window.Initialization;
        await UiTestSupport.WaitForIdleAsync();

        var item = Assert.Single(history.Items);
        Assert.Same(item, history.SelectedItem);

        // Each entry names its domain; the window carries no single domain's chrome (it outlives the window's sessions).
        Assert.Equal("contoso.test", item.Domain);
        Assert.Null(ConnectionChrome.GetIdentity(window));
        Assert.DoesNotContain("contoso.test", window.Title, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(item.Script));
        Assert.Equal(item.Script, window.ScriptBox.Text);
        Assert.Equal(Visibility.Collapsed, window.EmptyHint.Visibility);
        history.CopyCommand.Execute(null);
        Assert.Equal(item.Script, clipboard.Text);

        // The next change is added on top while the window is open.
        await ApplyAsync(context, context.Company.GrazynaDabrowska, Attr.Title, "Starsza księgowa");
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(2, history.Items.Count);
        Assert.Equal(2, window.ItemsList.Items.Count);
        history.SelectedItem = history.Items[0];
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(history.Items[0].Script, window.ScriptBox.Text);
        context.AssertHealthy();
    });

    [Fact]
    public Task PowerShellHistory_IsOpenedFromTheToolsMenu_AsOneWindow() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        await main.Shell.InitializeAsync();
        await UiTestSupport.WaitForIdleAsync();

        main.PowerShellHistoryMenuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        main.PowerShellHistoryMenuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await UiTestSupport.WaitForIdleAsync();

        var window = Assert.Single(Application.Current.Windows.OfType<PowerShellHistoryWindow>());
        Assert.Empty(window.ViewModel.Items);
        Assert.Equal(Visibility.Visible, window.EmptyHint.Visibility);
        context.AssertHealthy();
    });

    [Fact]
    public Task DialogService_ShowsOneSessionLog() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        var dialogs = context.Services.GetRequiredService<IDialogService>();

        await dialogs.ShowSessionLogAsync();
        await dialogs.ShowSessionLogAsync();
        await UiTestSupport.WaitForIdleAsync();

        var window = Assert.Single(Application.Current.Windows.OfType<SessionLogWindow>());
        Assert.Same(window, context.Services.GetRequiredService<IWindowService>().FindOpen(ToolWindows.SessionLogKey));
        context.AssertHealthy();
    });

    [Fact]
    public Task Settings_ValidatesSavesAndCloses() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        var settings = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateSettings();
        var window = (SettingsWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(settings);
        UiTestSupport.ShowOffScreen(window);
        await window.Initialization;
        await UiTestSupport.WaitForIdleAsync();
        Assert.Same(settings.Language, window.LanguageBox.SelectedItem);
        Assert.Same(settings.Theme, window.ThemeBox.SelectedItem);

        // Icons (V1): colour by default, monochrome as the other choice, with the High Contrast note under the box.
        Assert.Equal(IconStylePreference.Colour, settings.IconStyle.Value);
        Assert.Same(settings.IconStyle, window.IconStyleBox.SelectedItem);
        Assert.Equal(2, window.IconStyleBox.Items.Count);
        Assert.True(window.IconStyleBox.IsVisible);
        Assert.Equal(context.Localizer()[AdMng.Presentation.Localization.L.Settings.IconStyleHint], window.IconStyleHint.Text);
        window.IconStyleBox.SelectedItem = settings.IconStyles.Single(i => i.Value == IconStylePreference.Monochrome);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(IconStylePreference.Monochrome, settings.IconStyle.Value);
        settings.IconStyle = settings.IconStyles.Single(i => i.Value == IconStylePreference.Colour);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Same(settings.IconStyle, window.IconStyleBox.SelectedItem);

        // Background (V1): the theme's by default, solid as the other choice, with the note about the restart under the box.
        Assert.Equal(WindowBackgroundPreference.Theme, settings.WindowBackground.Value);
        Assert.Same(settings.WindowBackground, window.WindowBackgroundBox.SelectedItem);
        Assert.Equal(2, window.WindowBackgroundBox.Items.Count);
        Assert.True(window.WindowBackgroundBox.IsVisible);
        Assert.Equal(context.Localizer()[AdMng.Presentation.Localization.L.Settings.WindowBackgroundHint], window.WindowBackgroundHint.Text);
        window.WindowBackgroundBox.SelectedItem = settings.WindowBackgrounds.Single(b => b.Value == WindowBackgroundPreference.Solid);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(WindowBackgroundPreference.Solid, settings.WindowBackground.Value);
        Assert.Equal(WindowBackgroundPreference.Theme, context.Services.GetRequiredService<ISettingsStore>().Current.WindowBackground);

        // Motion (V1): follow Windows by default, on and off as the other choices, with the note about the Windows
        // setting under the box.
        Assert.Equal(MotionPreference.FollowWindows, settings.Motion.Value);
        Assert.Same(settings.Motion, window.MotionBox.SelectedItem);
        Assert.Equal(3, window.MotionBox.Items.Count);
        Assert.True(window.MotionBox.IsVisible);
        Assert.Equal(context.Localizer()[AdMng.Presentation.Localization.L.Settings.MotionHint], window.MotionHint.Text);
        window.MotionBox.SelectedItem = settings.MotionChoices.Single(m => m.Value == MotionPreference.On);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(MotionPreference.On, settings.Motion.Value);
        Assert.Equal(MotionPreference.FollowWindows, context.Services.GetRequiredService<ISettingsStore>().Current.Motion);

        // Typing in the box updates the setting; out of range values disable Save (the box is on Lists and export).
        settings.SelectedCategoryId = AdMng.Presentation.Settings.Catalog.SettingsCatalog.ListsCategory;
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(window.PageSizeBox.IsVisible);
        window.PageSizeBox.Text = "10";
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(10, settings.PageSize);
        Assert.NotNull(settings.Error);
        Assert.Equal(settings.Error, window.ErrorMessage.Text);
        Assert.False(settings.SaveCommand.CanExecute(null));

        window.PageSizeBox.Text = "1000";
        settings.ConfirmationThreshold = 40;
        settings.ShowAdvancedFeatures = true;
        settings.Language = settings.Languages.Single(l => l.Value == "pl");
        await UiTestSupport.WaitForIdleAsync();
        Assert.Null(settings.Error);
        await settings.SaveCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync();

        Assert.True(window.Result);
        Assert.False(window.IsVisible);
        var current = context.Services.GetRequiredService<ISettingsStore>().Current;
        Assert.Equal(1000, current.PageSize);
        Assert.Equal(40, current.ConfirmationThreshold);
        Assert.True(current.ShowAdvancedFeatures);
        Assert.Equal("pl", current.Language);
        Assert.Equal(IconStylePreference.Colour, current.IconStyle);

        // The background choice is stored; the running process keeps its background (the theme reads the switch at start).
        Assert.Equal(WindowBackgroundPreference.Solid, current.WindowBackground);
        Assert.False(AppContext.TryGetSwitch(WindowBackdrop.DisableSwitchName, out var backdropDisabled) && backdropDisabled);

        // The motion choice is stored and handed to the service at once; the test host keeps motion off all the same.
        Assert.Equal(MotionPreference.On, current.Motion);
        var motion = context.Services.GetRequiredService<MotionService>();
        Assert.Equal(MotionPreference.On, motion.Preference);
        Assert.True(motion.IsForcedOff);
        Assert.False(motion.IsOn);
        Assert.False(AdMng.App.Behaviors.Motion.IsEnabled);
        Assert.Equal("pl-PL", context.Localizer().Culture.Name);
        context.AssertHealthy();
    });

    [Fact]
    public Task Settings_ShowTheWatchdogPin_AndRemoveItOnSave() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync("pl");
        var store = context.Services.GetRequiredService<ISettingsStore>();
        await store.UpdateAsync(s => s.Watchdog.PinnedCertificateSha256 = "3F2A9C1E0B7D4A559E8C1F206A3B5D7E9F0C2B4D6E8A1C3F5B7D9E0A2C4F6B8D", TestContext.Current.CancellationToken);
        var settings = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateSettings();
        var window = (SettingsWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(settings);
        UiTestSupport.ShowOffScreen(window);
        await window.Initialization;
        settings.SelectedCategoryId = AdMng.Presentation.Settings.Catalog.SettingsCatalog.WatchdogCategory;
        await UiTestSupport.WaitForIdleAsync();

        Assert.True(window.PinnedCertificateText.IsVisible);
        Assert.Equal("3F2A 9C1E 0B7D 4A55 9E8C 1F20 6A3B 5D7E\n9F0C 2B4D 6E8A 1C3F 5B7D 9E0A 2C4F 6B8D", window.PinnedCertificateText.Text);
        Assert.True(window.RemovePinButton.IsEnabled);
        Assert.Equal("Usuń przypięcie", window.RemovePinButton.Content);

        window.RemovePinButton.Command.Execute(null);
        await UiTestSupport.WaitForIdleAsync();
        Assert.False(window.RemovePinButton.IsEnabled);
        Assert.Equal("Żaden certyfikat nie jest przypięty.", window.PinnedCertificateText.Text);
        Assert.NotNull(store.Current.Watchdog.PinnedCertificateSha256);

        await settings.SaveCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Null(store.Current.Watchdog.PinnedCertificateSha256);
        context.AssertHealthy();
    });

    [Fact]
    public Task Settings_CancelLeavesTheSettingsUnchanged() => WpfTestHost.RunAsync(async () =>
    {
        // Cancel with an unsaved change asks first (docs/dev/v5-settings.md D10): the question is answered, never shown.
        var dialogs = new ScriptedDialogService { ConfirmAnswer = false };
        await using var context = await UiTestContext.CreateAsync(configure: services => services.Replace(ServiceDescriptor.Singleton<IDialogService>(dialogs)));
        var settings = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateSettings();
        var window = (SettingsWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(settings);
        UiTestSupport.ShowOffScreen(window);
        await window.Initialization;
        await UiTestSupport.WaitForIdleAsync();

        settings.InactiveDays = 30;

        // Declined (Enter and Esc decline): the window stays with its change, nothing is saved.
        settings.CancelCommand.Execute(null);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(["Discard unsaved changes (1)?"], dialogs.ConfirmationMessages);
        Assert.True(window.IsVisible);
        Assert.Equal(30, settings.InactiveDays);
        Assert.Equal(90, context.Services.GetRequiredService<ISettingsStore>().Current.InactiveDays);

        // Yes discards: the window closes without saving.
        dialogs.ConfirmAnswer = true;
        settings.CancelCommand.Execute(null);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(["Discard unsaved changes (1)?", "Discard unsaved changes (1)?"], dialogs.ConfirmationMessages);
        Assert.False(window.Result);
        Assert.False(window.IsVisible);
        Assert.Equal(90, context.Services.GetRequiredService<ISettingsStore>().Current.InactiveDays);
        context.AssertHealthy();
    });

    /// <summary>Applies one attribute change through the change pipeline (as a simple action would).</summary>
    private static async Task ApplyAsync(UiTestContext context, string dn, string attribute, string value)
    {
        var outcome = await context.Services.GetRequiredService<IChangeCoordinator>()
            .ApplyAsync(new ChangeRequest([dn], [new SetAttributeOperation(attribute, value)], "Zmiana atrybutu"));
        Assert.Equal(ChangeOutcome.Executed, outcome);
    }

    private sealed class RecordingClipboard : IClipboardService
    {
        public string? Text { get; private set; }

        public bool SetText(string text)
        {
            Text = text;
            return true;
        }

        public bool SetSecret(string secret)
        {
            Text = secret;
            return true;
        }
    }
}
