using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Presentation.Lists;

namespace AdMng.Presentation.Extraction;

/// <summary>Where a recipe of a value extraction takes its objects from.</summary>
public enum ExtractionSourceKind
{
    /// <summary>A container: the OU alone or with all sub-OUs.</summary>
    Container,

    /// <summary>A saved view: its base, scope, filter and filter chips.</summary>
    SavedView,

    /// <summary>The members of a group.</summary>
    Group,

    /// <summary>The selection of a list. A recipe stores no object of it: it runs on the selection of that moment.</summary>
    Selection,
}

/// <summary>The source of a recipe. A flat record: a portable DN or a view id, never a directory value.</summary>
public sealed record ExtractionRecipeSource
{
    public ExtractionSourceKind Kind { get; init; } = ExtractionSourceKind.Container;

    /// <summary>The container or group as a portable DN (<c>{domain}</c>); null for the other kinds (a selection stores no DN).</summary>
    public string? Dn { get; init; }

    /// <summary>The saved view, for <see cref="ExtractionSourceKind.SavedView"/>.</summary>
    public string? ViewId { get; init; }

    /// <summary>The container alone or with all sub-OUs.</summary>
    public SearchScope Scope { get; init; } = SearchScope.Subtree;

    /// <summary>Members of nested groups too.</summary>
    public bool Nested { get; init; } = true;

    /// <summary>The kind only: no DN.</summary>
    public override string ToString() => $"ExtractionRecipeSource({Kind})";
}

/// <summary>
/// What a value extraction reads and how it is written, saved by name (README phase 4): source, object types, conditions,
/// column names, key and format. It is text the operator chose (names, portable DNs, attribute names) and never holds a
/// directory value. The day counts of the date based quick filters are those of the settings of the moment, as for saved
/// views.
/// </summary>
public sealed record ExtractionRecipe
{
    public string Id { get; init; } = NewId();

    public string Name { get; init; } = string.Empty;

    public ExtractionRecipeSource Source { get; init; } = new();

    public ExtractionObjectTypes Types { get; init; } = ExtractionObjectTypes.Users;

    /// <summary>Enabled accounts only.</summary>
    public bool EnabledOnly { get; init; } = true;

    /// <summary>Quick filter chips applied on top of the source.</summary>
    public IReadOnlyList<QuickFilterKind> QuickFilters { get; init; } = [];

    /// <summary>Ids of saved filters applied on top of the source.</summary>
    public IReadOnlyList<string> SavedFilters { get; init; } = [];

    public IReadOnlyList<ExtractionColumn> Columns { get; init; } = [];

    public ExtractionKeyColumn Key { get; init; } = ExtractionKeyColumn.None;

    public ExtractionFormat Format { get; init; } = new();

    public static string NewId() => Guid.NewGuid().ToString("N");

    /// <summary>
    /// A recipe of a hand-edited settings file with its values repaired; null when it cannot be: no id or name, a source kind
    /// outside the enum, no known object type or no column. A recipe with a name this version does not know (a later version's
    /// settings) is already left out when the file is read (<c>ExtractionRecipeListJsonConverter</c>).
    /// </summary>
    internal static ExtractionRecipe? Normalize(ExtractionRecipe? recipe)
    {
        const ExtractionObjectTypes all = ExtractionObjectTypes.Users | ExtractionObjectTypes.Computers
            | ExtractionObjectTypes.Groups | ExtractionObjectTypes.Contacts;
        if (recipe is null || string.IsNullOrWhiteSpace(recipe.Id) || string.IsNullOrWhiteSpace(recipe.Name))
        {
            return null;
        }

        var source = recipe.Source ?? new ExtractionRecipeSource();
        var types = recipe.Types & all;
        if (!Enum.IsDefined(source.Kind) || types == ExtractionObjectTypes.None)
        {
            return null;
        }

        var columns = new List<ExtractionColumn>();
        var expanded = false;
        foreach (var column in recipe.Columns ?? [])
        {
            if (column is null || !Enum.IsDefined(column.Kind)
                || (column.Kind == ExtractionColumnKind.Attribute && string.IsNullOrWhiteSpace(column.Attribute)))
            {
                continue;
            }

            var attribute = column.Kind == ExtractionColumnKind.Attribute ? column.Attribute!.Trim() : null;
            if (columns.Any(c => c.Kind == column.Kind && string.Equals(c.Attribute, attribute, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var each = column.Multivalue == MultivalueMode.EachValue && !expanded;
            expanded |= each;
            columns.Add(new ExtractionColumn(column.Kind, attribute, each ? MultivalueMode.EachValue : MultivalueMode.Joined));
        }

        if (columns.Count == 0)
        {
            return null;
        }

        var format = recipe.Format ?? new ExtractionFormat();
        return recipe with
        {
            Name = recipe.Name.Trim(),
            Source = source with
            {
                Dn = source.Kind is ExtractionSourceKind.Container or ExtractionSourceKind.Group && !string.IsNullOrWhiteSpace(source.Dn) ? source.Dn : null,
                ViewId = source.Kind == ExtractionSourceKind.SavedView && !string.IsNullOrWhiteSpace(source.ViewId) ? source.ViewId : null,
                Scope = Enum.IsDefined(source.Scope) ? source.Scope : SearchScope.Subtree,
            },
            Types = types,
            QuickFilters = [.. (recipe.QuickFilters ?? []).Where(Enum.IsDefined).Distinct()],
            SavedFilters = [.. (recipe.SavedFilters ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal)],
            Columns = columns,
            Key = Enum.IsDefined(recipe.Key) ? recipe.Key : ExtractionKeyColumn.None,
            Format = format with
            {
                Kind = Enum.IsDefined(format.Kind) ? format.Kind : ExtractionFormatKind.SemicolonList,
                Separator = format.Separator ?? string.Empty,
                BatchSize = Math.Clamp(format.BatchSize, 0, MaxBatchSize),
                CsvDelimiter = format.CsvDelimiter is ';' or ',' or '\t' ? format.CsvDelimiter : ';',
            },
        };
    }

    /// <summary>Largest batch a recipe or the window keeps.</summary>
    public const int MaxBatchSize = 100_000;

    /// <summary>The number of columns only.</summary>
    public override string ToString() => $"ExtractionRecipe({Columns.Count} columns)";
}
