using AdMng.Core.Directory;

namespace AdMng.Core.Pki.Ca;

/// <summary>Whether the CA client can work for a connection window (docs/dev/p-certificate-services.md 3.3, <i>The transport</i>).</summary>
public enum CaClientState
{
    /// <summary>The CA can be reached with the window's account.</summary>
    Available,

    /// <summary>
    /// The transport can use only the Windows account and the window was opened with other credentials: the CA pages and the
    /// issuance say which account they would use and do not run (the fallback of 3.3).
    /// </summary>
    NeedsWindowsAccount,

    /// <summary>A simple-bind window (a DN): there is no Windows logon to reach the CA with.</summary>
    NoWindowsLogon,

    /// <summary>Not Windows (Linux tests, a host without the client).</summary>
    NotSupported,
}

/// <summary>What <see cref="ICertificateAuthorityClient.GetAvailability"/> says. <see cref="ToString"/> prints the state only.</summary>
/// <param name="State">The state.</param>
public sealed record CaClientAvailability(CaClientState State)
{
    /// <summary>The account the CA calls use or would use (<c>DOMAIN\name</c>, a UPN or the Windows account), for the page text.</summary>
    public string? AccountName { get; init; }

    /// <summary>The state only.</summary>
    public override string ToString() => $"{nameof(CaClientAvailability)}({State})";
}

/// <summary>
/// The CA client (docs/dev/p-certificate-services.md 3.5; implementation <c>CertificateAuthorityClient</c> in
/// <c>AdMng.CertificateAuthority</c>, App only, Windows at run time): opens a session to one CA with the connection window's
/// credentials over DCOM/RPC with packet privacy (rule 4: the only new path outside the directory session – never CertEnroll's
/// enrollment policy, never <c>/certsrv</c>). The constructor touches no COM. Thread-safe.
/// <para><b>Cancellation and time-outs</b> (this interface and <see cref="ICertificateAuthoritySession"/>): a cancelled token
/// always surfaces as <see cref="OperationCanceledException"/> – never as a <see cref="CertificateAuthorityException"/> with
/// <see cref="CaErrorKind.Cancelled"/>, which is the kind callers <i>report</i> a cancellation with. A call that gets no answer
/// fails with <see cref="CaErrorKind.Timeout"/> after the client's own call time-out (fixed and documented by the
/// implementation, counted from the moment the call is queued – the queue rules of <see cref="ICertificateAuthoritySession"/>;
/// the DCOM call may still complete on the CA). The executor's CA steps pass no token and rely on that time-out.
/// <see cref="ConnectAsync"/> is bounded by the same time-out.</para>
/// </summary>
public interface ICertificateAuthorityClient
{
    /// <summary>Whether the CA can be reached for <paramref name="session"/>'s window, and with which account. No network call.</summary>
    CaClientAvailability GetAvailability(IDirectorySession session);

    /// <summary>
    /// A session to <paramref name="target"/> with the window's credentials (the logon of <paramref name="session"/>; never a
    /// stored credential). Failures throw <see cref="CertificateAuthorityException"/> (<see cref="CaErrorKind.NotSupported"/>
    /// when <see cref="GetAvailability"/> is not <see cref="CaClientState.Available"/>).
    /// </summary>
    Task<ICertificateAuthoritySession> ConnectAsync(CaTarget target, IDirectorySession session, CancellationToken cancellationToken);
}

/// <summary>
/// One CA, opened by <see cref="ICertificateAuthorityClient.ConnectAsync"/> (3.5): every call runs on the client's STA worker,
/// is async and cancellable on the client side only (a DCOM call in flight completes on the CA – a cancelled submit may have
/// issued). Failures throw <see cref="CertificateAuthorityException"/> with value-free messages; cancellation and time-outs as
/// <see cref="ICertificateAuthorityClient"/> says. Dispose to release the COM objects and the logon.
/// <para><b>The worker's queue</b> (binding for the implementation; the executor's CA steps pass no token, so these rules are
/// what ends a run against a CA that hangs):</para>
/// <list type="bullet">
/// <item>Calls run one at a time in the order they were queued. The call time-out counts from the moment a call is queued, so a
/// call waiting behind a hung one times out as well.</item>
/// <item>A call that timed out or was cancelled <b>before the worker started it</b> is removed and never runs – not later, and
/// not during <see cref="IAsyncDisposable.DisposeAsync"/>; its time-out is a <see cref="CaErrorKind.Timeout"/> with
/// <see cref="CertificateAuthorityException.NotSent"/> (a cancellation, as always, an <see cref="OperationCanceledException"/>).
/// A call in flight that times out is reported without that flag: it may complete on the CA, and its late result is
/// dropped.</item>
/// <item><see cref="IAsyncDisposable.DisposeAsync"/> returns within a fixed bound (documented by the implementation, at most
/// the call time-out): it removes the queued calls, releases the COM objects and the logon when the worker is free, and
/// otherwise abandons a worker stuck in a DCOM call – that call ends on its own, the worker then releases what it holds and
/// runs nothing else. A caller (the executor's <c>finally</c>, the <c>CaSessionCache</c>) is never held longer than the
/// bound.</item>
/// </list>
/// </summary>
public interface ICertificateAuthoritySession : IAsyncDisposable
{
    /// <summary>The CA.</summary>
    CaTarget Target { get; }

    /// <summary>The operator's roles (MS-CSRA <c>GetMyRoles</c>).</summary>
    Task<CaRoles> GetMyRolesAsync(CancellationToken cancellationToken);

    /// <summary>Submits a request (MS-WCCE). A refused request is a result (<see cref="CaSubmitDisposition.Denied"/>, <see cref="CaSubmitDisposition.Error"/>), not an exception.</summary>
    Task<CaSubmitResult> SubmitAsync(CaSubmitRequest request, CancellationToken cancellationToken);

    /// <summary>Retrieves a pending request's answer by its ID (MS-WCCE retrieve).</summary>
    Task<CaSubmitResult> RetrieveAsync(int requestId, CancellationToken cancellationToken);

    /// <summary>
    /// Streams a view (MS-CSRA <c>ICertView</c>): rows enumerated in batches of <see cref="CaViewQuery.BatchSize"/> on the worker;
    /// the token ends the enumeration between batches.
    /// </summary>
    IAsyncEnumerable<IReadOnlyList<CaRow>> ReadViewAsync(CaViewQuery query, CancellationToken cancellationToken);

    /// <summary>The CA's enrollment-agent restrictions; <see cref="CaAgentRestrictions.NotReadable"/> when the role does not allow reading them.</summary>
    Task<CaAgentRestrictions> GetEnrollmentAgentRestrictionsAsync(CancellationToken cancellationToken);

    /// <summary>Approves a pending request (<c>ResubmitRequest</c>, <i>Officer</i>); the answer says whether it was issued.</summary>
    Task<CaSubmitResult> ApproveAsync(int requestId, CancellationToken cancellationToken);

    /// <summary>Denies a pending request (<c>DenyRequest</c>, <i>Officer</i>).</summary>
    Task DenyAsync(int requestId, CancellationToken cancellationToken);

    /// <summary>Revokes a certificate (<c>RevokeCertificate</c>, <i>Officer</i>); null <paramref name="effectiveAt"/>: now.</summary>
    Task RevokeAsync(string serialNumber, CaRevocationReason reason, DateTimeOffset? effectiveAt, CancellationToken cancellationToken);

    /// <summary>Takes a <see cref="CaRevocationReason.CertificateHold"/> revocation back (<c>RevokeCertificate</c> with the unrevoke reason, <i>Officer</i>).</summary>
    Task UnrevokeAsync(string serialNumber, CancellationToken cancellationToken);

    /// <summary>Publishes CRLs (<c>PublishCRLs</c>, <i>Administrator</i>).</summary>
    Task PublishCrlAsync(CaCrlPublish kind, CancellationToken cancellationToken);
}
