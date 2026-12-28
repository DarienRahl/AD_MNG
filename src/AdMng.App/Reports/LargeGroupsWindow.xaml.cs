using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.Reports;

namespace AdMng.App.Reports;

/// <summary>
/// The large groups report (<see cref="LargeGroupsViewModel"/>; docs/dev/p4-reports.md 3.1 and 5). Modeless, one per
/// connection window. The list's multi-selection goes to the view model; double-click or Enter opens the properties of a
/// group, F5 reads again.
/// </summary>
public partial class LargeGroupsWindow : Window, IDialogResultWindow
{
    private readonly WindowViewModelLifecycle _lifecycle;

    public LargeGroupsWindow(LargeGroupsViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        DataContext = viewModel;
        viewModel.SelectedItems = GroupList.SelectedItems;
        _lifecycle = new WindowViewModelLifecycle(this, viewModel);
        Loaded += (_, _) => ReadButton.Focus();
    }

    public LargeGroupsViewModel ViewModel { get; }

    public bool? Result => _lifecycle.Result;

    /// <summary>Completes when the view model finished initializing (nothing is read before the operator asks).</summary>
    public Task Initialization => _lifecycle.Initialization;

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => ViewModel.NotifySelectionChanged();

    private void OnItemDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListViewItem { DataContext: LargeGroupRowViewModel row } && ViewModel.PropertiesCommand.CanExecute(row))
        {
            e.Handled = true;
            ViewModel.PropertiesCommand.Execute(row);
        }
    }
}
