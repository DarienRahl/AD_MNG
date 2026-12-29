using System.Text.Json;
using System.Text.Json.Serialization;
using AdMng.Presentation.Extraction;

namespace AdMng.Presentation.Settings;

/// <summary>
/// The value extraction (README phase 4, design note docs/dev/p4-extract-values.md): the saved recipes - names, portable
/// DNs, filter ids and attribute names, never a value read from the directory.
/// </summary>
public sealed class ExtractionSettings
{
    /// <summary>Most recipes kept.</summary>
    public const int MaxRecipes = 200;

    [JsonConverter(typeof(ExtractionRecipeListJsonConverter))]
    public List<ExtractionRecipe> Recipes { get; set; } = [];

    /// <summary>Repairs values of a hand-edited or older settings file.</summary>
    public void Normalize() => Recipes = [.. (Recipes ?? [])
        .Select(ExtractionRecipe.Normalize)
        .OfType<ExtractionRecipe>()
        .DistinctBy(r => r.Id, StringComparer.Ordinal)
        .Take(MaxRecipes)];
}

/// <summary>
/// Reads the recipes one by one and leaves out one that cannot be read (a name of a later version, such as a new source kind,
/// or a hand edit): a failed read makes the settings store treat the whole file - connection profiles, saved views - as
/// corrupt. A recipe is left out rather than read with a default, which could widen what it reads.
/// </summary>
internal sealed class ExtractionRecipeListJsonConverter : JsonConverter<List<ExtractionRecipe>>
{
    public override List<ExtractionRecipe> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var recipes = new List<ExtractionRecipe>();
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            reader.Skip();
            return recipes;
        }

        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            using var element = JsonDocument.ParseValue(ref reader);
            try
            {
                if (element.RootElement.Deserialize<ExtractionRecipe>(options) is { } recipe)
                {
                    recipes.Add(recipe);
                }
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException)
            {
                // Left out; the rest of the file is read.
            }
        }

        return recipes;
    }

    public override void Write(Utf8JsonWriter writer, List<ExtractionRecipe> value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        writer.WriteStartArray();
        foreach (var recipe in value)
        {
            JsonSerializer.Serialize(writer, recipe, options);
        }

        writer.WriteEndArray();
    }
}
