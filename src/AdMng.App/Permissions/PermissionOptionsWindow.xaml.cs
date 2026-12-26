using System.Windows;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.Permissions;

namespace AdMng.App.Permissions;

/// <summary>
/// The permission options of the selected objects (<see cref="PermissionOptionsViewModel"/>, docs/dev/p5-acl.md). The
/// window hosts the view model only; the read starts when it is loaded.
/// </summary>
public partial class PermissionOptionsWindow : Window, IDialogResultWindow
{
    private readonly WindowViewModelLifecycle _lifecycle;

    public PermissionOptionsWindow(PermissionOptionsViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        DataContext = viewModel;
        _lifecycle = new WindowViewModelLifecycle(this, viewModel);
    }

    public PermissionOptionsViewModel ViewModel { get; }

    public bool? Result => _lifecycle.Result;

    /// <summary>Completes when the view model read the objects (tests).</summary>
    public Task Initialization => _lifecycle.Initialization;
}
