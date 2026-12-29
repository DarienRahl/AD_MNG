using AdMng.Presentation.Lists;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Tests.TestDoubles;
using AdMng.Presentation.Views;
using static AdMng.Presentation.Tests.TestDoubles.TestDirectory;

namespace AdMng.Presentation.Tests.Lists;

/// <summary>
/// N5 of the settings renewal (docs/dev/v5-settings.md): the Expiring chip, the built-in view of expiring accounts and the
/// card lookup's pill follow <see cref="AppSettings.ExpiringDays"/>; a change reaches open windows at once (D20).
/// </summary>
public class ExpiringDaysSettingTests
{
    [Fact]
    public void QuickFilterDays_Default_IsWhatNewSettingsHold()
    {
        Assert.Equal(QuickFilterDays.Default, QuickFilterDays.From(new AppSettings()));
        Assert.Equal(new QuickFilterDays(90, 30), QuickFilterDays.Default);
        Assert.Equal(new QuickFilterDays(45, 14), QuickFilterDays.From(new AppSettings { InactiveDays = 45, ExpiringDays = 14 }));
    }

    [Fact]
    public async Task ExpiringChip_ShowsTheChosenDays()
    {
        var harness = await TestHarness.ConnectedAsync();
        await harness.Settings.UpdateAsync(s => s.ExpiringDays = 14, TestContext.Current.CancellationToken);
        var list = await harness.OpenContainerAsync(It);
        var chip = list.FilterChips.Single(c => c.Kind == QuickFilterKind.Expiring);
        Assert.Equal("Expiring in 14 days", chip.Title);

        chip.IsActive = true;
        await list.CurrentLoad;

        Assert.Contains(Limit(14), list.LastSearch!.Filter, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangedExpiringDays_WhileTheChipIsActive_RetitleAndReload()
    {
        var harness = await TestHarness.ConnectedAsync();
        var list = await harness.OpenContainerAsync(It);
        var chip = list.FilterChips.Single(c => c.Kind == QuickFilterKind.Expiring);
        Assert.Equal("Expiring in 30 days", chip.Title);
        chip.IsActive = true;
        await list.CurrentLoad;
        Assert.Contains(Limit(30), list.LastSearch!.Filter, StringComparison.Ordinal);
        var searches = harness.Directory.Searches.Count;

        await harness.Settings.UpdateAsync(s => s.ExpiringDays = 60, TestContext.Current.CancellationToken);
        await list.CurrentLoad;

        Assert.Equal("Expiring in 60 days", chip.Title);
        Assert.Contains(Limit(60), list.LastSearch!.Filter, StringComparison.Ordinal);
        Assert.Equal(searches + 1, harness.Directory.Searches.Count);
    }

    [Fact]
    public async Task ChangedExpiringDays_WithTheChipOff_OnlyRetitleIt()
    {
        var harness = await TestHarness.ConnectedAsync();
        var list = await harness.OpenContainerAsync(It);
        var searches = harness.Directory.Searches.Count;

        await harness.Settings.UpdateAsync(s => s.ExpiringDays = 7, TestContext.Current.CancellationToken);

        Assert.Equal("Expiring in 7 days", list.FilterChips.Single(c => c.Kind == QuickFilterKind.Expiring).Title);
        Assert.Equal(searches, harness.Directory.Searches.Count);
    }

    [Fact]
    public async Task ExpiringView_InTheTree_FollowsTheSetting_TitleAndFilter()
    {
        var harness = await TestHarness.ConnectedAsync();
        var tree = harness.CreateTree();
        await tree.InitializeAsync();
        var quick = Assert.IsType<FolderNodeViewModel>(tree.ViewsNode.Children[0]);
        Assert.Contains(quick.Children, c => c.Name == "Accounts expiring in 30 days");

        await harness.Settings.UpdateAsync(s => s.ExpiringDays = 21, TestContext.Current.CancellationToken);

        quick = Assert.IsType<FolderNodeViewModel>(tree.ViewsNode.Children[0]);
        Assert.Contains(quick.Children, c => c.Name == "Accounts expiring in 21 days");
        var expiring = BuiltInViews.All.Single(v => v.Kind == BuiltInViewKind.ExpiringAccounts);
        var location = expiring.ToLocation(harness.Localizer, Domain, TestHarness.Now, new QuickFilterDays(90, 21));
        Assert.Equal("Accounts expiring in 21 days", location.Title);
        Assert.Contains(Limit(21), location.Filter, StringComparison.Ordinal);
        Assert.Equal("Accounts expiring in 21 days", location.Relocalize(harness.Localizer).Title);
    }

    [Fact]
    public async Task ExpiringView_OpenedFromTheShell_UsesTheChosenDays()
    {
        var harness = await TestHarness.ConnectedAsync();
        await harness.Settings.UpdateAsync(s => s.ExpiringDays = 10, TestContext.Current.CancellationToken);
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        var quick = Assert.IsType<FolderNodeViewModel>(shell.Tree.ViewsNode.Children[0]);
        var node = quick.Children.OfType<ViewNodeViewModel>().Single(v => v.BuiltIn?.Kind == BuiltInViewKind.ExpiringAccounts);

        node.IsSelected = true;
        await shell.SelectedDocument!.CurrentLoad;

        Assert.Equal("Accounts expiring in 10 days", shell.SelectedDocument.Title);
        Assert.Contains(Limit(10), shell.SelectedDocument.LastSearch!.Filter, StringComparison.Ordinal);
    }

    private static string Limit(int days) => $"(accountExpires<={TestHarness.Now.AddDays(days).ToFileTime()})";
}
