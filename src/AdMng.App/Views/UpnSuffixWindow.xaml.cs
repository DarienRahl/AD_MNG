using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.Wizards;

namespace AdMng.App.Views;

/// <summary>
/// "UPN suffix change" (<see cref="UpnSuffixViewModel"/>, modal; docs/dev/p3-wizards.md 9). Closing asks the view model
/// (<see cref="Presentation.Dialogs.WindowViewModelBase.CanCloseAsync"/>, also for the title bar button): a running
/// execution is not left without a word.
/// </summary>
public partial class UpnSuffixWindow : Window, IDialogResultWindow
{
    private readonly WindowViewModelHost _host;

    public UpnSuffixWindow(UpnSuffixViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = viewModel;
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _host = WindowViewModelHost.Attach(this, viewModel);
        Loaded += OnLoaded;
    }

    public UpnSuffixViewModel ViewModel { get; }

    public bool? Result => _host.Result;

    /// <summary>Completes when the accounts and the forest's suffixes were read (tests).</summary>
    internal Task Initialization => _host.Initialization;

    protected override void OnClosed(EventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        base.OnClosed(e);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;

        // The new suffix is what is missing when the window opens.
        NewSuffixBox.Focus();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(UpnSuffixViewModel.Step))
        {
            // After the layout: the other step is shown only then.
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
            NewSuffixBox.Focus();
        }
    }
}
