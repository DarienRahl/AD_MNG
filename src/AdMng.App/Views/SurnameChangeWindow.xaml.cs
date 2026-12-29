using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.Wizards;

namespace AdMng.App.Views;

/// <summary>
/// "Surname change" (<see cref="SurnameChangeViewModel"/>, modal; docs/dev/p3-wizards.md 9). Closing asks the view model
/// (<see cref="Presentation.Dialogs.WindowViewModelBase.CanCloseAsync"/>, also for the title bar button): a running
/// execution is not left without a word.
/// </summary>
public partial class SurnameChangeWindow : Window, IDialogResultWindow
{
    private readonly WindowViewModelHost _host;

    public SurnameChangeWindow(SurnameChangeViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = viewModel;
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _host = WindowViewModelHost.Attach(this, viewModel);
    }

    public SurnameChangeViewModel ViewModel { get; }

    public bool? Result => _host.Result;

    /// <summary>Completes when the account was read (tests).</summary>
    internal Task Initialization => _host.Initialization;

    protected override void OnClosed(EventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        base.OnClosed(e);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SurnameChangeViewModel.Step)
            || (e.PropertyName == nameof(SurnameChangeViewModel.IsReady) && ViewModel.IsReady))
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
            NewSurnameBox.Focus();
        }
    }
}
