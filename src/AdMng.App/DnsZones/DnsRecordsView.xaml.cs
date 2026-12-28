using System.Windows;
using System.Windows.Controls;
using AdMng.App.GroupPolicy;
using AdMng.Presentation.DnsZones;

namespace AdMng.App.DnsZones;

/// <summary>The records of a DNS zone or of a record search (DataContext: <see cref="DnsRecordsDocumentViewModel"/>).</summary>
public partial class DnsRecordsView : UserControl
{
    public DnsRecordsView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    /// <summary>The zone column is for search results only: in one zone it would repeat the title on every row.</summary>
    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e) =>
        GroupPolicyUi.ShowColumn(RecordsGrid, ZoneColumn, e.NewValue is DnsRecordsDocumentViewModel { IsSearch: true }, 0);
}
