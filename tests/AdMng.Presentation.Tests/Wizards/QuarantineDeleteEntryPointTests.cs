using System.Globalization;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.Dialogs;

namespace AdMng.Presentation.Tests.Wizards;

/// <summary>
/// The entry points of "Delete quarantined accounts" (docs/dev/p3-inactive-delete.md 8): <c>tools.quarantineDelete</c> of the
/// Tools menu and the palette. The tree has none.
/// </summary>
public sealed class QuarantineDeleteEntryPointTests
{
    private static async Task<(B2Harness Harness, ShellViewModel Shell)> ConnectedAsync(CultureInfo? culture = null)
    {
        var harness = await B2Harness.CreateAsync(culture);
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        return (harness, shell);
    }

    [Fact]
    public async Task TheCommand_HasNoShortcut_NamesInBothLanguages_AndFollowsTheWizard()
    {
        var (harness, shell) = await ConnectedAsync();

        var command = shell.CommandPalette.Find("tools.quarantineDelete")!;

        Assert.Equal(L.CommandCategories.Tools, command.CategoryKey);
        Assert.Equal(string.Empty, command.Shortcut);
        Assert.Same(shell.ShowQuarantineDeleteCommand, command.Command);
        Assert.Null(command.Parameter);
        Assert.Equal("Delete quarantined accounts…", harness.Localizer[command.TitleKey]);
        Assert.Equal("Usuń konta z kwarantanny…", new ResxLocalizer(CultureInfo.GetCultureInfo("pl-PL"))[command.TitleKey]);
        var ids = shell.CommandDescriptors.Select(d => d.Id).ToList();
        Assert.Equal(ids.IndexOf("tools.inactiveAccounts") + 1, ids.IndexOf("tools.quarantineDelete"));
    }

    [Theory]
    [InlineData("pl-PL", "konta z kwarant")]
    [InlineData("en-US", "delete quarant")]
    public async Task ThePalette_FindsTheCommand(string culture, string query)
    {
        var (_, shell) = await ConnectedAsync(CultureInfo.GetCultureInfo(culture));

        shell.CommandPalette.FilterText = query;
        shell.CommandPalette.Refresh();

        Assert.Contains(shell.CommandPalette.Results, r => r.Descriptor.Id == "tools.quarantineDelete");
    }

    [Fact]
    public async Task TheCommand_OpensTheWindow_AndNothingWithoutAConnection()
    {
        var (harness, shell) = await ConnectedAsync();
        Assert.True(shell.ShowQuarantineDeleteCommand.CanExecute(null));

        await shell.ShowQuarantineDeleteCommand.ExecuteAsync(null);

        Assert.Equal(["quarantineDelete"], harness.Dialogs.Shown.Where(s => s == "quarantineDelete"));

        await shell.DisconnectCommand.ExecuteAsync(null);
        Assert.False(shell.ShowQuarantineDeleteCommand.CanExecute(null));
        Assert.Equal(
            harness.Localizer[L.Errors.NotConnected],
            shell.CommandPalette.Find("tools.quarantineDelete")!.DisabledReason!(null));
    }
}
