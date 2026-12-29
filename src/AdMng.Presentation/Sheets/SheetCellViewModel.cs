using AdMng.Core.Sheets;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Sheets;

/// <summary>The most important mark of a cell, for the one sign the grid shows besides colour (docs/dev/p3-sheet-editor.md 5).</summary>
public enum SheetCellMark
{
    None,

    /// <summary>The value differs from the value read.</summary>
    Changed,

    /// <summary>The changed value looks like scientific notation: check it.</summary>
    Check,

    /// <summary>The changed value breaks the attribute's length, syntax or Boolean form.</summary>
    Invalid,

    /// <summary>The directory changed the value since the operator edited it: <em>Keep my value</em> or <em>Revert</em>.</summary>
    Conflict,
}

/// <summary>
/// One cell of the sheet. It holds a position only: the text, the marks and the tool tip are read from the window's
/// <see cref="SheetDocument"/> when the view asks, so what is shown cannot differ from what would be written.
/// <see cref="Refresh"/> tells the view that they changed. A cell of a row or column that is no longer there shows nothing.
/// </summary>
public sealed class SheetCellViewModel : ObservableObject
{
    private readonly SheetEditorViewModel _window;

    internal SheetCellViewModel(SheetEditorViewModel window, int row, int column)
    {
        _window = window;
        At = new SheetCellRef(row, column);
    }

    /// <summary>Where the cell is (what the cell commands of the window take).</summary>
    public SheetCellRef At { get; }

    /// <summary>What the cell shows: the edited value or the value read (several values joined).</summary>
    public string Text => Document?.Text(At) ?? string.Empty;

    /// <summary>
    /// What the grid's editor binds to: setting it types the value into the sheet (trimmed; empty clears the attribute). An
    /// unchanged editor and a read-only cell change nothing.
    /// </summary>
    public string EditText
    {
        get => Text;
        set => _window.SetCell(this, value ?? string.Empty);
    }

    public SheetCellState State => Document?.State(At) ?? SheetCellState.ReadOnly;

    public bool IsChanged => State.HasFlag(SheetCellState.Changed);

    public bool IsInvalid => State.HasFlag(SheetCellState.Invalid);

    public bool IsConflict => State.HasFlag(SheetCellState.Conflict);

    public bool IsCheck => State.HasFlag(SheetCellState.Check);

    /// <summary>The editor does not open in such a cell (<see cref="ToolTip"/> says why).</summary>
    public bool IsReadOnly => State.HasFlag(SheetCellState.ReadOnly);

    /// <summary>The most important of the marks: conflict, invalid, check, changed.</summary>
    public SheetCellMark Mark
    {
        get
        {
            var state = State;
            return state.HasFlag(SheetCellState.Conflict) ? SheetCellMark.Conflict
                : state.HasFlag(SheetCellState.Invalid) ? SheetCellMark.Invalid
                : state.HasFlag(SheetCellState.Check) ? SheetCellMark.Check
                : state.HasFlag(SheetCellState.Changed) ? SheetCellMark.Changed
                : SheetCellMark.None;
        }
    }

    /// <summary>The value as read and what is wrong, or why the cell cannot be edited; null when there is nothing to say.</summary>
    public string? ToolTip => Document is null ? null : _window.ToolTipOf(At);

    /// <summary>The window's sheet while the position is in it, else null.</summary>
    private SheetDocument? Document => _window.Document is { } document && At.Row < document.RowCount && At.Column < document.ColumnCount
        ? document
        : null;

    /// <summary>All properties changed (also the texts, after a language change).</summary>
    internal void Refresh() => OnPropertyChanged(string.Empty);

    /// <summary>The position only: the value is directory data.</summary>
    public override string ToString() => $"SheetCell({At.Row}, {At.Column})";
}
