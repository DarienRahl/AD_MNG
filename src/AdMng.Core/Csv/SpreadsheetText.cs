using System.Text.RegularExpressions;

namespace AdMng.Core.Csv;

/// <summary>
/// Text that is safe in one cell of tab-separated text pasted into a spreadsheet, a chat or a ticket (Ctrl+C on a list,
/// the value extraction). CSV files are protected by <see cref="ICsvCodec"/> itself.
/// </summary>
public static partial class SpreadsheetText
{
    /// <summary>
    /// One cell: tabs and line breaks become spaces (they would split the cell), and a value starting with <c>=</c>,
    /// <c>+</c>, <c>-</c> or <c>@</c> gets an apostrophe so Excel does not run it as a formula (like the CSV export) -
    /// except plain numbers and phone numbers ("+48 22 123 45 67"), which cannot run anything and would otherwise carry a
    /// stray apostrophe into a chat or a ticket.
    /// </summary>
    public static string Cell(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var text = value.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        return text[0] is '=' or '+' or '-' or '@' && !NumberLike().IsMatch(text) ? "'" + text : text;
    }

    [GeneratedRegex(@"^[+\-]?[0-9][0-9 ()./\-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberLike();
}
