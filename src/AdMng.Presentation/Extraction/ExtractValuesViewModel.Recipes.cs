using AdMng.Core.Extraction;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Views;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Extraction;

/// <content>Saved recipes: save, apply, delete by name.</content>
public sealed partial class ExtractValuesViewModel
{
    /// <summary>The saved recipes, sorted by name.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<Option<string>> Recipes { get; private set; } = [];

    [ObservableProperty]
    public partial string? SelectedRecipeId { get; set; }

    /// <summary>The name <see cref="SaveRecipeCommand"/> saves under.</summary>
    [ObservableProperty]
    public partial string RecipeName { get; set; } = string.Empty;

    [RelayCommand]
    private async Task SaveRecipeAsync()
    {
        var name = RecipeName.Trim();
        var missing = name.Length == 0 ? L.Extraction.RecipeNameMissing
            : Types == ExtractionObjectTypes.None ? L.Extraction.NoTypes
            : Columns.Count == 0 ? L.Extraction.NoColumns
            : SourceKind switch
            {
                ExtractionSourceKind.Container when ContainerDn is null => L.Extraction.NoContainer,
                ExtractionSourceKind.Group when GroupDn is null => L.Extraction.NoGroup,
                ExtractionSourceKind.SavedView when SelectedViewId is null => L.Extraction.ViewMissing,
                _ => null,
            };
        if (missing is not null)
        {
            Refuse(missing);
            return;
        }

        // A recipe of the same name is replaced.
        var id = _library.FindByName(name)?.Id ?? ExtractionRecipe.NewId();
        if (!await _library.SaveAsync(CurrentChoices() with { Id = id, Name = name }).ConfigureAwait(true))
        {
            Refuse(L.Extraction.RecipeLimit, ExtractionSettings.MaxRecipes);
            return;
        }

        SelectedRecipeId = id;
        Say(PageStatus.Done(Localizer.Format(L.Extraction.RecipeSaved, name), new PageStatusLog(L.Extraction.RecipeSaved)));
    }

    /// <summary>
    /// Sets the choices of a recipe (the selected one when <paramref name="id"/> is null). A recipe of a selection runs on
    /// the objects selected when this window was opened.
    /// </summary>
    [RelayCommand]
    private void ApplyRecipe(string? id)
    {
        if (_library.Find(id ?? SelectedRecipeId) is not { } recipe)
        {
            return;
        }

        var nc = _info?.DefaultNamingContext ?? string.Empty;
        string? Resolve(string? dn) => dn?.Replace(SavedView.DomainPlaceholder, nc, StringComparison.OrdinalIgnoreCase);

        _applying = true;
        try
        {
            SelectedRecipeId = recipe.Id;
            RecipeName = recipe.Name;
            var source = recipe.Source;
            SourceKind = source.Kind;
            if (source.Kind == ExtractionSourceKind.Container)
            {
                ContainerDn = Resolve(source.Dn);
            }
            else if (source.Kind == ExtractionSourceKind.Group)
            {
                GroupDn = Resolve(source.Dn);
            }
            else if (source.Kind == ExtractionSourceKind.SavedView)
            {
                SelectedViewId = source.ViewId;
                UpdateViewOptions();
            }

            Scope = source.Scope;
            Nested = source.Nested;
            IncludeUsers = recipe.Types.HasFlag(ExtractionObjectTypes.Users);
            IncludeComputers = recipe.Types.HasFlag(ExtractionObjectTypes.Computers);
            IncludeGroups = recipe.Types.HasFlag(ExtractionObjectTypes.Groups);
            IncludeContacts = recipe.Types.HasFlag(ExtractionObjectTypes.Contacts);
            foreach (var chip in QuickFilters)
            {
                chip.IsActive = recipe.QuickFilters.Contains(chip.Kind);
            }

            EnabledOnly = recipe.EnabledOnly;
            _enabledOnlyOffForView = false;
            SetSavedFilterChoices(recipe.SavedFilters.ToHashSet(StringComparer.Ordinal));
            Columns.ReplaceAll(recipe.Columns.Select(CreateColumn));
            UpdateKeyColumns();
            KeyColumn = KeyColumns.Any(o => o.Value == recipe.Key) ? recipe.Key : ExtractionKeyColumn.None;
            FormatKind = recipe.Format.Kind;
            Separator = recipe.Format.Separator;
            BatchSize = recipe.Format.BatchSize;
            Headers = recipe.Format.Headers;
            CsvDelimiter = recipe.Format.CsvDelimiter;
        }
        finally
        {
            _applying = false;
        }

        OnPropertyChanged(nameof(Types));
        OnPropertyChanged(nameof(SourceNote));
        UpdateSuggestions();
        FitEnabledOnlyToSource();
        ChoicesChanged();
        _ = RefreshAsync();

        if (recipe.Source.Kind == ExtractionSourceKind.SavedView && _views.FindView(recipe.Source.ViewId ?? string.Empty) is null)
        {
            Refuse(L.Extraction.ViewMissing);
        }
        else if (SavedFilterChoices.Any(f => f.IsMissing))
        {
            Refuse(L.Extraction.FilterMissing);
        }
    }

    [RelayCommand]
    private async Task DeleteRecipeAsync()
    {
        if (_library.Find(SelectedRecipeId) is not { } recipe)
        {
            return;
        }

        var confirmed = await Services.Dialogs.ConfirmAsync(
            Localizer[L.Extraction.DeleteRecipeTitle], Localizer.Format(L.Extraction.DeleteRecipeConfirm, recipe.Name), destructive: true)
            .ConfigureAwait(true);
        if (!confirmed)
        {
            return;
        }

        await _library.DeleteAsync(recipe.Id).ConfigureAwait(true);
        SelectedRecipeId = null;
        RecipeName = string.Empty;
    }

    partial void OnSelectedRecipeIdChanged(string? value)
    {
        if (_library.Find(value) is { } recipe)
        {
            RecipeName = recipe.Name;
        }
    }

    private void UpdateRecipeOptions()
    {
        var selected = SelectedRecipeId;
        Recipes = [.. _library.Recipes
            .OrderBy(r => r.Name, StringComparer.Create(Localizer.Culture, ignoreCase: true))
            .Select(r => new Option<string>(r.Id, r.Name))];

        // A combo box clears its selection when its items are replaced.
        SelectedRecipeId = _library.Find(selected)?.Id;
    }
}
