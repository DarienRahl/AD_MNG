using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.Delegation;

namespace AdMng.App.Delegation;

/// <summary>
/// The delegation review (<see cref="DelegationReviewViewModel"/>; docs/dev/p6-delegation.md 4 and 8). Modeless, one per
/// connection window. F5 reads again, Space on a row chooses it for removal, Enter in the filter box goes to the list.
/// </summary>
public partial class DelegationReviewWindow : Window, IDialogResultWindow
{
    private readonly WindowViewModelLifecycle _lifecycle;

    public DelegationReviewWindow(DelegationReviewViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        DataContext = viewModel;
        _lifecycle = new WindowViewModelLifecycle(this, viewModel);
        Loaded += (_, _) => ReviewButton.Focus();
    }

    public DelegationReviewViewModel ViewModel { get; }

    public bool? Result => _lifecycle.Result;

    /// <summary>Completes when the view model finished initializing (nothing is read before the operator asks).</summary>
    public Task Initialization => _lifecycle.Initialization;

    /// <summary>Space on a focused row ticks or clears its box; the box of a row that cannot be removed stays clear.</summary>
    private void OnEntriesKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.None
            && e.OriginalSource is ListViewItem { DataContext: DelegationEntryRowViewModel { CanSelect: true } row })
        {
            e.Handled = true;
            row.IsSelected = !row.IsSelected;
        }
    }

    /// <summary>The filter applies while typing; Enter moves to the filtered list.</summary>
    private void OnFilterKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None)
        {
            return;
        }

        e.Handled = true;

        // The first row shown: with grouping the rows are inside the groups of the list.
        if (FirstRow(EntriesList) is { } row)
        {
            row.Focus();
        }
        else
        {
            EntriesList.Focus();
        }
    }

    private static ListViewItem? FirstRow(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ListViewItem { IsVisible: true } row)
            {
                return row;
            }

            if (FirstRow(child) is { } nested)
            {
                return nested;
            }
        }

        return null;
    }
}
