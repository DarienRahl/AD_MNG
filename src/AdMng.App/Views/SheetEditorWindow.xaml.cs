using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Core.Sheets;
using AdMng.Presentation.Sheets;

namespace AdMng.App.Views;

/// <summary>
/// "Edit in a sheet" (<see cref="SheetEditorViewModel"/>, modal; docs/dev/p3-sheet-editor.md 10). What the view does that
/// the view model cannot: it builds a text column per column of the sheet (bound to the row's <c>Cells[i]</c>), turns the
/// grid's selection into <see cref="SheetCellRef"/>s for the cell commands, keeps the editor out of read-only cells, routes
/// Ctrl+V/C/D/Z/Y, Delete and F5 to the view model (a cell in edit mode keeps its own keys) and commits an open editor
/// before a command changes the sheet. Closing asks the view model
/// (<see cref="Presentation.Dialogs.WindowViewModelBase.CanCloseAsync"/>, also for the title bar button).
/// </summary>
public partial class SheetEditorWindow : Window, IDialogResultWindow
{
    /// <summary>The sheet cell a value cell of the grid shows, for the triggers of its style.</summary>
    public static readonly DependencyProperty CellProperty = DependencyProperty.RegisterAttached(
        "Cell", typeof(SheetCellViewModel), typeof(SheetEditorWindow), new PropertyMetadata(null));

    private readonly WindowViewModelHost _host;

    public SheetEditorWindow(SheetEditorViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = viewModel;
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        SheetGrid.LoadingRow += (_, e) => e.Row.Header = (e.Row.Item as SheetRowViewModel)?.Number;
        SheetGrid.BeginningEdit += OnBeginningEdit;
        SheetGrid.CellEditEnding += (_, _) => ViewModel.IsCellBeingEdited = false;
        SheetGrid.CurrentCellChanged += (_, _) => UpdateCurrentColumn();
        SheetGrid.PreviewMouseRightButtonDown += OnRightButtonDown;
        PreviewKeyDown += OnPreviewKeyDown;
        _host = WindowViewModelHost.Attach(this, viewModel);

        // A typed value of an open editor counts also when the window is closed by its title bar (the question of the
        // view model comes after this).
        Closing += (_, _) => CommitEdit();
        BuildColumns();
        Loaded += OnLoaded;
    }

    public SheetEditorViewModel ViewModel { get; }

    public bool? Result => _host.Result;

    /// <summary>Completes when the sheet was read (tests).</summary>
    internal Task Initialization => _host.Initialization;

    public static SheetCellViewModel? GetCell(DependencyObject element) => (SheetCellViewModel?)element.GetValue(CellProperty);

    public static void SetCell(DependencyObject element, SheetCellViewModel? value) => element.SetValue(CellProperty, value);

    /// <summary>The command a key of the grid runs, or null when the key is the grid's own (tests).</summary>
    internal ICommand? CommandFor(Key key, ModifierKeys modifiers) => (key, modifiers) switch
    {
        (Key.V, ModifierKeys.Control) or (Key.Insert, ModifierKeys.Shift) => ViewModel.PasteCommand,
        (Key.C, ModifierKeys.Control) or (Key.Insert, ModifierKeys.Control) => ViewModel.CopyCommand,
        (Key.D, ModifierKeys.Control) => ViewModel.FillDownCommand,
        (Key.Delete, ModifierKeys.None) => ViewModel.ClearCommand,
        (Key.Z, ModifierKeys.Control) => ViewModel.UndoCommand,
        (Key.Y, ModifierKeys.Control) => ViewModel.RedoCommand,
        (Key.F5, ModifierKeys.None) => ViewModel.ReloadCommand,
        _ => null,
    };

    /// <summary>The selected cells as the cell commands take them (the name column is <see cref="SheetCellRef.NameColumn"/>).</summary>
    internal IReadOnlyList<SheetCellRef> SelectedRefs()
    {
        var cells = new List<SheetCellRef>(SheetGrid.SelectedCells.Count);
        foreach (var info in SheetGrid.SelectedCells)
        {
            if (info.Item is SheetRowViewModel row && info.Column is { DisplayIndex: >= 0 } column)
            {
                cells.Add(new SheetCellRef(row.Index, column.DisplayIndex - 1));
            }
        }

        return cells;
    }

    protected override void OnClosed(EventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        base.OnClosed(e);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        SheetGrid.Focus();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(SheetEditorViewModel.Columns):
                BuildColumns();
                break;

            // After the layout: the rows or the other step are shown only then.
            case nameof(SheetEditorViewModel.HasSheet):
            case nameof(SheetEditorViewModel.Step):
                _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, FocusStep);
                break;

            default:
                break;
        }
    }

    // ---- Columns -------------------------------------------------------------------------------------------------

    /// <summary>The frozen name column and one text column per column of the sheet.</summary>
    private void BuildColumns()
    {
        SheetGrid.CancelEdit(DataGridEditingUnit.Row);
        ViewModel.IsCellBeingEdited = false;
        SheetGrid.Columns.Clear();
        var name = new DataGridTextColumn
        {
            Binding = new Binding(nameof(SheetRowViewModel.Name)) { Mode = BindingMode.OneWay },
            IsReadOnly = true,
            Width = new DataGridLength(220),
            MinWidth = 120,
            CellStyle = (Style)FindResource("SheetNameCell"),
            ElementStyle = (Style)FindResource("CellText"),
        };
        BindingOperations.SetBinding(
            name, DataGridColumn.HeaderProperty, new Binding(nameof(SheetEditorViewModel.NameHeader)) { Source = ViewModel, Mode = BindingMode.OneWay });
        SheetGrid.Columns.Add(name);
        foreach (var column in ViewModel.Columns)
        {
            SheetGrid.Columns.Add(ValueColumn(column));
        }

        UpdateCurrentColumn();
    }

    private DataGridTextColumn ValueColumn(SheetColumnViewModel column)
    {
        var style = new Style(typeof(DataGridCell), (Style)FindResource("SheetValueCell"));
        style.Setters.Add(new Setter(CellProperty, new Binding($"Cells[{column.Index}]") { Mode = BindingMode.OneWay }));
        var result = new DataGridTextColumn
        {
            Binding = new Binding($"Cells[{column.Index}].{nameof(SheetCellViewModel.EditText)}")
            {
                Mode = BindingMode.TwoWay,
                UpdateSourceTrigger = UpdateSourceTrigger.LostFocus,
            },
            Width = new DataGridLength(180),
            MinWidth = 90,
            CellStyle = style,
            ElementStyle = (Style)FindResource("CellText"),
            EditingElementStyle = (Style)FindResource("CellEditor"),
        };
        BindingOperations.SetBinding(
            result, DataGridColumn.HeaderProperty, new Binding(nameof(SheetColumnViewModel.Header)) { Source = column, Mode = BindingMode.OneWay });
        return result;
    }

    /// <summary><em>Remove column</em> takes the column of the current cell.</summary>
    private void UpdateCurrentColumn()
    {
        var index = (SheetGrid.CurrentCell.Column?.DisplayIndex ?? 0) - 1;
        var column = index >= 0 && index < ViewModel.Columns.Count ? ViewModel.Columns[index] : null;
        RemoveColumnButton.CommandParameter = column;
        RemoveColumnMenuItem.CommandParameter = column;

        // A button does not ask again when only its parameter changes.
        ViewModel.RemoveColumnCommand.NotifyCanExecuteChanged();
    }

    // ---- Editing and commands -------------------------------------------------------------------------------------

    // The editor does not open in a read-only cell (its tool tip says why).
    private void OnBeginningEdit(object? sender, DataGridBeginningEditEventArgs e)
    {
        var index = e.Column.DisplayIndex - 1;
        if (e.Row.Item is not SheetRowViewModel row || index < 0 || index >= row.Cells.Count || row.Cells[index].IsReadOnly)
        {
            e.Cancel = true;
            return;
        }

        ViewModel.IsCellBeingEdited = true;
    }

    /// <summary>Writes the text of an open editor into the sheet and closes it, so a command sees it.</summary>
    private void CommitEdit()
    {
        SheetGrid.CommitEdit(DataGridEditingUnit.Row, exitEditingMode: true);
        ViewModel.IsCellBeingEdited = false;
    }

    private bool IsCellCommand(ICommand? command) =>
        command == ViewModel.PasteCommand || command == ViewModel.CopyCommand || command == ViewModel.FillDownCommand
        || command == ViewModel.ClearCommand || command == ViewModel.RevertCommand || command == ViewModel.KeepMineCommand;

    // A button of the toolbar or an item of the context menu: WPF raises Click before it runs the command, so the editor is
    // committed and the cell commands get the selection here.
    private void OnCommandClick(object sender, RoutedEventArgs e)
    {
        switch (e.OriginalSource)
        {
            case Button button:
                CommitEdit();
                if (IsCellCommand(button.Command))
                {
                    button.CommandParameter = SelectedRefs();
                }

                break;

            case MenuItem item:
                CommitEdit();
                if (IsCellCommand(item.Command))
                {
                    item.CommandParameter = SelectedRefs();
                }

                break;

            default:
                break;
        }
    }

    // The footer and the status line: what their buttons start sees the typed value.
    private void OnButtonClick(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is Button)
        {
            CommitEdit();
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // A cell in edit mode (and any text box) keeps its own keys; so does the column picker but for F5.
        if (e.Handled || !ViewModel.IsSheetStep || Keyboard.FocusedElement is TextBoxBase
            || (e.Key != Key.F5 && Keyboard.FocusedElement is ComboBox or ComboBoxItem)
            || CommandFor(e.Key, Keyboard.Modifiers) is not { } command)
        {
            return;
        }

        e.Handled = true;
        CommitEdit();
        object? parameter = IsCellCommand(command) ? SelectedRefs() : null;
        if (command.CanExecute(parameter))
        {
            command.Execute(parameter);
        }
    }

    // A right click makes the cell the current one (its column is the one "Remove column" takes) and, outside the selection,
    // selects it, so the menu acts on the cell that was clicked (as in Excel).
    private void OnRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        var element = e.OriginalSource as DependencyObject;
        while (element is not null and not DataGridCell)
        {
            element = element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
        }

        if (element is not DataGridCell { IsEditing: false } cell)
        {
            return;
        }

        CommitEdit();
        var info = new DataGridCellInfo(cell);
        if (!cell.IsSelected)
        {
            SheetGrid.SelectedCells.Clear();
            SheetGrid.SelectedCells.Add(info);
        }

        SheetGrid.CurrentCell = info;
        cell.Focus();
    }

    // ---- Focus -----------------------------------------------------------------------------------------------------

    private void FocusStep()
    {
        if (ViewModel.IsPreviewStep)
        {
            PreviewBody.ChangesTab.Focus();
        }
        else
        {
            FocusSheet();
        }
    }

    /// <summary>The current cell, else the first value cell (which is then selected: a paste starts there).</summary>
    private void FocusSheet()
    {
        if (SheetGrid.CurrentCell.Item is not SheetRowViewModel && ViewModel.Rows.Count > 0 && SheetGrid.Columns.Count > 1)
        {
            var first = new DataGridCellInfo(ViewModel.Rows[0], SheetGrid.Columns[1]);
            SheetGrid.SelectedCells.Clear();
            SheetGrid.SelectedCells.Add(first);
            SheetGrid.CurrentCell = first;
        }

        var current = SheetGrid.CurrentCell;
        if (current.Item is SheetRowViewModel && current.Column?.GetCellContent(current.Item)?.Parent is DataGridCell cell)
        {
            cell.Focus();
        }
        else
        {
            SheetGrid.Focus();
        }
    }
}
