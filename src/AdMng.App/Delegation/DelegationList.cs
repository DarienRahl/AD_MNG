using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using AdMng.Presentation.Delegation;

namespace AdMng.App.Delegation;

/// <summary>
/// The list of the delegation review (docs/dev/p6-delegation.md 7): the rows as they are, or, when the view model gives
/// groups, the rows of the groups in the order of the groups with one header per principal (as the list of the Security tab).
/// </summary>
public static class DelegationList
{
    /// <summary>The rows of the list without grouping (<see cref="DelegationReviewViewModel.Rows"/>).</summary>
    public static readonly DependencyProperty RowsProperty = DependencyProperty.RegisterAttached(
        "Rows", typeof(IReadOnlyList<DelegationEntryRowViewModel>), typeof(DelegationList), new PropertyMetadata(null, OnChanged));

    /// <summary>The groups (<see cref="DelegationReviewViewModel.Groups"/>); empty when the list is not grouped.</summary>
    public static readonly DependencyProperty GroupsProperty = DependencyProperty.RegisterAttached(
        "Groups", typeof(IReadOnlyList<DelegationPrincipalGroup>), typeof(DelegationList), new PropertyMetadata(null, OnChanged));

    public static IReadOnlyList<DelegationEntryRowViewModel>? GetRows(DependencyObject element) =>
        (IReadOnlyList<DelegationEntryRowViewModel>?)element.GetValue(RowsProperty);

    public static void SetRows(DependencyObject element, IReadOnlyList<DelegationEntryRowViewModel>? value) =>
        element.SetValue(RowsProperty, value);

    public static IReadOnlyList<DelegationPrincipalGroup>? GetGroups(DependencyObject element) =>
        (IReadOnlyList<DelegationPrincipalGroup>?)element.GetValue(GroupsProperty);

    public static void SetGroups(DependencyObject element, IReadOnlyList<DelegationPrincipalGroup>? value) =>
        element.SetValue(GroupsProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ItemsControl list)
        {
            return;
        }

        if (GetGroups(list) is not { Count: > 0 } groups)
        {
            // The collection of the view model itself: it says its own changes while a read appends rows.
            list.ItemsSource = GetRows(list);
            return;
        }

        var groupOf = new Dictionary<object, DelegationPrincipalGroup>(ReferenceEqualityComparer.Instance);
        var rows = new List<DelegationEntryRowViewModel>();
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
    private sealed class ByGroup(IReadOnlyDictionary<object, DelegationPrincipalGroup> groupOf) : GroupDescription
    {
        public override object GroupNameFromItem(object item, int level, CultureInfo culture) => groupOf[item];
    }
}
