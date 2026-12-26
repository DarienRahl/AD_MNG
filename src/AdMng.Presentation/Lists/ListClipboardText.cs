using System.Text;
using AdMng.Core.Csv;

namespace AdMng.Presentation.Lists;

/// <summary>
/// Ctrl+C on an object list: rows as tab-separated text (Excel, Teams, helpdesk tickets), one row per line, optionally
/// with the column headers first.
/// </summary>
public static class ListClipboardText
{
    /// <summary>
    /// The rows (already formatted, one cell per column) as tab-separated lines. Cells are passed through
    /// <see cref="Cell"/>.
    /// </summary>
    public static string Format(IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows, bool includeHeaders)
    {
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(rows);
        var text = new StringBuilder();
        if (includeHeaders)
        {
            AppendLine(text, headers);
        }

        foreach (var row in rows)
        {
            AppendLine(text, row);
        }

        // No line break after the last row: pasting into one Excel cell or a chat must not add an empty line.
        if (text.Length >= Environment.NewLine.Length)
        {
            text.Length -= Environment.NewLine.Length;
        }

        return text.ToString();
    }

    /// <summary>One cell of the tab-separated text: <see cref="SpreadsheetText.Cell"/>.</summary>
    public static string Cell(string? value) => SpreadsheetText.Cell(value);

    private static void AppendLine(StringBuilder text, IReadOnlyList<string> cells)
    {
        for (var i = 0; i < cells.Count; i++)
        {
            if (i > 0)
            {
                text.Append('\t');
            }

            text.Append(Cell(cells[i]));
        }

        text.Append(Environment.NewLine);
    }
}
