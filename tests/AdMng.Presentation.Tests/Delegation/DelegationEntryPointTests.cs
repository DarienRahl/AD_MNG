using System.Globalization;
using AdMng.Presentation.Delegation;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.TestDoubles;

namespace AdMng.Presentation.Tests.Delegation;

/// <summary>Where the delegation windows are offered (docs/dev/p6-delegation.md 7): the commands of the shell and the palette.</summary>
public class DelegationEntryPointTests
{
    [Theory]
    [InlineData("en-US", "Delegate Control…", "Delegation review…")]
    [InlineData("pl-PL", "Deleguj kontrolę…", "Przegląd delegacji…")]
    public async Task TheCommands_AreObjectCommands_WithoutAShortcut(string culture, string control, string review)
    {
        var harness = await B2Harness.CreateAsync(CultureInfo.GetCultureInfo(culture));
        var shell = harness.CreateShell();
        await shell.InitializeAsync();

        var first = shell.CommandPalette.Find("object.delegateControl")!;
        var second = shell.CommandPalette.Find("object.delegationReview")!;

        Assert.All(new[] { first, second }, d =>
        {
            Assert.Equal(L.CommandCategories.Object, d.CategoryKey);
            Assert.Equal(string.Empty, d.Shortcut);
        });
        Assert.Equal(control, harness.Localizer[first.TitleKey]);
        Assert.Equal(review, harness.Localizer[second.TitleKey]);
        Assert.Same(shell.ShowDelegateControlCommand, first.Command);
        Assert.Same(shell.ShowDelegationReviewCommand, second.Command);
    }

    [Fact]
    public async Task TheTarget_IsAnOuOrTheDomain()
    {
        var harness = await B2Harness.CreateAsync();
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        var domain = harness.Session.Info.DefaultNamingContext;

        // The parameter.
        Assert.True(shell.ShowDelegateControlCommand.CanExecute(harness.Company.ItOu));
        Assert.True(shell.ShowDelegationReviewCommand.CanExecute(domain));
        Assert.False(shell.ShowDelegateControlCommand.CanExecute(harness.Builder.UsersDn));

        // The current list's container.
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.ItOu));
        Assert.True(shell.ShowDelegateControlCommand.CanExecute(null));
        await shell.ShowDelegateControlCommand.ExecuteAsync(null);
        await shell.ShowDelegationReviewCommand.ExecuteAsync(null);
        Assert.Equal([harness.Company.ItOu], harness.Dialogs.DelegateControlRequests);
        Assert.Equal([harness.Company.ItOu], harness.Dialogs.DelegationReviewRequests);

        // CN=Users is neither an OU nor the domain.
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Builder.UsersDn));
        Assert.False(shell.ShowDelegateControlCommand.CanExecute(null));
        Assert.False(shell.ShowDelegationReviewCommand.CanExecute(null));

        // The one selected OU row, before the container.
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.CompanyOu));
        var document = shell.SelectedDocument!;
        document.SelectedItems = null;
        document.SelectedItem = document.Items.Single(r => r.Name == "Grupy");
        await shell.ShowDelegateControlCommand.ExecuteAsync(null);
        Assert.Equal(harness.Company.GroupsOu, harness.Dialogs.DelegateControlRequests[^1]);
    }

    [Fact]
    public async Task WithoutAConnection_TheyAreDisabled()
    {
        var harness = TestHarness.Disconnected();
        var shell = harness.CreateShell();

        Assert.False(shell.ShowDelegateControlCommand.CanExecute(null));
        Assert.False(shell.ShowDelegationReviewCommand.CanExecute("OU=IT,DC=contoso,DC=test"));
        await shell.ShowDelegateControlCommand.ExecuteAsync(null);
        Assert.Empty(harness.Dialogs.DelegateControlRequests);
    }

    [Fact]
    public async Task TheFactory_BuildsBothWindows_ForTheContainer()
    {
        var harness = await B2Harness.CreateAsync();

        using var control = harness.Factory.CreateDelegateControl(harness.Company.ItOu);
        using var review = harness.Factory.CreateDelegationReview(harness.Company.ItOu);
        using var domain = harness.Factory.CreateDelegationReview(harness.Session.Info.DefaultNamingContext);

        Assert.Equal("IT", control.TargetName);
        Assert.Equal(harness.Company.ItOu, review.RootDn);
        Assert.Null(domain.RootDn);
        Assert.IsType<DelegationReviewViewModel>(review);
    }
}
