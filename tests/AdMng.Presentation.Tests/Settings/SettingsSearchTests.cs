using System.Globalization;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Settings.Catalog;

namespace AdMng.Presentation.Tests.Settings;

/// <summary>
/// The search of the settings (design note docs/dev/v5-settings.md D8): titles of cards and categories match as a
/// subsequence, descriptions and keywords only as words of their text; only the interface language is searched, and the
/// Polish keywords carry the English technical words.
/// </summary>
public sealed class SettingsSearchTests
{
    private static readonly ResxLocalizer English = new(CultureInfo.GetCultureInfo("en-US"));
    private static readonly ResxLocalizer Polish = new(CultureInfo.GetCultureInfo("pl-PL"));

    [Theory]
    [InlineData("en-US")]
    [InlineData("pl-PL")]
    public void Search_FindsEveryCard_ByItsTitle(string culture)
    {
        var localizer = new ResxLocalizer(CultureInfo.GetCultureInfo(culture));
        foreach (var card in SettingsCatalog.Cards)
        {
            var results = SettingsSearch.Find(localizer[card.TitleKey], localizer);
            Assert.Contains(results, r => r.Card == card);
        }

        foreach (var category in SettingsCatalog.Categories)
        {
            var results = SettingsSearch.Find(localizer[category.TitleKey], localizer);
            Assert.Contains(results, r => r.Card is null && r.Category == category);
        }

        // An exact title comes first.
        Assert.Equal("lists.inactiveDays", SettingsSearch.Find(localizer[SettingsCatalog.Card("lists.inactiveDays").TitleKey], localizer)[0].Card?.Id);
    }

    [Fact]
    public void Search_DescriptionsMatchWordsNotSubsequences()
    {
        // "Mica" is in the description of the background only: a word of a description finds its card.
        var mica = SettingsSearch.Find("Mica", English);
        Assert.Contains(mica, r => r.Card?.Id == "general.windowBackground");

        // A subsequence of a description does not: "lzq" is scattered through many sentences, and a title has none of it.
        Assert.Empty(SettingsSearch.Find("lzq", English));

        // A word that only a description holds (no title or keyword has it) finds its card alone, no card whose
        // description merely has its letters in order.
        var lostAndFound = SettingsSearch.Find("LostAndFound", English);
        Assert.Equal(["lists.advancedFeatures"], lostAndFound.Where(r => r.Card is not null).Select(r => r.Card!.Id));

        // Title matches rank above description matches.
        var theme = SettingsSearch.Find("theme", English);
        Assert.Equal("general.theme", theme[0].Card?.Id);

        // Groups: the results of one category are together, and the order inside a category is the score's.
        var categories = SettingsSearch.Find("days", English).Select(r => r.Category.Id).ToList();
        Assert.True(categories.Distinct().Count() > 1);
        Assert.Equal(categories.Distinct().Count(), categories.Where((id, i) => i == 0 || categories[i - 1] != id).Count());

        // Nothing typed: nothing found.
        Assert.Empty(SettingsSearch.Find("   ", English));
    }

    [Theory]
    [InlineData("SMTP", "messages.smtpHost")]
    [InlineData("theme", "general.theme")]
    [InlineData("CSV", "export.csvSeparator")]
    [InlineData("BOM", "export.csvEncoding")]
    [InlineData("WinRM", "computers.remoteTimeout")]
    [InlineData("TLS", "messages.smtpTls")]
    [InlineData("LDAP", "lists.pageSize")]
    [InlineData("Mica", "general.windowBackground")]
    [InlineData("timeout", "connections.requestTimeout")]
    public void Search_PolishFindsEnglishTerms(string query, string cardId)
    {
        var results = SettingsSearch.Find(query, Polish);

        Assert.Contains(results, r => r.Card?.Id == cardId);
    }

    [Theory]
    [InlineData("wyglad", "general.theme")]
    [InlineData("jezyk", "general.language")]
    [InlineData("zrodlo html", null)]
    [InlineData("Wygasajace", "lists.expiringDays")]
    [InlineData("dzwieki", "cards.sounds")]
    [InlineData("ZDJĘCIA", "cards.showPhotos")]
    public void Search_IgnoresDiacritics(string query, string? cardId)
    {
        var results = SettingsSearch.Find(query, Polish);

        if (cardId is null)
        {
            // "źródło HTML" is in the description of the formatted preview: both words of the description, found as words.
            Assert.Contains(results, r => r.Card?.Id == "messages.renderedPreview");
        }
        else
        {
            Assert.Contains(results, r => r.Card?.Id == cardId);
        }
    }

    [Fact]
    public void Search_HeadsEachCategoryGroup_WithTheCategoryName_UnlessItsOwnRowLeadsIt()
    {
        // D8 groups the results by category: the first row of a group carries the category's name as a heading, unless that
        // row is the category itself (it names the category already).
        var results = SettingsSearch.Find("days", English);
        Assert.True(results.Select(r => r.Category.Id).Distinct().Count() > 1, "the query must find more than one category");
        for (var i = 0; i < results.Count; i++)
        {
            var leads = i == 0 || results[i - 1].Category.Id != results[i].Category.Id;
            Assert.Equal(leads && results[i].Card is not null ? English[results[i].Category.TitleKey] : null, results[i].GroupTitle);
        }

        var computers = SettingsSearch.Find(English[SettingsCatalog.Categories.Single(c => c.Id == SettingsCatalog.ComputersCategory).TitleKey], English);
        var row = computers.First(r => r.Category.Id == SettingsCatalog.ComputersCategory);
        Assert.Null(row.Card);
        Assert.Null(row.GroupTitle);
        Assert.Equal("Komputery", SettingsSearch.Find("Port WinRM", Polish).First(r => r.Card?.Id == "computers.remotePort").GroupTitle);
    }

    [Fact]
    public void Search_LeavesOutHiddenCategories_AndUsesTheGivenDescription()
    {
        var all = SettingsSearch.Find("SMTP", English);
        Assert.Contains(all, r => r.Category.Id == SettingsCatalog.MessagesCategory);

        var withoutMessages = SettingsSearch.Find("SMTP", English, visible: c => c.Id != SettingsCatalog.MessagesCategory);
        Assert.DoesNotContain(withoutMessages, r => r.Category.Id == SettingsCatalog.MessagesCategory);

        // The description a result shows is the one the window gives (counts filled in).
        var described = SettingsSearch.Find("recent locations", English, describe: card => card.Id == "lists.recent" ? "Containers you opened recently: 7." : null);
        Assert.Equal("Containers you opened recently: 7.", described.Single(r => r.Card?.Id == "lists.recent").Description);
    }
}
