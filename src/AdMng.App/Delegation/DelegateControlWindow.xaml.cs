using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.Delegation;

namespace AdMng.App.Delegation;

/// <summary>
/// "Delegate Control…" (<see cref="DelegateControlViewModel"/>, modal; docs/dev/p6-delegation.md 8). Closing asks the view
/// model (<see cref="Presentation.Dialogs.WindowViewModelBase.CanCloseAsync"/>, also for the title bar button): a running
/// execution is not left without a word.
/// </summary>
public partial class DelegateControlWindow : Window, IDialogResultWindow
{
    private readonly WindowViewModelHost _host;

    public DelegateControlWindow(DelegateControlViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = viewModel;
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _host = WindowViewModelHost.Attach(this, viewModel);
    }

    public DelegateControlViewModel ViewModel { get; }

    public bool? Result => _host.Result;

    /// <summary>Completes when the container was read (tests).</summary>
    internal Task Initialization => _host.Initialization;

    protected override void OnClosed(EventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        base.OnClosed(e);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DelegateControlViewModel.Step)
            || (e.PropertyName == nameof(DelegateControlViewModel.IsReady) && ViewModel.IsReady))
        {
            // After the layout: the lists are enabled, or the other step is shown, only then.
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
            // The principals are what is missing when the window opens.
            AddPrincipalsButton.Focus();
        }
    }
}
