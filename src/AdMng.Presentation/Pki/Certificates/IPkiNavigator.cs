using AdMng.Core.Pki.Ca;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>The pages of the <i>Certyfikaty</i> window (docs/dev/p-certificate-services.md 3.4, decision 16), in the page list's order.</summary>
public enum PkiPageKind
{
    /// <summary><i>Start</i>: the CAs with health and roles, pending requests, expiring certificates, the checks' summary.</summary>
    Start,

    /// <summary><i>Usługi kluczy publicznych</i> (the P1 overview document as a page).</summary>
    Overview,

    /// <summary><i>Szablony certyfikatów</i> (P1).</summary>
    Templates,

    /// <summary><i>Przegląd bezpieczeństwa AD CS</i> (P1).</summary>
    SecurityReview,

    /// <summary><i>Gotowość na silne mapowanie i NTAuth</i> (P1).</summary>
    Readiness,

    /// <summary><i>W katalogu</i>: certificates published on accounts.</summary>
    InDirectory,

    /// <summary><i>W folderze</i>: the key files of the root folder.</summary>
    InFolder,

    /// <summary><i>W bazie urzędu</i>: the CA database views and actions.</summary>
    CaDatabase,

    /// <summary><i>Wystaw dla wielu osób…</i>: the wizard.</summary>
    Issue,

    /// <summary>
    /// <i>Utwórz .sig z pliku .pfx…</i>; the window has the page only while <see cref="CertificateFeatures.SigFiles"/>, and a
    /// request for it otherwise opens <i>Start</i>.
    /// </summary>
    SigFromPfx,

    /// <summary><i>Kontrole</i>.</summary>
    Checks,
}

/// <summary>
/// A request to open the connection's <i>Certyfikaty</i> window on a page (3.4): widens <see cref="PkiDocumentRequest"/> with the
/// new pages and keeps <see cref="TemplateCn"/>, <see cref="CaDn"/> and <see cref="FindingCode"/> (applied to the P1 pages through
/// <c>IPkiRequestTarget</c>), plus the people of <see cref="PkiPageKind.Issue"/>, the view of <see cref="PkiPageKind.CaDatabase"/>
/// and the folder of <see cref="PkiPageKind.InFolder"/>. <see cref="ToString"/> prints the kind only.
/// </summary>
/// <param name="Kind">The page.</param>
public sealed record PkiPageRequest(PkiPageKind Kind)
{
    /// <summary>The template the templates page selects (<i>Otwórz szablon</i>), its cn.</summary>
    public string? TemplateCn { get; init; }

    /// <summary>The enterprise CA the overview or the CA database selects, its DN.</summary>
    public string? CaDn { get; init; }

    /// <summary>The finding code the security review filters to.</summary>
    public string? FindingCode { get; init; }

    /// <summary>The people (DNs: users, groups, OUs) the wizard starts with (<i>Wystaw certyfikaty…</i>).</summary>
    public IReadOnlyList<string> People { get; init; } = [];

    /// <summary>The view of the CA database page.</summary>
    public CaView? View { get; init; }

    /// <summary>The request the CA database page selects (<i>Sprawdź w bazie urzędu</i>).</summary>
    public int? RequestId { get; init; }

    /// <summary>The requester the CA database page filters to (<c>DOMAIN\name</c>).</summary>
    public string? RequesterName { get; init; }

    /// <summary>
    /// <i>Sprawdź w bazie urzędu</i> of a submit without an answer and without a request ID (3.3): the CA database page lists the
    /// requests of <see cref="RequesterName"/> submitted at or after this time, every disposition (<c>CaViewQuery.SubmittedFrom</c>
    /// with no view). The caller passes the run's start (<c>KeyFileIssuance.RunTime</c>); the page subtracts its own margin for
    /// the clock difference to the CA.
    /// </summary>
    public DateTimeOffset? SubmittedFrom { get; init; }

    /// <summary>
    /// The folder of <i>W folderze</i> (else the <c>KeyFileRoot</c> setting; a path below the page's root folder selects that
    /// file or person folder instead) or the <c>.pfx</c> of <i>Utwórz .sig</i>.
    /// </summary>
    public string? Path { get; init; }

    /// <summary>
    /// The certificate the CA database page selects (<i>Odwołaj…</i> of <i>Kontrole</i>) or <i>W katalogu</i> selects (a row of
    /// <i>Kontrole</i>), its serial number.
    /// </summary>
    public string? SerialNumber { get; init; }

    /// <summary>
    /// <i>Odwołaj…</i> of <i>Kontrole</i> (3.6): the CA database page opens its revocation of the certificate it selects
    /// (<see cref="RequestId"/>, else <see cref="SerialNumber"/>, on the CA of <see cref="CaDn"/>) with this reason offered first –
    /// nothing is revoked before the operator confirms it in the preview (rule 5). Null: no action.
    /// </summary>
    public CaRevocationReason? Revoke { get; init; }

    /// <summary>The page of a P1 document request (the tree node, <i>Otwórz szablon/urząd</i> inside the window).</summary>
    public static PkiPageRequest From(PkiDocumentRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var kind = request.Kind switch
        {
            PkiDocumentKind.Overview => PkiPageKind.Overview,
            PkiDocumentKind.Templates => PkiPageKind.Templates,
            PkiDocumentKind.SecurityReview => PkiPageKind.SecurityReview,
            PkiDocumentKind.Readiness => PkiPageKind.Readiness,
            _ => throw new ArgumentOutOfRangeException(nameof(request)),
        };
        return new PkiPageRequest(kind) { TemplateCn = request.TemplateCn, CaDn = request.CaDn, FindingCode = request.FindingCode };
    }

    /// <summary>The P1 document request of a P1 page (the hosted document applies it); null for the new pages.</summary>
    public PkiDocumentRequest? ToDocumentRequest()
    {
        PkiDocumentKind? kind = Kind switch
        {
            PkiPageKind.Overview => PkiDocumentKind.Overview,
            PkiPageKind.Templates => PkiDocumentKind.Templates,
            PkiPageKind.SecurityReview => PkiDocumentKind.SecurityReview,
            PkiPageKind.Readiness => PkiDocumentKind.Readiness,
            _ => null,
        };
        return kind is { } document ? new PkiDocumentRequest(document) { TemplateCn = TemplateCn, CaDn = CaDn, FindingCode = FindingCode } : null;
    }

    /// <summary>The kind only (never a template name, DN, person or path).</summary>
    public override string ToString() => $"{nameof(PkiPageRequest)}({Kind})";
}

/// <summary>
/// The command ids of the window's entry points (3.4): the P1 ids keep their meaning and open the window on their page; the new
/// ids open the other pages; <c>object.issueCertificates</c> is <i>Wystaw certyfikaty…</i> of users, groups, OUs and a
/// multi-selection.
/// </summary>
public static class PkiPageIds
{
    public const string Window = "pki.window";
    public const string Overview = "pki.overview";
    public const string Templates = "pki.templates";
    public const string SecurityReview = "pki.security";
    public const string Readiness = "pki.readiness";
    public const string InDirectory = "pki.directory";
    public const string InFolder = "pki.folder";
    public const string CaDatabase = "pki.caDatabase";
    public const string Issue = "pki.issue";
    public const string SigFromPfx = "pki.sigFromPfx";
    public const string Checks = "pki.checks";

    /// <summary><i>Wystaw certyfikaty…</i> in the context menus of users, groups, OUs and a multi-selection.</summary>
    public const string IssueForObjects = "object.issueCertificates";

    /// <summary>The command id of a page (<see cref="Window"/> for <see cref="PkiPageKind.Start"/>).</summary>
    public static string Of(PkiPageKind kind) => kind switch
    {
        PkiPageKind.Start => Window,
        PkiPageKind.Overview => Overview,
        PkiPageKind.Templates => Templates,
        PkiPageKind.SecurityReview => SecurityReview,
        PkiPageKind.Readiness => Readiness,
        PkiPageKind.InDirectory => InDirectory,
        PkiPageKind.InFolder => InFolder,
        PkiPageKind.CaDatabase => CaDatabase,
        PkiPageKind.Issue => Issue,
        PkiPageKind.SigFromPfx => SigFromPfx,
        PkiPageKind.Checks => Checks,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}

/// <summary>
/// Opens the connection's <i>Certyfikaty</i> window (3.4; scoped – one per connection window; the App's <c>PkiNavigator</c>
/// creates the window from the connection's scope through <c>IWindowService</c>, owned by the connection window, one per
/// connection: a second open activates it) and navigates it. Replaces <c>ShellViewModel.OpenPkiDocument</c>: the tree node,
/// the <i>Narzędzia</i> menu, the palette and the context menus call it. May be called from the UI thread only.
/// <para><b>Between the waves</b> (3.13): item C registers the fallback <c>UnavailablePkiNavigator</c>
/// (<see cref="CanOpen"/> false, <see cref="Open"/> throws <see cref="InvalidOperationException"/>) with <c>TryAddScoped</c> in
/// <c>AddAdMngPki()</c>, and the shell's entry points call the navigator only when <see cref="CanOpen"/> – otherwise they keep
/// opening the P1 documents as tabs through <c>OpenPkiDocument</c>, so the App works unchanged until item E registers
/// <c>PkiNavigator</c> and removes the tab path with its callers.</para>
/// </summary>
public interface IPkiNavigator
{
    /// <summary>The host can show the window (false for C's fallback: hosts without the App, view-model tests without a fake, the App before item E).</summary>
    bool CanOpen { get; }

    /// <summary>Opens or activates the window and navigates it to <paramref name="request"/>'s page.</summary>
    void Open(PkiPageRequest request);
}
