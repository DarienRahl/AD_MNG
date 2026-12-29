using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.Reports;

namespace AdMng.App.Reports;

/// <summary>
/// The object counts per OU report (<see cref="ContainerCountsViewModel"/>; docs/dev/p4-reports.md 3.2 and 5). Modeless, one
/// per connection window. Double-click or Enter shows a container in the tree of the main window, F5 counts again.
/// </summary>
public partial class ContainerCountsWindow : Window, IDialogResultWindow
{
    private readonly WindowViewModelLifecycle _lifecycle;

    public ContainerCountsWindow(ContainerCountsViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        DataContext = viewModel;
        _lifecycle = new WindowViewModelLifecycle(this, viewModel);
        Loaded += (_, _) => ReadButton.Focus();
    }

    public ContainerCountsViewModel ViewModel { get; }

    public bool? Result => _lifecycle.Result;

    /// <summary>Completes when the view model finished initializing (nothing is read before the operator asks).</summary>
    public Task Initialization => _lifecycle.Initialization;

    private void OnItemDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListViewItem { DataContext: ContainerCountRowViewModel row } && ViewModel.ShowInTreeCommand.CanExecute(row))
        {
            e.Handled = true;
            ViewModel.ShowInTreeCommand.Execute(row);
        }
    }
}
