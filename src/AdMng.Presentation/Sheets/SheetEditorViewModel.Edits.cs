using AdMng.Core.Sheets;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Sheets;

// The operations of the grid (docs/dev/p3-sheet-editor.md 5). They change the sheet only, never the directory. A command
// takes the selected cells; cells that are not in the sheet any more (a selection from before a reload) are left out.
public sealed partial class SheetEditorViewModel
{
    /// <summary>
    /// Pastes the clipboard's text into the selection (the rules of <see cref="SheetDocument.Paste"/>) and says what was
    /// written and what was skipped.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void Paste(IReadOnlyList<SheetCellRef>? selection)
    {
        if (!CanEdit || Document is not { } document)
        {
            return;
        }

        var cells = InSheet(selection);
        if (cells.Count == 0)
        {
            Status.Show(PageStatus.Attention(Localizer[L.Sheet.SelectCells], new PageStatusLog(L.Sheet.SelectCells)));
            return;
        }

        var text = Services.Clipboard.ReadTable()?.Text;
        if (string.IsNullOrEmpty(text))
        {
            Status.Show(PageStatus.Attention(Localizer[L.Sheet.ClipboardEmpty], new PageStatusLog(L.Sheet.ClipboardEmpty)));
            return;
        }

        var result = document.Paste(cells, text);
        if (result.Written > 0)
        {
            Refresh(result.Cells);
            UpdateCounts();
            NotifyCellCommands();
        }

        Status.Show(PasteStatus(result));
    }

    /// <summary>Copies the rectangle around the selection as Excel's tab-separated text, formula protection applied.</summary>
    [RelayCommand(CanExecute = nameof(CanCopy))]
    private void Copy(IReadOnlyList<SheetCellRef>? selection)
    {
        var cells = InSheet(selection);
        if (Document is not { } document || cells.Count == 0)
        {
            return;
        }

        var count = (cells.Max(c => c.Row) - cells.Min(c => c.Row) + 1) * (cells.Max(c => c.Column) - cells.Min(c => c.Column) + 1);
        var text = document.CopyText(cells);
        if (text.Length == 0)
        {
            // One empty cell: the clipboard must not keep what it held before, or a paste would bring that.
            Services.Clipboard.SetText(text);
            return;
        }

        ClipboardCopy.Text(Services.Clipboard, Services.Notifications, text, Localizer.Format(L.Sheet.Copied, count));
    }

    private bool CanCopy() => Document is not null && Step == SheetStep.Sheet;

    /// <summary>In each selected column the top selected cell goes into the other selected cells.</summary>
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void FillDown(IReadOnlyList<SheetCellRef>? selection) => Edit(selection, static (document, cells) => document.FillDown(cells));

    /// <summary>Empties the selected cells: their attributes are cleared.</summary>
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void Clear(IReadOnlyList<SheetCellRef>? selection) => Edit(selection, static (document, cells) => document.Clear(cells));

    /// <summary>Puts back the values as read; for a cell in conflict: takes the directory value.</summary>
    [RelayCommand(CanExecute = nameof(CanRevert))]
    private void Revert(IReadOnlyList<SheetCellRef>? selection) => Edit(selection, static (document, cells) => document.Revert(cells));

    private bool CanRevert() => CanEdit && Counts.ChangedCells > 0;

    /// <summary>Decides the selected conflicts for the edited values.</summary>
    [RelayCommand(CanExecute = nameof(CanKeepMine))]
    private void KeepMine(IReadOnlyList<SheetCellRef>? selection) => Edit(selection, static (document, cells) => document.KeepMine(cells));

    private bool CanKeepMine() => CanEdit && Counts.ConflictCells > 0;

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        if (CanUndo() && Document is { } document)
        {
            AfterEdit(document.Undo());
        }
    }

    private bool CanUndo() => CanEdit && Document is { CanUndo: true };

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo()
    {
        if (CanRedo() && Document is { } document)
        {
            AfterEdit(document.Redo());
        }
    }

    private bool CanRedo() => CanEdit && Document is { CanRedo: true };

    /// <summary>A value typed into a cell (<see cref="SheetCellViewModel.EditText"/>).</summary>
    internal void SetCell(SheetCellViewModel cell, string text)
    {
        if (CanEdit && Document is { } document && Contains(document, cell.At) && document.Set(cell.At, text) is { Count: > 0 } changed)
        {
            AfterEdit(changed);
        }

        // The editor shows the sheet's value again, also when nothing changed (trimmed text, a read-only cell).
        cell.Refresh();
    }

    /// <summary>The tool tip of a cell: the value as read, why the value is invalid or why the cell cannot be edited.</summary>
    internal string? ToolTipOf(SheetCellRef at)
    {
        if (Document is not { } document || !Contains(document, at))
        {
            return null;
        }

        var lines = new List<string>(3);
        var state = document.State(at);
        if (state.HasFlag(SheetCellState.Conflict))
        {
            lines.Add(Localizer.Format(L.Sheet.TipConflict, Shown(document.ReadText(at))));
        }
        else if (state.HasFlag(SheetCellState.Changed))
        {
            lines.Add(Localizer.Format(L.Sheet.TipChanged, Shown(document.ReadText(at))));
        }

        if (state.HasFlag(SheetCellState.Invalid) && document.Issue(at) is { } issue)
        {
            lines.Add(Localizer.IssueText(issue, Session?.Schema ?? OpenedSessionSchema));
        }

        if (state.HasFlag(SheetCellState.Check))
        {
            lines.Add(Localizer[L.Sheet.TipCheck]);
        }

        if (L.Sheet.ReadOnlyKey(document.ReadOnlyReason(at)) is { } reason)
        {
            lines.Add(Localizer[reason]);
        }

        return lines.Count == 0 ? null : string.Join(Environment.NewLine, lines);
    }

    private string Shown(string value) => value.Length == 0 ? Localizer[L.Sheet.NoValue] : value;

    private void Edit(IReadOnlyList<SheetCellRef>? selection, Func<SheetDocument, IReadOnlyList<SheetCellRef>, IReadOnlyList<SheetCellRef>> operation)
    {
        if (!CanEdit || Document is not { } document)
        {
            return;
        }

        var cells = InSheet(selection);
        if (cells.Count == 0)
        {
            Status.Show(PageStatus.Attention(Localizer[L.Sheet.SelectCells], new PageStatusLog(L.Sheet.SelectCells)));
            return;
        }

        AfterEdit(operation(document, cells));
    }

    private void AfterEdit(IReadOnlyList<SheetCellRef> changed)
    {
        Refresh(changed);
        UpdateCounts();

        // What an earlier command said is over: the line shows the counts.
        Status.Clear();
        NotifyCellCommands();
    }

    private void Refresh(IReadOnlyList<SheetCellRef> cells)
    {
        foreach (var at in cells)
        {
            if (at.Row < Rows.Count && at.Column >= 0 && at.Column < Rows[at.Row].Cells.Count)
            {
                Rows[at.Row].Cells[at.Column].Refresh();
            }
        }
    }

    private List<SheetCellRef> InSheet(IReadOnlyList<SheetCellRef>? selection) =>
        Document is { } document && selection is not null ? [.. selection.Where(at => Contains(document, at))] : [];

    private static bool Contains(SheetDocument document, SheetCellRef at) =>
        at.Row >= 0 && at.Row < document.RowCount && at.Column >= SheetCellRef.NameColumn && at.Column < document.ColumnCount;

    private int ChangedCellsIn(int column) => Document is { } document
        ? Enumerable.Range(0, document.RowCount).Count(row => document.State(new SheetCellRef(row, column)).HasFlag(SheetCellState.Changed))
        : 0;

    private PageStatus PasteStatus(SheetPasteResult result)
    {
        if (result.MismatchRow is { } mismatch)
        {
            return PageStatus.Attention(
                Localizer.Format(L.Sheet.PasteMismatch, mismatch + 1), new PageStatusLog(L.Sheet.PasteMismatch, mismatch + 1));
        }

        var parts = new List<string>();
        Add(L.Sheet.Pasted, result.Written);
        Add(L.Sheet.PasteReadOnly, result.ReadOnly);
        Add(L.Sheet.PasteExcelErrors, result.Errors);
        Add(L.Sheet.PasteTooLong, result.TooLong);
        Add(L.Sheet.PasteOutside, result.Outside);
        Add(L.Sheet.PasteScientific, result.Scientific);
        var key = parts.Count == 0 ? L.Sheet.PasteNothing : L.Sheet.Pasted;
        if (parts.Count == 0)
        {
            parts.Add(Localizer[L.Sheet.PasteNothing]);
        }

        var text = string.Join(" ", parts);
        var log = new PageStatusLog(key, result.Written, result.ReadOnly, result.Errors, result.TooLong, result.Outside, result.Scientific);
        return result.ReadOnly + result.Errors + result.TooLong + result.Outside + result.Scientific > 0
            ? PageStatus.Attention(text, log)
            : PageStatus.Done(text, log);

        void Add(string resource, int count)
        {
            if (count > 0)
            {
                parts.Add(Localizer.Format(resource, count));
            }
        }
    }

    /// <summary>Counts the marks again; at rest the status line says them.</summary>
    private void UpdateCounts()
    {
        if (Document is not { } document)
        {
            Counts = default;
            Status.SetIdle(null);
            return;
        }

        var counts = document.Counts();
        Counts = counts;
        var parts = new List<string> { Localizer.Format(L.Sheet.Rows, document.RowCount) };
        if (counts.ChangedCells > 0)
        {
            parts.Add(Localizer.Format(L.Sheet.Changed, counts.ChangedCells, counts.ChangedObjects));
        }

        Add(L.Sheet.Invalid, counts.InvalidCells);
        Add(L.Sheet.Conflicts, counts.ConflictCells);
        Add(L.Sheet.ToCheck, counts.CheckCells);
        Add(L.Sheet.LeftOut, _leftOut);
        if (_overLimit > 0)
        {
            parts.Add(Localizer.Format(L.Sheet.OverLimit, SheetAttributes.MaxRows, _overLimit));
        }

        Status.SetIdle(string.Join(" ", parts));

        void Add(string resource, int count)
        {
            if (count > 0)
            {
                parts.Add(Localizer.Format(resource, count));
            }
        }
    }

    private void NotifyCellCommands()
    {
        PasteCommand.NotifyCanExecuteChanged();
        CopyCommand.NotifyCanExecuteChanged();
        FillDownCommand.NotifyCanExecuteChanged();
        ClearCommand.NotifyCanExecuteChanged();
        RevertCommand.NotifyCanExecuteChanged();
        KeepMineCommand.NotifyCanExecuteChanged();
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
    }
}
