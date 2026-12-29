using System.Windows;
using System.Windows.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.PasteList;

namespace AdMng.App.Views;

/// <summary>
/// The basket of objects (<see cref="BasketViewModel"/>; docs/dev/p3-paste-list.md 6): the objects of the connection window,
/// removed or cleared here and handed to the other windows. Modeless, one per connection window. The list's multi-selection
/// goes to the view model; Delete removes the selection.
/// </summary>
public partial class BasketWindow : Window, IDialogResultWindow
{
    private readonly WindowViewModelLifecycle _lifecycle;

    public BasketWindow(BasketViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        DataContext = viewModel;
        viewModel.SelectedItems = ItemsList.SelectedItems;
        _lifecycle = new WindowViewModelLifecycle(this, viewModel);
        Loaded += (_, _) => ItemsList.Focus();
    }

    public BasketViewModel ViewModel { get; }

    public bool? Result => _lifecycle.Result;

    /// <summary>Completes when the view model finished loading (the basket is already in memory).</summary>
    public Task Initialization => _lifecycle.Initialization;

    private void OnItemsSelectionChanged(object sender, SelectionChangedEventArgs e) => ViewModel.NotifySelectionChanged();

    /// <summary>The "Copy as" button opens its menu below itself (also with Enter / Space).</summary>
    private void OnCopyButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: { } menu } button)
        {
            menu.PlacementTarget = button;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        }
    }
}
