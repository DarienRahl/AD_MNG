using System.IO;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Settings.Catalog;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.App.UiTests;

/// <summary>
/// Unit 4 of the settings renewal (docs/dev/v5-settings.md D12-D15), through the real window: <em>Export…</em> writes the saved
/// settings and waits while there are unsaved changes, <em>Import…</em> puts a file into the draft (the footer counts it),
/// a link button closes the window with its command, and the <em>Cards</em> page chooses the card attribute on the window's
/// schema - its pickers disabled without a session.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class SettingsDataUiTests
{
    [Fact]
    public Task ExportAndImportButtons_WriteTheSavedSettings_AndImportIntoTheDraft() => WpfTestHost.RunAsync(async () =>
    {
        var files = new ScriptedSettingsFiles();
        await using var context = await CreateAsync(files);
        var (window, settings) = await OpenAsync(context);
        settings.SelectedCategoryId = SettingsCatalog.DataCategory;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);

        // Nothing unsaved: Export is enabled, the e-mail box ticked, the connections box not.
        Assert.True(window.ExportButton.IsVisible);
        Assert.True(window.ExportButton.IsEnabled);
        Assert.False(window.ExportBlockedText.IsVisible);
        Assert.True(window.ExportMailSenderBox.IsChecked);
        Assert.False(window.ExportConnectionsBox.IsChecked);
        Assert.True(window.ImportButton.IsEnabled);
        Assert.Equal(settings.SettingsFolder, window.SettingsFolderText.Text);
        Assert.True(window.OpenSettingsFolderButton.IsEnabled);

        files.NextSavePath = Path.Combine(Path.GetTempPath(), "admng-settings-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            ControlHost.Press(window.ExportButton);
            await UiWait.UntilAsync(() => settings.Status.Current.Kind == PageStatusKind.Done, "the export to end");
            Assert.StartsWith("AdMng-settings-", files.SaveAsAsked.Single(), StringComparison.Ordinal);
            Assert.Equal([ExportGroup.Preferences, ExportGroup.MailSender], SettingsTransfer.Parse(await File.ReadAllTextAsync(files.NextSavePath)).Groups.Order());

            // An unsaved change: Export waits and says why; Import does not.
            settings.InactiveDays = 120;
            await UiTestSupport.WaitForIdleAsync(rounds: 1);
            Assert.False(window.ExportButton.IsEnabled);
            Assert.True(window.ExportBlockedText.IsVisible);
            Assert.Equal("Save or cancel your changes first.", window.ExportBlockedText.Text);
            settings.InactiveDays = 90;
            await UiTestSupport.WaitForIdleAsync(rounds: 1);
            Assert.True(window.ExportButton.IsEnabled);

            // Import: a file of another computer, its values in the draft and counted in the footer; nothing saved.
            var source = new AppSettings { Theme = ThemePreference.Dark, InactiveDays = 45 };
            source.Normalize();
            files.NextOpenPath = files.NextSavePath;
            await File.WriteAllTextAsync(files.NextOpenPath, SettingsTransfer.Export(source, SettingsTransfer.Groups(false, false), "0.18.0"));
            ControlHost.Press(window.ImportButton);
            await UiWait.UntilAsync(() => window.UnsavedChangesText.IsVisible, "the import to reach the draft");
            Assert.Equal(ThemePreference.Dark, settings.Theme.Value);
            Assert.Equal(45, settings.InactiveDays);
            Assert.Equal(PageStatusKind.Done, settings.Status.Current.Kind);
            Assert.StartsWith("Imported settings: ", settings.Status.Current.Message, StringComparison.Ordinal);
            Assert.False(window.ExportButton.IsEnabled);
        }
        finally
        {
            File.Delete(files.NextSavePath);
        }

        context.AssertHealthy();
    });

    [Fact]
    public Task ALinkButton_ClosesTheWindow_WithItsCommand() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync(new ScriptedSettingsFiles());
        var (window, settings) = await OpenAsync(context);
        settings.SelectedCategoryId = SettingsCatalog.DataCategory;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);

        // Every link of the page names a command of the palette.
        Assert.Equal("view.importViews", window.ImportViewsButton.CommandParameter);
        Assert.Equal("tools.savedFilters", window.ManageFiltersButton.CommandParameter);
        Assert.Equal("events.open", window.OpenEventLogsButton.CommandParameter);
        Assert.Equal("tools.cardOwner", window.FindCardOwnerButton.CommandParameter);
        Assert.Equal("tools.correspondence", window.OpenCorrespondenceButton.CommandParameter);
        Assert.Equal("tools.computerReview", window.OpenComputerReviewButton.CommandParameter);
        Assert.Equal("tools.watchdog", window.OpenWatchdogButton.CommandParameter);
        Assert.Equal("session.newWindow", window.NewConnectionButton.CommandParameter);

        ControlHost.Press(window.ManageFiltersButton);
        await UiWait.UntilAsync(() => !window.IsVisible, "the window to close");
        Assert.Equal("tools.savedFilters", settings.LinkCommandId);
        context.AssertHealthy();
    });

    [Fact]
    public Task CardsPage_ChoosesTheCardAttribute_OnTheSchemaOfTheWindow() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync(new ScriptedSettingsFiles());

        // Without a session: the pickers are disabled and the page says why.
        var (offline, offlineSettings) = await OpenAsync(context);
        offlineSettings.SelectedCategoryId = SettingsCatalog.CardsCategory;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.False(offline.CardAttributeBox.IsEnabled);
        Assert.False(offline.CardLookupAttribute1Box.IsEnabled);
        Assert.True(offline.CardsConnectNote.IsVisible);
        Assert.Equal(offlineSettings.CardSettings.AttributeSummary, offline.CardAttributeText.Text);
        Assert.Equal(offlineSettings.CardSettings.ConfirmationText, offline.CardFormatPill.Text);

        // Connected: the attributes of the schema; another one is an unsaved change and the pill says the walk checks first.
        await context.ConnectAsync();
        var (window, settings) = await OpenAsync(context);
        settings.SelectedCategoryId = SettingsCatalog.CardsCategory;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(window.CardAttributeBox.IsEnabled);
        Assert.False(window.CardsConnectNote.IsVisible);

        // The two Also look in pickers are told apart by a screen reader.
        Assert.Equal("Also look in – first attribute", System.Windows.Automation.AutomationProperties.GetName(window.CardLookupAttribute1Box));
        Assert.Equal("Also look in – second attribute", System.Windows.Automation.AutomationProperties.GetName(window.CardLookupAttribute2Box));
        Assert.Contains("schema of contoso.test", window.CardAttributeText.Text, StringComparison.Ordinal);
        var other = settings.CardSettings.Draft.AttributeChoices.First(c => c.LdapName != settings.CardSettings.Draft.AttributeName);
        window.CardAttributeBox.SelectedItem = other;
        await UiTestSupport.WaitForIdleAsync(rounds: 1);
        Assert.Equal(other.LdapName, settings.CardSettings.Draft.AttributeName);
        Assert.True(window.UnsavedChangesText.IsVisible);
        Assert.Equal("Not confirmed – the next card walk starts with a check scan", window.CardFormatPill.Text);

        // The switches are the section's.
        window.CardShowPhotosBox.IsChecked = false;
        Assert.False(settings.CardSettings.Draft.ShowPhotos);

        // The page's reset builds a new draft: the picker shows the new draft's list with the chosen attribute still selected,
        // and the switch is back on.
        settings.ResetCategoryCommand.Execute(SettingsCatalog.CardsCategory);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Same(settings.CardSettings.Draft.AttributeChoices, window.CardAttributeBox.ItemsSource);
        Assert.NotNull(window.CardAttributeBox.SelectedItem);
        // A choice is a record: the combo box keeps its selected instance when the new list holds an equal one (WPF compares
        // the selection by Equals), so the selection is the draft's attribute by value, at the same place in the new list.
        Assert.Equal(settings.CardSettings.Draft.Attribute, window.CardAttributeBox.SelectedItem);
        Assert.Equal(settings.CardSettings.Draft.AttributeChoices.ToList().IndexOf(settings.CardSettings.Draft.Attribute!), window.CardAttributeBox.SelectedIndex);
        Assert.Equal(other.LdapName, settings.CardSettings.Draft.AttributeName);
        Assert.True(settings.CardSettings.Draft.ShowPhotos);
        Assert.True(window.CardShowPhotosBox.IsChecked);
        context.AssertHealthy();
    });

    private static Task<UiTestContext> CreateAsync(ScriptedSettingsFiles files) =>
        UiTestContext.CreateAsync(configure: services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IDialogService>(new ScriptedDialogService { ConfirmAnswer = true }));
            services.Replace(ServiceDescriptor.Scoped<IFileDialogService>(_ => files));
        });

    private static async Task<(SettingsWindow Window, SettingsViewModel Settings)> OpenAsync(UiTestContext context)
    {
        var settings = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateSettings();
        var window = (SettingsWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(settings);
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        return (window, settings);
    }

    /// <summary>The file dialogs of the settings: Save As answers <see cref="NextSavePath"/>, Open <see cref="NextOpenPath"/>.</summary>
    private sealed class ScriptedSettingsFiles : IFileDialogService
    {
        public string? NextSavePath { get; set; }

        public string? NextOpenPath { get; set; }

        public List<string> SaveAsAsked { get; } = [];

        public Task<string?> OpenFileAsync(string title, IReadOnlyList<FileFilter> filters) => Task.FromResult(NextOpenPath);

        public Task<string?> SaveFileAsync(string title, string defaultFileName, IReadOnlyList<FileFilter> filters)
        {
            SaveAsAsked.Add(defaultFileName);
            return Task.FromResult(NextSavePath);
        }
    }
}
