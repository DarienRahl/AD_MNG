using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using AdMng.Presentation.Pki.Certificates;

namespace AdMng.App.Views.Pki;

/// <summary>
/// <i>W bazie urzędu</i> (DataContext: <see cref="CertificatesCaDatabasePageViewModel"/>). The view hands the multi-selection of
/// the rows to the view model, opens the requester's account on a double-click or Enter, scrolls a row selected alone into view,
/// sorts the rows read by the submission or the end of the validity when their headers are clicked (ascending, descending, then
/// the CA's order again) and moves the keyboard to the reason of the revocation panel when it opens (Esc closes it).
/// </summary>
public partial class CertificatesCaDatabaseView : UserControl, ICertificatesSearchView
{
    public CertificatesCaDatabaseView()
    {
        InitializeComponent();
        Loaded += (_, _) => HandSelectionOver();
    }

    bool ICertificatesSearchView.FocusSearch() => CertificateListView.FocusBox(FilterBox);

    private CertificatesCaDatabasePageViewModel? ViewModel => DataContext as CertificatesCaDatabasePageViewModel;

    private void OnRowDoubleClick(object sender, MouseButtonEventArgs e) => CertificateListView.Open(ViewModel?.OpenAccountCommand, e);

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        CertificateListView.BringSelectionIntoView(RowsList);
        HandSelectionOver();
    }

    private void HandSelectionOver() => ViewModel?.SetSelection([.. RowsList.SelectedItems.OfType<CaRequestRowViewModel>()]);

    private void OnColumnHeaderClick(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is GridViewColumnHeader { Column: { } column })
        {
            Sort(column);
        }
    }

    /// <summary>
    /// Sorts the rows by <paramref name="column"/> (the submission or the end of the validity): ascending, then descending, then
    /// the CA's order again; another column does nothing.
    /// </summary>
    internal void Sort(GridViewColumn column)
    {
        var member = ReferenceEquals(column, SubmittedColumn) ? nameof(CaRequestRowViewModel.SubmittedWhen)
            : ReferenceEquals(column, ValidToColumn) ? nameof(CaRequestRowViewModel.NotAfter)
            : null;
        if (member is null || RowsList.ItemsSource is null)
        {
            return;
        }

        var view = CollectionViewSource.GetDefaultView(RowsList.ItemsSource);
        var current = view.SortDescriptions.Count == 1 && view.SortDescriptions[0].PropertyName == member
            ? view.SortDescriptions[0].Direction
            : (ListSortDirection?)null;
        view.SortDescriptions.Clear();
        SubmittedColumn.HeaderTemplate = null;
        ValidToColumn.HeaderTemplate = null;
        if (current == ListSortDirection.Descending)
        {
            return;
        }

        var direction = current == ListSortDirection.Ascending ? ListSortDirection.Descending : ListSortDirection.Ascending;
        view.SortDescriptions.Add(new SortDescription(member, direction));
        column.HeaderTemplate = (DataTemplate)Resources[direction == ListSortDirection.Ascending ? "AscendingHeader" : "DescendingHeader"];
    }

    private void OnRevocationVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            // After the panel's bindings filled it.
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (ReasonBox.IsVisible && ReasonBox.IsEnabled)
                {
                    ReasonBox.Focus();
                }
            });
        }
    }

    private void OnRevocationKeyDown(object sender, KeyEventArgs e)
    {
        // Esc closes an open list first (the combo box and the date picker handle it themselves).
        if (e.Key == Key.Escape && !ReasonBox.IsDropDownOpen && !EffectiveDatePicker.IsDropDownOpen
            && ViewModel?.CancelRevocationCommand is { } cancel && cancel.CanExecute(null))
        {
            cancel.Execute(null);
            e.Handled = true;
        }
    }
}
