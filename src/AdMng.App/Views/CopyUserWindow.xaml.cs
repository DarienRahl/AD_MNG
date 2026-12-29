using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.CopyUser;

namespace AdMng.App.Views;

/// <summary>
/// "Copy user" (modal; docs/dev/p3-copy-user.md 7). The password boxes are handed to the view model as
/// <see cref="PasswordBoxInput"/> adapters and never bound; typing in one of them takes the place of a generated password.
/// Closing asks the view model (<see cref="Presentation.Dialogs.WindowViewModelBase.CanCloseAsync"/>, also for the title
/// bar button): a running execution, and a generated password that was never shown or copied.
/// </summary>
public partial class CopyUserWindow : Window, IDialogResultWindow
{
    private readonly WindowViewModelHost _host;

    public CopyUserWindow(CopyUserViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = viewModel;
        InitializeComponent();
        UiLanguage.ApplyTo(this);

        // Read only when the plan is made; never bound as strings.
        viewModel.PasswordInput = new PasswordBoxInput(PasswordBox);
        viewModel.ConfirmPasswordInput = new PasswordBoxInput(ConfirmPasswordBox);
        PasswordBox.PasswordChanged += OnPasswordTyped;
        ConfirmPasswordBox.PasswordChanged += OnPasswordTyped;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;

        _host = WindowViewModelHost.Attach(this, viewModel);
    }

    public CopyUserViewModel ViewModel { get; }

    public bool? Result => _host.Result;

    /// <summary>Completes when the template was read (tests).</summary>
    internal Task Initialization => _host.Initialization;

    protected override void OnClosed(EventArgs e)
    {
        PasswordBox.PasswordChanged -= OnPasswordTyped;
        ConfirmPasswordBox.PasswordChanged -= OnPasswordTyped;
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        ViewModel.PasswordInput = null;
        ViewModel.ConfirmPasswordInput = null;
        PasswordBox.Clear();
        ConfirmPasswordBox.Clear();
        base.OnClosed(e);
    }

    private void OnPasswordTyped(object sender, RoutedEventArgs e) => ViewModel.NotifyPasswordTyped();

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CopyUserViewModel.Step)
            || (e.PropertyName == nameof(CopyUserViewModel.IsTemplateLoaded) && ViewModel.IsTemplateLoaded))
        {
            // After the layout: the fields are enabled, or the other step is shown, only then.
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, FocusStep);
        }
    }

    private void FocusStep()
    {
        if (ViewModel.IsPreviewStep)
        {
            PreviewBody.ChangesTab.Focus();
        }
        else if (ViewModel.CanEdit)
        {
            GivenNameBox.Focus();
        }
    }
}
