using System.Windows;
using System.Windows.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.DnsZones;

namespace AdMng.App.DnsZones;

/// <summary>Add or change one DNS record (modal, <see cref="DnsRecordEditorViewModel"/>).</summary>
public partial class DnsRecordEditorWindow : Window, IDialogResultWindow
{
    private readonly WindowViewModelHost _host;

    public DnsRecordEditorWindow(DnsRecordEditorViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = viewModel;
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        _host = WindowViewModelHost.Attach(this, viewModel);
        Loaded += OnLoadedFocus;
    }

    public DnsRecordEditorViewModel ViewModel { get; }

    public bool? Result => _host.Result;

    /// <summary>A new record starts with its name; a change (the name is fixed) with the first data field.</summary>
    private void OnLoadedFocus(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoadedFocus;
        var first = ViewModel.IsAdd ? NameBox : FirstDataBox();
        first.Focus();
        first.SelectAll();
    }

    private TextBox FirstDataBox() =>
        ViewModel.IsAddress ? AddressBox
        : ViewModel.IsMx ? PreferenceBox
        : ViewModel.IsSrv ? PriorityBox
        : ViewModel.HasTarget ? TargetBox
        : StringsBox;
}
