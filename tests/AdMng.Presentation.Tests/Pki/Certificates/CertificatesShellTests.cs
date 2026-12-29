using AdMng.Core.Csv;
using AdMng.Core.Pki.Ca;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Pki;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Services;
using AdMng.Presentation.Shell;
using AdMng.Testing;
using AdMng.Testing.Pki;
using static AdMng.Presentation.Tests.Pki.Certificates.IssuanceSamples;

namespace AdMng.Presentation.Tests.Pki.Certificates;

/// <summary>
/// The shell and the <i>Certyfikaty</i> window (docs/dev/p-certificate-services.md 3.4, 3.12, 3.13 item C): <i>Rozłącz</i> asks while
/// passwords or keys would be lost – <i>Odrzuć te żądania</i> denies the held requests while the session is still open – and then
/// clears the issuance state; with a navigator that can show the window, the PKI entry points, the window's own palette ids and
/// <i>Wystaw certyfikaty…</i> of users, groups and OUs open it on their page.
/// </summary>
public sealed class CertificatesShellTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Rozlacz_WithNothingToLose_DisconnectsWithoutAQuestion()
    {
        using var h = await CertificatesHarness.CreateAsync();
        using var shell = CreateShell(h, new RecordingNavigator());
        h.Session.Add(Issued(KeyFileSamples.Lucja, generated: false));

        await shell.DisconnectCommand.ExecuteAsync(null);

        Assert.Null(h.B2.Sessions.Current);
        Assert.DoesNotContain(h.B2.Dialogs.Shown, s => s.StartsWith("confirm:", StringComparison.Ordinal));
        Assert.Empty(h.Session.Outcomes);
    }

    [Fact]
    public async Task Rozlacz_AsksAboutPasswordsNotHandedOut_StaysOnNo_AndClearsOnYes()
    {
        using var h = await CertificatesHarness.CreateAsync();
        using var shell = CreateShell(h, new RecordingNavigator());
        var outcome = Issued(KeyFileSamples.Lucja);
        h.Session.Add(outcome);

        h.B2.Dialogs.ConfirmAnswers.Enqueue(false);
        await shell.DisconnectCommand.ExecuteAsync(null);
        Assert.NotNull(h.B2.Sessions.Current);
        Assert.Same(outcome, Assert.Single(h.Session.Outcomes));
        Assert.False(outcome.Password!.IsCleared);
        Assert.Contains("Rozłączyć mimo to?", h.B2.Dialogs.Shown[^1], StringComparison.Ordinal);

        h.B2.Dialogs.ConfirmAnswers.Enqueue(true);
        await shell.DisconnectCommand.ExecuteAsync(null);
        Assert.Null(h.B2.Sessions.Current);
        Assert.Empty(h.Session.Outcomes);
        Assert.True(outcome.Password.IsCleared);
    }

    [Fact]
    public async Task Rozlacz_OdrzucTeZadania_DeniesTheHeldRequestsBeforeTheSessionCloses()
    {
        using var h = await CertificatesHarness.CreateAsync();
        using var shell = CreateShell(h, new RecordingNavigator());
        var record = h.IssuingCa.AddPending([0x30, 0x03, 0x02, 0x01, 0x01], @"CONTOSO\lucja.zolc", Template.Oid, PkiSamples.Now.AddMinutes(-5));
        var outcome = Pending(KeyFileSamples.Lucja, record.RequestId);
        h.Session.Add(outcome);
        h.B2.Dialogs.AlternativeAnswers.Enqueue(ConfirmAnswer.Alternative);

        await shell.DisconnectCommand.ExecuteAsync(null);

        Assert.Equal(CaRowDisposition.Denied, record.Disposition);
        Assert.Null(h.B2.Sessions.Current);
        Assert.Empty(h.Session.Pending);
        Assert.True(outcome.HeldKey!.IsDisposed);
        Assert.Equal("Rozłącz", h.B2.Dialogs.AlternativeQuestions[0].Title);
    }

    [Fact]
    public async Task TheWindowsEntryPoints_OpenItsPages_WhenTheHostCanShowIt()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var navigator = new RecordingNavigator();
        using var shell = CreateShell(h, navigator);
        await shell.InitializeAsync();

        Assert.True(shell.CanOpenCertificatesWindow);
        Assert.Same(h.Session, shell.Issuance);
        Assert.Equal(
            ["pki.overview", "pki.templates", "pki.security", "pki.readiness", "pki.window", "pki.directory", "pki.folder", "pki.caDatabase", "pki.issue", "pki.request",
                "pki.sigFromPfx", "pki.checks"],
            shell.CommandDescriptors.Where(d => d.Id.StartsWith("pki.", StringComparison.Ordinal)).Select(d => d.Id));
        Assert.Equal("Certyfikaty…", h.B2.Localizer[shell.CommandDescriptors.Single(d => d.Id == "pki.window").TitleKey]);
        Assert.Equal("Wystaw certyfikat z żądania lub dla serwera…", h.B2.Localizer[shell.CommandDescriptors.Single(d => d.Id == "pki.request").TitleKey]);

        // The tree node and the P1 commands open the window on their page – no tab.
        shell.Tree.PkiNode!.IsSelected = true;
        shell.OpenPkiTemplatesCommand.Execute(null);
        foreach (var id in (string[])["pki.window", "pki.directory", "pki.folder", "pki.caDatabase", "pki.issue", "pki.request", "pki.sigFromPfx", "pki.checks"])
        {
            var command = shell.CommandDescriptors.Single(d => d.Id == id).Command;
            Assert.True(command.CanExecute(null), id);
            command.Execute(null);
        }

        Assert.Equal(
            [PkiPageKind.Overview, PkiPageKind.Templates, PkiPageKind.Start, PkiPageKind.InDirectory, PkiPageKind.InFolder, PkiPageKind.CaDatabase, PkiPageKind.Issue,
                PkiPageKind.Request, PkiPageKind.SigFromPfx, PkiPageKind.Checks],
            navigator.Requests.Select(r => r.Kind));
        Assert.Empty(shell.Documents.OfType<PkiDocumentBase>());

        // "Otwórz szablon" inside the window navigates the window too.
        h.Pki.Services.RequestDocument(new PkiDocumentRequest(PkiDocumentKind.Templates) { TemplateCn = KeyFileTemplates.Signing });
        Assert.Equal(KeyFileTemplates.Signing, navigator.Requests[^1].TemplateCn);
        Assert.Equal(PkiPageKind.Templates, navigator.Requests[^1].Kind);
    }

    [Fact]
    public async Task WystawCertyfikaty_TakesTheUsersGroupsAndOusOfTheSelection_OrATreeNode()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var navigator = new RecordingNavigator();
        using var shell = CreateShell(h, navigator);
        await shell.InitializeAsync();
        var descriptor = shell.CommandDescriptors.Single(d => d.Id == PkiPageIds.IssueForObjects);
        Assert.Equal("Wystaw certyfikaty…", h.B2.Localizer[descriptor.TitleKey]);
        Assert.Equal("Zaznacz co najmniej jednego użytkownika, grupę lub jednostkę organizacyjną", descriptor.DisabledReason!(null));
        Assert.False(descriptor.Command.CanExecute(null));

        await shell.NavigateAsync(ListLocation.ForContainer(h.Sample.Ou));
        var document = shell.SelectedDocument!;
        var rows = document.Items.ToList();
        document.SelectedItem = rows[0];
        document.SelectedItems = rows;
        shell.RefreshCommandStates();

        Assert.True(descriptor.Command.CanExecute(null));
        descriptor.Command.Execute(null);
        var request = Assert.Single(navigator.Requests);
        Assert.Equal(PkiPageKind.Issue, request.Kind);
        Assert.Equal(rows.Select(r => r.Dn), request.People);

        shell.IssueCertificatesCommand.Execute(h.Sample.StaffGroup);
        Assert.Equal([h.Sample.StaffGroup], navigator.Requests[^1].People);
    }

    [Fact]
    public async Task WithoutTheWindow_ThePkiEntryPointsAreDisabled_AndWystawCertyfikatySaysWhy()
    {
        using var h = await CertificatesHarness.CreateAsync();
        using var shell = CreateShell(h, new UnavailablePkiNavigator());
        await shell.InitializeAsync();

        Assert.False(shell.CanOpenCertificatesWindow);
        Assert.Equal(
            ["pki.overview", "pki.templates", "pki.security", "pki.readiness"],
            shell.CommandDescriptors.Where(d => d.Id.StartsWith("pki.", StringComparison.Ordinal)).Select(d => d.Id));
        var issue = shell.CommandDescriptors.Single(d => d.Id == PkiPageIds.IssueForObjects);
        Assert.False(issue.Command.CanExecute(h.Sample.StaffGroup));
        Assert.Equal("Okno Certyfikaty nie jest tu dostępne", issue.DisabledReason!(h.Sample.StaffGroup));

        Assert.False(shell.OpenPkiTemplatesCommand.CanExecute(null));
        shell.Tree.PkiNode!.IsSelected = true;
        shell.OpenPki(new PkiDocumentRequest(PkiDocumentKind.Templates));
        Assert.Empty(shell.Documents.OfType<PkiDocumentBase>());
    }

    private static ShellViewModel CreateShell(CertificatesHarness h, IPkiNavigator navigator)
    {
        var b2 = h.B2;
        return new ShellViewModel(
            b2.Lists,
            new NavigationTreeViewModel(b2.Sessions, b2.Settings, b2.Localizer, b2.Dispatcher, b2.Errors, b2.Views, b2.Changes, pki: h.Pki.Factory),
            b2.Activities,
            h.Coordinator,
            b2.Views,
            b2.Dialogs,
            b2.Files,
            b2.Clipboard,
            b2.Notifications,
            new CsvCodec(),
            b2.Regional,
            pkiNavigator: navigator,
            issuance: h.Session,
            certificateFeatures: h.Features);
    }

    /// <summary>A navigator that can show the window and records what it was asked to open.</summary>
    private sealed class RecordingNavigator : IPkiNavigator
    {
        public List<PkiPageRequest> Requests { get; } = [];

        public bool CanOpen => true;

        public void Open(PkiPageRequest request) => Requests.Add(request);
    }
}
