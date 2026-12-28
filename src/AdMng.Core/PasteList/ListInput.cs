using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Creation;

namespace AdMng.Core.PasteList;

/// <summary>
/// The entries of a list and what was left out of it. It holds entries, so <see cref="ToString"/> counts them only.
/// </summary>
public sealed record ListEntries
{
    /// <summary>The entries, the same one once (<see cref="ListEntry.Count"/>), in the order of the list.</summary>
    public IReadOnlyList<ListEntry> Entries { get; init; } = [];

    /// <summary>The first entry of a list was a column header and was left out.</summary>
    public bool HeaderWordDropped { get; init; }

    /// <summary>Different entries beyond <see cref="ListInput.MaxEntries"/>, left out.</summary>
    public int DroppedEntries { get; init; }

    /// <summary>Lines beyond the reader's limit, not read.</summary>
    public int DroppedRows { get; init; }

    /// <summary>Columns beyond the reader's limit, not read.</summary>
    public int DroppedColumns { get; init; }

    /// <summary>Cells cut at the reader's limit; their last, incomplete entry is left out.</summary>
    public int CutCells { get; init; }

    /// <summary>Password columns (by their header) that were not read: a password is never searched.</summary>
    public int PasswordColumns { get; init; }

    /// <summary>Excel error values (<c>#N/A</c> …) in the cells that were read: the reader emptied them.</summary>
    public int ErrorCells { get; init; }

    /// <summary>Hidden rows of an <c>.xlsx</c> sheet (a filtered list), not read.</summary>
    public int HiddenRows { get; init; }

    /// <summary>Other sheets of an <c>.xlsx</c> file that hold something, not read.</summary>
    public int OtherSheets { get; init; }

    public override string ToString() => $"ListEntries({Entries.Count} entries)";
}

/// <summary>
/// The entries of a pasted or loaded text (docs/dev/p3-paste-list.md 3). Text is read as cells by
/// <see cref="TableTextReader"/>. A <em>table</em> (at least two columns and two lines) gives the entries of one column or of
/// every cell, with header detection; anything else is a <em>list</em>: every cell is split on <c>;</c>, never on a comma.
/// Pure; nothing is written anywhere, and <see cref="ToString"/> counts only.
/// </summary>
public sealed class ListInput
{
    /// <summary>Different entries of one list at most.</summary>
    public const int MaxEntries = TableTextReader.MaxRows;

    /// <summary>Headers of a column that holds a DN.</summary>
    private static readonly HashSet<string> DnHeaders = new(StringComparer.Ordinal)
    {
        "dn", "distinguishedname", "objectdn", "nazwawyrozniajaca",
    };

    /// <summary>The first non-empty lines of a table that may hold the header of a password column.</summary>
    private const int PasswordHeaderLines = 10;

    /// <summary>Attributes of a header that names a unique identifier (the default column of a table).</summary>
    private static readonly HashSet<string> IdentifierAttributes = new(StringComparer.OrdinalIgnoreCase)
    {
        Attr.SamAccountName, Attr.UserPrincipalName, Attr.Mail, Attr.EmployeeId,
    };

    private readonly InputTable _read;
    private readonly HashSet<int> _passwordColumns;

    /// <param name="read">The cells, read with or without a header (the header choice is made again).</param>
    /// <param name="header">The header switch of a table; a list never has one.</param>
    public ListInput(InputTable read, HeaderMode header = HeaderMode.Auto)
    {
        ArgumentNullException.ThrowIfNull(read);
        _read = read.HasHeader || read.TitleRows.Count > 0 ? TableTextReader.Reinterpret(read, HeaderMode.NoHeader) : read;
        IsTable = _read.Columns.Count >= 2 && _read.Rows.Count >= 2;
        var top = _read.Rows.Take(PasswordHeaderLines).Select(r => r.Cells).ToList();
        var (naming, named) = NamingLine(top);

        // Header detection counts password words as headers: a value of a column that the first line names (a group such
        // as "Allowed RODC Password Replication Group") must not be taken for the header.
        int? headerLine = header == HeaderMode.Auto && TableTextReader.FindHeaderRow(top) is { } found && found > naming
            && named.Any(c => c < top[found].Count && ColumnSynonyms.IsPasswordLike(top[found][c])) ? naming + 1 : null;
        Table = IsTable && header != HeaderMode.NoHeader ? TableTextReader.Reinterpret(_read, header, headerLine) : _read;
        _passwordColumns = IsTable ? PasswordColumnsOf(top, naming, named) : [];
        DefaultColumn = IsTable ? ChooseColumn() : 0;
    }

    /// <summary>At least two columns and two lines: the operator picks a column or every cell.</summary>
    public bool IsTable { get; }

    /// <summary>The table with the header applied; for a list the cells as read.</summary>
    public InputTable Table { get; }

    /// <summary>The first line of a table is its header.</summary>
    public bool HasHeader => Table.HasHeader;

    /// <summary>
    /// The column a table offers first: the first with a header of an identifier (logon name, UPN, e-mail, employee ID, DN),
    /// else the one with the most addresses (whose domain has a dot), else the first with a name header, else the first.
    /// Never a password column.
    /// </summary>
    public int DefaultColumn { get; }

    /// <summary>
    /// Whether a table column is a password column (by its header) that is never read, whatever header detection found
    /// and the header switch says.
    /// </summary>
    public bool IsPasswordColumn(int column) => _passwordColumns.Contains(column);

    /// <summary>The same text with the other header choice.</summary>
    public ListInput With(HeaderMode header) => new(_read, header);

    /// <summary>Pasted text (the clipboard's formats), also the content of a <c>.txt</c> file.</summary>
    public static ListInput FromClipboard(string? text, byte[]? cfHtml = null, string? cfHtmlText = null, HeaderMode header = HeaderMode.Auto) =>
        new(TableTextReader.ReadClipboard(SplitLongLines(text), cfHtml, cfHtmlText, HeaderMode.NoHeader), header);

    /// <summary>
    /// The content of a <c>.csv</c> file. A file whose first line starts with a DN is read line by line, so that an
    /// unquoted DN is not split at its commas.
    /// </summary>
    public static ListInput FromCsv(string text, HeaderMode header = HeaderMode.Auto)
    {
        ArgumentNullException.ThrowIfNull(text);
        return StartsWithDn(text)
            ? FromClipboard(text.TrimStart('\uFEFF'), header: header)
            : new ListInput(TableTextReader.ReadDelimited(text, delimiter: null, HeaderMode.NoHeader), header);
    }

    /// <summary>The content of an <c>.xlsx</c> file.</summary>
    /// <exception cref="InvalidDataException">The file is not a readable workbook (<see cref="TableTextReader.ReadXlsx"/>).</exception>
    public static ListInput FromXlsx(byte[] content, HeaderMode header = HeaderMode.Auto) =>
        new(TableTextReader.ReadXlsx(content, HeaderMode.NoHeader), header);

    /// <summary>
    /// The entries: of a table, those of <paramref name="column"/> or, with null, of every cell (password columns left
    /// out); of a list, those of every cell (<paramref name="column"/> is ignored).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The table has no such column.</exception>
    public ListEntries Read(int? column = null)
    {
        if (!IsTable)
        {
            column = null;
        }
        else if (column is { } chosen)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(chosen, nameof(column));
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(chosen, Table.Columns.Count, nameof(column));
        }

        var cut = Table.Warnings.Where(w => w.Code == TableWarningCode.CellTooLong && w.Row is not null)
            .Select(w => (w.Row!.Value, w.Column ?? 0))
            .ToHashSet();
        var entries = new List<ListEntry>();
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var dropped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var cutCells = 0;
        var skippedColumns = 0;

        if (column is { } only && _passwordColumns.Contains(only))
        {
            skippedColumns = 1;
        }
        else
        {
            skippedColumns = column is null ? _passwordColumns.Count : 0;
            foreach (var row in Table.Rows)
            {
                var first = column ?? 0;
                var last = column ?? row.Cells.Count - 1;
                for (var c = first; c <= last; c++)
                {
                    if (_passwordColumns.Contains(c))
                    {
                        continue;
                    }

                    var pieces = Split(row.Cell(c), separators: !IsTable);
                    if (cut.Contains((row.Number, c)))
                    {
                        // The end of a cut cell is not what was typed: it must not be searched as if it were.
                        cutCells++;
                        pieces.RemoveAt(pieces.Count - 1);
                    }

                    foreach (var piece in pieces)
                    {
                        Add(piece);
                    }
                }
            }
        }

        var headerWord = false;
        if (!IsTable && entries.Count > 1 && entries[0] is { Shape: ListShape.Text } start && ColumnSynonyms.IsPasswordLike(start.Value))
        {
            // A password column copied as a list: nothing of it is searched.
            entries.Clear();
            dropped.Clear();
            skippedColumns = 1;
        }
        else if (!IsTable && entries.Count > 1 && entries[0].Shape == ListShape.Text && IsHeaderWord(entries[0].Value))
        {
            entries.RemoveAt(0);
            headerWord = true;
        }

        return new ListEntries
        {
            Entries = entries,
            HeaderWordDropped = headerWord,
            DroppedEntries = dropped.Count,
            DroppedRows = Count(TableWarningCode.TooManyRows),
            DroppedColumns = Count(TableWarningCode.TooManyColumns),
            CutCells = cutCells,
            PasswordColumns = skippedColumns,
            ErrorCells = Table.ErrorsInEmptyLines + Table.Warnings.Count(w => w.Code == TableWarningCode.FormulaError
                && w.Row is not null && w.Column is { } c && (column is null || c == column) && !_passwordColumns.Contains(c)),
            HiddenRows = Count(TableWarningCode.HiddenRowsIgnored),
            OtherSheets = Count(TableWarningCode.OtherSheetsIgnored),
        };

        void Add(string piece)
        {
            if (ListEntry.Parse(piece) is not { } entry)
            {
                return;
            }

            if (seen.TryGetValue(entry.Key, out var index))
            {
                entries[index] = entries[index] with { Count = entries[index].Count + 1 };
            }
            else if (entries.Count < MaxEntries)
            {
                seen.Add(entry.Key, entries.Count);
                entries.Add(entry);
            }
            else
            {
                dropped.Add(entry.Key);
            }
        }

        int Count(TableWarningCode code) => Table.Warnings.Where(w => w.Code == code).Sum(w => w.Count);
    }

    /// <summary>The size only; never a value.</summary>
    public override string ToString() =>
        $"ListInput({(IsTable ? "table" : "list")}, {Table.Columns.Count} columns, {Table.Rows.Count} rows)";

    /// <summary>The pieces of a cell: at line breaks and, for a list, at every <c>;</c> that no <c>\</c> escapes.</summary>
    private static List<string> Split(string cell, bool separators)
    {
        var pieces = new List<string>();
        var start = 0;
        var backslashes = 0;
        for (var i = 0; i < cell.Length; i++)
        {
            var c = cell[i];
            if (c is '\r' or '\n' || (separators && c == ';' && backslashes % 2 == 0))
            {
                pieces.Add(cell[start..i]);
                start = i + 1;
            }

            backslashes = c == '\\' ? backslashes + 1 : 0;
        }

        pieces.Add(cell[start..]);
        return pieces;
    }

    /// <summary>
    /// A pasted line longer than the reader's cell limit is split at its <c>;</c> first (only text without tabs, a list):
    /// otherwise the reader would cut it.
    /// </summary>
    private static string? SplitLongLines(string? text)
    {
        if (text is null || text.Length <= TableTextReader.MaxCellLength || text.Contains('\t', StringComparison.Ordinal))
        {
            return text;
        }

        return string.Join('\n', text.Split('\n').Select(line => line.Length > TableTextReader.MaxCellLength
            ? string.Join('\n', Split(line.TrimEnd('\r'), separators: true))
            : line));
    }

    private static bool StartsWithDn(string text)
    {
        var line = text.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        var end = line.IndexOfAny(['\r', '\n']);
        line = end < 0 ? line : line[..end];
        return !line.StartsWith('"') && ListEntry.Parse(Split(line, separators: true)[0]) is { Shape: ListShape.DistinguishedName };
    }

    /// <summary>A word that names a column of identifiers or names, dropped when a list starts with it.</summary>
    private static bool IsHeaderWord(string value)
    {
        var folded = ColumnSynonyms.Fold(value);
        return DnHeaders.Contains(folded) || Suggestion(value) switch
        {
            { Kind: ColumnTargetKind.FullName or ColumnTargetKind.Groups } => true,
            { Kind: ColumnTargetKind.Attribute, Attribute: { } attribute } => IdentifierAttributes.Contains(attribute)
                || attribute is "employeeNumber" or "displayName" or "cn",
            _ => false,
        };
    }

    private static ColumnSuggestion? Suggestion(string header) => ColumnSynonyms.Suggest(header, Model.ObjectKind.User);

    /// <summary>
    /// The first line of two cells or more (a one-cell title is none) and the columns it names as identifiers or names: what
    /// such a column holds below it are accounts and names, whatever words they hold.
    /// </summary>
    private static (int Line, HashSet<int> Named) NamingLine(List<IReadOnlyList<string>> lines)
    {
        var line = lines.FindIndex(cells => cells.Count(cell => cell.Length > 0) >= 2);
        return line < 0
            ? (line, [])
            : (line, [.. Enumerable.Range(0, lines[line].Count).Where(i => IsHeaderWord(lines[line][i]))]);
    }

    /// <summary>
    /// The password columns. Header detection can miss the header of one (unknown headers beside it, a title above it) and
    /// the header switch can say there is none, so this depends on neither: a column is one when a cell of the first
    /// non-empty lines reads as a password header. Its cells must not reach a search filter.
    /// </summary>
    private static HashSet<int> PasswordColumnsOf(List<IReadOnlyList<string>> lines, int naming, HashSet<int> named)
    {
        var columns = new HashSet<int>();
        for (var line = 0; line < lines.Count; line++)
        {
            for (var c = 0; c < lines[line].Count; c++)
            {
                var cell = lines[line][c];
                if (!(line > naming && named.Contains(c)) && ColumnSynonyms.IsPasswordLike(cell) && !IsData(cell))
                {
                    columns.Add(c);
                }
            }
        }

        return columns;
    }

    /// <summary>A DN or an address is data whatever words it holds, never a column header.</summary>
    private static bool IsData(string cell) => IsAddress(cell) || ListEntry.Parse(cell) is { Shape: ListShape.DistinguishedName };

    /// <summary>A UPN or an e-mail address: its domain has a dot and ends in a word, unlike a password such as "Zima@2026".</summary>
    private static bool IsAddress(string cell)
    {
        if (!cell.Contains('@', StringComparison.Ordinal) || ListEntry.Parse(cell) is not { Shape: ListShape.Address, Value: var address })
        {
            return false;
        }

        var dot = address.LastIndexOf('.');
        return dot > address.IndexOf('@', StringComparison.Ordinal) && address[(dot + 1)..].Any(char.IsLetter);
    }

    private int ChooseColumn()
    {
        var columns = Table.Columns.Where(c => !_passwordColumns.Contains(c.Index)).ToList();
        var identifier = columns.FirstOrDefault(c => DnHeaders.Contains(ColumnSynonyms.Fold(c.Header))
            || Suggestion(c.Header) is { Kind: ColumnTargetKind.Attribute, Attribute: { } attribute } && IdentifierAttributes.Contains(attribute));
        if (identifier is not null)
        {
            return identifier.Index;
        }

        var addresses = columns
            .Select(c => (c.Index, Count: Table.Rows.Count(r => IsAddress(r.Cell(c.Index)))))
            .Where(c => c.Count > 0)
            .OrderByDescending(c => c.Count)
            .ThenBy(c => c.Index)
            .ToList();
        if (addresses.Count > 0)
        {
            return addresses[0].Index;
        }

        var name = columns.FirstOrDefault(c => Suggestion(c.Header) is { Kind: ColumnTargetKind.FullName }
            or { Kind: ColumnTargetKind.Attribute, Attribute: "displayName" or "cn" });
        return name?.Index ?? (columns.Count > 0 ? columns[0].Index : 0);
    }
}
