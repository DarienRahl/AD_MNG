using System.Text.Json.Serialization;

namespace AdMng.Core.Extraction;

/// <summary>The output formats of an extraction.</summary>
public enum ExtractionFormatKind
{
    /// <summary>"a; b; c" - for the "To" field of Outlook and Teams.</summary>
    SemicolonList,

    /// <summary>One value per line.</summary>
    Lines,

    /// <summary>"a, b, c".</summary>
    CommaList,

    /// <summary>The values joined with <see cref="ExtractionFormat.Separator"/>.</summary>
    CustomList,

    /// <summary>Tab-separated rows (pasted into Excel).</summary>
    Table,

    /// <summary>CSV (UTF-8, formulas protected, as the list export).</summary>
    Csv,
}

/// <summary>How the rows of an extraction are written. It holds only what the operator chose, no directory value.</summary>
public sealed record ExtractionFormat
{
    public ExtractionFormatKind Kind { get; init; } = ExtractionFormatKind.SemicolonList;

    /// <summary>The separator of <see cref="ExtractionFormatKind.CustomList"/>, as typed.</summary>
    public string Separator { get; init; } = string.Empty;

    /// <summary>
    /// Rows per batch, 0 for no batches. The clipboard gets one batch at a time; a file gets all of them, list batches with
    /// an empty line between them (table and CSV files ignore batches).
    /// </summary>
    public int BatchSize { get; init; }

    /// <summary>Column names as the first line of a <see cref="ExtractionFormatKind.Table"/> (CSV always has them).</summary>
    public bool Headers { get; init; } = true;

    /// <summary>The column separator of <see cref="ExtractionFormatKind.Csv"/>.</summary>
    public char CsvDelimiter { get; init; } = ';';

    /// <summary>A list kind: it needs one value column and no key column.</summary>
    [JsonIgnore]
    public bool IsList => Kind is ExtractionFormatKind.SemicolonList or ExtractionFormatKind.Lines
        or ExtractionFormatKind.CommaList or ExtractionFormatKind.CustomList;
}
