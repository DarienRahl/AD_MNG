using System.Windows;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.Helpdesk;

namespace AdMng.App.Helpdesk;

/// <summary>
/// The search for a BitLocker recovery key by its ID (<see cref="BitLockerSearchViewModel"/>). The window hosts the view
/// model only; the key ID box takes the keyboard when the window opens and Enter runs the search.
/// </summary>
public partial class BitLockerSearchWindow : Window, IDialogResultWindow
{
    private readonly WindowViewModelLifecycle _lifecycle;

    public BitLockerSearchWindow(BitLockerSearchViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        DataContext = viewModel;
        _lifecycle = new WindowViewModelLifecycle(this, viewModel);
        Loaded += (_, _) => KeyIdBox.Focus();
    }

    public BitLockerSearchViewModel ViewModel { get; }

    public bool? Result => _lifecycle.Result;

    /// <summary>Completes when the view model finished loading (nothing to read: the operator searches).</summary>
    public Task Initialization => _lifecycle.Initialization;
}
