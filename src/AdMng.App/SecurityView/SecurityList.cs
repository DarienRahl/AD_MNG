using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using AdMng.Presentation.SecurityView;

namespace AdMng.App.SecurityView;

/// <summary>
/// The list of the Security tab (docs/dev/p5-security-view.md): the entries as they are, or, when the view model gives
/// groups, the rows of the groups in the order of the groups with one header per principal.
/// </summary>
public static class SecurityList
{
    /// <summary>The entries of the list without grouping (<see cref="SecurityPageViewModel.Rows"/>).</summary>
    public static readonly DependencyProperty RowsProperty = DependencyProperty.RegisterAttached(
        "Rows", typeof(IReadOnlyList<PermissionEntryRowViewModel>), typeof(SecurityList), new PropertyMetadata(null, OnChanged));

    /// <summary>The groups (<see cref="SecurityPageViewModel.Groups"/>); empty when the list is not grouped.</summary>
    public static readonly DependencyProperty GroupsProperty = DependencyProperty.RegisterAttached(
        "Groups", typeof(IReadOnlyList<PrincipalGroupViewModel>), typeof(SecurityList), new PropertyMetadata(null, OnChanged));

    public static IReadOnlyList<PermissionEntryRowViewModel>? GetRows(DependencyObject element) =>
        (IReadOnlyList<PermissionEntryRowViewModel>?)element.GetValue(RowsProperty);

    public static void SetRows(DependencyObject element, IReadOnlyList<PermissionEntryRowViewModel>? value) =>
        element.SetValue(RowsProperty, value);

    public static IReadOnlyList<PrincipalGroupViewModel>? GetGroups(DependencyObject element) =>
        (IReadOnlyList<PrincipalGroupViewModel>?)element.GetValue(GroupsProperty);

    public static void SetGroups(DependencyObject element, IReadOnlyList<PrincipalGroupViewModel>? value) =>
        element.SetValue(GroupsProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ItemsControl list)
        {
            return;
        }

        if (GetGroups(list) is not { Count: > 0 } groups)
        {
            list.ItemsSource = GetRows(list);
            return;
        }

        var groupOf = new Dictionary<object, PrincipalGroupViewModel>(ReferenceEqualityComparer.Instance);
        var rows = new List<PermissionEntryRowViewModel>();
        foreach (var group in groups)
        {
            foreach (var row in group.Rows)
            {
                groupOf[row] = group;
                rows.Add(row);
            }
        }

        var view = new ListCollectionView(rows);
        view.GroupDescriptions.Add(new ByGroup(groupOf));
        list.ItemsSource = view;
    }

    /// <summary>The group of a row is the view model's group of its principal: the header binds to it.</summary>
    private sealed class ByGroup(IReadOnlyDictionary<object, PrincipalGroupViewModel> groupOf) : GroupDescription
    {
        public override object GroupNameFromItem(object item, int level, CultureInfo culture) => groupOf[item];
    }
}
