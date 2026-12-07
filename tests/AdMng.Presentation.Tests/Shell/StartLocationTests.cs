using AdMng.Presentation.Feedback;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.TestDoubles;
using static AdMng.Presentation.Tests.TestDoubles.TestDirectory;

namespace AdMng.Presentation.Tests.Shell;

/// <summary>
/// N7 of the settings renewal (docs/dev/v5-settings.md): the first tab after connecting shows the domain, the last container
/// opened in that domain, or one pinned container; a place outside the domain or no longer there opens the domain and says so.
/// </summary>
public class StartLocationTests
{
    private const string OtherDomainOu = "OU=Sprzedaż,DC=fabrikam,DC=test";

    [Fact]
    public async Task ByDefault_TheFirstTabShowsTheDomain()
    {
        var shell = await StartAsync(_ => { });

        Assert.Equal(Domain, shell.SelectedDocument!.Location!.BaseDn);
        Assert.Equal(PageStatusKind.Idle, shell.SelectedDocument.Status.Current.Kind);
    }

    [Fact]
    public async Task LastContainer_OpensTheNewestRecentContainerOfThisDomain()
    {
        var shell = await StartAsync(s =>
        {
            s.StartLocation = StartLocationChoice.LastContainer;
            s.RecentContainers = [OtherDomainOu, It, Firma];
        });

        var list = shell.SelectedDocument!;
        Assert.Equal(It, list.Location!.BaseDn);
        Assert.Equal("IT", list.Title);
        Assert.Contains(list.Items, r => r.Dn == Lukasz);
        Assert.Single(shell.ListDocuments);
    }

    [Fact]
    public async Task LastContainer_WithNoneOfThisDomain_OpensTheDomain_WithoutANote()
    {
        var shell = await StartAsync(s =>
        {
            s.StartLocation = StartLocationChoice.LastContainer;
            s.RecentContainers = [OtherDomainOu];
        });

        Assert.Equal(Domain, shell.SelectedDocument!.Location!.BaseDn);
        Assert.Equal(PageStatusKind.Idle, shell.SelectedDocument.Status.Current.Kind);
    }

    [Fact]
    public async Task Pinned_OpensThePinnedContainer_WhateverTheCaseOfItsName()
    {
        var shell = await StartAsync(s =>
        {
            s.StartLocation = StartLocationChoice.Pinned;
            s.StartPinnedDn = "ou=firma,dc=CONTOSO,dc=test";
        });

        Assert.Equal("ou=firma,dc=CONTOSO,dc=test", shell.SelectedDocument!.Location!.BaseDn);
        Assert.Equal(PageStatusKind.Idle, shell.SelectedDocument.Status.Current.Kind);
    }

    [Fact]
    public async Task APlaceThatNoLongerExists_OpensTheDomain_AndSaysSo()
    {
        var shell = await StartAsync(s =>
        {
            s.StartLocation = StartLocationChoice.Pinned;
            s.StartPinnedDn = "OU=Zlikwidowany Dział,OU=Firma,DC=contoso,DC=test";
        });

        var list = shell.SelectedDocument!;
        Assert.Equal(Domain, list.Location!.BaseDn);
        Assert.Equal(PageStatusKind.Attention, list.Status.Current.Kind);
        Assert.Equal(
            "contoso.test/Firma/Zlikwidowany Dział could not be opened after connecting: it is not in this domain or no longer exists. The domain is shown instead.",
            list.Status.Current.Message);
    }

    [Fact]
    public async Task APlaceInAnotherDomain_OpensTheDomain_AndSaysSo()
    {
        var shell = await StartAsync(s =>
        {
            s.StartLocation = StartLocationChoice.Pinned;
            s.StartPinnedDn = OtherDomainOu;
        });

        var list = shell.SelectedDocument!;
        Assert.Equal(Domain, list.Location!.BaseDn);
        Assert.Equal(PageStatusKind.Attention, list.Status.Current.Kind);
        Assert.StartsWith("fabrikam.test/Sprzedaż could not be opened", list.Status.Current.Message, StringComparison.Ordinal);
    }

    private static async Task<ShellViewModel> StartAsync(Action<AppSettings> settings)
    {
        var harness = await TestHarness.ConnectedAsync();
        await harness.Settings.UpdateAsync(settings, TestContext.Current.CancellationToken);
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        await shell.SelectedDocument!.CurrentLoad;
        return shell;
    }
}
