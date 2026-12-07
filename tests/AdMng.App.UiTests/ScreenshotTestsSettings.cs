using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Settings.Catalog;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests;

/// <summary>
/// Release screenshot 45 of the settings window (docs/dev/v5-settings.md, question 7 of section 10: one picture, in English like
/// the others): the categories on the left and the page <em>Lists and export</em> on the right - its header with the chapter of the
/// settings guide, its cards, and two preferences saved away from their defaults, so their <em>Custom</em> marks show; nothing is
/// unsaved, so the footer has no count. The window is opened over a connection to the sample company, as the settings UI tests open
/// it, at its declared size (960 × 680). UI in the language of <see cref="ScreenshotWriter.LanguageVariable"/>, light theme. Like
/// <see cref="ScreenshotTests"/> it runs only when <see cref="ScreenshotWriter.DirectoryVariable"/> is set; the class name starts
/// with "ScreenshotTests" so the CI step "Screenshots" takes it too.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class ScreenshotTestsSettings
{
    private static readonly ScreenshotInfo SettingsWindowShot = new(
        "45-settings.png",
        "Ustawienia – kategorie po lewej, strona „Listy i eksport” z kartami ustawień, znacznikami „Własne” i rozdziałem przewodnika",
        "Settings – the categories on the left, the page “Lists and export” with its setting cards, “Custom” marks and the chapter of the guide");

    [Fact]
    public Task Screenshot45_SettingsWindow()
    {
        ScreenshotWriter.RequireOutputDirectory();
        return WpfTestHost.RunAsync(async () =>
        {
            var (context, _) = await TestDialogService.CreateContextAsync(ScreenshotWriter.Language);
            await using var _ = context;
            await context.ConnectAsync();
            var themes = context.Services.GetRequiredService<IThemeService>();
            themes.Apply(ThemePreference.Light);
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            try
            {
                // Two preferences of the page away from their defaults: their cards carry the Custom mark and a restore button.
                await context.Services.GetRequiredService<ISettingsStore>().UpdateAsync(s =>
                {
                    s.InactiveDays = 120;
                    s.ExpiringDays = 14;
                }, TestContext.Current.CancellationToken);

                var settings = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateSettings();
                var window = (SettingsWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(settings);
                await ScreenshotWriter.ShowAsync(window);
                await UiWait.InitializedAsync(window.Initialization);
                settings.SelectedCategoryId = SettingsCatalog.ListsCategory;
                await UiTestSupport.WaitForIdleAsync(rounds: 3);

                Assert.Same(window.ListsTab, window.SettingsTabs.SelectedItem);
                Assert.Equal(0, settings.UnsavedCount);
                Assert.False(window.UnsavedChangesText.IsVisible);
                Assert.True(settings.Cards["lists.inactiveDays"].IsCustom);
                Assert.True(settings.Cards["lists.expiringDays"].IsCustom);

                await ScreenshotWriter.SaveAsync(window, SettingsWindowShot, dark: false);
                context.AssertHealthy();
            }
            finally
            {
                UiTestSupport.CloseAllWindows();
                await UiTestSupport.WaitForIdleAsync(rounds: 2);
                themes.Apply(ThemePreference.System);
                await UiTestSupport.WaitForIdleAsync(rounds: 2);
            }
        });
    }
}
