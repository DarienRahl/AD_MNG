using System.Globalization;
using System.Text;
using AdMng.Core.Csv;

namespace AdMng.Core.Extraction;

/// <summary>
/// The text of an extraction: the clipboard parts (one per batch), a file, a short preview and the count of values that
/// contain the list separator. Every cell goes through <see cref="SpreadsheetText.Cell"/>; CSV is written by
/// <see cref="ICsvCodec.Write"/> with formula protection, like the list export. The headers of a table are the names the
/// window shows (passed by the caller); the headers of a CSV file are the LDAP names (<see cref="ExtractionTable.LdapNames"/>).
/// </summary>
public static class ExtractionText
{
    /// <summary>Lines of the preview.</summary>
    public const int PreviewLines = 20;

    /// <summary>Characters of one line of the preview.</summary>
    public const int PreviewLineLength = 200;

    private const string Ellipsis = "…";

    /// <summary>Whether the table can be written in the format: a list needs one value column and no key, an own separator a text.</summary>
    public static bool Supports(ExtractionTable table, ExtractionFormat format)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(format);
        return (!format.IsList || table.IsSingleColumn)
            && (format.Kind != ExtractionFormatKind.CustomList || !string.IsNullOrEmpty(format.Separator))
            && format.BatchSize >= 0;
    }

    /// <summary>The number of clipboard parts: one per batch, none for an empty table.</summary>
    public static int PartCount(ExtractionTable table, ExtractionFormat format)
    {
        Check(table, format);
        var rows = table.Rows.Count;
        return rows == 0 ? 0 : format.BatchSize == 0 ? 1 : ((rows - 1) / format.BatchSize) + 1;
    }

    /// <summary>
    /// One clipboard part (a batch; every part of a table or CSV has the header line, when on). No line break at the end:
    /// pasting into one cell or a chat must not add an empty line.
    /// </summary>
    /// <param name="table">The rows.</param>
    /// <param name="format">The format.</param>
    /// <param name="index">Zero based part, below <see cref="PartCount"/>.</param>
    /// <param name="headers">Names of the columns of a table with headers (key first).</param>
    /// <param name="csv">The CSV writer of the program.</param>
    public static string Part(ExtractionTable table, ExtractionFormat format, int index, IReadOnlyList<string>? headers, ICsvCodec csv)
    {
        ArgumentNullException.ThrowIfNull(csv);
        var count = PartCount(table, format);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, count);
        CheckHeaders(table, format, headers);
        var (start, length) = Range(table, format, index);
        var rows = Enumerable.Range(start, length).Select(i => table.Rows[i]);
        switch (format.Kind)
        {
            case ExtractionFormatKind.Table:
                var lines = rows.Select(r => TabLine(r.Cells));
                return string.Join(Environment.NewLine, format.Headers ? lines.Prepend(TabLine(headers!)) : lines);
            case ExtractionFormatKind.Csv:
                var text = WriteCsv(table, format, rows, csv);
                return text[..^"\r\n".Length];
            default:
                return string.Join(SeparatorOf(format), rows.Select(r => SpreadsheetText.Cell(r.Cells[0])));
        }
    }

    /// <summary>
    /// The whole table as the content of a file: all batches of a list with an empty line between them; a table or CSV
    /// ignores batches. A line break ends the last line. The encoding is the caller's (UTF-8). Stopping throws between two
    /// rows, the caller then deletes the partial file.
    /// </summary>
    public static void Write(
        TextWriter writer,
        ExtractionTable table,
        ExtractionFormat format,
        IReadOnlyList<string>? headers,
        ICsvCodec csv,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(csv);
        Check(table, format);
        CheckHeaders(table, format, headers);
        cancellationToken.ThrowIfCancellationRequested();
        switch (format.Kind)
        {
            case ExtractionFormatKind.Csv:
                csv.Write(writer, table.LdapNames, table.Rows.Select(CellsOf), format.CsvDelimiter, protectFormulas: true);
                break;
            case ExtractionFormatKind.Table:
                if (format.Headers)
                {
                    writer.Write(TabLine(headers!));
                    writer.Write(Environment.NewLine);
                }

                foreach (var row in table.Rows)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    writer.Write(TabLine(row.Cells));
                    writer.Write(Environment.NewLine);
                }

                break;
            default:
                var separator = SeparatorOf(format);
                for (var i = 0; i < table.Rows.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (i > 0)
                    {
                        if (format.BatchSize > 0 && i % format.BatchSize == 0)
                        {
                            writer.Write(Environment.NewLine);
                            writer.Write(Environment.NewLine);
                        }
                        else
                        {
                            writer.Write(separator);
                        }
                    }

                    writer.Write(SpreadsheetText.Cell(table.Rows[i].Cells[0]));
                }

                if (table.Rows.Count > 0)
                {
                    writer.Write(Environment.NewLine);
                }

                break;
        }

        IReadOnlyList<string> CellsOf(ExtractionRow row)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Protected(row.Cells);
        }
    }

    /// <summary>
    /// The start of what would be copied (the first part): at most <paramref name="maxLines"/> lines, longer ones cut. The
    /// whole text is not built, so the preview of a large result costs little.
    /// </summary>
    public static string Preview(
        ExtractionTable table,
        ExtractionFormat format,
        IReadOnlyList<string>? headers,
        ICsvCodec csv,
        int maxLines = PreviewLines,
        int maxLineLength = PreviewLineLength)
    {
        ArgumentNullException.ThrowIfNull(csv);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLines, 2);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLineLength, 2);
        if (PartCount(table, format) == 0)
        {
            return string.Empty;
        }

        CheckHeaders(table, format, headers);
        var (start, length) = Range(table, format, 0);
        var rows = Enumerable.Range(start, length).Select(i => table.Rows[i]);
        IEnumerable<string> lines;
        switch (format.Kind)
        {
            case ExtractionFormatKind.Table:
                var body = rows.Select(r => TabLine(r.Cells));
                lines = format.Headers ? body.Prepend(TabLine(headers!)) : body;
                break;
            case ExtractionFormatKind.Csv:
                // The header line and maxLines rows are enough to see that there is more.
                var text = WriteCsv(table, format, rows.Take(maxLines), csv);
                lines = text[..^"\r\n".Length].Split("\r\n");
                break;
            case ExtractionFormatKind.Lines:
                lines = rows.Select(r => SpreadsheetText.Cell(r.Cells[0]));
                break;
            default:
                var separator = SeparatorOf(format);
                var list = new StringBuilder();
                var first = true;
                foreach (var row in rows)
                {
                    if (!first)
                    {
                        list.Append(separator);
                    }

                    first = false;

                    list.Append(SpreadsheetText.Cell(row.Cells[0]));
                    if (list.Length > maxLineLength)
                    {
                        break;
                    }
                }

                lines = [list.ToString()];
                break;
        }

        var shown = lines.Take(maxLines + 1).ToList();
        if (shown.Count > maxLines)
        {
            shown = [.. shown.Take(maxLines - 1), Ellipsis];
        }

        return string.Join(Environment.NewLine, shown.Select(line => Cut(line, maxLineLength)));
    }

    /// <summary>
    /// The values of a list that contain its separator (";" for "; ", "," for ", ", the own separator without the spaces
    /// around it): they would split into two recipients. They are reported, not changed. Lines, tables and CSV have none.
    /// </summary>
    public static int CountValuesContainingSeparator(ExtractionTable table, ExtractionFormat format)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(format);
        if (!format.IsList || format.Kind == ExtractionFormatKind.Lines || !Supports(table, format))
        {
            return 0;
        }

        var separator = SeparatorOf(format);
        var marker = separator.Trim().Length > 0 ? separator.Trim() : separator;
        return table.Rows.Count(r => SpreadsheetText.Cell(r.Cells[0]).Contains(marker, StringComparison.Ordinal));
    }

    private static void Check(ExtractionTable table, ExtractionFormat format)
    {
        if (!Supports(table, format))
        {
            throw new ArgumentException("The table cannot be written in this format.", nameof(format));
        }
    }

    private static void CheckHeaders(ExtractionTable table, ExtractionFormat format, IReadOnlyList<string>? headers)
    {
        if (format.Kind == ExtractionFormatKind.Table && format.Headers && headers?.Count != table.LdapNames.Count)
        {
            throw new ArgumentException("A name is required for every column.", nameof(headers));
        }
    }

    /// <summary>A line longer than <paramref name="length"/> ends with an ellipsis; a surrogate pair is not split.</summary>
    private static string Cut(string line, int length)
    {
        if (line.Length <= length)
        {
            return line;
        }

        var end = length - 1;
        if (char.IsHighSurrogate(line[end - 1]))
        {
            end--;
        }

        return line[..end] + Ellipsis;
    }

    private static (int Start, int Length) Range(ExtractionTable table, ExtractionFormat format, int index)
    {
        if (format.BatchSize == 0)
        {
            return (0, table.Rows.Count);
        }

        var start = index * format.BatchSize;
        return (start, Math.Min(format.BatchSize, table.Rows.Count - start));
    }

    private static string SeparatorOf(ExtractionFormat format) => format.Kind switch
    {
        ExtractionFormatKind.CommaList => ", ",
        ExtractionFormatKind.CustomList => format.Separator,
        ExtractionFormatKind.Lines => Environment.NewLine,
        _ => "; ",
    };

    private static string TabLine(IReadOnlyList<string> cells) => string.Join('\t', cells.Select(SpreadsheetText.Cell));

    private static IReadOnlyList<string> Protected(IReadOnlyList<string> cells) => [.. cells.Select(SpreadsheetText.Cell)];

    private static string WriteCsv(ExtractionTable table, ExtractionFormat format, IEnumerable<ExtractionRow> rows, ICsvCodec csv)
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        csv.Write(writer, table.LdapNames, rows.Select(r => Protected(r.Cells)), format.CsvDelimiter, protectFormulas: true);
        return writer.ToString();
    }
}
