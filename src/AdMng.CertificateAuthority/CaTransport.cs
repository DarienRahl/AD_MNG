using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using AdMng.Core.Directory;
using AdMng.Core.Pki.Ca;

namespace AdMng.CertificateAuthority;

/// <summary>
/// The late-bound CA objects of one session – the only place that creates COM objects (tests pass CLR fakes with the same
/// member names). Every member is called on the session's worker thread; the session releases what it got.
/// </summary>
internal interface ICaComObjects : IDisposable
{
    /// <summary><c>CertificateAuthority.Request</c> (<c>certcli</c>, <c>ICertRequest3</c>, MS-WCCE).</summary>
    object CreateRequest();

    /// <summary><c>CertificateAuthority.Admin</c> (<c>certadm</c>, <c>ICertAdmin2</c>, MS-CSRA).</summary>
    object CreateAdmin();

    /// <summary><c>CertificateAuthority.View</c> (<c>certadm</c>, <c>ICertView2</c>, MS-CSRA) – one per view read.</summary>
    object CreateView();
}

/// <summary>
/// How a session reaches the CA and with which account (docs/dev/p-certificate-services.md 3.3, <i>The transport</i>).
/// <para><b>Shipped:</b> <see cref="WindowsAccountCaTransport"/> – the fallback of 3.3: <c>certcli</c> / <c>certadm</c> under the
/// Windows account of the process, used only when the window's account is the Windows account (a window opened with other
/// credentials is <see cref="CaClientState.NeedsWindowsAccount"/>: the CA pages and the issuance say which account they would use
/// and do not run).</para>
/// <para><b>Not shipped yet</b> (until the lab decides, 3.9 item 1 and 3.11 item 2): a transport with
/// <see cref="UsesWindowCredentials"/> = true that acts with the window's typed credentials. It takes the window's logon with
/// <c>SessionLogons.Of(session)</c> in <see cref="Open"/> (an in-memory copy, disposed with the returned objects, never stored –
/// rule 2) and is one of the three candidates of 3.3: (1) an own <c>ICertRequestD2</c> / <c>ICertAdminD2</c> client –
/// <c>CoCreateInstanceEx</c> on the CA host with a <c>COAUTHIDENTITY</c> and <c>CoSetProxyBlanket</c> (packet privacy, Kerberos);
/// (2) an own MS-ICPR client (<c>ICertPassage</c> over plain RPC – requests only; the database still needs MS-CSRA); (3)
/// <c>certcli</c> / <c>certadm</c> created on the worker while it impersonates a <c>LOGON32_LOGON_NEW_CREDENTIALS</c> token with
/// COM cloaking (like <c>runas /netonly</c>; the token reverted and closed when the returned objects are disposed, on the worker).
/// The client picks it by <see cref="UsesWindowCredentials"/>; nothing else changes – the session, the worker and the queue rules
/// stay the same.</para>
/// <para><b>Packet privacy.</b> <c>certcli</c> (since Windows Vista) and <c>certadm</c> set
/// <c>RPC_C_AUTHN_LEVEL_PKT_PRIVACY</c> on their own DCOM proxies to <c>ICertRequestD</c> and <c>ICertAdminD</c> – which is why
/// they work against a CA that enforces encrypted requests (<c>IF_ENFORCEENCRYPTICERTREQUEST</c>, the ESC11 fix, and
/// <c>IF_ENFORCEENCRYPTICERTADMIN</c>; the lab confirms it, 3.9 item 1); an own client must set it with <c>CoSetProxyBlanket</c>.
/// Never CertEnroll's enrollment policy and never <c>/certsrv</c> (rule 4).</para>
/// </summary>
internal interface ICaTransport
{
    /// <summary>The transport acts with the window's typed credentials (false: the Windows account of the process only).</summary>
    bool UsesWindowCredentials { get; }

    /// <summary>On the session's worker thread: the object source for <paramref name="session"/>'s window.</summary>
    ICaComObjects Open(CaTarget target, IDirectorySession session);
}

/// <summary>
/// The fallback transport of 3.3 (the one shipped until the lab decides): <c>certcli</c> / <c>certadm</c> through their ProgIDs,
/// under the Windows account of the process. <c>certadm</c> may be missing without RSAT (3.9 item 1): the objects are created
/// on first use, so requests work without it and the database calls fail with <see cref="CaErrorKind.NotSupported"/>.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsAccountCaTransport : ICaTransport
{
    public const string RequestProgId = "CertificateAuthority.Request";
    public const string AdminProgId = "CertificateAuthority.Admin";
    public const string ViewProgId = "CertificateAuthority.View";

    public bool UsesWindowCredentials => false;

    public ICaComObjects Open(CaTarget target, IDirectorySession session) => new ProgIdObjects();

    public override string ToString() => nameof(WindowsAccountCaTransport);

    private sealed class ProgIdObjects : ICaComObjects
    {
        public object CreateRequest() => Create(RequestProgId);

        public object CreateAdmin() => Create(AdminProgId);

        public object CreateView() => Create(ViewProgId);

        public void Dispose()
        {
            // Nothing held: the session releases the objects it created.
        }

        private static object Create(string progId)
        {
            var type = Type.GetTypeFromProgID(progId) ?? throw new COMException(null, CaErrors.ClassNotRegistered);
            return Activator.CreateInstance(type) ?? throw new COMException(null, CaErrors.ClassNotRegistered);
        }
    }
}
