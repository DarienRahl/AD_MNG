using System.Windows.Controls;
using System.Windows.Input;
using AdMng.Presentation.Pki.Certificates;

namespace AdMng.App.Views.Pki;

/// <summary>
/// <i>Kontrole</i> (DataContext: <see cref="CertificatesChecksPageViewModel"/>). A double-click or Enter goes to the row's page.
/// </summary>
public partial class CertificatesChecksView : UserControl, ICertificatesSearchView
{
    public CertificatesChecksView()
    {
        InitializeComponent();
    }

    bool ICertificatesSearchView.FocusSearch() => CertificateListView.FocusBox(FilterBox);

    private void OnRowDoubleClick(object sender, MouseButtonEventArgs e) =>
        CertificateListView.Open((DataContext as CertificatesChecksPageViewModel)?.GoToCommand, e);

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => CertificateListView.BringSelectionIntoView((ListView)sender);
}
