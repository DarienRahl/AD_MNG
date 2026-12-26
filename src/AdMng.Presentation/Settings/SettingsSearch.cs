using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Settings.Catalog;

namespace AdMng.Presentation.Settings;

/// <summary>A result of the search of the settings: a card, or a category whose name matched (<see cref="Card"/> null).</summary>
/// <param name="Category">The category the result opens.</param>
/// <param name="Card">The card, or null for the category itself.</param>
/// <param name="Title">The title of the card or the name of the category, in the interface language.</param>
/// <param name="Description">The description as the window shows it.</param>
/// <param name="Score">Higher is better (a title match is above every description match).</param>
public sealed record SettingsSearchResult(SettingCategory Category, SettingCard? Card, string Title, string Description, int Score)
{
    /// <summary>
    /// The name of the category over the first row of its group (D8: results grouped by category, a heading), or null: on
    /// the other rows, and when the first row is the category itself (it names the category already).
    /// </summary>
    public string? GroupTitle { get; init; }
}

/// <summary>
/// The search of the settings window (design note docs/dev/v5-settings.md D8). Titles of cards and categories match with
/// <see cref="TextFolding.SubsequenceScore"/> (the palette's matcher, diacritics-insensitive: <em>wyglad</em> finds
/// <em>Wygląd</em>); descriptions and keywords only when every word of the query is in their text
/// (<see cref="TextFolding.Contains"/>) - a subsequence over sentence-long descriptions would match nearly every card.
/// Only the interface language is searched; the Polish keywords carry the English technical words.
/// </summary>
public static class SettingsSearch
{
    /// <summary>The score of a match in the description or the keywords only: below every title match.</summary>
    private const int TextScore = int.MinValue / 2;

    /// <summary>
    /// The results for <paramref name="query"/>, grouped by category: the categories by their best result, the results of one
    /// category by score, ties in catalog order. Nothing for an empty query.
    /// </summary>
    /// <param name="query">What was typed.</param>
    /// <param name="localizer">The interface language.</param>
    /// <param name="visible">Which categories the window shows (null: all).</param>
    /// <param name="describe">The description the window shows for a card (counts filled in), or null for the resource text.</param>
    /// <param name="cards">The cards the window offers, or null: <see cref="SettingsCatalog.Cards"/>.</param>
    public static IReadOnlyList<SettingsSearchResult> Find(
        string? query, ILocalizer localizer, Func<SettingCategory, bool>? visible = null, Func<SettingCard, string?>? describe = null,
        IReadOnlyList<SettingCard>? cards = null)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        var words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var results = new List<(SettingsSearchResult Result, int Order)>();
        var order = 0;
        foreach (var category in SettingsCatalog.Categories.Where(c => visible?.Invoke(c) ?? true))
        {
            var name = localizer[category.TitleKey];
            var categoryDescription = localizer[category.DescriptionKey];
            if (Score(name, categoryDescription, null, query, words) is { } categoryScore)
            {
                results.Add((new SettingsSearchResult(category, null, name, categoryDescription, categoryScore), order++));
            }

            foreach (var card in (cards ?? SettingsCatalog.Cards).Where(c => c.CategoryId == category.Id))
            {
                var title = localizer[card.TitleKey];
                var description = describe?.Invoke(card) ?? localizer[card.DescriptionKey];
                var keywords = card.KeywordsKey is { } key ? localizer[key] : null;
                var section = card.SectionKey is { } sectionKey ? localizer[sectionKey] : null;
                if (Score(title, description, Join(keywords, section), query, words) is { } score)
                {
                    results.Add((new SettingsSearchResult(category, card, title, description, score), order++));
                }
            }
        }

        // Grouped by category: the category of the best result first; inside a category the best first, then catalog order.
        // The first row of a group carries the category's name as its heading, unless it is the category's own row.
        return [.. results
            .GroupBy(r => r.Result.Category.Id, StringComparer.Ordinal)
            .OrderByDescending(g => g.Max(r => r.Result.Score))
            .ThenBy(g => g.Min(r => r.Order))
            .SelectMany(g => g
                .OrderByDescending(r => r.Result.Score)
                .ThenBy(r => r.Order)
                .Select((r, i) => i == 0 && r.Result.Card is not null ? r.Result with { GroupTitle = localizer[r.Result.Category.TitleKey] } : r.Result))];
    }

    private static int? Score(string title, string description, string? keywords, string query, string[] words)
    {
        if (TextFolding.SubsequenceScore(title, query) is { } titleScore)
        {
            return titleScore;
        }

        // Words of the description, the keywords or the section header: every word of the query must be in the text.
        var text = string.Join(' ', title, description, keywords ?? string.Empty);
        return words.Length > 0 && words.All(w => TextFolding.Contains(text, w)) ? TextScore : null;
    }

    private static string? Join(string? first, string? second) =>
        first is null ? second : second is null ? first : first + " " + second;
}
