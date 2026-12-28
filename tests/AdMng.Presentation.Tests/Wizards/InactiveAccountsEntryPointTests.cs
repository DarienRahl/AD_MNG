using System.Globalization;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.Dialogs;

namespace AdMng.Presentation.Tests.Wizards;

/// <summary>
/// The entry points of "Inactive accounts" (docs/dev/p3-inactive-wizard.md 9): <c>tools.inactiveAccounts</c> of the Tools
/// menu and the palette (the domain) and the same command of the tree's context menu (the container).
/// </summary>
public sealed class InactiveAccountsEntryPointTests
{
    private static async Task<(B2Harness Harness, ShellViewModel Shell)> ConnectedAsync(CultureInfo? culture = null)
    {
        var harness = await B2Harness.CreateAsync(culture);
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        return (harness, shell);
    }

    [Fact]
    public async Task TheCommand_HasNoShortcut_NamesInBothLanguages_AndItsPlace()
    {
        var (harness, shell) = await ConnectedAsync();

        var command = shell.CommandPalette.Find("tools.inactiveAccounts")!;

        Assert.Equal(L.CommandCategories.Tools, command.CategoryKey);
        Assert.Equal(string.Empty, command.Shortcut);
        Assert.Same(shell.ShowInactiveAccountsCommand, command.Command);
        Assert.Null(command.Parameter);
        Assert.Equal("Inactive accounts…", harness.Localizer[command.TitleKey]);
        Assert.Equal("Nieaktywne konta…", new ResxLocalizer(CultureInfo.GetCultureInfo("pl-PL"))[command.TitleKey]);
        var ids = shell.CommandDescriptors.Select(d => d.Id).ToList();
        Assert.True(ids.IndexOf("tools.inactiveAccounts") > ids.IndexOf("tools.computerReview"));
    }

    [Theory]
    [InlineData("pl-PL", "nieaktywne kont")]
    [InlineData("en-US", "inactive acc")]
    public async Task ThePalette_FindsTheCommand(string culture, string query)
    {
        var (_, shell) = await ConnectedAsync(CultureInfo.GetCultureInfo(culture));

        shell.CommandPalette.FilterText = query;
        shell.CommandPalette.Refresh();

        Assert.Contains(shell.CommandPalette.Results, r => r.Descriptor.Id == "tools.inactiveAccounts");
    }

    [Fact]
    public async Task TheMenuOpensTheWindowForTheDomain_TheTreeForTheContainer_AndNothingWithoutAConnection()
    {
        var (harness, shell) = await ConnectedAsync();
        Assert.True(shell.ShowInactiveAccountsCommand.CanExecute(null));

        await shell.ShowInactiveAccountsCommand.ExecuteAsync(null);
        await shell.ShowInactiveAccountsCommand.ExecuteAsync(harness.Company.ItOu);

        Assert.Equal([null, harness.Company.ItOu], harness.Dialogs.InactiveStarts.Select(s => s.ContainerDn));

        await shell.DisconnectCommand.ExecuteAsync(null);
        Assert.False(shell.ShowInactiveAccountsCommand.CanExecute(null));
        Assert.Equal(
            harness.Localizer[L.Errors.NotConnected],
            shell.CommandPalette.Find("tools.inactiveAccounts")!.DisabledReason!(null));
    }
}
