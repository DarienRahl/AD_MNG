using AdMng.Presentation.Infrastructure;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>The pages of the <i>Certyfikaty</i> window (docs/dev/p-certificate-services.md 3.4): which view model each page is.</summary>
public sealed partial class CertificatesViewModel
{
    /// <summary>
    /// The view model of <paramref name="kind"/>'s page, created when the page is first shown: the P1 documents through the window's
    /// own <see cref="PkiViewModelFactory"/> (with the request's template, CA or finding), the window's pages over
    /// <see cref="Certificates"/> (each page derives from <see cref="CertificatesPageBase"/> and takes <see cref="Navigate"/>).
    /// </summary>
    private object CreatePage(PkiPageKind kind, PkiPageRequest? request) => kind switch
    {
        PkiPageKind.Overview or PkiPageKind.Templates or PkiPageKind.SecurityReview or PkiPageKind.Readiness =>
            _documents.Create((request ?? new PkiPageRequest(kind)).ToDocumentRequest()!),
        PkiPageKind.Start => new CertificatesStartPageViewModel(Certificates, Navigate),
        PkiPageKind.InDirectory => new CertificatesDirectoryPageViewModel(Certificates, Navigate),
        PkiPageKind.InFolder => new CertificatesFolderPageViewModel(Certificates, Navigate),
        PkiPageKind.Checks => new CertificatesChecksPageViewModel(Certificates, Navigate),
        PkiPageKind.CaDatabase => new CertificatesCaDatabasePageViewModel(Certificates, Navigate),
        PkiPageKind.Issue => new CertificatesIssuePageViewModel(Certificates, Navigate),
        PkiPageKind.Request => new CertificatesRequestPageViewModel(Certificates, Navigate),
        PkiPageKind.SigFromPfx => new CertificatesSigFromPfxPageViewModel(Certificates, Navigate),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>A page of the window asks for another page (its links and row actions).</summary>
    private void Navigate(PkiPageRequest request) => NavigateAsync(request).Forget();
}
