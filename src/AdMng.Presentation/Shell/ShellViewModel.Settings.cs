using AdMng.Presentation.Localization;
using AdMng.Presentation.Settings.Catalog;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Shell;

/// <summary>
/// The settings of the connection window (design note docs/dev/v5-settings.md D8, D12): <em>Settings</em> (Ctrl+,) and one
/// palette entry per category, <em>Settings: Lists and export</em> (<c>settings.&lt;id&gt;</c>), which opens the window on it; a
/// link card of the window closes it and names a palette command, which the shell runs when it can.
/// </summary>
public sealed partial class ShellViewModel
{
    /// <summary>The id prefix of the palette entries of the settings categories (<c>settings.lists</c>).</summary>
    public const string SettingsCommandPrefix = "settings.";

    /// <summary>
    /// One entry per category of the settings, in the catalog's order, among the tools; <em>E-mail messages</em> only where messages
    /// to users exist (the window hides it otherwise). The title follows the language: its argument is the category's name, read
    /// when the palette shows it.
    /// </summary>
    private IEnumerable<CommandDescriptor> SettingsCommandDescriptors() =>
        SettingsCatalog.Categories
            .Where(c => c.Id != SettingsCatalog.MessagesCategory || _messages is not null)
            .Select(c => new CommandDescriptor(SettingsCommandPrefix + c.Id, L.Settings.PaletteEntry, L.CommandCategories.Tools, string.Empty, ShowSettingsCommand)
            {
                Parameter = c.Id,
                TitleArguments = [new LocalizedText(Localizer, c.TitleKey)],
            });

    /// <summary>
    /// The settings, open on <paramref name="categoryId"/> (null: General). When a link card closed the window, the command it
    /// names runs here - if the window still knows it and it can run now (D12).
    /// </summary>
    [RelayCommand]
    private async Task ShowSettingsAsync(string? categoryId)
    {
        var link = await _dialogs.ShowSettingsAsync(categoryId).ConfigureAwait(true);
        if (link is not null && !_disposed && CommandPalette.Find(link) is { } command && command.Command.CanExecute(command.Parameter))
        {
            command.Command.Execute(command.Parameter);
        }
    }
}
