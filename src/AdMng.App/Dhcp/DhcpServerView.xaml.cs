using System.Windows.Controls;
using System.Windows.Input;
using AdMng.Presentation.Dhcp;

namespace AdMng.App.Dhcp;

/// <summary>One DHCP server (DataContext: <see cref="DhcpServerDocumentViewModel"/>).</summary>
public partial class DhcpServerView : UserControl
{
    public DhcpServerView()
    {
        InitializeComponent();
    }

    /// <summary>A double click on a scope shows its leases.</summary>
    private void OnScopeDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left
            && sender is ListViewItem { DataContext: DhcpScopeRowViewModel row }
            && DataContext is DhcpServerDocumentViewModel document
            && document.ShowLeasesCommand.CanExecute(row))
        {
            document.ShowLeasesCommand.Execute(row);
            e.Handled = true;
        }
    }
}
