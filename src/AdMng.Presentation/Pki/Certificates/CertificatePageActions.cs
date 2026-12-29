using AdMng.Core.Directory;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Session;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>The row actions the inventory pages share (docs/dev/p-certificate-services.md 3.6, decision 13).</summary>
internal static class CertificatePageActions
{
    /// <summary>
    /// <i>Historia w bazie urzędu</i> of an account: its requester name (<c>DOMAIN\sAMAccountName</c>, read on the session DC through
    /// the issuance's people reader) on the CA database page. An account that is no user (a computer, a contact) or cannot be read
    /// is said on the page's line.
    /// </summary>
    public static async Task ShowHistoryAsync(IHasPageStatus page, CertificatesServices services, string accountDn, Action<PkiPageRequest> navigate)
    {
        string? requester = null;
        try
        {
            var people = await services.Issuance.ReadPeopleAsync([accountDn], services.Lifetime).ConfigureAwait(true);
            requester = people.FirstOrDefault()?.RequesterName;
        }
        catch (Exception ex) when (ex is DirectoryException or SessionEndedException or InvalidOperationException)
        {
            page.Status.Show(PageStatus.Error(services.Errors.Translate(ex), new PageStatusLog(L.CertificatesInventory.ShowHistory).WithCode(ResultCode.Of(ex))));
            return;
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (requester is null)
        {
            page.Status.Show(PageStatus.Attention(
                services.Localizer[L.CertificatesInventory.HistoryNotAvailable], new PageStatusLog(L.CertificatesInventory.HistoryNotAvailable)));
            return;
        }

        navigate(new PkiPageRequest(PkiPageKind.CaDatabase) { RequesterName = requester });
    }

    /// <summary><i>Otwórz folder</i>: Explorer with the file (or folder) selected; a failure is said on the page's line.</summary>
    public static void ShowInFolder(IHasPageStatus page, CertificatesServices services, string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        if (!services.Dialogs.ShowInFolder(path))
        {
            page.Status.Show(PageStatus.Error(services.Localizer[L.CertificatesInventory.OpenFolderFailed], new PageStatusLog(L.CertificatesInventory.OpenFolderFailed)));
        }
    }
}
