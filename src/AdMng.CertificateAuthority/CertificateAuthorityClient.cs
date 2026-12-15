using AdMng.Core.Directory;
using AdMng.Core.Pki.Ca;

namespace AdMng.CertificateAuthority;

/// <summary>
/// <see cref="ICertificateAuthorityClient"/> (docs/dev/p-certificate-services.md 3.3 <i>The transport</i>, 3.5): one STA worker per
/// session with the COM message filter of <c>AdMng.Outlook</c>; the window's credentials through the transport candidate the lab
/// picks (an own <c>ICertRequestD2</c> / <c>ICertAdminD2</c> client with <c>COAUTHIDENTITY</c> and packet privacy, MS-ICPR for
/// requests, or <c>certcli</c> / <c>certadm</c> under a <c>LOGON32_LOGON_NEW_CREDENTIALS</c> token with cloaking); the fallback
/// <c>certcli</c> / <c>certadm</c> under the Windows account only when the window's account is the Windows account
/// (<c>SessionLogon.IsWindowsAccount</c>). Off Windows: <see cref="CaClientState.NotSupported"/>. The constructor never touches
/// COM; nothing is persisted.
/// </summary>
public sealed class CertificateAuthorityClient : ICertificateAuthorityClient
{
    /// <inheritdoc />
    public CaClientAvailability GetAvailability(IDirectorySession session) =>
        throw new NotImplementedException("P4a B: CertificateAuthorityClient.GetAvailability (3.3).");

    /// <inheritdoc />
    public Task<ICertificateAuthoritySession> ConnectAsync(CaTarget target, IDirectorySession session, CancellationToken cancellationToken) =>
        throw new NotImplementedException("P4a B: CertificateAuthorityClient.ConnectAsync (3.5).");
}
