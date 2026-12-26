using System.Windows.Controls;
using System.Windows.Input;
using AdMng.Presentation.Pki.Certificates;

namespace AdMng.App.Views.Pki;

/// <summary>
/// <i>W folderze</i> (DataContext: <see cref="CertificatesFolderPageViewModel"/>). A double-click or Enter opens the folder with
/// the row's file selected; a row the view model selects is scrolled into view.
/// </summary>
public partial class CertificatesFolderView : UserControl, ICertificatesSearchView
{
    public CertificatesFolderView()
    {
        InitializeComponent();
    }

    bool ICertificatesSearchView.FocusSearch() => CertificateListView.FocusBox(FilterBox);

    private void OnRowDoubleClick(object sender, MouseButtonEventArgs e) =>
        CertificateListView.Open((DataContext as CertificatesFolderPageViewModel)?.OpenFolderCommand, e);

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => CertificateListView.BringSelectionIntoView((ListView)sender);
}
