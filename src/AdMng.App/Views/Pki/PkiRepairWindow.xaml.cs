using System.Windows;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.Pki.Repair;

namespace AdMng.App.Views.Pki;

/// <summary>
/// The repair dialog of one finding about a certificate template (<see cref="PkiRepairViewModel"/>, modal;
/// docs/dev/p3-pki-remediation.md 5). The host runs the view model's read once the window is loaded, keeps the dialog result
/// and disposes the view model when the window closed; closing stops a read or a preparation (nothing was written).
/// </summary>
public partial class PkiRepairWindow : Window, IDialogResultWindow
{
    private readonly WindowViewModelHost _host;

    public PkiRepairWindow(PkiRepairViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = viewModel;
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        _host = WindowViewModelHost.Attach(this, viewModel);
    }

    public PkiRepairViewModel ViewModel { get; }

    public bool? Result => _host.Result;

    /// <summary>Completes when the permissions of the directory's object types were read (tests).</summary>
    internal Task Initialization => _host.Initialization;
}
