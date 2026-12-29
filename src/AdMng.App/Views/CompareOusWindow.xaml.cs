using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.Comparison;

namespace AdMng.App.Views;

/// <summary>
/// "Compare OUs…" (<see cref="OuComparisonViewModel"/>; docs/dev/p4-compare.md 3): the objects of two containers of the
/// domain, read only. Modeless, one per launch, owned by this connection's main window and carrying this connection's
/// chrome. Double-click or Enter compares the two objects of a matched row, F5 compares the OUs again.
/// </summary>
public partial class CompareOusWindow : Window, IDialogResultWindow
{
    private readonly WindowViewModelLifecycle _lifecycle;

    public CompareOusWindow(OuComparisonViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        DataContext = viewModel;
        _lifecycle = new WindowViewModelLifecycle(this, viewModel);
        Loaded += (_, _) => (viewModel.BaseDnA is null ? ChooseAButton : ChooseBButton).Focus();
    }

    public OuComparisonViewModel ViewModel { get; }

    public bool? Result => _lifecycle.Result;

    /// <summary>Completes when the view model finished initializing (nothing is read before the operator asks).</summary>
    public Task Initialization => _lifecycle.Initialization;

    private void OnItemDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListViewItem { DataContext: OuComparisonRowViewModel row } && ViewModel.OpenPairCommand.CanExecute(row))
        {
            e.Handled = true;
            ViewModel.OpenPairCommand.Execute(row);
        }
    }
}
