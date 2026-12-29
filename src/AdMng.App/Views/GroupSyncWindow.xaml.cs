using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.GroupSync;

namespace AdMng.App.Views;

/// <summary>
/// "Synchronise group members" (<see cref="GroupSyncViewModel"/>, modal; docs/dev/p3-group-sync.md 11). Closing asks the view
/// model (<see cref="Presentation.Dialogs.WindowViewModelBase.CanCloseAsync"/>, also for the title bar button): a running
/// execution is not left without a word.
/// </summary>
public partial class GroupSyncWindow : Window, IDialogResultWindow
{
    private readonly WindowViewModelHost _host;

    public GroupSyncWindow(GroupSyncViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = viewModel;
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _host = WindowViewModelHost.Attach(this, viewModel);
        Loaded += OnLoaded;
    }

    public GroupSyncViewModel ViewModel { get; }

    public bool? Result => _host.Result;

    /// <summary>Completes when the group the window was opened for was read (tests).</summary>
    internal Task Initialization => _host.Initialization;

    protected override void OnClosed(EventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        base.OnClosed(e);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        FocusStep();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GroupSyncViewModel.Step))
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
        else if (ViewModel.IsComparisonStep)
        {
            ComparisonList.Focus();
        }
        else if (ViewModel.GroupDn is null)
        {
            PickGroupButton.Focus();
        }
        else if (ViewModel.IsListSource)
        {
            ListBody.ListText.Focus();
        }
        else
        {
            SourceBox.Focus();
        }
    }
}
