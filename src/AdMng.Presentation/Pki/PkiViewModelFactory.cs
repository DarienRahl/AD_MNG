using AdMng.Presentation.Shell;

namespace AdMng.Presentation.Pki;

/// <summary>
/// Creates the PKI documents (scoped, docs/dev/p-certificate-services.md 2.5): the overview and templates documents (W5) and,
/// through <c>PkiViewModelFactory.Security.cs</c>, the security review and the readiness report (W6) – the pages of the
/// <i>Certyfikaty</i> window (one per kind). <see cref="Matches"/> says whether a document is the one a request names.
/// </summary>
/// <param name="pki">The window's PKI services (the node and the tree use them too).</param>
public sealed partial class PkiViewModelFactory(PkiServices pki)
{
    /// <summary>The window's PKI services.</summary>
    public PkiServices Pki { get; } = pki ?? throw new ArgumentNullException(nameof(pki));

    /// <summary>A new document for <paramref name="request"/> (not loaded yet: the window calls its <c>LoadAsync</c>).</summary>
    public IShellDocument Create(PkiDocumentRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Kind switch
        {
            PkiDocumentKind.SecurityReview => CreateSecurity(request),
            PkiDocumentKind.Readiness => CreateReadiness(request),
            PkiDocumentKind.Templates => new PkiTemplatesDocumentViewModel(Pki, request),
            _ => new PkiOverviewDocumentViewModel(Pki, request),
        };
    }

    /// <summary>The <paramref name="document"/> is the one <paramref name="request"/> names.</summary>
    public static bool Matches(IShellDocument document, PkiDocumentRequest request)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(request);
        return request.Kind switch
        {
            PkiDocumentKind.SecurityReview or PkiDocumentKind.Readiness => MatchesSecurity(document, request),
            PkiDocumentKind.Templates => document is PkiTemplatesDocumentViewModel,
            _ => document is PkiOverviewDocumentViewModel,
        };
    }
}

/// <summary>
/// A PKI document that points at what a request names when it is already there (<i>Otwórz szablon</i> selects the template,
/// <i>Otwórz urząd</i> the CA): the <i>Certyfikaty</i> window calls <see cref="Apply"/> when it shows the page for a request.
/// </summary>
public interface IPkiRequestTarget
{
    /// <summary>Selects what <paramref name="request"/> names (its <c>TemplateCn</c> / <c>CaDn</c> / <c>FindingCode</c>), when the document shows it.</summary>
    void Apply(PkiDocumentRequest request);
}
