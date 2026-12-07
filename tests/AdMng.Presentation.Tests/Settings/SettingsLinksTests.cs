using System.Globalization;
using AdMng.Core.Csv;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Settings.Catalog;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.UserMessages;

namespace AdMng.Presentation.Tests.Settings;

/// <summary>
/// The links of the settings window and its palette entries (design note docs/dev/v5-settings.md D8, D12, unit 4): a link card
/// closes the window through the unsaved-changes question and the connection window runs its command; each category is an entry
/// <em>Settings: …</em> of the palette that opens the window on it.
/// </summary>
public sealed class SettingsLinksTests
{
    [Fact]
    public async Task LinkCard_AsksAboutUnsaved_ClosesAndRunsItsCommand()
    {
        var h = await B2Harness.CreateAsync();
        using (var settings = h.Factory.CreateSettings())
        {
            var closed = new List<bool?>();
            settings.CloseRequested += (_, result) => closed.Add(result);
            settings.InactiveDays = 120;

            // Unsaved changes: the question of Cancel (D10). No: the window stays, and nothing is to be run.
            h.Dialogs.ConfirmAnswers.Enqueue(false);
            await settings.OpenLinkCommand.ExecuteAsync("tools.savedFilters");
            Assert.Equal("confirm:Discard unsaved changes (1)?", h.Dialogs.Shown[^1]);
            Assert.Empty(closed);
            Assert.Null(settings.LinkCommandId);

            // Yes: the changes are dropped, the window closes as Cancel closes it and names the command.
            h.Dialogs.ConfirmAnswers.Enqueue(true);
            await settings.OpenLinkCommand.ExecuteAsync("tools.savedFilters");
            Assert.Equal([false], closed);
            Assert.Equal("tools.savedFilters", settings.LinkCommandId);
            Assert.Equal(90, h.Settings.Current.InactiveDays);
        }

        // Without unsaved changes it closes without a question.
        using (var settings = h.Factory.CreateSettings())
        {
            var shown = h.Dialogs.Shown.Count;
            var closed = new List<bool?>();
            settings.CloseRequested += (_, result) => closed.Add(result);
            await settings.OpenLinkCommand.ExecuteAsync("tools.accountReview");
            Assert.Equal([false], closed);
            Assert.Equal("tools.accountReview", settings.LinkCommandId);
            Assert.Equal(shown, h.Dialogs.Shown.Count);
        }

        // The connection window runs the command the settings name, when it can; a name it does not know runs nothing.
        using var shell = CreateShell(h);
        h.Dialogs.SettingsLink = "tools.savedFilters";
        await shell.ShowSettingsCommand.ExecuteAsync(null);
        Assert.Equal(["settings", "savedFilters"], h.Dialogs.Shown.TakeLast(2));
        h.Dialogs.SettingsLink = "tools.unknown";
        await shell.ShowSettingsCommand.ExecuteAsync(null);
        Assert.Equal("settings", h.Dialogs.Shown[^1]);

        // A command that cannot run now (not connected) is not run.
        h.Dialogs.SettingsLink = "tools.accountReview";
        await h.Sessions.DisconnectAsync();
        await shell.ShowSettingsCommand.ExecuteAsync(null);
        Assert.Equal("settings", h.Dialogs.Shown[^1]);
        h.Dialogs.SettingsLink = null;
    }

    [Fact]
    public async Task Palette_HasOneEntryPerCategory_AndOpensIt()
    {
        var scenario = await MessageScenario.CreateAsync();
        var h = scenario.Harness;
        using var shell = CreateShell(h, scenario.Launcher);

        // One entry per category, in the catalog's order, among the tools (D8).
        var entries = shell.CommandPalette.Commands.Where(c => c.Id.StartsWith("settings.", StringComparison.Ordinal)).ToList();
        Assert.Equal(SettingsCatalog.Categories.Select(c => "settings." + c.Id), entries.Select(e => e.Id));
        Assert.All(entries, e => Assert.Equal(L.CommandCategories.Tools, e.CategoryKey));
        Assert.All(entries, e => Assert.Same(shell.ShowSettingsCommand, e.Command));
        Assert.Equal(SettingsCatalog.Categories.Select(c => c.Id), entries.Select(e => e.Parameter));

        // Found by the category's name, in the interface language; after a change of language in the new one.
        shell.CommandPalette.FilterText = "lists and export";
        var found = Assert.Single(shell.CommandPalette.Results, r => r.Descriptor.Id == "settings.lists");
        Assert.Equal("Settings: Lists and export", found.Title);
        h.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));
        shell.CommandPalette.FilterText = "listy eksport";
        found = Assert.Single(shell.CommandPalette.Results, r => r.Descriptor.Id == "settings.lists");
        Assert.Equal("Ustawienia: Listy i eksport", found.Title);
        h.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));

        // The entry opens the window on its category.
        shell.CommandPalette.ExecuteCommand.Execute(found);
        await WaitAsync(() => h.Dialogs.Shown.Contains("settings:lists"));
        Assert.Equal("settings:lists", h.Dialogs.Shown[^1]);
        using (var settings = scenario.Factory.CreateSettings("lists"))
        {
            Assert.Equal(SettingsCatalog.ListsCategory, settings.SelectedCategoryId);
        }

        using (var settings = scenario.Factory.CreateSettings(SettingsCatalog.MessagesCategory))
        {
            Assert.Equal(SettingsCatalog.MessagesCategory, settings.SelectedCategoryId);
            Assert.Same(settings.Messages!.Status, settings.Status.Front);
        }

        // Without messages to users the window has no E-mail messages, and neither has the palette.
        using (var plain = h.Factory.CreateSettings(SettingsCatalog.MessagesCategory))
        {
            Assert.Equal(SettingsViewModel.GeneralCategory, plain.SelectedCategoryId);
        }

        using (var plain = h.Factory.CreateSettings("nothing"))
        {
            Assert.Equal(SettingsViewModel.GeneralCategory, plain.SelectedCategoryId);
        }

        using var without = CreateShell(h);
        Assert.DoesNotContain(without.CommandPalette.Commands, c => c.Id == "settings.messages");
        Assert.Equal(SettingsCatalog.Categories.Count - 1, without.CommandPalette.Commands.Count(c => c.Id.StartsWith("settings.", StringComparison.Ordinal)));

        // The plain Settings entry (Ctrl+,) opens General, as always.
        await shell.ShowSettingsCommand.ExecuteAsync(null);
        Assert.Equal("settings", h.Dialogs.Shown[^1]);
    }

    private static ShellViewModel CreateShell(B2Harness h, Presentation.AccountReview.IUserMessageLauncher? messages = null) => new(
        h.Lists,
        new NavigationTreeViewModel(h.Sessions, h.Settings, h.Localizer, h.Dispatcher, h.Errors, h.Views, h.Changes),
        h.Activities,
        h.Coordinator,
        h.Views,
        h.Dialogs,
        h.Files,
        h.Clipboard,
        h.Notifications,
        new CsvCodec(),
        h.Regional,
        messages: messages);

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(condition());
    }
}
