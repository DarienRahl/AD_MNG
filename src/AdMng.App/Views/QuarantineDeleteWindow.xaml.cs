using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.Wizards;

namespace AdMng.App.Views;

/// <summary>
/// "Delete quarantined accounts" (<see cref="QuarantineDeleteViewModel"/>, modal; docs/dev/p3-inactive-delete.md 8). Closing
/// asks the view model (also for the title bar button): a running delete is not left without a word. A click on a column
/// header sorts the rows (ascending, descending, then the order of the search again), a double-click or Enter opens the
/// properties of a row.
/// </summary>
public partial class QuarantineDeleteWindow : Window, IDialogResultWindow
{
    private readonly WindowViewModelHost _host;

    public QuarantineDeleteWindow(QuarantineDeleteViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = viewModel;
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _host = WindowViewModelHost.Attach(this, viewModel);
        Loaded += OnLoaded;
    }

    public QuarantineDeleteViewModel ViewModel { get; }

    public bool? Result => _host.Result;

    /// <summary>Completes when the window was initialized (tests; nothing is read on open).</summary>
    internal Task Initialization => _host.Initialization;

    /// <summary>
    /// Sorts the rows by <paramref name="column"/>: ascending, then descending, then the order of the search again; the
    /// column of the boxes does nothing.
    /// </summary>
    internal void Sort(GridViewColumn column)
    {
        var member = SortMember(column);
        if (member is null || AccountsList.ItemsSource is null)
        {
            return;
        }

        var view = CollectionViewSource.GetDefaultView(AccountsList.ItemsSource);
        var current = view.SortDescriptions.Count == 1 && view.SortDescriptions[0].PropertyName == member
            ? view.SortDescriptions[0].Direction
            : (ListSortDirection?)null;
        view.SortDescriptions.Clear();
        foreach (var other in ((GridView)AccountsList.View).Columns)
        {
            other.HeaderTemplate = null;
        }

        if (current == ListSortDirection.Descending)
        {
            return;
        }

        var direction = current == ListSortDirection.Ascending ? ListSortDirection.Descending : ListSortDirection.Ascending;
        view.SortDescriptions.Add(new SortDescription(member, direction));
        column.HeaderTemplate = (DataTemplate)Resources[direction == ListSortDirection.Ascending ? "AscendingHeader" : "DescendingHeader"];
    }

    protected override void OnClosed(EventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        base.OnClosed(e);
    }

    // The dates sort as dates (never = oldest), not as the texts of the column.
    private string? SortMember(GridViewColumn column) =>
        ReferenceEquals(column, NameColumn) ? nameof(QuarantineDeleteRow.Name)
        : ReferenceEquals(column, TypeColumn) ? nameof(QuarantineDeleteRow.TypeText)
        : ReferenceEquals(column, LogonNameColumn) ? nameof(QuarantineDeleteRow.SamAccountName)
        : ReferenceEquals(column, NotedOnColumn) ? nameof(QuarantineDeleteRow.NotedOn)
        : ReferenceEquals(column, LastLogonColumn) ? nameof(QuarantineDeleteRow.LastLogon)
        : ReferenceEquals(column, ExactLastLogonColumn) ? nameof(QuarantineDeleteRow.ExactLastLogon)
        : ReferenceEquals(column, ChildrenColumn) ? nameof(QuarantineDeleteRow.ChildCount)
        : ReferenceEquals(column, ReasonsColumn) ? nameof(QuarantineDeleteRow.ReasonsText)
        : ReferenceEquals(column, LocationColumn) ? nameof(QuarantineDeleteRow.Path)
        : null;

    private void OnColumnHeaderClick(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is GridViewColumnHeader { Column: { } column })
        {
            Sort(column);
        }
    }

    private void OnRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Not the double-click of the box.
        if (e.ChangedButton != MouseButton.Left || e.OriginalSource is not DependencyObject source || IsInCheckBox(source))
        {
            return;
        }

        if ((sender as ListViewItem)?.DataContext is QuarantineDeleteRow row && ViewModel.PropertiesCommand.CanExecute(row))
        {
            ViewModel.PropertiesCommand.Execute(row);
            e.Handled = true;
        }
    }

    private static bool IsInCheckBox(DependencyObject element)
    {
        // Text inside a cell is no visual: its parent is logical.
        for (var current = element;
             current is not null and not ListViewItem;
             current = current is Visual or Visual3D ? VisualTreeHelper.GetParent(current) : LogicalTreeHelper.GetParent(current))
        {
            if (current is CheckBox)
            {
                return true;
            }
        }

        return false;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        FocusFields();
    }

    // The quarantine OU is what is missing at first; with it (remembered) "Find" is next.
    private void FocusFields()
    {
        if (ViewModel.QuarantineDn is null)
        {
            ChooseQuarantineButton.Focus();
        }
        else
        {
            FindButton.Focus();
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(QuarantineDeleteViewModel.Step))
        {
            // After the layout: the other step is shown only then.
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, FocusStep);
        }
    }

    private void FocusStep()
    {
        if (ViewModel.IsPreviewStep)
        {
            PreviewBody.ChangesTab.Focus();
        }
        else if (ViewModel.IsComplete)
        {
            AccountsList.Focus();
        }
        else if (ViewModel.CanEdit)
        {
            FocusFields();
        }
    }
}
