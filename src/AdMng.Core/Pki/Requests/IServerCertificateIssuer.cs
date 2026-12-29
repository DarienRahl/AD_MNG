using System.Globalization;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Core.Pki.Requests;

/// <summary>Where the issuance of a server certificate ended (docs/dev/p2b-certificate-issuance.md 6).</summary>
public enum ServerCertificateStatus
{
    /// <summary>Issued and the <c>.pfx</c> written.</summary>
    Issued,

    /// <summary>The CA holds the request: the key is gone, so the request should be denied.</summary>
    Pending,

    /// <summary>The CA denied the request.</summary>
    Denied,

    /// <summary>Failed before, at or after the CA (<see cref="ServerCertificateOutcome.Error"/> or <see cref="ServerCertificateOutcome.Failure"/>).</summary>
    Failed,

    /// <summary>Cancelled; the CA may have issued (<see cref="ServerCertificateOutcome.MayHaveIssued"/>).</summary>
    Cancelled,

    /// <summary>Issued, but the <c>.pfx</c> was not written: only its sealed bytes are held, for <i>Zapisz ponownie…</i>.</summary>
    FileNotWritten,
}

/// <summary>Why an issuance failed on the program's side, without a CA error.</summary>
public enum ServerCertificateFailure
{
    /// <summary>The chosen file name or folder cannot be written (nothing was sent; <see cref="ServerCertificateOutcome.File"/> says why).</summary>
    FileNotWritable,

    /// <summary>The key or the request could not be built (nothing was sent).</summary>
    RequestNotBuilt,

    /// <summary>The CA issued but its certificate did not come back: revoke it.</summary>
    CertificateNotRetrieved,

    /// <summary>The certificate is unreadable or not of the generated key: no file was written; revoke it.</summary>
    CertificateUnusable,
}

/// <summary>
/// What <see cref="IServerCertificateIssuer"/> did. It never holds a key or a password: the key is zeroed once the
/// <c>.pfx</c> is sealed, and a file that could not be written stays as its encrypted bytes (<see cref="SealedPfx"/>).
/// <see cref="ToString"/> prints the status and kinds only.
/// </summary>
/// <param name="Status">Where it ended.</param>
public sealed record ServerCertificateOutcome(ServerCertificateStatus Status)
{
    /// <summary>The CA's answer, null when nothing was submitted.</summary>
    public CaSubmitResult? Submit { get; init; }

    /// <summary>The issued certificate's DER.</summary>
    public byte[]? CertificateDer { get; init; }

    /// <summary>The issued certificate's fields.</summary>
    public CertificateSummary? Certificate { get; init; }

    /// <summary>The file written and the earlier file renamed, or why nothing was written.</summary>
    public KeyFileWriteOutcome? File { get; init; }

    /// <summary>The encrypted <c>.pfx</c> of a <see cref="ServerCertificateStatus.FileNotWritten"/> outcome, else null.</summary>
    public byte[]? SealedPfx { get; init; }

    /// <summary>The CA error of a denied, failed or cancelled issuance.</summary>
    public CaErrorKind? Error { get; init; }

    /// <summary>A submit without an answer that may have reached the CA: it may have issued.</summary>
    public bool MayHaveIssued { get; init; }

    /// <summary>Why it failed on the program's side.</summary>
    public ServerCertificateFailure? Failure { get; init; }

    /// <summary>The status and kinds only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(ServerCertificateOutcome)}({Status}{(Error is { } error ? ", " + error : string.Empty)}{(Failure is { } failure ? ", " + failure : string.Empty)}, sealed {SealedPfx is not null})");
}

/// <summary>
/// Issues a server certificate with a key made in memory (docs/dev/p2b-certificate-issuance.md 5, 6; implementation
/// <c>ServerCertificateIssuer</c> in <c>AdMng.Pki</c>): the folder takes a file → RSA key → PKCS#10 → MS-WCCE submit with
/// <c>CertificateTemplate:&lt;cn&gt;</c> → the certificate checked against the key → the <c>.pfx</c> sealed (the key zeroed) →
/// written. Never throws for a CA or file failure – the outcome says it. Nothing touches a Windows key store, nothing is
/// logged.
/// </summary>
public interface IServerCertificateIssuer
{
    /// <summary>
    /// Issues the certificate of <paramref name="step"/> (server kind) through <paramref name="ca"/>, sealed with
    /// <paramref name="password"/> (the caller's: not cleared here).
    /// </summary>
    Task<ServerCertificateOutcome> IssueAsync(ICertificateAuthoritySession ca, CertificateRequestStep step, KeyFilePassword password, CancellationToken cancellationToken);

    /// <summary>
    /// <i>Zapisz ponownie…</i>: writes the sealed bytes of a <see cref="ServerCertificateStatus.FileNotWritten"/> outcome to
    /// <paramref name="path"/> (an existing file there is renamed to <c>.bak</c>).
    /// </summary>
    Task<ServerCertificateOutcome> WriteAgainAsync(ServerCertificateOutcome outcome, string path, CancellationToken cancellationToken);
}
