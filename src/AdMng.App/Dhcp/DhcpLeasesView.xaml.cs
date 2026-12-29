using System.Windows;
using System.Windows.Controls;
using AdMng.App.GroupPolicy;
using AdMng.Presentation.Dhcp;

namespace AdMng.App.Dhcp;

/// <summary>The leases of a DHCP scope or of a lease search (DataContext: <see cref="DhcpLeasesDocumentViewModel"/>).</summary>
public partial class DhcpLeasesView : UserControl
{
    public DhcpLeasesView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    /// <summary>The scope column is for a search only: in one scope it would repeat the heading on every row.</summary>
    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e) =>
        GroupPolicyUi.ShowColumn(LeasesGrid, ScopeColumn, e.NewValue is DhcpLeasesDocumentViewModel { IsSearch: true }, 0);
}
