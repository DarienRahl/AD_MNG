using AdMng.Core.Directory;
using AdMng.Core.Pki.Ca;

namespace AdMng.CertificateAuthority;

/// <summary>
/// <see cref="ICertificateAuthorityClient"/> (docs/dev/p-certificate-services.md 3.3 <i>The transport</i>, 3.5): one STA worker per
/// session (<see cref="CaWorker"/>) with the COM message filter of <c>AdMng.Outlook</c>, <c>certcli</c> / <c>certadm</c> through
/// late binding (no <c>COMReference</c>; every Windows call guarded), packet privacy as <see cref="ICaTransport"/> describes.
/// <para><b>The transport.</b> Until the lab decides (3.9 item 1), the fallback of 3.3 ships: <c>certcli</c> / <c>certadm</c>
/// under the Windows account of the process, used only when the window's account is the Windows account (a window opened with
/// other credentials is <see cref="CaClientState.NeedsWindowsAccount"/>, a simple-bind window
/// <see cref="CaClientState.NoWindowsLogon"/>). The credential transport plugs in through <see cref="ICaTransport"/> without
/// changing the session. Off Windows: <see cref="CaClientState.NotSupported"/>. The constructor never touches COM; nothing is
/// persisted or logged.</para>
/// <para><b>Time-outs.</b> Every call – <see cref="ConnectAsync"/> included – fails with <see cref="CaErrorKind.Timeout"/> after
/// <see cref="CallTimeout"/>, counted from the moment it is queued on the session's worker (the queue rules of
/// <see cref="ICertificateAuthoritySession"/>): two minutes – above the time an RPC needs to report an unreachable host (about
/// 20–45 s for the endpoint mapper and the TCP retries, so that case is reported as <see cref="CaErrorKind.Unreachable"/>), above
/// a CRL publication or a view batch on a busy CA, and short enough that a run against a CA that hangs ends (the executor's CA
/// steps pass no token). <c>DisposeAsync</c> of a session returns within <see cref="DisposeBound"/>: the worker releases the COM
/// objects at once when it is free; a worker stuck in a DCOM call is abandoned and releases them when the call returns.</para>
/// </summary>
public sealed class CertificateAuthorityClient : ICertificateAuthorityClient
{
    /// <summary>The call time-out of every CA call, counted from queuing.</summary>
    public static readonly TimeSpan CallTimeout = TimeSpan.FromMinutes(2);

    /// <summary>The bound of a session's <c>DisposeAsync</c> (far below <see cref="CallTimeout"/>).</summary>
    public static readonly TimeSpan DisposeBound = TimeSpan.FromSeconds(5);

    private readonly ICaTransport? _transport;
    private readonly CaClientOptions _options;
    private readonly Lazy<string?> _windowsAccount;

    /// <summary>The client of the App: the Windows-account transport on Windows, none elsewhere.</summary>
    public CertificateAuthorityClient()
        : this(transport: null, options: null)
    {
    }

    /// <param name="transport">The transport (tests pass one with CLR fakes); null: <see cref="WindowsAccountCaTransport"/> on Windows, none elsewhere.</param>
    /// <param name="options">Time-outs, clock and releaser (null: the defaults).</param>
    internal CertificateAuthorityClient(ICaTransport? transport, CaClientOptions? options = null)
    {
        _transport = transport ?? (OperatingSystem.IsWindows() ? new WindowsAccountCaTransport() : null);
        _options = options ?? new CaClientOptions();
        _windowsAccount = new Lazy<string?>(_options.WindowsAccountName);
    }

    /// <inheritdoc />
    public CaClientAvailability GetAvailability(IDirectorySession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (_transport is null)
        {
            return new CaClientAvailability(CaClientState.NotSupported);
        }

        return session.Info.Authentication switch
        {
            AuthenticationMode.CurrentUser => new CaClientAvailability(CaClientState.Available) { AccountName = _windowsAccount.Value },
            AuthenticationMode.Credentials when _transport.UsesWindowCredentials =>
                new CaClientAvailability(CaClientState.Available) { AccountName = session.Info.BoundIdentity },
            AuthenticationMode.Credentials => new CaClientAvailability(CaClientState.NeedsWindowsAccount) { AccountName = _windowsAccount.Value },
            _ => new CaClientAvailability(CaClientState.NoWindowsLogon),
        };
    }

    /// <inheritdoc />
    /// <exception cref="CertificateAuthorityException">
    /// <see cref="CaErrorKind.NotSupported"/> when <see cref="GetAvailability"/> is not <see cref="CaClientState.Available"/>; the
    /// classified failure of the first call (<see cref="CaErrorKind.Unreachable"/>, <see cref="CaErrorKind.AccessDenied"/>,
    /// <see cref="CaErrorKind.Timeout"/>, …).
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public async Task<ICertificateAuthoritySession> ConnectAsync(CaTarget target, IDirectorySession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(session);
        if (GetAvailability(session).State != CaClientState.Available || _transport is null)
        {
            throw new CertificateAuthorityException(CaErrorKind.NotSupported);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var caSession = new CertificateAuthoritySession(target, _transport, _options);
        try
        {
            await caSession.OpenAsync(session, cancellationToken).ConfigureAwait(false);
            return caSession;
        }
        catch
        {
            await caSession.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public override string ToString() => nameof(CertificateAuthorityClient);
}

/// <summary>The time-outs, clock and seams of <see cref="CertificateAuthorityClient"/> (tests shorten them and pass a fake clock).</summary>
internal sealed record CaClientOptions
{
    /// <summary>The call time-out (<see cref="CertificateAuthorityClient.CallTimeout"/>).</summary>
    public TimeSpan CallTimeout { get; init; } = CertificateAuthorityClient.CallTimeout;

    /// <summary>The dispose bound (<see cref="CertificateAuthorityClient.DisposeBound"/>).</summary>
    public TimeSpan DisposeBound { get; init; } = CertificateAuthorityClient.DisposeBound;

    /// <summary>The clock of the time-outs.</summary>
    public TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>Register the COM message filter on the worker (null: on Windows).</summary>
    public bool? UseMessageFilter { get; init; }

    /// <summary>Releases one late-bound object (<see cref="CaComRelease.Release"/>; tests record it).</summary>
    public Action<object> Release { get; init; } = CaComRelease.Release;

    /// <summary>The Windows account of the process as <c>DOMAIN\name</c>, for the page text (read once, lazily).</summary>
    public Func<string?> WindowsAccountName { get; init; } = DefaultWindowsAccountName;

    private static string? DefaultWindowsAccountName()
    {
        try
        {
            return OperatingSystem.IsWindows() ? Environment.UserDomainName + "\\" + Environment.UserName : null;
        }
        catch (Exception ex) when (ex is PlatformNotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }
}
