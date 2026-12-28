using System.Windows;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.Helpdesk;

namespace AdMng.App.Helpdesk;

/// <summary>
/// The password policies of the domain (<see cref="PasswordPoliciesViewModel"/>): the window only hosts the view model;
/// F5 reads again.
/// </summary>
public partial class PasswordPoliciesWindow : Window, IDialogResultWindow
{
    private readonly WindowViewModelLifecycle _lifecycle;

    public PasswordPoliciesWindow(PasswordPoliciesViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        DataContext = viewModel;
        _lifecycle = new WindowViewModelLifecycle(this, viewModel);
        Loaded += (_, _) => CloseButton.Focus();
    }

    public PasswordPoliciesViewModel ViewModel { get; }

    public bool? Result => _lifecycle.Result;

    /// <summary>Completes when the view model finished its first load.</summary>
    public Task Initialization => _lifecycle.Initialization;
}
