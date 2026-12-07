using AdMng.Presentation.Settings;
using AdMng.Presentation.Settings.Catalog;
using AdMng.Presentation.Tests.Dialogs;

namespace AdMng.Presentation.Tests.Settings;

/// <summary>
/// What the window of the settings renewal binds its cards and its category list to (design note docs/dev/v5-settings.md D2,
/// D5, D13; unit 2): each card item carries its title, its description as the window shows it - the counts of saved items filled
/// in from the settings and following a <em>Clear</em> that waits for Save - and the value of the draft as a short text for a card
/// that only shows it; each category item names its area icon.
/// </summary>
public sealed class SettingsWindowItemsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CardItems_CarryTheTitle_AndTheDescriptionWithItsCounts_AsTheWindowShowsThem()
    {
        var h = await B2Harness.CreateAsync();
        await h.Settings.UpdateAsync(s =>
        {
            s.AddRecentContainer("OU=Łódź,DC=contoso,DC=test");
            s.AddRecentContainer("OU=Kraków,DC=contoso,DC=test");
        }, Ct);
        using var settings = h.Factory.CreateSettings();

        // Every card of a shown category has an item with the card's own title and description.
        foreach (var card in settings.Cards.Values)
        {
            Assert.Equal(h.Localizer[card.Descriptor.TitleKey], card.Title);
            Assert.Equal(settings.CardDescription(card.Id), card.Description);
            Assert.False(string.IsNullOrWhiteSpace(card.Description), card.Id);
        }

        var recent = settings.Cards["lists.recent"];
        Assert.Equal("Recent locations", recent.Title);
        Assert.Equal("Containers you opened recently: 2.", recent.Description);
        Assert.Equal("Saved: 0. Managed in the Saved filters window.", settings.Cards["data.filters"].Description);

        // Clear waits for Save, and the description already counts what Save will leave.
        var told = new List<string?>();
        recent.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        settings.ClearRecentContainersCommand.Execute(null);
        Assert.Equal("Containers you opened recently: 0.", recent.Description);
        Assert.Contains(nameof(SettingsCardItem.Description), told);
        Assert.Equal(2, h.Settings.Current.RecentContainers.Count);
    }

    [Fact]
    public async Task CardItems_ShowTheDraftValue_AsAShortText()
    {
        var h = await B2Harness.CreateAsync();
        await h.Settings.UpdateAsync(s =>
        {
            s.CardAssignment.Attribute = "uLLegPracCSN";
            s.Watchdog.ServiceUrl = "https://watchdog.contoso.test:8443/";
        }, Ct);
        using var settings = h.Factory.CreateSettings();

        // The values a card only shows: the card attribute and the Watchdog address.
        Assert.Equal("uLLegPracCSN", settings.Cards["cards.attribute"].ValueText);
        Assert.Equal("https://watchdog.contoso.test:8443/", settings.Cards["watchdog.address"].ValueText);

        // A value of the draft follows the field; a value with no short text (a list) has none.
        Assert.Equal("90", settings.Cards["lists.inactiveDays"].ValueText);
        settings.InactiveDays = 120;
        Assert.Equal("120", settings.Cards["lists.inactiveDays"].ValueText);
        Assert.Null(settings.Cards["computers.placementRules"].ValueText);

        // Not set: no text (the window says "Not set" itself).
        var fresh = await B2Harness.CreateAsync();
        using var empty = fresh.Factory.CreateSettings();
        Assert.Null(empty.Cards["watchdog.address"].ValueText);
    }

    [Fact]
    public async Task CategoryItems_NameTheirAreaIcon()
    {
        var h = await B2Harness.CreateAsync();
        using var settings = h.Factory.CreateSettings();

        Assert.Equal(
            ["Icon.Settings", "Icon.Connection", "Icon.Directory", "Icon.BulkEdit", "Icon.Correspondence", "Icon.Card", "Icon.Computers",
                "Icon.GroupPolicy", "Icon.Watchdog", "Icon.Pinned"],
            settings.Categories.Select(c => c.IconKey));
        Assert.All(settings.Categories, c => Assert.Equal("Icon." + SettingsCatalog.Category(c.Id)!.IconName, c.IconKey));
    }
}
