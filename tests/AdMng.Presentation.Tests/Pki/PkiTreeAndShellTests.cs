using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Core.Pki;
using AdMng.Presentation.Pki;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.Pki.Certificates;
using AdMng.Presentation.Tests.Connections;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Pki;

/// <summary>
/// The PKI node of the tree, the <c>pki.*</c> commands and the pages of the <i>Certyfikaty</i> window they open
/// (docs/dev/p-certificate-services.md 2.5, 3.4).
/// </summary>
public sealed class PkiTreeAndShellTests
{
    [Fact]
    public async Task ThePkiNode_StandsAfterTheGroupPolicyNodes_AndTheMergeKeepsIt()
    {
        var builder = new FakeDirectoryBuilder();
        builder.AddSampleCompany();
        await using var host = new ConnectionScopeHost(domains: [builder.Build()]);
        await using var window = host.CreateConnection();
        await window.ConnectAsync();
        var shell = window.Get<ShellViewModel>();
        await shell.InitializeAsync();
        var domain = shell.Tree.DomainNode!;
        await domain.EnsureChildrenLoadedAsync();

        var gpoNodes = domain.Children.TakeWhile(c => c is GroupPolicyNodeViewModel).Count();
        Assert.Equal(3, gpoNodes);
        Assert.IsType<PublicKeyServicesNodeViewModel>(domain.Children[gpoNodes]);
        Assert.Same(shell.Tree.PkiNode, domain.Children[gpoNodes]);

        await domain.RefreshAsync();
        Assert.IsType<GroupPolicyObjectsNodeViewModel>(domain.Children[0]);
        Assert.IsType<PublicKeyServicesNodeViewModel>(domain.Children[3]);

        // Without the Group Policy nodes the PKI node is the first child.
        await shell.ToggleGroupPolicyNodesCommand.ExecuteAsync(null);
        await B2Harness.WaitUntilAsync(() => !shell.Tree.IsGroupPolicyShown);
        Assert.IsType<PublicKeyServicesNodeViewModel>(domain.Children[0]);
    }

    [Fact]
    public async Task TheNode_HasTheFourDocuments_InPolish_AndRelocalizes()
    {
        var h = await PkiHarness.CreateAsync();
        using var shell = h.CreateShell();
        await shell.InitializeAsync();
        var node = shell.Tree.PkiNode!;

        Assert.Equal("Usługi kluczy publicznych", node.Name);
        Assert.Equal(PkiDocumentKind.Overview, node.Kind);
        Assert.Equal(
            ["Szablony certyfikatów", "Przegląd bezpieczeństwa AD CS", "Gotowość na silne mapowanie i NTAuth"],
            node.Children.Select(c => c.Name));
        Assert.Equal(
            [PkiDocumentKind.Templates, PkiDocumentKind.SecurityReview, PkiDocumentKind.Readiness],
            node.Children.OfType<PkiNodeViewModel>().Select(c => c.Kind));

        h.B2.Localizer.SetCulture(System.Globalization.CultureInfo.GetCultureInfo("en-US"));
        await B2Harness.WaitUntilAsync(() => node.Name == "Public Key Services");
        Assert.Equal("Certificate Templates", node.Children[0].Name);
    }

    [Fact]
    public async Task TheViewToggle_HidesAndShowsTheNode_ThroughTheSetting()
    {
        var h = await PkiHarness.CreateAsync();
        using var shell = h.CreateShell();
        await shell.InitializeAsync();
        Assert.True(shell.Tree.IsPkiShown);
        Assert.True(shell.IsPkiNodesShown);

        shell.Tree.PkiNode!.IsSelected = true;
        await shell.TogglePkiNodesCommand.ExecuteAsync(null);
        await B2Harness.WaitUntilAsync(() => !shell.Tree.IsPkiShown);
        Assert.False(h.B2.Settings.Current.Pki.ShowInTree);
        Assert.Null(shell.Tree.PkiNode);
        Assert.Empty(shell.Tree.DomainNode!.Children.OfType<PkiNodeViewModel>());
        Assert.False(shell.IsPkiNodesShown);
        Assert.False(shell.Tree.SelectedNode is PkiNodeViewModel);

        await shell.TogglePkiNodesCommand.ExecuteAsync(null);
        await B2Harness.WaitUntilAsync(() => shell.Tree.IsPkiShown);
        Assert.NotNull(shell.Tree.PkiNode);
    }

    [Fact]
    public async Task SelectingTheNodes_OpensTheirPagesOfTheCertificatesWindow()
    {
        var h = await PkiHarness.CreateAsync();
        var navigator = new RecordingPkiNavigator();
        using var shell = h.CreateShell(navigator);
        await shell.InitializeAsync();
        var node = shell.Tree.PkiNode!;

        node.IsSelected = true;
        foreach (var child in node.Children)
        {
            child.IsSelected = true;
        }

        node.IsSelected = true;

        Assert.Equal(
            [PkiPageKind.Overview, PkiPageKind.Templates, PkiPageKind.SecurityReview, PkiPageKind.Readiness, PkiPageKind.Overview],
            navigator.Opened.Select(r => r.Kind));
        Assert.Empty(shell.Documents.OfType<PkiDocumentBase>());
    }

    /// <summary>
    /// The view tells the tree that the keys move through it: a PKI node is selected without opening the Certificates window
    /// (which would take the keyboard); Enter (<see cref="NavigationTreeViewModel.ActivateSelected"/>) opens it, a click too.
    /// </summary>
    [Fact]
    public async Task KeyboardBrowsing_SelectsThePkiNodesWithoutOpeningThem_AndActivatingOpensThem()
    {
        var h = await PkiHarness.CreateAsync();
        var navigator = new RecordingPkiNavigator();
        using var shell = h.CreateShell(navigator);
        await shell.InitializeAsync();
        var node = shell.Tree.PkiNode!;

        shell.Tree.IsBrowsingByKeyboard = true;
        node.IsSelected = true;
        node.Children[0].IsSelected = true;
        Assert.Empty(navigator.Opened);
        Assert.Same(node.Children[0], shell.Tree.SelectedNode);

        // Other nodes open as they are reached, as before.
        var domain = shell.Tree.DomainNode!;
        await domain.EnsureChildrenLoadedAsync();
        var container = domain.Children.OfType<ContainerNodeViewModel>().First();
        container.IsSelected = true;
        await B2Harness.WaitUntilAsync(() => shell.SelectedDocument?.Location is { } location && Core.Ldap.DistinguishedName.AreEqual(location.BaseDn, container.Dn));

        node.Children[0].IsSelected = true;
        shell.Tree.ActivateSelected();
        Assert.Equal(PkiPageKind.Templates, Assert.Single(navigator.Opened).Kind);

        shell.Tree.IsBrowsingByKeyboard = false;
        node.IsSelected = true;
        Assert.Equal(PkiPageKind.Overview, navigator.Opened[^1].Kind);
    }

    [Fact]
    public async Task ThePalette_ListsThePkiCommands_AndTheyOpenTheWindow()
    {
        var h = await PkiHarness.CreateAsync();
        var navigator = new RecordingPkiNavigator();
        using var shell = h.CreateShell(navigator);
        await shell.InitializeAsync();

        // The P1 commands and the tree toggle; the window's own page commands are CertificatesShellTests'.
        Assert.Equal(
            ["pki.overview", "pki.templates", "pki.security", "pki.readiness", "view.pkiNodes"],
            shell.CommandDescriptors
                .Where(d => d.Id is PkiPageIds.Overview or PkiPageIds.Templates or PkiPageIds.SecurityReview or PkiPageIds.Readiness or "view.pkiNodes")
                .Select(d => d.Id));
        var templates = Assert.Single(shell.CommandDescriptors, d => d.Id == "pki.templates");
        Assert.Equal(h.B2.Localizer[L.PkiTemplates.Command], h.B2.Localizer[templates.TitleKey]);
        Assert.True(templates.Command.CanExecute(null));

        templates.Command.Execute(null);
        Assert.Equal(PkiPageKind.Templates, Assert.Single(navigator.Opened).Kind);
        Assert.Empty(shell.Documents.OfType<PkiDocumentBase>());
    }

    [Fact]
    public async Task ADocumentRequest_OfTheConnection_OpensItsPageOfTheWindow_WithWhatItNames()
    {
        var h = await PkiHarness.CreateAsync();
        var navigator = new RecordingPkiNavigator();
        using var shell = h.CreateShell(navigator);
        await shell.InitializeAsync();

        h.Services.RequestDocument(new PkiDocumentRequest(PkiDocumentKind.Templates) { TemplateCn = PublicKeyTemplates.Esc1 });
        h.Services.RequestDocument(new PkiDocumentRequest(PkiDocumentKind.Overview) { CaDn = h.Sample.RootCa });
        shell.OpenPki(new PkiDocumentRequest(PkiDocumentKind.SecurityReview) { FindingCode = PkiFindingCodes.TemplateWriteable });

        Assert.Equal([PkiPageKind.Templates, PkiPageKind.Overview, PkiPageKind.SecurityReview], navigator.Opened.Select(r => r.Kind));
        Assert.Equal(PublicKeyTemplates.Esc1, navigator.Opened[0].TemplateCn);
        Assert.Equal(h.Sample.RootCa, navigator.Opened[1].CaDn);
        Assert.Equal(PkiFindingCodes.TemplateWriteable, navigator.Opened[2].FindingCode);
    }

    [Fact]
    public async Task WithoutPkiServices_TheShellHasNoNode_AndTheCommandsAreDisabled()
    {
        var b2 = await B2Harness.CreateAsync();
        using var shell = b2.CreateShell();
        await shell.InitializeAsync();

        Assert.Null(shell.Tree.PkiNode);
        Assert.False(shell.OpenPkiOverviewCommand.CanExecute(null));
        Assert.False(shell.TogglePkiNodesCommand.CanExecute(null));
    }

    [Fact]
    public async Task Disconnected_TheOpenCommandsWait_ButTheToggleWorks()
    {
        var h = await PkiHarness.CreateAsync();
        using var shell = h.CreateShell(new RecordingPkiNavigator());
        await shell.InitializeAsync();
        Assert.True(shell.OpenPkiOverviewCommand.CanExecute(null));
        await h.B2.Sessions.DisconnectAsync();
        await B2Harness.WaitUntilAsync(() => !shell.OpenPkiOverviewCommand.CanExecute(null));

        Assert.False(shell.OpenPkiTemplatesCommand.CanExecute(null));
        Assert.True(shell.TogglePkiNodesCommand.CanExecute(null));
    }

}
