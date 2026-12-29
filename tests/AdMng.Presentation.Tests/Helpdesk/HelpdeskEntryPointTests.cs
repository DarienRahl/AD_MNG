using System.Globalization;
using AdMng.Presentation.Helpdesk;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.TestDoubles;

namespace AdMng.Presentation.Tests.Helpdesk;

/// <summary>
/// The entry points of the helpdesk views (p5-helpdesk.md): the pages of the property sheet, the two commands of the
/// palette and the menus, and the windows the dialog factory builds.
/// </summary>
public class HelpdeskEntryPointTests
{
    [Fact]
    public async Task TheSheetOfAComputer_HasTheHelpdeskPages_AndTheyReadNothingUntilShown()
    {
        var harness = await HelpdeskHarness.CreateAsync();
        using var sheet = harness.B2.Factory.CreatePropertySheet(harness.Computer);

        await sheet.InitializeAsync();

        Assert.Single(sheet.Pages.OfType<LapsPageViewModel>());
        Assert.Single(sheet.Pages.OfType<BitLockerPageViewModel>());
        Assert.Single(sheet.Pages.OfType<ObjectHistoryPageViewModel>());
        Assert.Empty(sheet.Pages.OfType<PasswordPolicyPageViewModel>());
        // The sheet's own read has the expiry times already (the computer's status tab shows them); the history metadata
        // and every secret are left alone.
        harness.AssertNoSecretAttributeWasRequested();
        Assert.DoesNotContain(harness.RequestedAttributes(), a => a == "msDS-ReplAttributeMetaData");

        var laps = sheet.Pages.OfType<LapsPageViewModel>().Single();
        sheet.SelectedPage = laps;
        await B2Harness.WaitUntilAsync(() => !laps.IsLoading && laps.Entries.Count == 2);

        harness.AssertNoSecretAttributeWasRequested();
    }

    [Fact]
    public async Task ThePasswordPolicy_IsAPageOfUsersOnly_AndTheHistoryOfEveryObject()
    {
        var harness = await HelpdeskHarness.CreateAsync();
        var company = harness.B2.Company;
        foreach (var (dn, user) in new[]
        {
            (company.JanKowalski, true), (company.GroupIt, false), (company.ItOu, false), (company.Computer1, false),
        })
        {
            using var sheet = harness.B2.Factory.CreatePropertySheet(dn);
            await sheet.InitializeAsync();

            Assert.Equal(user, sheet.Pages.OfType<PasswordPolicyPageViewModel>().Any());
            Assert.Single(sheet.Pages.OfType<ObjectHistoryPageViewModel>());
            Assert.IsType<PropertySheets.AttributeEditorPageViewModel>(sheet.Pages[^1]);
        }
    }

    [Theory]
    [InlineData("tools.bitlockerSearch", "Find BitLocker recovery key…", "Znajdź klucz odzyskiwania BitLocker…", "bitLockerSearch")]
    [InlineData("tools.passwordPolicies", "Password policies…", "Zasady haseł…", "passwordPolicies")]
    public async Task TheCommand_IsInTheTools_WithoutAShortcut_AndOpensItsWindow(string id, string english, string polish, string shown)
    {
        var harness = await B2Harness.CreateAsync();
        var shell = harness.CreateShell();
        await shell.InitializeAsync();

        var descriptor = shell.CommandPalette.Find(id)!;
        Assert.Equal(L.CommandCategories.Tools, descriptor.CategoryKey);
        Assert.Empty(descriptor.Shortcut);
        Assert.Equal(english, harness.Localizer[descriptor.TitleKey]);
        Assert.Equal(polish, (await B2Harness.CreateAsync(CultureInfo.GetCultureInfo("pl-PL"))).Localizer[descriptor.TitleKey]);
        Assert.Null(descriptor.DisabledReason!(null));
        Assert.True(descriptor.Command.CanExecute(null));

        descriptor.Command.Execute(null);

        Assert.Equal([shown], harness.Dialogs.Shown);
    }

    [Theory]
    [InlineData("tools.bitlockerSearch")]
    [InlineData("tools.passwordPolicies")]
    public void TheCommand_IsDisabledWithoutASession_WithTheReason(string id)
    {
        var harness = TestHarness.Disconnected();
        var shell = harness.CreateShell();
        var descriptor = shell.CommandPalette.Find(id)!;

        Assert.False(descriptor.Command.CanExecute(null));
        Assert.Equal("Not connected to a domain.", descriptor.DisabledReason!(null));
    }

    [Fact]
    public async Task TheFactory_BuildsTheTwoWindows_OverTheCurrentSession()
    {
        var harness = await HelpdeskHarness.CreateAsync();

        using var search = harness.B2.Factory.CreateBitLockerSearch();
        using var policies = harness.B2.Factory.CreatePasswordPolicies();
        search.KeyIdText = "4a1b2c3d";

        Assert.True(search.SearchCommand.CanExecute(null));
        Assert.Equal("Password policies – contoso.test", policies.WindowTitle);
    }
}
