using AdMng.Presentation.Pki;
using AdMng.Presentation.Pki.Certificates;

namespace AdMng.Presentation.Tests.Pki;

/// <summary>
/// The P2a + P4a contract commit (docs/dev/p-certificate-services.md 3.12) on the Presentation side: the page requests of the
/// <i>Certyfikaty</i> window map the P1 document requests both ways and print their kind only, and every page has its own command
/// id (the P1 ids keep theirs). The records of <c>AdMng.Presentation.Pki.Certificates</c> are covered by <c>PkiContractTests</c>.
/// </summary>
public sealed class CertificatesContractTests
{
    [Theory]
    [InlineData(PkiDocumentKind.Overview, PkiPageKind.Overview)]
    [InlineData(PkiDocumentKind.Templates, PkiPageKind.Templates)]
    [InlineData(PkiDocumentKind.SecurityReview, PkiPageKind.SecurityReview)]
    [InlineData(PkiDocumentKind.Readiness, PkiPageKind.Readiness)]
    public void P1DocumentRequests_BecomePages_AndBack(PkiDocumentKind document, PkiPageKind page)
    {
        var request = new PkiDocumentRequest(document) { TemplateCn = "Podpis-Dokumentów", CaDn = "CN=Kontoso Wystawiający CA", FindingCode = "x" };

        var pageRequest = PkiPageRequest.From(request);

        Assert.Equal(page, pageRequest.Kind);
        Assert.Equal(request, pageRequest.ToDocumentRequest());
        Assert.Equal($"PkiPageRequest({page})", pageRequest.ToString());
    }

    [Fact]
    public void TheNewPages_HaveNoDocument_AndEveryPageHasItsOwnCommandId()
    {
        var ids = Enum.GetValues<PkiPageKind>().Select(PkiPageIds.Of).ToList();

        Assert.Null(new PkiPageRequest(PkiPageKind.Issue) { People = ["CN=Łucja Żółć-Nowak,DC=contoso,DC=test"] }.ToDocumentRequest());
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(["pki.overview", "pki.templates", "pki.security", "pki.readiness"],
            [PkiPageIds.Of(PkiPageKind.Overview), PkiPageIds.Of(PkiPageKind.Templates), PkiPageIds.Of(PkiPageKind.SecurityReview), PkiPageIds.Of(PkiPageKind.Readiness)]);
        Assert.Equal("pki.window", PkiPageIds.Of(PkiPageKind.Start));
    }
}
