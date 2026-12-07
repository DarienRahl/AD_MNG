using AdMng.Core.Directory;
using AdMng.Presentation.Connections;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.TestDoubles;
using AdMng.Testing;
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

    [Theory]
    [InlineData(DirectoryErrorKind.Timeout)]
    [InlineData(DirectoryErrorKind.Busy)]
    [InlineData(DirectoryErrorKind.ServerUnavailable)]
    public async Task AReadErrorThatSaysNothingAboutThePlace_StillOpensIt_AndItsTabReadsItItself(DirectoryErrorKind error)
    {
        // A slow or busy DC (N3 exists for slow links) is no answer about the container: the window still gets its first tab,
        // which shows the container and reports its own read as it does for the domain - never an empty window or an error
        // dialog, and never "not in this domain or no longer exists".
        var h = await B2Harness.CreateAsync();
        await h.Settings.UpdateAsync(s =>
        {
            s.StartLocation = StartLocationChoice.Pinned;
            s.StartPinnedDn = h.Company.ItOu;
        }, TestContext.Current.CancellationToken);
        h.Session.FailNext(FakeOperationKind.Get, h.Company.ItOu, error);
        using var shell = h.CreateShell();

        await shell.InitializeAsync();
        var list = Assert.Single(shell.ListDocuments);
        await list.CurrentLoad;

        Assert.Same(list, shell.SelectedDocument);
        Assert.Equal(h.Company.ItOu, list.Location!.BaseDn);
        Assert.NotEmpty(list.Items);
        Assert.NotEqual(PageStatusKind.Attention, list.Status.Current.Kind);
        Assert.Empty(h.Dialogs.Errors);
    }

    [Fact]
    public async Task TheWindowClosingDuringTheStartRead_EndsTheStartQuietly()
    {
        var h = await B2Harness.CreateAsync();
        await h.Settings.UpdateAsync(s =>
        {
            s.StartLocation = StartLocationChoice.LastContainer;
            s.RecentContainers = [h.Company.ItOu];
        }, TestContext.Current.CancellationToken);
        using var connection = new ConnectionContext(h.Sessions, new ConnectionRegistry(h.Dispatcher));
        h.Session.BeforeOperation = operation =>
        {
            if (operation.Kind == FakeOperationKind.Get && operation.DistinguishedName == h.Company.ItOu)
            {
                // The main window starts closing while the DC answers: the read ends as a cancelled one.
                connection.EndLifetime();
                throw new OperationCanceledException(connection.Lifetime);
            }
        };
        using var shell = h.CreateShell(connection: connection);

        await shell.InitializeAsync();

        Assert.Empty(shell.ListDocuments);
        Assert.Empty(h.Dialogs.Errors);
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
