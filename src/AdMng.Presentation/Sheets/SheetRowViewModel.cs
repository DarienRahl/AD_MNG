using AdMng.Core.Sheets;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Sheets;

/// <summary>One object of the sheet: its name (the frozen first column) and a cell per attribute column.</summary>
public sealed class SheetRowViewModel : ObservableObject
{
    private readonly SheetEditorViewModel _window;

    internal SheetRowViewModel(SheetEditorViewModel window, int index, int columns)
    {
        _window = window;
        Index = index;
        Cells = CreateCells(columns);
    }

    /// <summary>The row in the sheet, 0-based (the name column of a cell reference is <c>-1</c>).</summary>
    public int Index { get; }

    /// <summary>The 1-based number of the row header.</summary>
    public int Number => Index + 1;

    /// <summary>The object's name.</summary>
    public string Name => Source?.Name ?? string.Empty;

    /// <summary>Where the object was when it was read (tool tip of the name).</summary>
    public string DistinguishedName => Source?.DistinguishedName ?? string.Empty;

    /// <summary>The cells, left to right; a new list when the columns change.</summary>
    public IReadOnlyList<SheetCellViewModel> Cells { get; private set; }

    private SheetObject? Source => _window.Document is { } document && Index < document.RowCount ? document.Object(Index) : null;

    internal void SetColumns(int columns)
    {
        Cells = CreateCells(columns);
        OnPropertyChanged(nameof(Cells));
    }

    /// <summary>The object was read again: the name, the DN and every cell may differ.</summary>
    internal void Refresh()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(DistinguishedName));
        foreach (var cell in Cells)
        {
            cell.Refresh();
        }
    }

    private SheetCellViewModel[] CreateCells(int columns)
    {
        var cells = new SheetCellViewModel[columns];
        for (var column = 0; column < columns; column++)
        {
            cells[column] = new SheetCellViewModel(_window, Index, column);
        }

        return cells;
    }

    /// <summary>The position only: the name is directory data.</summary>
    public override string ToString() => $"SheetRow({Number}, {Cells.Count} cells)";
}
