using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.Pki.Requests;

namespace AdMng.Pki;

/// <summary>
/// <see cref="IServerCertificateIssuer"/> (docs/dev/p2b-certificate-issuance.md 5, 6): the chosen file and folder checked,
/// <c>RSA.Create(size)</c> in memory and its PKCS#8 into a <see cref="SensitiveBuffer"/>; the PKCS#10
/// (<see cref="ServerRequestBuilder"/>); the MS-WCCE submit with <c>CertificateTemplate:&lt;cn&gt;</c>; the certificate checked
/// against the key; the <c>.pfx</c> with the chain from AD (<see cref="IssuerChain"/>, <see cref="KeyFilePkcs12"/>); then the
/// write order of the key files (<see cref="KeyFileReplacement"/>). Key generation and PKCS#12 work run on <c>Task.Run</c>
/// (rule 6). The key is zeroed as soon as the <c>.pfx</c> is sealed and in every other ending; an outcome never holds it.
/// Nothing touches a Windows key store; nothing is logged.
/// </summary>
/// <remarks>
/// <b>Cancellation:</b> a token cancelled before the submit ends the call without <see cref="ServerCertificateOutcome.MayHaveIssued"/>;
/// once the submit is with the CA client, a cancellation or a time-out that does not say
/// <see cref="CertificateAuthorityException.NotSent"/> may have left an issued certificate behind. A write that fails, is
/// cancelled or throws after the CA issued leaves the sealed (encrypted) bytes in <see cref="ServerCertificateOutcome.SealedPfx"/>.
/// </remarks>
public sealed class ServerCertificateIssuer(IKeyFileStore store, TimeProvider time) : IServerCertificateIssuer
{
    private readonly IKeyFileStore _store = store ?? throw new ArgumentNullException(nameof(store));
    private readonly TimeProvider _time = time ?? throw new ArgumentNullException(nameof(time));

    /// <inheritdoc />
    /// <exception cref="ArgumentException">The step is no server certificate, the session is another CA's, or the password was cleared.</exception>
    public async Task<ServerCertificateOutcome> IssueAsync(
        ICertificateAuthoritySession ca, CertificateRequestStep step, KeyFilePassword password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ca);
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(password);
        if (step.Kind != CertificateRequestKind.ServerKey || string.IsNullOrEmpty(step.PfxPath))
        {
            throw new ArgumentException("The step is no server certificate.", nameof(step));
        }

        if (!Equals(ca.Target, step.Ca))
        {
            throw new ArgumentException("The session is not the certification authority of the request.", nameof(ca));
        }

        if (password.IsCleared)
        {
            throw new ArgumentException("The password was cleared.", nameof(password));
        }

        var runTime = step.RunTime == default ? _time.GetLocalNow() : step.RunTime;
        var basis = new ServerCertificateOutcome(ServerCertificateStatus.Failed);
        HeldPrivateKey? key = null;
        try
        {
            if (await CheckFileAsync(step.PfxPath, runTime, cancellationToken).ConfigureAwait(false) is { } problem)
            {
                return basis with { Failure = ServerCertificateFailure.FileNotWritable, File = KeyFileReplacement.Failed(problem) };
            }

            PreparedKey prepared;
            try
            {
                prepared = await Task.Run(() => Prepare(step), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception e) when (e is CryptographicException or ArgumentException)
            {
                return basis with { Failure = ServerCertificateFailure.RequestNotBuilt };
            }

            key = prepared.Key;
            cancellationToken.ThrowIfCancellationRequested();

            CaSubmitResult submit;
            try
            {
                submit = await ca.SubmitAsync(
                    new CaSubmitRequest(prepared.Pkcs10, CaRequestFormat.Pkcs10) { Attributes = step.SubmitAttributes },
                    cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return basis with { Status = ServerCertificateStatus.Cancelled, Error = CaErrorKind.Cancelled, MayHaveIssued = true };
            }
            catch (CertificateAuthorityException e)
            {
                return e.Kind switch
                {
                    CaErrorKind.Cancelled => basis with { Status = ServerCertificateStatus.Cancelled, Error = e.Kind, MayHaveIssued = !e.NotSent },
                    CaErrorKind.Timeout => basis with { Error = e.Kind, MayHaveIssued = !e.NotSent },
                    _ => basis with { Error = e.Kind },
                };
            }

            basis = basis with { Submit = submit };
            switch (submit.Disposition)
            {
                case CaSubmitDisposition.Issued or CaSubmitDisposition.IssuedOutOfBand:
                    var der = submit.CertificateDer ?? await RetrieveIssuedAsync(ca, submit.RequestId, cancellationToken).ConfigureAwait(false);
                    if (der is null)
                    {
                        return basis with { Failure = ServerCertificateFailure.CertificateNotRetrieved };
                    }

                    return await SealAndWriteAsync(basis, step, der, prepared, password, runTime, cancellationToken).ConfigureAwait(false);
                case CaSubmitDisposition.UnderSubmission:
                    return basis with { Status = ServerCertificateStatus.Pending };
                case CaSubmitDisposition.Denied:
                    return basis with { Status = ServerCertificateStatus.Denied, Error = CaStatusCodes.ClassifyRefusal(submit.StatusCode, denied: true) };
                default:
                    return basis with { Error = CaStatusCodes.ClassifyRefusal(submit.StatusCode, denied: false) };
            }
        }
        catch (OperationCanceledException)
        {
            return basis with { Status = ServerCertificateStatus.Cancelled, Error = CaErrorKind.Cancelled };
        }
        finally
        {
            key?.Dispose();
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">The outcome holds no unwritten file.</exception>
    public async Task<ServerCertificateOutcome> WriteAgainAsync(ServerCertificateOutcome outcome, string path, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (outcome is not { Status: ServerCertificateStatus.FileNotWritten, SealedPfx: { } pfx })
        {
            throw new ArgumentException("The outcome holds no unwritten file.", nameof(outcome));
        }

        var now = _time.GetLocalNow();
        var problem = CertificateTargetFile.CheckPath(path, now);
        var written = problem != KeyFilePathProblem.None
            ? KeyFileReplacement.Failed(ErrorOf(problem))
            : await WriteAsync(path, pfx, now, cancellationToken).ConfigureAwait(false);
        return written.Succeeded
            ? outcome with { Status = ServerCertificateStatus.Issued, File = written, SealedPfx = null }
            : outcome with { File = written };
    }

    public override string ToString() => nameof(ServerCertificateIssuer);

    /// <summary>Why the chosen file cannot be written (nothing is sent then), or null.</summary>
    private async Task<KeyFileErrorKind?> CheckFileAsync(string path, DateTimeOffset runTime, CancellationToken cancellationToken)
    {
        var problem = CertificateTargetFile.CheckPath(path, runTime);
        return problem != KeyFilePathProblem.None
            ? ErrorOf(problem)
            : await CertificateTargetFile.ProbeAsync(_store, path, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The key and the request (on the thread pool).</summary>
    private static PreparedKey Prepare(CertificateRequestStep step)
    {
        using var rsa = RSA.Create(step.KeySize);
        var key = new HeldPrivateKey(new SensitiveBuffer(rsa.ExportPkcs8PrivateKey()), "RSA", step.KeySize);
        try
        {
            return new PreparedKey(key, rsa.ExportRSAPublicKey(), ServerRequestBuilder.Build(rsa, step.Subject, step.Names));
        }
        catch
        {
            key.Dispose();
            throw;
        }
    }

    private static async Task<byte[]?> RetrieveIssuedAsync(ICertificateAuthoritySession ca, int requestId, CancellationToken cancellationToken)
    {
        if (requestId <= 0)
        {
            return null;
        }

        try
        {
            var retrieved = await ca.RetrieveAsync(requestId, cancellationToken).ConfigureAwait(false);
            return retrieved.IsIssued ? retrieved.CertificateDer : null;
        }
        catch (Exception e) when (e is OperationCanceledException or CertificateAuthorityException)
        {
            return null;
        }
    }

    /// <summary>The certificate must be of the generated key; the <c>.pfx</c> sealed (the key zeroed) and written.</summary>
    private async Task<ServerCertificateOutcome> SealAndWriteAsync(
        ServerCertificateOutcome basis,
        CertificateRequestStep step,
        byte[] der,
        PreparedKey prepared,
        KeyFilePassword password,
        DateTimeOffset runTime,
        CancellationToken cancellationToken)
    {
        var summary = CertificateSummary.Of(der);
        basis = basis with { CertificateDer = der, Certificate = summary };
        if (summary is null || !CertifiesKey(der, prepared.PublicKey))
        {
            return basis with { Failure = ServerCertificateFailure.CertificateUnusable };
        }

        byte[] pfx;
        try
        {
            // No token: the certificate exists now, and the file is how its key survives.
            pfx = await Task.Run(
                () => KeyFilePkcs12.Build(
                    der,
                    IssuerChain.Build(der, step.IssuerCandidates).Certificates,
                    prepared.Key,
                    password,
                    Pkcs12Parameters.For(step.PfxEncryption),
                    step.FriendlyName),
                CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception e) when (e is CryptographicException or ArgumentException)
        {
            return basis with { Failure = ServerCertificateFailure.CertificateUnusable };
        }

        prepared.Key.Dispose();
        var written = await WriteAsync(step.PfxPath!, pfx, runTime, cancellationToken).ConfigureAwait(false);
        return written.Succeeded
            ? basis with { Status = ServerCertificateStatus.Issued, File = written }
            : basis with { Status = ServerCertificateStatus.FileNotWritten, File = written, SealedPfx = pfx };
    }

    /// <summary>The write order of the key files; whatever goes wrong is a failed write, so the sealed bytes are never lost.</summary>
    private async Task<KeyFileWriteOutcome> WriteAsync(string path, byte[] pfx, DateTimeOffset time, CancellationToken cancellationToken)
    {
        var folder = Path.GetDirectoryName(path)!;
        var file = ReplacedFile.Of(folder, Path.GetFileName(path), time);
        file.Content = pfx;
        try
        {
            return await KeyFileReplacement.WriteAsync(_store, folder, [file], cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return KeyFileReplacement.Failed(KeyFileErrorKind.Io);
        }
    }

    private static KeyFileErrorKind ErrorOf(KeyFilePathProblem problem) =>
        problem == KeyFilePathProblem.TooLong ? KeyFileErrorKind.PathTooLong : KeyFileErrorKind.InvalidName;

    private static bool CertifiesKey(byte[] der, byte[] publicKey)
    {
        try
        {
            using var certificate = X509CertificateLoader.LoadCertificate(der);
            using var rsa = certificate.GetRSAPublicKey();
            return rsa is not null && rsa.ExportRSAPublicKey().AsSpan().SequenceEqual(publicKey);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    /// <summary>The generated key, its public key and the request.</summary>
    private sealed record PreparedKey(HeldPrivateKey Key, byte[] PublicKey, byte[] Pkcs10)
    {
        /// <summary>The kind only.</summary>
        public override string ToString() => nameof(PreparedKey);
    }
}
