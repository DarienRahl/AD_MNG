using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Navigation;
using AdMng.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests;

/// <summary>Navigation track of phase 1: well-known container badges in the tree and the virtual (VLV) object list.</summary>
[Collection(UiTestCollection.Name)]
public sealed class NavigationTrackTests
{
    [Fact]
    public Task Tree_MarksTheWellKnownContainers_WithABadgeAndTooltip() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync("pl");
        await context.ConnectAsync();
        var window = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(window);
        await window.Shell.InitializeAsync();
        await UiTestSupport.WaitForIdleAsync();

        var domain = window.Shell.Tree.DomainNode!;
        var users = domain.Children.OfType<ContainerNodeViewModel>().Single(c => c.Name == "Users");
        var company = domain.Children.OfType<ContainerNodeViewModel>().First(c => c.WellKnown is null && c.Kind == Core.Model.ObjectKind.OrganizationalUnit);
        Assert.Equal(WellKnownContainer.Users, users.WellKnown);
        await UiWait.UntilAsync(() => Badge(window, users) is not null, "badge of CN=Users realized");

        var badge = Badge(window, users)!;
        Assert.Equal(Visibility.Visible, badge.Visibility);
        Assert.Equal("Domyślny kontener nowych użytkowników i grup", System.Windows.Automation.AutomationProperties.GetName(badge));
        Assert.StartsWith("Domyślny kontener nowych użytkowników i grup", Assert.IsType<string>(((FrameworkElement)badge.Parent).ToolTip), StringComparison.Ordinal);
        Assert.Equal(Visibility.Collapsed, Badge(window, company)?.Visibility ?? Visibility.Collapsed);

        // Keyboard and screen reader users get the role from the focused tree item itself (the tooltip is mouse-only).
        var item = UiWait.Descendants<TreeViewItem>(window.NavigationTree).First(i => ReferenceEquals(i.DataContext, users));
        Assert.StartsWith("Domyślny kontener nowych użytkowników i grup", System.Windows.Automation.AutomationProperties.GetHelpText(item), StringComparison.Ordinal);
        var plain = UiWait.Descendants<TreeViewItem>(window.NavigationTree).First(i => ReferenceEquals(i.DataContext, window.Shell.Tree.ViewsNode));
        Assert.Equal(string.Empty, System.Windows.Automation.AutomationProperties.GetHelpText(plain));
        context.AssertHealthy();
    });

    [Fact]
    public Task ObjectList_VeryLargeContainer_IsAVirtualList_WithoutBindingErrors() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync("pl");
        var ou = context.Directory.AddOu("Masowe");
        for (var i = 0; i < 300; i++)
        {
            context.Directory.AddUser("Użytkownik", $"Numer{i:000}", ou);
        }

        await context.ConnectAsync();
        var window = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(window);
        await window.Shell.InitializeAsync();
        var document = window.Shell.SelectedDocument!;
        document.VirtualThreshold = 100;
        document.VirtualPageSize = 50;
        await window.Shell.NavigateAsync(ListLocation.ForContainer(ou));
        await UiTestSupport.WaitForIdleAsync();

        Assert.True(document.IsVirtual);
        var list = window.SelectedListView!.ListControl;
        Assert.Same(document.VirtualRows, list.ItemsSource);
        Assert.Equal(300, list.Items.Count);
        Assert.False(list.IsTextSearchEnabled);
        Assert.Equal(Visibility.Visible, window.VirtualListBadge.Visibility);
        Assert.Equal("Lista wirtualna (VLV)", System.Windows.Automation.AutomationProperties.GetName(window.VirtualListBadge));
        Assert.StartsWith("Bardzo duży kontener", System.Windows.Automation.AutomationProperties.GetHelpText(window.VirtualListBadge), StringComparison.Ordinal);
        Assert.Contains("lista wirtualna (VLV)", window.Shell.StatusText, StringComparison.Ordinal);

        // Scrolling to the end reads the last page: its placeholders are replaced in place.
        list.ScrollIntoView(list.Items[299]);
        await UiWait.UntilAsync(() => document.VirtualRows!.GetLoaded(299) is not null, "last page read");
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal("Użytkownik Numer299", document.VirtualRows!.GetLoaded(299)!.Name);

        // Type-to-find seeks on the server and selects the row.
        Assert.True(await document.FindByPrefixAsync("Użytkownik Numer15"));
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal("Użytkownik Numer150", document.SelectedItem?.Name);
        Assert.Same(document.SelectedItem, list.SelectedItem);

        // Another container: the normal list again, the badge disappears.
        await window.Shell.NavigateAsync(ListLocation.ForContainer(context.Company.ItOu));
        await UiTestSupport.WaitForIdleAsync();
        Assert.Same(document.Items, list.ItemsSource);
        Assert.True(list.IsTextSearchEnabled);
        Assert.Equal(Visibility.Collapsed, window.VirtualListBadge.Visibility);
        context.AssertHealthy();
    });

    /// <summary>
    /// The owner's report on 1.0.0: a very large container on a domain controller whose VLV numbers are estimates (Active
    /// Directory documents the target position and the content count as such; Samba answers exactly) - the quick
    /// search's locate of a person near the end selects the person in the real ListView, the reads and Resets stop, and
    /// no realized row stays "Ładowanie…" (WPF's collection view reads item 0 again after every Reset). Also with a row
    /// selected before (someone else found earlier): after each Reset the ListView's selector reads the items from 0
    /// until it finds the selected row - through the whole list when its page was dropped, which queues the last pages.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ObjectList_VeryLargeContainer_OnAnEstimatingDc_LocateSelectsTheObject_AndTheRowsSettle(bool rowSelected) => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync("pl");
        var ou = context.Directory.AddOu("Masowe");
        var users = new List<string>();
        for (var i = 0; i < 300; i++)
        {
            users.Add(context.Directory.AddUser("Użytkownik", $"Numer{i:000}", ou));
        }

        // Positions reported one higher from row 60 on, windows asked from row 150 on starting two entries later, and a
        // content count one higher from row 200 on.
        context.Directory.Session.VirtualListDc = new VirtualListDcModel
        {
            ReportedPosition = (_, start, _) => start >= 60 ? start + 1 : start,
            Positioning = VirtualListDcModel.ShiftedFrom(150, 2),
            ContentCount = (_, start, total) => start >= 200 ? total + 1 : total,
        };
        await context.ConnectAsync();
        var window = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(window);
        await window.Shell.InitializeAsync();
        var document = window.Shell.SelectedDocument!;
        document.VirtualThreshold = 100;
        document.VirtualPageSize = 50;
        await window.Shell.NavigateAsync(ListLocation.ForContainer(ou));
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(document.IsVirtual);
        var list = window.SelectedListView!.ListControl;
        var rows = document.VirtualRows!;
        Assert.Same(rows, list.ItemsSource);
        if (rowSelected)
        {
            list.SelectedItem = rows[5];
            await UiTestSupport.WaitForIdleAsync();
            Assert.Same(rows[5], document.SelectedItem);
        }

        var resets = 0;
        rows.CollectionChanged += (_, e) => resets += e.Action == NotifyCollectionChangedAction.Reset ? 1 : 0;
        int VirtualListReads() => context.Directory.Session.Operations.Count(o => o.Kind == FakeOperationKind.VirtualListPage);
        var before = VirtualListReads();

        // The suggestion of the quick search with the container already shown (OpenSuggestion -> LocateAsync).
        var target = users[275];
        await window.Shell.LocateAsync(target);
        await UiWait.UntilAsync(
            () => list.SelectedItem is ObjectRowViewModel { IsPlaceholder: false } row && DistinguishedName.AreEqual(row.Dn, target),
            "the located object selected in the ListView");
        await UiTestSupport.WaitForIdleAsync();

        // A seek and a few pages, never one request per row. Two Resets are expected: the seek's count (301) taken for a
        // change while the list still trusts the DC, and the end of the list shown by the window asked at 250 (it starts
        // at 252 and holds 48 rows: 298) - one more is allowed (the order in which the list notices the estimates). With
        // a row selected, each Reset's selector walk queues up to MaxPendingPages pages at the end of the list.
        var settled = (Reads: VirtualListReads(), Resets: resets);
        Assert.InRange(settled.Resets, 0, 3);
        Assert.InRange(settled.Reads - before, 1, 12 + (rowSelected ? settled.Resets * VirtualRowList.MaxPendingPages : 0));
        Assert.True(rows.ServerEstimates);
        Assert.True(rows.WindowsShowEstimates);

        // Nothing keeps reading or resetting.
        await Task.Delay(1000);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(settled, (VirtualListReads(), resets));
        Assert.Same(rows, list.ItemsSource);
        Assert.Same(document.SelectedItem, list.SelectedItem);
        Assert.True(DistinguishedName.AreEqual(document.SelectedItem!.Dn, target));

        // The realized rows are objects, the located one among them; none shows the placeholder.
        var items = UiWait.Descendants<ListViewItem>(list).Where(i => i.IsVisible).ToList();
        Assert.NotEmpty(items);
        Assert.Contains(items, i => ReferenceEquals(i.DataContext, document.SelectedItem));
        Assert.All(items, i => Assert.False(Assert.IsType<ObjectRowViewModel>(i.DataContext).IsPlaceholder));
        Assert.DoesNotContain(items.SelectMany(UiWait.Descendants<TextBlock>), t => t.Text == "Ładowanie…");
        context.AssertHealthy();
    });

    private static TextBlock? Badge(MainWindow window, ContainerNodeViewModel node) =>
        UiWait.Descendants<TextBlock>(window.NavigationTree)
            .FirstOrDefault(t => t.Name == "WellKnownBadge" && ReferenceEquals(t.DataContext, node));
}
