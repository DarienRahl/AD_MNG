using AdMng.Core.Model;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Pki;
using AdMng.Presentation.Pki.Certificates;
using CommunityToolkit.Mvvm.Input;
using AdMng.Presentation.Services;

namespace AdMng.Presentation.Shell;

/// <summary>
/// AD CS in the main window (P1, docs/dev/p-certificate-services.md 2.5; P2a + P4a, 3.4): the PKI nodes of the tree, the
/// palette's <c>pki.overview</c>, <c>pki.templates</c>, <c>pki.security</c>, <c>pki.readiness</c> and <c>view.pkiNodes</c>
/// (<i>Widok → Usługi kluczy publicznych w drzewie</i>), and the documents' <c>DocumentRequested</c> (<i>Otwórz
/// szablon/urząd</i>). When the host can show the connection's <i>Certyfikaty</i> window (<see cref="IPkiNavigator.CanOpen"/>),
/// every entry point opens it on the matching page, the palette adds the window's own pages (<c>pki.window</c>,
/// <c>pki.directory</c>, <c>pki.folder</c>, <c>pki.caDatabase</c>, <c>pki.issue</c>, <c>pki.sigFromPfx</c> while
/// <see cref="CertificateFeatures.SigFiles"/>, <c>pki.checks</c>), and <i>Wystaw certyfikaty…</i>
/// (<c>object.issueCertificates</c>) of users, groups, OUs and a multi-selection opens the wizard with them. Otherwise – C's
/// fallback navigator, until item E – the P1 documents open as tabs, unchanged (one per kind; an open one is selected and
/// pointed at what the request names). The window has PKI documents when its tree has the <see cref="PkiViewModelFactory"/>
/// (<see cref="NavigationTreeViewModel.Pki"/>).
/// </summary>
public sealed partial class ShellViewModel
{
    private readonly IPkiNavigator? _pkiNavigator;
    private readonly IIssuanceSession? _issuance;
    private readonly CertificateFeatures _certificateFeatures;
    private IRelayCommand[]? _pkiStateCommands;

    /// <summary>The open PKI tabs.</summary>
    public IEnumerable<PkiDocumentBase> PkiDocuments => Documents.OfType<PkiDocumentBase>();

    /// <summary>The PKI node is shown in the tree (<i>Widok → Usługi kluczy publicznych w drzewie</i>).</summary>
    public bool IsPkiNodesShown => Tree.IsPkiShown;

    /// <summary>The host shows the connection's <i>Certyfikaty</i> window (the PKI entry points open it instead of tabs).</summary>
    public bool CanOpenCertificatesWindow => _pkiNavigator?.CanOpen == true;

    /// <summary>The connection's issuance state (the close question of <i>Rozłącz</i>), null in hosts without one.</summary>
    public IIssuanceSession? Issuance => _issuance;

    /// <summary>
    /// The PKI document the window is on (P1, docs/dev/p-certificate-services.md 2.5): the active PKI tab, null when none.
    /// The <c>pki.*</c> commands are kind-generic, so no arm needs the selected template or CA.
    /// </summary>
    public PkiDocumentBase? ActivePki() => SelectedTab switch
    {
        PkiDocumentBase pki => pki,
        _ => null,
    };

    /// <summary>The commands whose CanExecute depends on the session, the selection or the PKI services.</summary>
    private IRelayCommand[] PkiStateCommands => _pkiStateCommands ??=
    [
        OpenPkiOverviewCommand, OpenPkiTemplatesCommand, OpenPkiSecurityReviewCommand, OpenPkiReadinessCommand, TogglePkiNodesCommand,
        OpenCertificatesWindowCommand, OpenCertificatesInDirectoryCommand, OpenCertificatesInFolderCommand, OpenCertificatesCaDatabaseCommand,
        OpenCertificatesIssueCommand, OpenCertificatesSigFromPfxCommand, OpenCertificatesChecksCommand, IssueCertificatesCommand,
    ];

    /// <summary>
    /// Opens the PKI document a request names, or selects it when it is open (an open document is pointed at the request's
    /// template or CA through <see cref="IPkiRequestTarget"/>). Null when the window has no PKI services. The P1 tab path: the
    /// entry points take it only while the host cannot show the <i>Certyfikaty</i> window.
    /// </summary>
    public PkiDocumentBase? OpenPkiDocument(PkiDocumentRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Tree.Pki is not { } factory || _disposed)
        {
            return null;
        }

        var document = PkiDocuments.FirstOrDefault(d => PkiViewModelFactory.Matches(d, request));
        if (document is null)
        {
            document = (PkiDocumentBase)factory.Create(request);
            Documents.Add(document);
            document.LoadAsync().Forget();
        }
        else if (document is IPkiRequestTarget target)
        {
            target.Apply(request);
        }

        SelectedTab = document;
        return document;
    }

    /// <summary>
    /// The <c>pki.*</c> descriptors (kind-generic: the W6 documents need no type here), the tree toggle, <i>Wystaw certyfikaty…</i>
    /// and – when the host shows the <i>Certyfikaty</i> window – its own pages.
    /// </summary>
    private IEnumerable<CommandDescriptor> PkiCommandDescriptors()
    {
        const string tools = L.CommandCategories.Tools;
        const string view = L.CommandCategories.View;
        var descriptors = new List<CommandDescriptor>
        {
            new(PkiPageIds.Overview, L.Pki.OverviewCommand, tools, string.Empty, OpenPkiOverviewCommand),
            new(PkiPageIds.Templates, L.PkiTemplates.Command, tools, string.Empty, OpenPkiTemplatesCommand),
            new(PkiPageIds.SecurityReview, L.Pki.SecurityReviewCommand, tools, string.Empty, OpenPkiSecurityReviewCommand),
            new(PkiPageIds.Readiness, L.Pki.ReadinessCommand, tools, string.Empty, OpenPkiReadinessCommand),
        };
        if (CanOpenCertificatesWindow)
        {
            // The window's own pages exist only where the window can be shown (no tab path for them).
            descriptors.AddRange(
            [
                new(PkiPageIds.Window, L.CertificatesWindow.CommandKey(PkiPageKind.Start), tools, string.Empty, OpenCertificatesWindowCommand),
                new(PkiPageIds.InDirectory, L.CertificatesWindow.CommandKey(PkiPageKind.InDirectory), tools, string.Empty, OpenCertificatesInDirectoryCommand),
                new(PkiPageIds.InFolder, L.CertificatesWindow.CommandKey(PkiPageKind.InFolder), tools, string.Empty, OpenCertificatesInFolderCommand),
                new(PkiPageIds.CaDatabase, L.CertificatesWindow.CommandKey(PkiPageKind.CaDatabase), tools, string.Empty, OpenCertificatesCaDatabaseCommand),
                new(PkiPageIds.Issue, L.CertificatesWindow.CommandKey(PkiPageKind.Issue), tools, string.Empty, OpenCertificatesIssueCommand),
                new(PkiPageIds.Checks, L.CertificatesWindow.CommandKey(PkiPageKind.Checks), tools, string.Empty, OpenCertificatesChecksCommand),
            ]);
            if (_certificateFeatures.SigFiles)
            {
                descriptors.Insert(
                    descriptors.FindIndex(d => d.Id == PkiPageIds.Checks),
                    new(PkiPageIds.SigFromPfx, L.CertificatesWindow.CommandKey(PkiPageKind.SigFromPfx), tools, string.Empty, OpenCertificatesSigFromPfxCommand));
            }
        }

        descriptors.Add(new("view.pkiNodes", L.Pki.ToggleTreeCommand, view, string.Empty, TogglePkiNodesCommand));
        descriptors.Add(new(PkiPageIds.IssueForObjects, L.CertificatesWindow.IssueForObjectsCommand, L.CommandCategories.Object, string.Empty, IssueCertificatesCommand)
        {
            DisabledReason = p => !CanOpenCertificatesWindow ? Localizer[L.CertificatesWindow.Unavailable]
                : CanIssueCertificates(p as string) ? null
                : Localizer[L.CertificatesWindow.IssueForObjectsDisabled],
        });
        return descriptors;
    }

    /// <summary>Subscribes to the document requests of the window's PKI documents (constructor).</summary>
    private void AttachPki()
    {
        if (Tree.Pki is { } factory)
        {
            factory.Pki.DocumentRequested += OnPkiDocumentRequested;
        }

        Tree.PropertyChanged += OnTreePkiChanged;
    }

    /// <summary>Ends the subscriptions (Dispose).</summary>
    private void DetachPki()
    {
        if (Tree.Pki is { } factory)
        {
            factory.Pki.DocumentRequested -= OnPkiDocumentRequested;
        }

        Tree.PropertyChanged -= OnTreePkiChanged;
    }

    /// <summary>A PKI node was selected in the tree: its document or page opens (true when the node was one of them).</summary>
    private bool TryActivatePkiNode(TreeNodeViewModel node)
    {
        if (node is not PkiNodeViewModel pki)
        {
            return false;
        }

        OpenPki(pki.Request);
        return true;
    }

    private void OnPkiDocumentRequested(object? sender, PkiDocumentRequest request) =>
        _ = _lists.Dispatcher.RunAsync(() => OpenPki(request));

    /// <summary>A P1 document: the <i>Certyfikaty</i> window on its page when the host shows it, else the P1 tab (unchanged).</summary>
    private void OpenPki(PkiDocumentRequest request)
    {
        if (_disposed)
        {
            return;
        }

        if (_pkiNavigator is { CanOpen: true } navigator)
        {
            navigator.Open(PkiPageRequest.From(request));
            return;
        }

        OpenPkiDocument(request);
    }

    /// <summary>A page of the <i>Certyfikaty</i> window (only when the host shows it).</summary>
    private void OpenCertificatesPage(PkiPageRequest request)
    {
        if (!_disposed && _pkiNavigator is { CanOpen: true } navigator)
        {
            navigator.Open(request);
        }
    }

    private void OnTreePkiChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NavigationTreeViewModel.IsPkiShown))
        {
            OnPropertyChanged(nameof(IsPkiNodesShown));
        }
    }

    /// <summary><i>Usługi kluczy publicznych…</i>: the PKI overview.</summary>
    [RelayCommand(CanExecute = nameof(CanUsePki))]
    private void OpenPkiOverview() => OpenPki(new PkiDocumentRequest(PkiDocumentKind.Overview));

    /// <summary><i>Szablony certyfikatów…</i>.</summary>
    [RelayCommand(CanExecute = nameof(CanUsePki))]
    private void OpenPkiTemplates() => OpenPki(new PkiDocumentRequest(PkiDocumentKind.Templates));

    /// <summary><i>Przegląd bezpieczeństwa AD CS…</i> (the W6 document).</summary>
    [RelayCommand(CanExecute = nameof(CanUsePki))]
    private void OpenPkiSecurityReview() => OpenPki(new PkiDocumentRequest(PkiDocumentKind.SecurityReview));

    /// <summary><i>Gotowość na silne mapowanie i NTAuth…</i> (the W6 document).</summary>
    [RelayCommand(CanExecute = nameof(CanUsePki))]
    private void OpenPkiReadiness() => OpenPki(new PkiDocumentRequest(PkiDocumentKind.Readiness));

    /// <summary><i>Certyfikaty…</i> (<c>pki.window</c>): the window on <i>Start</i>.</summary>
    [RelayCommand(CanExecute = nameof(CanUseCertificatesWindow))]
    private void OpenCertificatesWindow() => OpenCertificatesPage(new PkiPageRequest(PkiPageKind.Start));

    /// <summary><c>pki.directory</c>: <i>W katalogu</i>.</summary>
    [RelayCommand(CanExecute = nameof(CanUseCertificatesWindow))]
    private void OpenCertificatesInDirectory() => OpenCertificatesPage(new PkiPageRequest(PkiPageKind.InDirectory));

    /// <summary><c>pki.folder</c>: <i>W folderze</i>.</summary>
    [RelayCommand(CanExecute = nameof(CanUseCertificatesWindow))]
    private void OpenCertificatesInFolder() => OpenCertificatesPage(new PkiPageRequest(PkiPageKind.InFolder));

    /// <summary><c>pki.caDatabase</c>: <i>W bazie urzędu</i>.</summary>
    [RelayCommand(CanExecute = nameof(CanUseCertificatesWindow))]
    private void OpenCertificatesCaDatabase() => OpenCertificatesPage(new PkiPageRequest(PkiPageKind.CaDatabase));

    /// <summary><c>pki.issue</c>: <i>Wystaw dla wielu osób…</i> without people.</summary>
    [RelayCommand(CanExecute = nameof(CanUseCertificatesWindow))]
    private void OpenCertificatesIssue() => OpenCertificatesPage(new PkiPageRequest(PkiPageKind.Issue));

    /// <summary><c>pki.sigFromPfx</c>: <i>Utwórz .sig z pliku .pfx…</i>.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenSigFromPfx))]
    private void OpenCertificatesSigFromPfx() => OpenCertificatesPage(new PkiPageRequest(PkiPageKind.SigFromPfx));

    /// <summary><c>pki.checks</c>: <i>Kontrole</i>.</summary>
    [RelayCommand(CanExecute = nameof(CanUseCertificatesWindow))]
    private void OpenCertificatesChecks() => OpenCertificatesPage(new PkiPageRequest(PkiPageKind.Checks));

    /// <summary>
    /// <i>Wystaw certyfikaty…</i> (<c>object.issueCertificates</c>): the wizard with the people of a tree node (<paramref name="dn"/>:
    /// a user, a group or an OU) or of the list's selection – its users, groups and OUs in the list's order (the wizard expands the
    /// groups and OUs to their users).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanIssueCertificates))]
    private void IssueCertificates(string? dn)
    {
        if (!CanIssueCertificates(dn))
        {
            return;
        }

        IReadOnlyList<string> people = dn is { Length: > 0 }
            ? [dn]
            : [.. OrderedSelection().Where(r => IsIssuanceKind(r.Kind)).Select(r => r.Dn)];
        OpenCertificatesPage(new PkiPageRequest(PkiPageKind.Issue) { People = people });
    }

    /// <summary><i>Widok → Usługi kluczy publicznych w drzewie</i> (shared by all windows: every tree follows the setting).</summary>
    [RelayCommand(CanExecute = nameof(CanUsePkiAlways))]
    private async Task TogglePkiNodesAsync()
    {
        await Settings.UpdateAsync(s => s.Pki.ShowInTree = !s.Pki.ShowInTree).ConfigureAwait(true);
        OnPropertyChanged(nameof(IsPkiNodesShown));
    }

    private bool CanUsePki() => (Tree.Pki is not null || CanOpenCertificatesWindow) && Sessions.Current is not null;

    private bool CanUsePkiAlways() => Tree.Pki is not null;

    private bool CanUseCertificatesWindow() => CanOpenCertificatesWindow && Sessions.Current is not null;

    private bool CanOpenSigFromPfx() => _certificateFeatures.SigFiles && CanUseCertificatesWindow();

    /// <summary>The window can be shown, and a tree node was given or the list's selection has a user, group or OU.</summary>
    private bool CanIssueCertificates(string? dn) =>
        CanUseCertificatesWindow() && (dn is { Length: > 0 } || CurrentSelection.Any(r => IsIssuanceKind(r.Kind)));

    /// <summary>The objects the wizard takes people from: users, groups and OUs (3.3, step <i>Osoby</i>).</summary>
    private static bool IsIssuanceKind(ObjectKind kind) =>
        kind is ObjectKind.User or ObjectKind.InetOrgPerson or ObjectKind.Group or ObjectKind.OrganizationalUnit;
}
