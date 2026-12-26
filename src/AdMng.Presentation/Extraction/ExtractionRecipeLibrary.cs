using System.Text.Json;
using AdMng.Presentation.Settings;

namespace AdMng.Presentation.Extraction;

/// <summary>
/// The saved recipes of the value extraction (stored in the settings), shared by every connection window: list, find, save,
/// delete - the pattern of <see cref="Filters.FilterLibrary"/>. A recipe holds names, portable DNs, filter ids and
/// attribute names only.
/// </summary>
public sealed class ExtractionRecipeLibrary
{
    private readonly ISettingsStore _settings;
    private readonly Lock _gate = new();
    private string _lastSnapshot;

    public ExtractionRecipeLibrary(ISettingsStore settings)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _lastSnapshot = Snapshot();
        _settings.Changed += OnSettingsChanged;
    }

    /// <summary>Raised when the recipes changed (also after the settings were reloaded), not for other settings.</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<ExtractionRecipe> Recipes => _settings.Current.Extraction.Recipes;

    public ExtractionRecipe? Find(string? id) => id is null ? null : Recipes.FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.Ordinal));

    /// <summary>The recipe of this name, ignoring case in the current culture.</summary>
    public ExtractionRecipe? FindByName(string name) =>
        Recipes.FirstOrDefault(r => string.Equals(r.Name, name?.Trim(), StringComparison.CurrentCultureIgnoreCase));

    /// <summary>
    /// Adds a recipe or replaces the one with the same id. False when it was not saved: the recipe cannot be stored (no name
    /// or no column), or there are <see cref="ExtractionSettings.MaxRecipes"/> others already.
    /// </summary>
    public async Task<bool> SaveAsync(ExtractionRecipe recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        if (ExtractionRecipe.Normalize(recipe) is not { } normalized)
        {
            return false;
        }

        var saved = false;
        await _settings.UpdateAsync(s =>
        {
            var index = s.Extraction.Recipes.FindIndex(r => string.Equals(r.Id, normalized.Id, StringComparison.Ordinal));
            if (index >= 0)
            {
                s.Extraction.Recipes[index] = normalized;
                saved = true;
            }
            else if (s.Extraction.Recipes.Count < ExtractionSettings.MaxRecipes)
            {
                s.Extraction.Recipes.Add(normalized);
                saved = true;
            }
        }).ConfigureAwait(true);
        return saved;
    }

    public Task DeleteAsync(string id) =>
        _settings.UpdateAsync(s => s.Extraction.Recipes.RemoveAll(r => string.Equals(r.Id, id, StringComparison.Ordinal)));

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        lock (_gate)
        {
            var snapshot = Snapshot();
            if (string.Equals(snapshot, _lastSnapshot, StringComparison.Ordinal))
            {
                return;
            }

            _lastSnapshot = snapshot;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The recipes in their stored form: record equality compares lists by reference and is no use here.</summary>
    private string Snapshot() => JsonSerializer.Serialize(_settings.Current.Extraction.Recipes, JsonSettingsStore.SerializerOptions);
}
