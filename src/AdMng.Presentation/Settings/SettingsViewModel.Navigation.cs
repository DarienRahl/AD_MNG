using AdMng.Presentation.Localization;
using AdMng.Presentation.Settings.Catalog;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Settings;

/// <summary>
/// Moving around the settings window (design note docs/dev/v5-settings.md D2, D8): the category is selected by id, never by
/// index; Ctrl+Tab and Ctrl+Shift+Tab go round the shown categories; the search shows its own page while the box has text
/// and opening a result selects the category of its card.
/// </summary>
public sealed partial class SettingsViewModel
{
    /// <summary>
    /// The category shown (the list and the page host bind it by id, D2). <em>E-mail messages</em> puts its status in front of
    /// the window's.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShownPageId))]
    public partial string SelectedCategoryId { get; set; }

    partial void OnSelectedCategoryIdChanged(string value)
    {
        Status.Front = value == MessagesCategory ? Messages?.Status : null;

        // A category picked while the box has text (the list, Ctrl+Tab): its page, not the results that would hide it.
        SearchText = string.Empty;
    }

    /// <summary>The page the host shows: <see cref="SearchPage"/> while the search box has text, else the selected category.</summary>
    public string ShownPageId => IsSearching ? SearchPage : SelectedCategoryId;

    /// <summary>Ctrl+Tab: the next shown category (after the last, the first).</summary>
    [RelayCommand]
    private void NextCategory() => MoveCategory(1);

    /// <summary>Ctrl+Shift+Tab: the previous shown category.</summary>
    [RelayCommand]
    private void PreviousCategory() => MoveCategory(-1);

    /// <summary>What was typed into <em>Search settings (Ctrl+F)</em>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSearching), nameof(ShownPageId), nameof(Results), nameof(ResultsText), nameof(NoResultsText))]
    public partial string SearchText { get; set; } = string.Empty;

    public bool IsSearching => !string.IsNullOrWhiteSpace(SearchText);

    /// <summary>The results of the search, grouped by category (<see cref="SettingsSearch"/>); the first is what Enter opens.</summary>
    public IReadOnlyList<SettingsSearchResult> Results { get; private set; } = [];

    partial void OnSearchTextChanged(string value) =>
        Results = SettingsSearch.Find(value, Localizer, IsShown, card => CardDescription(card.Id), _cardList);

    /// <summary><em>Results for “smtp”: 9</em> while there are results (a polite live region), else null.</summary>
    public string? ResultsText => IsSearching && Results.Count > 0 ? Localizer.Format(L.Settings.Search.Results, SearchText.Trim(), Results.Count) : null;

    /// <summary><em>No setting matches “…”.</em> while nothing matches, else null.</summary>
    public string? NoResultsText => IsSearching && Results.Count == 0 ? Localizer.Format(L.Settings.Search.NoResults, SearchText.Trim()) : null;

    /// <summary>The card a result opened: the page scrolls it into view, focuses its control and highlights it (D8).</summary>
    [ObservableProperty]
    public partial string? HighlightedCardId { get; private set; }

    /// <summary>
    /// <em>Show</em> of the error note (D11): the category of the value that is not valid, and its card opened as a result is -
    /// scrolled into view, its field focused, the card highlighted.
    /// </summary>
    [RelayCommand]
    private void ShowError()
    {
        if (ErrorCategoryId is { } id)
        {
            SearchText = string.Empty;
            SelectedCategoryId = id;
            HighlightedCardId = null;
            HighlightedCardId = ErrorCardId;
        }
    }

    /// <summary><em>Clear search</em> (and Esc in the box with text).</summary>
    [RelayCommand]
    private void ClearSearch() => SearchText = string.Empty;

    /// <summary>Enter in the box (the first result) or a click on a result: its category, its card highlighted.</summary>
    [RelayCommand]
    private void OpenResult(SettingsSearchResult? result)
    {
        if (result is null)
        {
            return;
        }

        SearchText = string.Empty;
        SelectedCategoryId = result.Category.Id;
        HighlightedCardId = null;
        HighlightedCardId = result.Card?.Id;
    }

    /// <summary>
    /// The description of a card as the window shows it: the counts of saved items filled in (from the settings only, rule 1),
    /// the resource text otherwise.
    /// </summary>
    public string CardDescription(string cardId)
    {
        var key = SettingsCatalog.Card(cardId).DescriptionKey;
        return cardId switch
        {
            "connections.saved" => Localizer.Format(key, SavedConnectionsCount),
            "lists.columns" => Localizer.Format(key, ColumnLayoutsCount),
            "lists.recent" => Localizer.Format(key, RecentContainersCount),
            "data.views" => Localizer.Format(key, _base.SavedViews.Count, _base.PinnedContainers.Count),
            "data.filters" => Localizer.Format(key, _base.SavedFilters.Count),
            "data.checkSets" => Localizer.Format(key, _base.AccountReview.CheckSets.Count),
            "data.privileges" => Localizer.Format(key, _base.AccountReview.Privileges.Marks.Count + _base.AccountReview.Privileges.Rules.Count),
            "data.namingProfiles" => Localizer.Format(key, _base.BulkCreate.Profiles.Count),
            "data.eventQueries" => Localizer.Format(key, _base.EventLogs.SavedQueries.Count),
            "data.watchdogFilters" => Localizer.Format(key, _base.Watchdog.FilterPresets.Count),
            "data.messageTemplates" => Localizer.Format(key, _base.UserMessages.Templates.Count),
            "data.correspondenceTemplates" => Localizer.Format(key, _base.Correspondence.Templates.Count),
            _ => Localizer[key],
        };
    }

    private void MoveCategory(int step)
    {
        if (Categories.Count == 0)
        {
            return;
        }

        // From a category the window does not show (E-mail messages without a host), go on from its place in the catalog.
        var shown = Categories.Select(c => c.Id).ToList();
        var index = shown.IndexOf(SelectedCategoryId);
        if (index < 0)
        {
            var order = SettingsCatalog.Categories.Select(c => c.Id).ToList();
            var position = order.IndexOf(SelectedCategoryId);
            index = step > 0
                ? shown.FindLastIndex(id => order.IndexOf(id) < position)
                : shown.FindIndex(id => order.IndexOf(id) > position);
            if (index < 0)
            {
                index = step > 0 ? -1 : 0;
            }
        }

        SelectedCategoryId = shown[(index + step + shown.Count) % shown.Count];
    }
}
