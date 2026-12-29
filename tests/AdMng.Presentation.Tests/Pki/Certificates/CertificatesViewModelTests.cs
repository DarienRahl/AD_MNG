using System.Globalization;
using AdMng.Testing;
using AdMng.Testing.Pki;
using AdMng.Presentation.Pki;
using AdMng.Presentation.Pki.Certificates;

namespace AdMng.Presentation.Tests.Pki.Certificates;

/// <summary>
/// The <i>Certyfikaty</i> window (docs/dev/p-certificate-services.md 3.4): the page list selected by id, the pages created when first
/// shown, the four P1 documents hosted unchanged and pointed at what a request names, their <i>Otwórz szablon/urząd</i> staying in the
/// window, the pages of an issuance prefilled, the status of the page in front and the close reminder.
/// </summary>
public sealed class CertificatesViewModelTests
{
    private static readonly string[] PageIds =
    [
        "pki.window", "pki.overview", "pki.templates", "pki.security", "pki.readiness", "pki.directory", "pki.folder", "pki.caDatabase",
        "pki.issue", "pki.request", "pki.sigFromPfx", "pki.checks",
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ThePageList_HasEveryPage_ByIdInTheWindowsOrder_WithItsTexts()
    {
        using var h = await CertificatesHarness.CreateAsync();
        using var window = h.WindowServices().CreateWindow();

        Assert.Equal(PageIds, window.Pages.Select(p => p.Id));
        Assert.Equal(
            [
                "Start", "Usługi kluczy publicznych", "Szablony certyfikatów", "Przegląd bezpieczeństwa AD CS", "Gotowość na silne mapowanie i NTAuth",
                "W katalogu", "W folderze", "W bazie urzędu", "Wystaw dla wielu osób…", "Wystaw certyfikat…", "Utwórz .sig z pliku .pfx…", "Kontrole",
            ],
            window.Pages.Select(p => p.Title));
        Assert.All(window.Pages, p => Assert.False(string.IsNullOrWhiteSpace(p.Description) || p.Description.StartsWith('[')));
        Assert.Equal(["pki.overview", "pki.directory", "pki.issue", "pki.checks"], window.Pages.Where(p => p.StartsGroup).Select(p => p.Id));
        Assert.Equal("Certyfikaty – contoso.test", window.WindowTitle);
        Assert.Equal("pki.window", window.SelectedPageId);
        Assert.Equal(PkiPageKind.Start, window.CurrentKind);
        Assert.IsType<CertificatesStartPageViewModel>(window.CurrentPage);
    }

    [Theory]
    [InlineData(PkiPageKind.Start, typeof(CertificatesStartPageViewModel))]
    [InlineData(PkiPageKind.Overview, typeof(PkiOverviewDocumentViewModel))]
    [InlineData(PkiPageKind.Templates, typeof(PkiTemplatesDocumentViewModel))]
    [InlineData(PkiPageKind.SecurityReview, typeof(PkiSecurityReviewDocumentViewModel))]
    [InlineData(PkiPageKind.Readiness, typeof(PkiReadinessDocumentViewModel))]
    [InlineData(PkiPageKind.InDirectory, typeof(CertificatesDirectoryPageViewModel))]
    [InlineData(PkiPageKind.InFolder, typeof(CertificatesFolderPageViewModel))]
    [InlineData(PkiPageKind.CaDatabase, typeof(CertificatesCaDatabasePageViewModel))]
    [InlineData(PkiPageKind.Issue, typeof(CertificatesIssuePageViewModel))]
    [InlineData(PkiPageKind.Request, typeof(CertificatesRequestPageViewModel))]
    [InlineData(PkiPageKind.SigFromPfx, typeof(CertificatesSigFromPfxPageViewModel))]
    [InlineData(PkiPageKind.Checks, typeof(CertificatesChecksPageViewModel))]
    public async Task ARequest_ShowsItsPage_AndReadsItOnce(PkiPageKind kind, Type pageType)
    {
        using var h = await CertificatesHarness.CreateAsync();
        using var window = h.WindowServices().CreateWindow();
        await window.InitializeAsync();

        await window.NavigateAsync(new PkiPageRequest(kind));

        Assert.Equal(PkiPageIds.Of(kind), window.SelectedPageId);
        Assert.Equal(kind, window.SelectedPage.Kind);
        Assert.IsType(pageType, window.CurrentPage);
        Assert.Same(window.CurrentPage, window.PageOf(kind));

        // Shown again, the page is the same one and is not read again.
        await window.NavigateAsync(new PkiPageRequest(PkiPageKind.Start));
        await window.NavigateAsync(new PkiPageRequest(kind));
        Assert.Same(window.PageOf(kind), window.CurrentPage);
        if (window.CurrentPage is PkiDocumentBase document)
        {
            Assert.False(document.IsLoading);
            Assert.Null(document.Error);
            Assert.NotEmpty(document.LoadedText);
        }
        else
        {
            var page = Assert.IsAssignableFrom<CertificatesPageBase>(window.CurrentPage);
            Assert.True(page.HasLoaded);
            Assert.Null(page.Error);
            Assert.Equal(PkiPageIds.Of(kind), page.PageId);
        }
    }

    [Fact]
    public async Task ARequestBeforeTheWindowIsInitialized_ChoosesThePageItOpensOn()
    {
        using var h = await CertificatesHarness.CreateAsync();
        using var window = h.WindowServices().CreateWindow(new PkiPageRequest(PkiPageKind.Templates) { TemplateCn = KeyFileTemplates.Signing });

        Assert.Equal(PkiPageIds.Templates, window.SelectedPageId);
        var document = Assert.IsType<PkiTemplatesDocumentViewModel>(window.CurrentPage);
        Assert.False(document.IsLoading);
        Assert.Empty(document.LoadedText);

        await window.InitializeAsync();

        Assert.NotEmpty(document.LoadedText);
        Assert.Equal(KeyFileTemplates.Signing, document.SelectedRow?.Cn);
    }

    [Fact]
    public async Task ARequestForTheShownPage_IsAppliedToIt_AlsoBeforeItsFirstRead()
    {
        using var h = await CertificatesHarness.CreateAsync();
        using var window = h.WindowServices().CreateWindow(new PkiPageRequest(PkiPageKind.Templates));
        var document = Assert.IsType<PkiTemplatesDocumentViewModel>(window.CurrentPage);

        // The request arrives after the page was created and before the window was initialized.
        await window.NavigateAsync(new PkiPageRequest(PkiPageKind.Templates) { TemplateCn = KeyFileTemplates.Signing });
        await window.InitializeAsync();
        Assert.Equal(KeyFileTemplates.Signing, document.SelectedRow?.Cn);

        // A later request for the page points the loaded document at what it names.
        await window.NavigateAsync(new PkiPageRequest(PkiPageKind.Templates) { TemplateCn = KeyFileTemplates.AgentWithoutApproval });
        Assert.Same(document, window.CurrentPage);
        Assert.Equal(KeyFileTemplates.AgentWithoutApproval, document.SelectedRow?.Cn);
    }

    [Fact]
    public async Task OpenTemplate_OfAHostedDocument_NavigatesTheWindow_AndNotTheShell()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var services = h.WindowServices();
        var shellRequests = new List<PkiDocumentRequest>();
        services.Pki.DocumentRequested += (_, request) => shellRequests.Add(request);
        using var window = services.CreateWindow(new PkiPageRequest(PkiPageKind.Overview));
        await window.InitializeAsync();
        var overview = Assert.IsType<PkiOverviewDocumentViewModel>(window.CurrentPage);

        Assert.True(overview.Pki.RequestDocument(new PkiDocumentRequest(PkiDocumentKind.Templates) { TemplateCn = KeyFileTemplates.Signing }));
        await window.Activation;

        Assert.Equal(PkiPageKind.Templates, window.CurrentKind);
        var templates = Assert.IsType<PkiTemplatesDocumentViewModel>(window.CurrentPage);
        Assert.Equal(KeyFileTemplates.Signing, templates.SelectedRow?.Cn);
        Assert.Empty(shellRequests);

        // The copy is the window's own: the connection's services are not the ones its documents ask.
        Assert.NotSame(services.Pki, overview.Pki);
        Assert.Same(services.Pki.Snapshot, overview.Pki.Snapshot);
    }

    [Fact]
    public async Task ARequestWithPeopleOrAFile_PrefillsTheIssuePages()
    {
        using var h = await CertificatesHarness.CreateAsync();
        using var window = h.WindowServices().CreateWindow();
        await window.InitializeAsync();

        await window.NavigateAsync(new PkiPageRequest(PkiPageKind.Issue) { People = [h.Sample.Lucja, h.Sample.Jan] });
        var issue = Assert.IsType<CertificatesIssuePageViewModel>(window.CurrentPage);
        Assert.Equal([h.Sample.Lucja, h.Sample.Jan], issue.People.Select(p => p.DistinguishedName));
        Assert.Equal(IssueStep.People, issue.Step);

        var path = Path.Combine(KeyFileSamples.Root, "Jan Kowalski", "Jan Kowalski.pfx");
        await window.NavigateAsync(new PkiPageRequest(PkiPageKind.SigFromPfx) { Path = path });
        var sig = Assert.IsType<CertificatesSigFromPfxPageViewModel>(window.CurrentPage);
        Assert.Equal(path, sig.PfxPath);
    }

    [Fact]
    public async Task NextAndPrevious_GoRoundThePages()
    {
        using var h = await CertificatesHarness.CreateAsync();
        using var window = h.WindowServices().CreateWindow();

        window.PreviousPageCommand.Execute(null);
        Assert.Equal(PkiPageIds.Checks, window.SelectedPageId);
        window.NextPageCommand.Execute(null);
        Assert.Equal(PkiPageIds.Window, window.SelectedPageId);
        window.NextPageCommand.Execute(null);
        Assert.Equal(PkiPageIds.Overview, window.SelectedPageId);

        // The list selects by id: what a view writes back shows the page.
        window.SelectedPageId = PkiPageIds.InFolder;
        Assert.Equal(PkiPageKind.InFolder, window.CurrentKind);
        Assert.IsType<CertificatesFolderPageViewModel>(window.CurrentPage);
    }

    [Fact]
    public async Task TheStatusOfThePageInFront_IsTheWindows()
    {
        using var h = await CertificatesHarness.CreateAsync();
        using var window = h.WindowServices().CreateWindow();
        await window.InitializeAsync();
        var start = Assert.IsType<CertificatesStartPageViewModel>(window.CurrentPage);

        Assert.Same(start.Status, window.Status.Front);
        Assert.Same(start.Status, window.FrontStatus);
        Assert.Equal(start.Status.Current.Message, window.Status.Current.Message);

        await window.NavigateAsync(new PkiPageRequest(PkiPageKind.InFolder));
        var folder = Assert.IsType<CertificatesFolderPageViewModel>(window.CurrentPage);
        Assert.Same(folder.Status, window.Status.Front);
        Assert.Equal(folder.Status.Current.Message, window.Status.Current.Message);
        Assert.Equal(2, window.StatusParts.Count());
        Assert.Contains(start.Status, window.StatusParts);
    }

    [Fact]
    public async Task ClosingWithPasswordsNotShown_GivesTheReminder_AndKeepsEverything()
    {
        using var h = await CertificatesHarness.CreateAsync();
        using var window = h.WindowServices().CreateWindow();
        await window.InitializeAsync();
        await h.IssueAsync(h.Sample.Lucja);
        var outcome = Assert.Single(h.Session.Outcomes);
        Assert.True(h.Session.NeedsCloseConfirmation);

        h.B2.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await window.CanCloseAsync());

        var question = Assert.Single(h.B2.Dialogs.Shown, s => s.StartsWith("confirm:", StringComparison.Ordinal));
        Assert.Contains("Zamknięcie okna niczego nie usuwa", question, StringComparison.Ordinal);
        Assert.Contains("Zamknąć okno?", question, StringComparison.Ordinal);
        Assert.False(Assert.Single(h.B2.Dialogs.ConfirmDestructive));

        h.B2.Dialogs.ConfirmAnswers.Enqueue(true);
        Assert.True(await window.CanCloseAsync());
        window.Dispose();

        // Nothing is cleared: the rows, their passwords and keys stay with the connection.
        Assert.Same(outcome, Assert.Single(h.Session.Outcomes));
        Assert.False(outcome.Password!.IsCleared);
        Assert.True(h.Session.NeedsCloseConfirmation);
    }

    [Fact]
    public async Task ClosingWithNothingToKeep_AsksNothing()
    {
        using var h = await CertificatesHarness.CreateAsync();
        using var window = h.WindowServices().CreateWindow();
        await window.InitializeAsync();

        Assert.True(await window.CanCloseAsync());

        Assert.DoesNotContain(h.B2.Dialogs.Shown, s => s.StartsWith("confirm:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheTitleAndThePages_FollowTheConnectionAndTheLanguage()
    {
        using var h = await CertificatesHarness.CreateAsync();
        using var window = h.WindowServices().CreateWindow();
        await window.InitializeAsync();
        var changed = new List<string?>();
        window.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        h.B2.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));

        Assert.Equal("Certificates – contoso.test", window.WindowTitle);
        Assert.Equal("In the CA database", window.Pages.Single(p => p.Kind == PkiPageKind.CaDatabase).Title);
        Assert.Contains(nameof(window.WindowTitle), changed);

        await h.B2.Sessions.DisconnectAsync();

        Assert.Equal("Certificates", window.WindowTitle);
        Assert.False(Assert.IsType<CertificatesStartPageViewModel>(window.CurrentPage).HasSession);
    }

    [Fact]
    public async Task ADisposedWindow_DisposesItsPages_AndIgnoresWhatFollows()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var window = h.WindowServices().CreateWindow();
        await window.InitializeAsync();
        await window.NavigateAsync(new PkiPageRequest(PkiPageKind.Overview));
        var start = Assert.IsType<CertificatesStartPageViewModel>(window.PageOf(PkiPageKind.Start));
        var message = start.Status.Current.Message;

        window.Dispose();
        window.Dispose();

        Assert.Null(window.PageOf(PkiPageKind.Start));
        Assert.Equal(PkiPageKind.Overview, window.CurrentKind);
        await window.NavigateAsync(new PkiPageRequest(PkiPageKind.Checks));
        Assert.Equal(PkiPageKind.Overview, window.CurrentKind);
        await h.B2.Sessions.DisconnectAsync();
        Assert.Equal(message, start.Status.Current.Message);
    }

    [Fact]
    public async Task TheTypeAndTheStateOnly_InToString()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var services = h.WindowServices();
        using var window = services.CreateWindow();

        Assert.Equal("CertificatesServices", services.ToString());
        Assert.Equal("CertificatesPageItem(Start)", window.Pages[0].ToString());
        Assert.Equal("CertificatesStartPageViewModel(Start, loaded False)", window.CurrentPage!.ToString());
        Assert.Equal("PkiPageRequest(InFolder)", new PkiPageRequest(PkiPageKind.InFolder) { Path = "C:\\klucze" }.ToString());
        await Task.CompletedTask.WaitAsync(Ct);
    }
}
