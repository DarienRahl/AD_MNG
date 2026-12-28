using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.Reports;

namespace AdMng.App.Reports;

/// <summary>
/// The membership report of several users (<see cref="MembershipReportViewModel"/>; docs/dev/p4-reports.md 3.3 and 5).
/// Modeless, one per connection window. The matrix gets one column per user, built from
/// <see cref="MembershipReportViewModel.MatrixColumns"/>; the multi-selections of the users, the matrix and the list go to
/// the view model; double-click or Enter opens the properties of a user or of the group of a row, Delete removes the chosen
/// users, F5 reads again.
/// </summary>
public partial class MembershipReportWindow : Window, IDialogResultWindow
{
    /// <summary>The columns of the matrix that are not a user: the group and its type.</summary>
    internal const int FixedColumns = 2;

    /// <summary>Width of the column of a user (device independent pixels): wide enough for "through nesting" in both languages.</summary>
    internal const double AccountColumnWidth = 140;

    private readonly WindowViewModelLifecycle _lifecycle;

    public MembershipReportWindow(MembershipReportViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        DataContext = viewModel;
        viewModel.SelectedAccounts = AccountList.SelectedItems;
        viewModel.SelectedMatrixRows = MatrixGrid.SelectedItems;
        viewModel.SelectedListRows = ResultList.SelectedItems;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        Closed += (_, _) => viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _lifecycle = new WindowViewModelLifecycle(this, viewModel);
        RebuildColumns();
        AccountList.PreviewKeyDown += OnAccountKeyDown;
        Loaded += (_, _) => (viewModel.ReadCommand.CanExecute(null) ? (UIElement)ReadButton : PasteBox).Focus();
    }

    public MembershipReportViewModel ViewModel { get; }

    public bool? Result => _lifecycle.Result;

    /// <summary>Completes when the view model finished initializing (nothing is read before the operator asks).</summary>
    public Task Initialization => _lifecycle.Initialization;

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MembershipReportViewModel.MatrixColumns))
        {
            RebuildColumns();
        }
    }

    /// <summary>One column per user of the report, after the group and its type; unchanged headers keep the columns.</summary>
    private void RebuildColumns()
    {
        var headers = ViewModel.MatrixColumns;
        if (headers.SequenceEqual(MatrixGrid.Columns.Skip(FixedColumns).Select(c => (string)c.Header), StringComparer.Ordinal))
        {
            return;
        }

        while (MatrixGrid.Columns.Count > FixedColumns)
        {
            MatrixGrid.Columns.RemoveAt(MatrixGrid.Columns.Count - 1);
        }

        var template = (DataTemplate)FindResource("AccountHeader");
        var style = (Style)FindResource("CellText");
        for (var i = 0; i < headers.Count; i++)
        {
            MatrixGrid.Columns.Add(new DataGridTextColumn
            {
                Header = headers[i],
                HeaderTemplate = template,
                ElementStyle = style,
                Binding = new Binding($"Cells[{i.ToString(CultureInfo.InvariantCulture)}]") { Mode = BindingMode.OneWay },
                Width = new DataGridLength(AccountColumnWidth),
            });
        }
    }

    // A row's name for screen readers (the item itself says only how many users it covers).
    private void OnLoadingRow(object? sender, DataGridRowEventArgs e)
    {
        if (e.Row.Item is MembershipMatrixRowViewModel row)
        {
            AutomationProperties.SetName(e.Row, row.Name);
        }
    }

    private void OnAccountSelectionChanged(object sender, SelectionChangedEventArgs e) => ViewModel.NotifySelectionChanged();

    private void OnMatrixSelectionChanged(object sender, SelectionChangedEventArgs e) => ViewModel.NotifySelectionChanged();

    private void OnListSelectionChanged(object sender, SelectionChangedEventArgs e) => ViewModel.NotifySelectionChanged();

    private void OnAccountDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBoxItem { DataContext: MembershipAccountViewModel account })
        {
            e.Handled = Open(account);
        }
    }

    private void OnMatrixDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Only a double click on a row: not on a column header or the scroll bar.
        if (e.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement(MatrixGrid, source) is DataGridRow { Item: MembershipMatrixRowViewModel row })
        {
            e.Handled = Open(row);
        }
    }

    private void OnItemDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListViewItem { DataContext: MembershipListRowViewModel row })
        {
            e.Handled = Open(row);
        }
    }

    private void OnAccountKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && AccountList.SelectedItem is { } account)
        {
            e.Handled = Open(account);
        }
        else if (e.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None && ViewModel.RemoveCommand.CanExecute(null))
        {
            ViewModel.RemoveCommand.Execute(null);
            e.Handled = true;
        }
    }

    // The data grid takes Enter to move down, so it is handled before it.
    private void OnMatrixKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && MatrixGrid.SelectedItem is { } row)
        {
            e.Handled = Open(row);
        }
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && ResultList.SelectedItem is { } row)
        {
            e.Handled = Open(row);
        }
    }

    private bool Open(object row)
    {
        if (!ViewModel.PropertiesCommand.CanExecute(row))
        {
            return false;
        }

        ViewModel.PropertiesCommand.Execute(row);
        return true;
    }
}
