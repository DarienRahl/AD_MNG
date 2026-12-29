using System.Security.Cryptography;
using AdMng.Core.Directory;
using AdMng.Core.Pki.Requests;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Session;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// <i>Zapisz certyfikat…</i> (docs/dev/p2b-certificate-issuance.md 2, 8; <i>Wystaw certyfikat…</i> and <i>W bazie urzędu</i>):
/// the issued certificate with its chain from AD (<see cref="IssuerChain"/> over the CA certificates of the window's snapshot,
/// nothing downloaded) into the file the operator chose in a save dialog – <c>.pem</c>, <c>.p7b</c> or <c>.cer</c>
/// (<see cref="CertificateFileEncoder"/>). Only a certificate, never a key: an operator export, not a plan action. The page's
/// status line says how it ended; the path is never logged.
/// </summary>
internal static class CertificateFileSaver
{
    private const int MaximumNameLength = 80;

    /// <summary>Characters a Windows file name cannot have (the same on every platform, so that the tests see them too).</summary>
    private const string InvalidNameCharacters = "<>:\"/\\|?*";

    /// <summary>Saves <paramref name="certificateDer"/>; true when a file was written.</summary>
    public static async Task<bool> SaveAsync(IHasPageStatus page, CertificatesServices services, byte[] certificateDer, string? suggestedName)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(certificateDer);
        var localizer = services.Localizer;
        try
        {
            var snapshot = await services.Pki.Snapshot.GetAsync(false, null, services.Lifetime).ConfigureAwait(true);
            byte[][] candidates = [.. snapshot.TrustMaterial.Roots, .. snapshot.TrustMaterial.Intermediates];
            var chain = await Task.Run(() => IssuerChain.Build(certificateDer, candidates), services.Lifetime).ConfigureAwait(true);
            var path = await services.Ui.Files.SaveFileAsync(
                    localizer[L.CertificatesRequest.SaveTitle],
                    DefaultFileName(suggestedName, CertificateFileEncoder.Extension(CertificateFileFormat.Pem)),
                    [
                        new FileFilter(localizer[L.CertificatesRequest.SavePemFilter], "*.pem"),
                        new FileFilter(localizer[L.CertificatesRequest.SaveP7bFilter], "*.p7b"),
                        new FileFilter(localizer[L.CertificatesRequest.SaveCerFilter], "*.cer"),
                    ])
                .ConfigureAwait(true);
            if (path is null)
            {
                return false;
            }

            var format = CertificateFileEncoder.FormatOf(path);
            var content = CertificateFileEncoder.Encode(format, certificateDer, chain.Certificates);
            await File.WriteAllBytesAsync(path, content, services.Lifetime).ConfigureAwait(true);
            var name = Path.GetFileName(path);
            page.Status.Show(format != CertificateFileFormat.Cer && !chain.IsComplete
                ? PageStatus.Attention(
                    localizer.Format(L.CertificatesRequest.SaveDoneChainIncomplete, name), new PageStatusLog(L.CertificatesRequest.SaveDoneChainIncomplete))
                : PageStatus.Done(localizer.Format(L.CertificatesRequest.SaveDone, name), new PageStatusLog(L.CertificatesRequest.SaveDone)));
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException
            or CryptographicException or DirectoryException or SessionEndedException or InvalidOperationException)
        {
            var code = ResultCode.Of(ex);
            page.Status.Show(PageStatus.Error(
                PageStatusText.Failure(localizer[L.CertificatesRequest.SaveTitle], services.Errors.Translate(ex), null, code),
                new PageStatusLog(L.CertificatesRequest.SaveTitle).WithCode(code)));
            return false;
        }
    }

    /// <summary>A file name from a common name: no character a file name cannot have, no dot at either end, not too long.</summary>
    internal static string DefaultFileName(string? name, string extension)
    {
        var text = new string([.. (name ?? string.Empty).Trim().Select(c => char.IsControl(c) || InvalidNameCharacters.Contains(c) ? '_' : c)])
            .Trim('.', ' ');
        if (text.Length > MaximumNameLength)
        {
            text = text[..MaximumNameLength].TrimEnd('.', ' ');
        }

        return (text.Length == 0 ? "certificate" : text) + extension;
    }
}
