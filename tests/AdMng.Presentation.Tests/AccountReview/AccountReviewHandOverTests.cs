using System.Globalization;
using AdMng.Presentation.AccountReview;
using AdMng.Testing;
using static AdMng.Presentation.Tests.AccountReview.ReviewAssert;

namespace AdMng.Presentation.Tests.AccountReview;

/// <summary>
/// "Inactive accounts wizard…" on the lists of inactive, never logged on and disabled accounts (docs/dev/p3-daily-small.md
/// 4): the selection or the whole list goes to the wizard, which reads and judges them itself; the review writes nothing.
/// </summary>
public class AccountReviewHandOverTests
{
    [Fact]
    public async Task TheButton_IsOnTheThreeListsOnly()
    {
        var scenario = await ReviewScenario.CreateAsync();
        using var review = await scenario.RunAsync();
        var offered = new[] { AccountCheck.Inactive, AccountCheck.NeverLoggedOn, AccountCheck.Disabled };

        foreach (var check in Enum.GetValues<AccountCheck>())
        {
            review.SelectedTile = review.Tiles.Single(t => t.Check == check);
            Assert.Equal(offered.Contains(check), review.ShowHandToInactiveWizard);
            Assert.Equal(offered.Contains(check) && review.Items.Count > 0, review.HandToInactiveWizardCommand.CanExecute(null));
        }
    }

    [Fact]
    public async Task TheWholeList_OrTheSelection_GoesToTheWizard_AndTheDisabledListAsksForDisabledToo()
    {
        var scenario = await ReviewScenario.CreateAsync();
        var harness = scenario.Harness;
        var session = harness.Session;
        using var review = await scenario.RunAsync();
        var written = session.Operations.Count(o => o.Kind == FakeOperationKind.Modify);

        review.SelectedTile = review.Tiles.Single(t => t.Check == AccountCheck.Inactive);
        await review.HandToInactiveWizardCommand.ExecuteAsync(null);
        var inactive = harness.Dialogs.InactiveStarts[^1];
        Assert.Equal([scenario.Company.PawelLewandowski], inactive.AccountDns!);
        Assert.False(inactive.IncludeDisabled);
        Assert.Null(inactive.ContainerDn);

        // The disabled list: Guest, Zbigniew and krbtgt, the whole list at first.
        review.SelectedTile = review.Tiles.Single(t => t.Check == AccountCheck.Disabled);
        await review.HandToInactiveWizardCommand.ExecuteAsync(null);
        var disabled = harness.Dialogs.InactiveStarts[^1];
        Assert.Equal(review.Items.Select(r => r.Dn), disabled.AccountDns!);
        Assert.Equal(3, disabled.AccountDns!.Count);
        Assert.True(disabled.IncludeDisabled);
        Assert.Equal("InactiveAccountsStart(3 accounts)", disabled.ToString());

        // And the selection only.
        review.SelectedItem = Row(review, AccountCheck.Disabled, "Zbigniew Kaźmierczak");
        await review.HandToInactiveWizardCommand.ExecuteAsync(null);
        var selected = harness.Dialogs.InactiveStarts[^1];
        Assert.Equal([scenario.Company.ZbigniewKazmierczak], selected.AccountDns!);
        Assert.Equal(written, session.Operations.Count(o => o.Kind == FakeOperationKind.Modify));
    }

    [Fact]
    public async Task AfterTheSessionEnded_NothingIsHandedOver()
    {
        var scenario = await ReviewScenario.CreateAsync();
        var harness = scenario.Harness;
        using var review = await scenario.RunAsync();
        review.SelectedTile = review.Tiles.Single(t => t.Check == AccountCheck.Inactive);
        Assert.True(review.HandToInactiveWizardCommand.CanExecute(null));

        await harness.ReconnectAsync(new FakeDirectoryBuilder(timeProvider: harness.Time).Session);

        Assert.False(review.HandToInactiveWizardCommand.CanExecute(null));
    }

    [Fact]
    public async Task Polish_ButtonLabel()
    {
        var scenario = await ReviewScenario.CreateAsync(CultureInfo.GetCultureInfo("pl-PL"));

        Assert.Equal("Kreator nieaktywnych kont…", scenario.Harness.Localizer[Presentation.Localization.L.AccountReview.HandToInactiveWizard]);
    }
}
