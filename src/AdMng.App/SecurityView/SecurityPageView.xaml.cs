using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AdMng.App.SecurityView;

/// <summary>
/// The Security tab of a property sheet. The page lives in its view model; code-behind only moves the keyboard from the
/// filter box to the list and decides when the page scrolls.
/// </summary>
public partial class SecurityPageView : UserControl
{
    public SecurityPageView()
    {
        InitializeComponent();
        foreach (FrameworkElement part in SecurityLayout.Children)
        {
            if (Grid.GetRow(part) != Grid.GetRow(SecurityListArea))
            {
                part.SizeChanged += OnPartSizeChanged;
            }
        }
    }

    /// <summary>
    /// The page is as high as the sheet allows and the list takes what the other parts leave. It is never lower than those
    /// parts with a list of its minimum height, so on a low sheet (its minimum height is 460) the page scrolls instead of
    /// cutting off the list and the export button. The list keeps a bounded height, so it stays virtualized.
    /// </summary>
    private void OnPartSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var listRow = Grid.GetRow(SecurityListArea);
        var height = SecurityPage.Padding.Top + SecurityPage.Padding.Bottom + SecurityLayout.RowDefinitions[listRow].MinHeight;
        foreach (FrameworkElement part in SecurityLayout.Children)
        {
            if (Grid.GetRow(part) != listRow)
            {
                height += part.ActualHeight + part.Margin.Top + part.Margin.Bottom;
            }
        }

        SecurityPage.MinHeight = height;
    }

    /// <summary>
    /// The filter applies while typing; Enter moves to the filtered list instead of pressing the sheet's OK button (which
    /// would apply the pending changes and close the sheet).
    /// </summary>
    private void OnFilterKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None)
        {
            return;
        }

        e.Handled = true;

        // The selected row, else the first one shown - with grouping the rows are inside the groups of the list.
        var row = SecurityEntries.SelectedItem is { } selected
            ? SecurityEntries.ItemContainerGenerator.ContainerFromItem(selected) as ListViewItem
            : null;
        row ??= FirstRow(SecurityEntries);
        if (row is null)
        {
            SecurityEntries.Focus();
        }
        else
        {
            row.Focus();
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
