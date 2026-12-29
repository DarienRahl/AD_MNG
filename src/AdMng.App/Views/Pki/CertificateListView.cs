using System.Windows.Controls;
using System.Windows.Input;

namespace AdMng.App.Views.Pki;

/// <summary>What the list views of the <i>Certyfikaty</i> window do alike: the search box, a double-click, the selection.</summary>
internal static class CertificateListView
{
    /// <summary>Moves the keyboard to the page's search box and selects its text.</summary>
    public static bool FocusBox(TextBox box)
    {
        var focused = box.Focus();
        box.SelectAll();
        return focused;
    }

    /// <summary>A double-click of the left button runs the row's command.</summary>
    public static void Open(ICommand? command, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && command is not null && command.CanExecute(null))
        {
            command.Execute(null);
            e.Handled = true;
        }
    }

    /// <summary>
    /// A row selected alone – also one the view model selected, a link from another page – is scrolled into view. While a
    /// multi-selection grows the list stays where the operator is.
    /// </summary>
    public static void BringSelectionIntoView(ListBox list)
    {
        if (list.SelectedItems.Count == 1 && list.SelectedItem is { } item)
        {
            list.ScrollIntoView(item);
        }
    }
}
