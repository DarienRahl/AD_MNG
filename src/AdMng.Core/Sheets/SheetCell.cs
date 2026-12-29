namespace AdMng.Core.Sheets;

/// <summary>A cell of the sheet: a row and a column of attributes. <see cref="NameColumn"/> is the frozen name column.</summary>
/// <param name="Row">0-based row.</param>
/// <param name="Column">0-based index of <see cref="SheetDocument.Columns"/>, or <see cref="NameColumn"/>.</param>
public readonly record struct SheetCellRef(int Row, int Column)
{
    /// <summary>The column of the object's name, left of the first attribute column.</summary>
    public const int NameColumn = -1;
}

/// <summary>The marks of a cell (docs/dev/p3-sheet-editor.md 5).</summary>
[Flags]
public enum SheetCellState
{
    None = 0,

    /// <summary>The value differs from the value read.</summary>
    Changed = 1,

    /// <summary>The changed value breaks the attribute's length, syntax or Boolean form (<see cref="SheetDocument.Issue"/>).</summary>
    Invalid = 2,

    /// <summary>The directory changed the value since the operator edited it: <em>Keep my value</em> or <em>Revert</em>.</summary>
    Conflict = 4,

    /// <summary>The changed value looks like scientific notation (Excel shortened a long number): check it.</summary>
    Check = 8,

    /// <summary>The cell cannot be edited (<see cref="SheetDocument.ReadOnlyReason"/>).</summary>
    ReadOnly = 16,
}

/// <summary>Counts of the marks of a whole sheet.</summary>
/// <param name="ChangedCells">Cells that differ from the value read.</param>
/// <param name="ChangedObjects">Rows with at least one such cell.</param>
/// <param name="InvalidCells">Changed cells with a problem.</param>
/// <param name="ConflictCells">Cells that wait for a decision.</param>
/// <param name="CheckCells">Changed cells to look at (scientific notation).</param>
public readonly record struct SheetCounts(int ChangedCells, int ChangedObjects, int InvalidCells, int ConflictCells, int CheckCells);
