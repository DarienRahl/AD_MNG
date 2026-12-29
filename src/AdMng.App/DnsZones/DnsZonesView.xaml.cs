using System.Windows.Controls;
using System.Windows.Input;
using AdMng.Presentation.DnsZones;

namespace AdMng.App.DnsZones;

/// <summary><i>Strefy DNS</i> (DataContext: <see cref="DnsZonesDocumentViewModel"/>).</summary>
public partial class DnsZonesView : UserControl
{
    public DnsZonesView()
    {
        InitializeComponent();
    }

    /// <summary>A double click on a zone opens its records (nothing for a forwarder, which has none).</summary>
    private void OnRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left
            && sender is ListViewItem { DataContext: DnsZoneRowViewModel row }
            && DataContext is DnsZonesDocumentViewModel document
            && document.OpenZoneCommand.CanExecute(row))
        {
            document.OpenZoneCommand.Execute(row);
            e.Handled = true;
        }
    }
}
