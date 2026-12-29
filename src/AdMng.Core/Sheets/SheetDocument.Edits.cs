using System.Text;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Batch.Planning;
using AdMng.Core.Csv;
using AdMng.Core.Schema;
using CopySafeText = AdMng.Core.Csv.SpreadsheetText;
using TsvText = AdMng.Core.Batch.Creation.SpreadsheetText;

namespace AdMng.Core.Sheets;

// The operations of the grid (design note docs/dev/p3-sheet-editor.md 5): one command is one undo step.
public sealed partial class SheetDocument
{
    /// <summary>
    /// Types a value into a cell. The ends are trimmed, empty means <em>clear the attribute</em>, Boolean cells accept
    /// TRUE/FALSE, 1/0 and PRAWDA/FAŁSZ; an unchanged editor and a read-only cell change nothing.
    /// </summary>
    public IReadOnlyList<SheetCellRef> Set(SheetCellRef at, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (ReadOnlyReason(at) != SheetReadOnlyReason.None || string.Equals(text, Text(at), StringComparison.Ordinal))
        {
            return [];
        }

        var step = new List<CellChange>();
        Apply(at, Canonical(at.Column, text.Trim()), step);
        return Commit(step);
    }

    /// <summary>
    /// Pastes the clipboard's tab-separated text (Excel's quoting rule). One copied cell goes into every selected cell;
    /// otherwise the block starts at the top left of the selection and adds no rows or columns. Each cell is normalized and
    /// loses the export apostrophe; blank cells change nothing; a cell equal to the copy form of the current value keeps it.
    /// A block that starts in the name column must repeat the names of its rows, else nothing is pasted.
    /// </summary>
    /// <param name="selection">The selected cells.</param>
    /// <param name="text">The clipboard text.</param>
    public SheetPasteResult Paste(IReadOnlyList<SheetCellRef> selection, string? text)
    {
        var cells = Checked(selection);
        var lines = string.IsNullOrEmpty(text) ? [] : TsvText.SplitTsv(text);
        if (cells.Count == 0 || lines.Count == 0)
        {
            return new SheetPasteResult();
        }

        var paste = new PasteRun(this);
        if (lines is [[var single]] && cells.Count > 1)
        {
            foreach (var at in cells)
            {
                paste.Write(at, single);
            }
        }
        else
        {
            var top = cells.Min(c => c.Row);
            var left = cells.Min(c => c.Column);
            if (left == SheetCellRef.NameColumn && NameMismatch(lines, top) is { } row)
            {
                return new SheetPasteResult { MismatchRow = row };
            }

            for (var i = 0; i < lines.Count; i++)
            {
                for (var j = 0; j < lines[i].Count; j++)
                {
                    var at = new SheetCellRef(top + i, left + j);
                    if (at.Row >= RowCount || at.Column >= ColumnCount)
                    {
                        paste.Outside(lines[i][j]);
                    }
                    else if (at.Column != SheetCellRef.NameColumn)
                    {
                        paste.Write(at, lines[i][j]);
                    }
                }
            }
        }

        var written = Commit(paste.Step);
        return paste.Result(written);
    }

    /// <summary>
    /// Fill down: in each selected column the value of the top selected cell goes into the other selected cells. A column
    /// whose top cell has no value of its own (not allowed, several values, not read) is left as it is.
    /// </summary>
    public IReadOnlyList<SheetCellRef> FillDown(IReadOnlyList<SheetCellRef> selection)
    {
        var step = new List<CellChange>();
        foreach (var column in Checked(selection).Where(c => c.Column != SheetCellRef.NameColumn).GroupBy(c => c.Column))
        {
            var ordered = column.OrderBy(c => c.Row).ToList();
            var source = ordered[0];
            if (ReadOnlyReason(source) is SheetReadOnlyReason.NotAllowed or SheetReadOnlyReason.MultipleValues
                or SheetReadOnlyReason.NotRead)
            {
                continue;
            }

            var value = CellAt(source).Value;
            foreach (var target in ordered.Skip(1).Where(t => ReadOnlyReason(t) == SheetReadOnlyReason.None))
            {
                Apply(target, value, step);
            }
        }

        return Commit(step);
    }

    /// <summary>Empties the selected cells (the attributes are cleared).</summary>
    public IReadOnlyList<SheetCellRef> Clear(IReadOnlyList<SheetCellRef> selection)
    {
        var step = new List<CellChange>();
        foreach (var at in Checked(selection).Where(at => ReadOnlyReason(at) == SheetReadOnlyReason.None))
        {
            Apply(at, null, step);
        }

        return Commit(step);
    }

    /// <summary>Puts back the values as read (for a cell in conflict: takes the directory value).</summary>
    public IReadOnlyList<SheetCellRef> Revert(IReadOnlyList<SheetCellRef> selection)
    {
        var step = new List<CellChange>();
        foreach (var at in Checked(selection).Where(at => at.Column != SheetCellRef.NameColumn))
        {
            SetState(at, CellValue.Clean, step);
        }

        return Commit(step);
    }

    /// <summary>Decides the selected conflicts for the edited values.</summary>
    public IReadOnlyList<SheetCellRef> KeepMine(IReadOnlyList<SheetCellRef> selection)
    {
        var step = new List<CellChange>();
        foreach (var at in Checked(selection).Where(at => ReadOnlyReason(at) == SheetReadOnlyReason.None))
        {
            var cell = CellAt(at);
            if (cell.Conflict)
            {
                SetState(at, cell.State with { Conflict = false }, step);
            }
        }

        return Commit(step);
    }

    /// <summary>Takes the last command back (the sheet only, never the directory).</summary>
    public IReadOnlyList<SheetCellRef> Undo()
    {
        if (_undo.Last is not { } last)
        {
            return [];
        }

        _undo.RemoveLast();
        var step = last.Value;
        for (var i = step.Count - 1; i >= 0; i--)
        {
            CellAt(step[i].At).Set(step[i].Before);
        }

        _redo.Push(step);
        return [.. step.Select(c => c.At)];
    }

    /// <summary>Does the last undone command again.</summary>
    public IReadOnlyList<SheetCellRef> Redo()
    {
        if (!_redo.TryPop(out var step))
        {
            return [];
        }

        foreach (var change in step)
        {
            CellAt(change.At).Set(change.After);
        }

        _undo.AddLast(step);
        return [.. step.Select(c => c.At)];
    }

    /// <summary>
    /// The rectangle around the selection as tab-separated text, each cell through <see cref="Csv.SpreadsheetText.Cell"/>
    /// (formula protection; line breaks become spaces).
    /// </summary>
    public string CopyText(IReadOnlyList<SheetCellRef> selection)
    {
        var cells = Checked(selection);
        if (cells.Count == 0)
        {
            return string.Empty;
        }

        var (top, bottom) = (cells.Min(c => c.Row), cells.Max(c => c.Row));
        var (left, right) = (cells.Min(c => c.Column), cells.Max(c => c.Column));
        var builder = new StringBuilder();
        for (var row = top; row <= bottom; row++)
        {
            if (row > top)
            {
                builder.Append("\r\n");
            }

            for (var column = left; column <= right; column++)
            {
                if (column > left)
                {
                    builder.Append('\t');
                }

                builder.Append(CopySafeText.Cell(Text(new SheetCellRef(row, column))));
            }
        }

        // Excel ends a block with a line break; without it an empty cell in the last row of one column would be lost.
        if (bottom > top)
        {
            builder.Append("\r\n");
        }

        return builder.ToString();
    }

    /// <summary>True when the pasted cell is what a copy of the value gives (also through the split's quoting rule).</summary>
    private static bool IsCopyOf(string raw, string value)
    {
        var copy = CopySafeText.Cell(value);
        return string.Equals(raw, copy, StringComparison.Ordinal)
            || (TsvText.SplitTsv(copy) is [[var split]] && string.Equals(raw, split, StringComparison.Ordinal));
    }

    private static string Clean(string raw) => CsvCodec.RemoveFormulaProtection(CellText.Normalize(raw));

    /// <summary>The first row of the block whose name differs from the pasted one; a wholly blank line writes nothing and is free.</summary>
    private int? NameMismatch(IReadOnlyList<IReadOnlyList<string>> lines, int top)
    {
        for (var i = 0; i < lines.Count && top + i < RowCount; i++)
        {
            if (lines[i].All(cell => CellText.Normalize(cell).Length == 0))
            {
                continue;
            }

            var name = RowAt(top + i).Object.Name;
            var raw = lines[i][0];
            if (!IsCopyOf(raw, name) && !string.Equals(Clean(raw), CellText.Normalize(name), StringComparison.Ordinal))
            {
                return top + i;
            }
        }

        return null;
    }

    /// <summary>The typed or pasted text as the value of the column: empty = no value, Booleans as TRUE/FALSE.</summary>
    private string? Canonical(int column, string text)
    {
        if (text.Length == 0)
        {
            return null;
        }

        var attribute = _columns[column];
        if (_schema.FindAttribute(attribute)?.Syntax != AttributeSyntax.Boolean)
        {
            return text;
        }

        return text.Trim().ToUpperInvariant() switch
        {
            "PRAWDA" => "TRUE",
            "FAŁSZ" => "FALSE",
            _ => PlanValidation.NormalizeValue(_schema, attribute, text),
        };
    }

    /// <summary>The selected cells without repetitions; every one must be in the sheet.</summary>
    private List<SheetCellRef> Checked(IReadOnlyList<SheetCellRef> selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        var cells = new List<SheetCellRef>(selection.Count);
        var seen = new HashSet<SheetCellRef>();
        foreach (var at in selection)
        {
            if (at.Row < 0 || at.Row >= RowCount || at.Column < SheetCellRef.NameColumn || at.Column >= ColumnCount)
            {
                throw new ArgumentOutOfRangeException(nameof(selection), "A selected cell is not in the sheet.");
            }

            if (seen.Add(at))
            {
                cells.Add(at);
            }
        }

        return cells;
    }

    /// <summary>Gives an editable cell the value; a value equal to the one read makes the cell clean again.</summary>
    private void Apply(SheetCellRef at, string? value, List<CellChange> step)
    {
        var cell = CellAt(at);
        var clean = cell.Read.Count <= 1 && string.Equals(cell.ReadValue, value, StringComparison.Ordinal);
        SetState(at, clean ? CellValue.Clean : new CellValue(true, value, cell.Conflict), step);
    }

    private void SetState(SheetCellRef at, CellValue value, List<CellChange> step)
    {
        var cell = CellAt(at);
        var before = cell.State;
        if (before == value)
        {
            return;
        }

        cell.Set(value);
        step.Add(new CellChange(at, before, value));
    }

    /// <summary>Records a command's changes as one undo step and returns its cells.</summary>
    private IReadOnlyList<SheetCellRef> Commit(List<CellChange> step)
    {
        if (step.Count == 0)
        {
            return [];
        }

        _undo.AddLast(step);
        if (_undo.Count > MaxUndoSteps)
        {
            _undo.RemoveFirst();
        }

        _redo.Clear();
        return [.. step.Select(c => c.At)];
    }

    /// <summary>One paste: the cells it writes and what it skips.</summary>
    private sealed class PasteRun(SheetDocument sheet)
    {
        private int _readOnly;
        private int _errors;
        private int _tooLong;
        private int _scientific;
        private int _outside;

        public List<CellChange> Step { get; } = [];

        public void Outside(string raw)
        {
            if (CellText.Normalize(raw).Length > 0)
            {
                _outside++;
            }
        }

        public void Write(SheetCellRef at, string raw)
        {
            // Copied back: the current value stays (line breaks are not flattened, no apostrophe is added).
            if (IsCopyOf(raw, sheet.Text(at)))
            {
                return;
            }

            var value = Clean(raw);
            if (value.Length == 0)
            {
                return;
            }

            if (sheet.ReadOnlyReason(at) != SheetReadOnlyReason.None)
            {
                _readOnly++;
                return;
            }

            if (CellText.IsSpreadsheetError(value))
            {
                _errors++;
                return;
            }

            var canonical = sheet.Canonical(at.Column, value)!;
            if (canonical.Length > sheet.LengthLimit(at.Row, at.Column))
            {
                _tooLong++;
                return;
            }

            var before = Step.Count;
            sheet.Apply(at, canonical, Step);
            if (Step.Count > before && CellText.IsScientificNotation(canonical))
            {
                _scientific++;
            }
        }

        public SheetPasteResult Result(IReadOnlyList<SheetCellRef> written) => new()
        {
            Cells = written,
            ReadOnly = _readOnly,
            Errors = _errors,
            TooLong = _tooLong,
            Scientific = _scientific,
            Outside = _outside,
        };
    }
}
