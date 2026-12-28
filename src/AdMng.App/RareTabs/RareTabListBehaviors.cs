using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using AdMng.Presentation.PropertySheets;

namespace AdMng.App.RareTabs;

/// <summary>
/// What the templates of <c>RareTabTemplates.xaml</c> cannot say in XAML: a merged dictionary has no code-behind, so what a
/// window would wire with event handlers is an attached property here (docs/dev/p6-aduc-tabs.md 5).
/// </summary>
public static class RowDoubleClick
{
    /// <summary>The command of a double click on a row of a list; its parameter is the row.</summary>
    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached(
        "Command", typeof(ICommand), typeof(RowDoubleClick), new PropertyMetadata(null, OnCommandChanged));

    public static ICommand? GetCommand(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (ICommand?)element.GetValue(CommandProperty);
    }

    public static void SetCommand(DependencyObject element, ICommand? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(CommandProperty, value);
    }

    private static void OnCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ItemsControl list)
        {
            return;
        }

        list.MouseDoubleClick -= OnDoubleClick;
        if (e.NewValue is not null)
        {
            list.MouseDoubleClick += OnDoubleClick;
        }
    }

    // A double click on the column headers, the scroll bar or the empty part of the list has no row and does nothing.
    private static void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left
            && sender is ItemsControl list
            && e.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement(list, source) is FrameworkElement { DataContext: { } row }
            && GetCommand(list) is { } command
            && command.CanExecute(row))
        {
            command.Execute(row);
            e.Handled = true;
        }
    }
}

/// <summary>
/// The selection of the list of revealed accounts, which <see cref="ListView"/> does not bind: the page takes the selected
/// rows for <i>Copy name</i> (as the membership lists of the sheet do in code-behind).
/// </summary>
public static class RevealedListSelection
{
    public static readonly DependencyProperty PageProperty = DependencyProperty.RegisterAttached(
        "Page", typeof(PasswordReplicationPageViewModel), typeof(RevealedListSelection), new PropertyMetadata(null, OnPageChanged));

    public static PasswordReplicationPageViewModel? GetPage(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (PasswordReplicationPageViewModel?)element.GetValue(PageProperty);
    }

    public static void SetPage(DependencyObject element, PasswordReplicationPageViewModel? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(PageProperty, value);
    }

    private static void OnPageChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ListBox list)
        {
            return;
        }

        list.SelectionChanged -= OnSelectionChanged;
        list.Loaded -= OnLoaded;
        list.Unloaded -= OnUnloaded;
        Release(list, e.OldValue as PasswordReplicationPageViewModel);
        if (e.NewValue is PasswordReplicationPageViewModel page)
        {
            page.SelectedRevealedItems = list.SelectedItems;
            list.SelectionChanged += OnSelectionChanged;
            list.Loaded += OnLoaded;
            list.Unloaded += OnUnloaded;
        }
    }

    private static void Release(ListBox list, PasswordReplicationPageViewModel? page)
    {
        if (page is not null && ReferenceEquals(page.SelectedRevealedItems, list.SelectedItems))
        {
            page.SelectedRevealedItems = null;
        }
    }

    private static void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ListBox list && GetPage(list) is { } page)
        {
            page.SelectedRevealedItems = list.SelectedItems;
        }
    }

    private static void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (sender is ListBox list)
        {
            Release(list, GetPage(list));
        }
    }

    private static void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is Selector list)
        {
            GetPage(list)?.NotifyRevealedSelectionChanged();
        }

        // The selection of the list is none of the enclosing tab controls' business.
        e.Handled = true;
    }
}
