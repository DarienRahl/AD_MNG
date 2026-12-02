using System.Globalization;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.TestDoubles;

namespace AdMng.Presentation.Tests.Shell;

/// <summary>
/// <em>Find card owner…</em> (design note docs/dev/phase3-card-lookup.md L1): <c>tools.cardOwner</c>, category Tools,
/// Ctrl+Shift+K, enabled when connected, found in the palette by "kart" and "card"; and <em>Show in the tree</em> of a
/// window of the connection (L9): the shell of the same connection locates the object it is asked for.
/// </summary>
public class CardOwnerCommandTests
{
    [Fact]
    public async Task TheCommand_IsInTheToolsAfterPowerShell_WithCtrlShiftK_AndOpensTheWindow()
    {
        var harness = await B2Harness.CreateAsync();
        var shell = harness.CreateShell();
        await shell.InitializeAsync();

        var descriptor = shell.CommandPalette.Find("tools.cardOwner")!;
        Assert.Equal(L.CardOwner.Command, descriptor.TitleKey);
        Assert.Equal(L.CommandCategories.Tools, descriptor.CategoryKey);
        Assert.Equal("Ctrl+Shift+K", descriptor.Shortcut);
        Assert.Same(shell.ShowCardOwnerCommand, descriptor.Command);
        Assert.Equal("Find card owner…", harness.Localizer[descriptor.TitleKey]);
        var ids = shell.CommandDescriptors.Select(d => d.Id).ToList();
        Assert.Equal(ids.IndexOf("tools.powershell") + 1, ids.IndexOf("tools.cardOwner"));
        Assert.Single(shell.CommandDescriptors, d => d.Shortcut == "Ctrl+Shift+K");

        Assert.True(shell.ShowCardOwnerCommand.CanExecute(null));
        Assert.Null(descriptor.DisabledReason!(null));
        await shell.ShowCardOwnerCommand.ExecuteAsync(null);

        Assert.Equal(["cardOwner"], harness.Dialogs.Shown);
    }

    [Fact]
    public async Task TheCommand_IsDisabledWithoutASession_WithTheReason()
    {
        var harness = TestHarness.Disconnected();
        var shell = harness.CreateShell();

        Assert.False(shell.ShowCardOwnerCommand.CanExecute(null));
        Assert.Equal("Not connected to a domain.", shell.CommandPalette.Find("tools.cardOwner")!.DisabledReason!(null));
        await shell.ShowCardOwnerCommand.ExecuteAsync(null);
        Assert.DoesNotContain("cardOwner", harness.Dialogs.Shown);
    }

    [Theory]
    [InlineData("pl-PL", "kart", true)]
    [InlineData("pl-PL", "właściciel", true)]
    [InlineData("pl-PL", "karta", false)]
    [InlineData("en-US", "card", true)]
    [InlineData("en-US", "owner", true)]
    public async Task ThePalette_FindsTheCommand(string culture, string query, bool found)
    {
        var harness = await B2Harness.CreateAsync(CultureInfo.GetCultureInfo(culture));
        var shell = harness.CreateShell();
        await shell.InitializeAsync();

        shell.CommandPalette.FilterText = query;
        shell.CommandPalette.Refresh();

        Assert.Equal(found, shell.CommandPalette.Results.Any(r => r.Descriptor.Id == "tools.cardOwner"));
    }

    [Fact]
    public async Task ARequestOfTheLocator_IsLocatedByTheShellOfTheConnection_UntilTheShellIsDisposed()
    {
        var harness = await B2Harness.CreateAsync();
        var locator = new ObjectLocator();
        var shell = harness.CreateShell(locator);
        await shell.InitializeAsync();

        locator.Request(harness.Company.MalgorzataWojcik);
        await B2Harness.WaitUntilAsync(() => shell.SelectedDocument?.SelectedItem?.Dn == harness.Company.MalgorzataWojcik);

        Assert.Equal(harness.Company.AccountingOu, shell.SelectedDocument!.Location!.BaseDn);

        shell.Dispose();
        var handlers = typeof(ObjectLocator).GetField("Requested", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(locator);
        Assert.Null(handlers);
    }
}
