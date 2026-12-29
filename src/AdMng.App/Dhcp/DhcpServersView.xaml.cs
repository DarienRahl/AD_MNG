using System.Windows.Controls;
using System.Windows.Input;
using AdMng.Presentation.Dhcp;

namespace AdMng.App.Dhcp;

/// <summary><i>Serwery DHCP</i> (DataContext: <see cref="DhcpServersDocumentViewModel"/>).</summary>
public partial class DhcpServersView : UserControl
{
    public DhcpServersView()
    {
        InitializeComponent();
    }

    /// <summary>A double click on a server opens its tab (nothing for an entry without a usable name).</summary>
    private void OnRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left
            && sender is ListViewItem { DataContext: DhcpServerRowViewModel row }
            && DataContext is DhcpServersDocumentViewModel document
            && document.OpenServerCommand.CanExecute(row))
        {
            document.OpenServerCommand.Execute(row);
            e.Handled = true;
        }
    }
}
