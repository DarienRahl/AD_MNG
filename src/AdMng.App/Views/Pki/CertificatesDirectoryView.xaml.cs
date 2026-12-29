using System.Windows.Controls;
using System.Windows.Input;
using AdMng.Presentation.Pki.Certificates;

namespace AdMng.App.Views.Pki;

/// <summary>
/// <i>W katalogu</i> (DataContext: <see cref="CertificatesDirectoryPageViewModel"/>). A double-click or Enter opens the row's
/// account; a row the view model selects (a link of <i>Kontrole</i>) is scrolled into view.
/// </summary>
public partial class CertificatesDirectoryView : UserControl, ICertificatesSearchView
{
    public CertificatesDirectoryView()
    {
        InitializeComponent();
    }

    bool ICertificatesSearchView.FocusSearch() => CertificateListView.FocusBox(FilterBox);

    private void OnRowDoubleClick(object sender, MouseButtonEventArgs e) =>
        CertificateListView.Open((DataContext as CertificatesDirectoryPageViewModel)?.OpenAccountCommand, e);

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => CertificateListView.BringSelectionIntoView((ListView)sender);
}
