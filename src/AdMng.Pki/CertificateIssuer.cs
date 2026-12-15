using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Pki;

/// <summary>
/// <see cref="ICertificateIssuer"/> (docs/dev/p-certificate-services.md 3.3): <c>RSA.Create(size)</c> in memory, its PKCS#8 into
/// a <see cref="SensitiveBuffer"/>; the PKCS#10 (<see cref="EoboRequestBuilder"/>); the CMS (<see cref="EoboCmsWrapper"/>) signed
/// with the agent certificate from <see cref="IEnrollmentAgentStore"/>; the MS-WCCE submit with <c>CertificateTemplate:&lt;cn&gt;</c>;
/// then the files through <see cref="IKeyFileWriter"/> (ownership re-checked right before). Key generation and PKCS#12 work
/// run on <c>Task.Run</c> (rule 6). Nothing touches a Windows key store; every key buffer is zeroed once sealed.
/// </summary>
/// <remarks>
/// <para><b>The secrets</b> (3.12, <see cref="IssuanceOutcome"/>): a generated password is made before anything is sent and is
/// the one every file of the person is sealed with, now or at <i>Odbierz</i>. <see cref="IssueAsync"/> hands out fresh
/// instances only: the generated password itself as the display copy (issued, pending, files not written), a clone as the
/// sealing copy and the key (pending, files not written); a typed password is never handed back – its sealing copy is a
/// clone, so the caller may clear its own. Everything not handed out is cleared or zeroed before the call returns, whatever
/// the outcome (denied, failed, cancelled – also when an exception escapes). <see cref="RetrieveAsync"/> and
/// <see cref="WriteAgainAsync"/> borrow the key and the sealing password of their input and dispose nothing.</para>
/// <para><b>Cancellation:</b> a token cancelled before the submit is sent ends the call as <see cref="IssuanceStatus.Cancelled"/>
/// without <see cref="IssuanceOutcome.MayHaveIssued"/>; once the submit is with the CA client, a cancellation (or a time-out
/// that does not say <see cref="CertificateAuthorityException.NotSent"/>) may have left an issued certificate behind
/// (<see cref="IssuanceOutcome.MayHaveIssued"/>; its key is gone – the certificate should be revoked). After the CA issued,
/// nothing loses the key: a file write that fails, is cancelled or throws is <see cref="IssuanceStatus.FilesNotWritten"/> with
/// the key held for <i>Zapisz ponownie…</i>.</para>
/// <para>Nothing is logged; the outcomes carry kinds, the CA's answer and the caller's paths only.</para>
/// </remarks>
public sealed class CertificateIssuer(IEnrollmentAgentStore agents, IKeyFileWriter writer, TimeProvider time) : ICertificateIssuer
{
    /// <summary>The key algorithm of the first version (3.11 item 6).</summary>
    private const string KeyAlgorithm = "RSA";

    private readonly IEnrollmentAgentStore _agents = agents ?? throw new ArgumentNullException(nameof(agents));
    private readonly IKeyFileWriter _writer = writer ?? throw new ArgumentNullException(nameof(writer));
    private readonly TimeProvider _time = time ?? throw new ArgumentNullException(nameof(time));

    /// <inheritdoc />
    /// <exception cref="ArgumentException">The session is not the issuance's CA, or the typed password was cleared.</exception>
    public async Task<IssuanceOutcome> IssueAsync(ICertificateAuthoritySession ca, KeyFileIssuance issuance, KeyFilePassword? typedPassword, IProgress<IssuanceStage>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ca);
        ArgumentNullException.ThrowIfNull(issuance);
        if (!Equals(ca.Target, issuance.Ca))
        {
            throw new ArgumentException("The session is not the certification authority of the issuance.", nameof(ca));
        }

        if (typedPassword is { IsCleared: true })
        {
            throw new ArgumentException("The typed password was cleared.", nameof(typedPassword));
        }

        var basis = new IssuanceOutcome(IssuanceStatus.Failed) { Issuance = issuance };
        if (issuance.Person.RequesterName is not { } requesterName)
        {
            return basis with { Failure = IssuanceFailure.RequesterUnknown };
        }

        using var secrets = new IssuanceSecrets(typedPassword, issuance.PasswordLength);
        PreparedRequest prepared;
        try
        {
            var signingTime = _time.GetUtcNow();
            prepared = await Task.Run(() => Prepare(issuance, requesterName, signingTime, progress, cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return basis with { Status = IssuanceStatus.Cancelled, Error = CaErrorKind.Cancelled };
        }

        if (prepared.Failure is { } failure)
        {
            return basis with { Failure = failure };
        }

        secrets.Key = prepared.Key;
        if (cancellationToken.IsCancellationRequested)
        {
            return basis with { Status = IssuanceStatus.Cancelled, Error = CaErrorKind.Cancelled };
        }

        progress?.Report(IssuanceStage.Submitting);
        var submittedAt = _time.GetUtcNow();
        basis = basis with { SubmittedAt = submittedAt };
        var request = new CaSubmitRequest(prepared.Cms!, CaRequestFormat.Pkcs7) { Attributes = EoboRequestBuilder.SubmitAttributes(issuance.Template) };
        CaSubmitResult submit;
        try
        {
            submit = await ca.SubmitAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return basis with { Status = IssuanceStatus.Cancelled, Error = CaErrorKind.Cancelled, MayHaveIssued = true };
        }
        catch (CertificateAuthorityException e)
        {
            return e.Kind switch
            {
                CaErrorKind.Cancelled => basis with { Status = IssuanceStatus.Cancelled, Error = CaErrorKind.Cancelled, MayHaveIssued = !e.NotSent },
                CaErrorKind.Timeout => basis with { Error = CaErrorKind.Timeout, MayHaveIssued = !e.NotSent },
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
                    // Issued, but the certificate did not come back: the key is held as for a pending request, Odbierz fetches it.
                    return secrets.HandOver(basis with { Status = IssuanceStatus.Pending });
                }

                return secrets.HandOver(await SealIssuedAsync(basis, der, prepared.PublicKey!, secrets, progress, cancellationToken).ConfigureAwait(false));
            case CaSubmitDisposition.UnderSubmission:
                return secrets.HandOver(basis with { Status = IssuanceStatus.Pending });
            case CaSubmitDisposition.Denied:
                return basis with { Status = IssuanceStatus.Denied, Error = Classify(submit.StatusCode, denied: true) };
            default:
                return basis with { Error = Classify(submit.StatusCode, denied: false) };
        }
    }

    /// <inheritdoc />
    /// <exception cref="ObjectDisposedException">The pending request's key or password was already cleared.</exception>
    public async Task<IssuanceOutcome> RetrieveAsync(ICertificateAuthoritySession ca, PendingIssuance pending, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ca);
        ArgumentNullException.ThrowIfNull(pending);
        ObjectDisposedException.ThrowIf(pending.Key.IsDisposed || pending.Password.IsCleared, pending);
        var basis = new IssuanceOutcome(IssuanceStatus.Pending) { Issuance = pending.Issuance, SubmittedAt = pending.SubmittedAt };
        CaSubmitResult result;
        try
        {
            result = await ca.RetrieveAsync(pending.RequestId, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return basis with { Error = CaErrorKind.Cancelled };
        }
        catch (CertificateAuthorityException e) when (e.Kind == CaErrorKind.NotFound)
        {
            return basis with { Status = IssuanceStatus.Failed, Error = CaErrorKind.NotFound };
        }
        catch (CertificateAuthorityException e)
        {
            // No answer about the request: it still pends as far as anyone knows, and its key is kept.
            return basis with { Error = e.Kind };
        }

        basis = basis with { Submit = result };
        switch (result.Disposition)
        {
            case CaSubmitDisposition.Issued or CaSubmitDisposition.IssuedOutOfBand when result.CertificateDer is { } der:
                byte[] publicKey;
                try
                {
                    publicKey = await Task.Run(() => PublicKeyOf(pending.Key), cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return basis with { Error = CaErrorKind.Cancelled };
                }

                return await SealAsync(
                    basis, der, publicKey, pending.Key, pending.Password, pending.Issuance.RootFolder, pending.Issuance.OwnerConfirmed, _time.GetLocalNow(), null, cancellationToken)
                    .ConfigureAwait(false);
            case CaSubmitDisposition.Issued or CaSubmitDisposition.IssuedOutOfBand or CaSubmitDisposition.UnderSubmission:
                return basis;
            case CaSubmitDisposition.Denied:
                return basis with { Status = IssuanceStatus.Denied, Error = Classify(result.StatusCode, denied: true) };
            default:
                return basis with { Status = IssuanceStatus.Failed, Error = Classify(result.StatusCode, denied: false) };
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">The outcome is not one whose files were not written (with its certificate, key, sealing password and specification).</exception>
    /// <exception cref="ObjectDisposedException">The outcome's key or sealing password was already cleared.</exception>
    public async Task<IssuanceOutcome> WriteAgainAsync(IssuanceOutcome outcome, string rootFolder, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentException.ThrowIfNullOrWhiteSpace(rootFolder);
        if (outcome is not { Status: IssuanceStatus.FilesNotWritten, CertificateDer: { } der, HeldKey: { } key, SealingPassword: { } password, Issuance: { } issuance })
        {
            throw new ArgumentException("The outcome holds no unwritten key files.", nameof(outcome));
        }

        ObjectDisposedException.ThrowIf(key.IsDisposed || password.IsCleared, outcome);

        // The operator's tick for a folder without proof was given for the run's root folder, not for another one.
        var sameRoot = string.Equals(TrimSeparators(rootFolder), TrimSeparators(issuance.RootFolder), StringComparison.OrdinalIgnoreCase);
        var request = WriteRequest(issuance, rootFolder, der, _time.GetLocalNow(), issuance.OwnerConfirmed && sameRoot);
        var files = await WriteFilesAsync(request, key, password, cancellationToken).ConfigureAwait(false);
        return new IssuanceOutcome(files.Succeeded ? IssuanceStatus.Issued : IssuanceStatus.FilesNotWritten)
        {
            Submit = outcome.Submit,
            CertificateDer = der,
            Certificate = outcome.Certificate ?? CertificateSummary.Of(der),
            Files = files,
            SubmittedAt = outcome.SubmittedAt,
            Issuance = files.Succeeded && !sameRoot ? issuance with { RootFolder = rootFolder } : issuance,
        };
    }

    public override string ToString() => nameof(CertificateIssuer);

    /// <summary>The key, the PKCS#10 and the CMS (on the thread pool): <see cref="PreparedRequest.Failure"/> says what could not be built.</summary>
    private PreparedRequest Prepare(KeyFileIssuance issuance, string requesterName, DateTimeOffset signingTime, IProgress<IssuanceStage>? progress, CancellationToken cancellationToken)
    {
        using var agent = _agents.Open(issuance.Agent);
        if (agent is null)
        {
            return PreparedRequest.Failed(IssuanceFailure.AgentNotFound);
        }

        if (!agent.HasPrivateKey)
        {
            return PreparedRequest.Failed(IssuanceFailure.AgentKeyUnusable);
        }

        cancellationToken.ThrowIfCancellationRequested();
        progress?.Report(IssuanceStage.GeneratingKey);
        var size = Math.Max(issuance.KeySize, EoboRequestBuilder.MinimumKeySize);
        HeldPrivateKey? key = null;
        try
        {
            byte[] pkcs10;
            byte[] publicKey;
            try
            {
                using var rsa = RSA.Create(size);
                key = new HeldPrivateKey(new SensitiveBuffer(rsa.ExportPkcs8PrivateKey()), KeyAlgorithm, size);
                publicKey = rsa.ExportRSAPublicKey();
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(IssuanceStage.BuildingRequest);
                pkcs10 = EoboRequestBuilder.BuildPkcs10(rsa, issuance.Person, issuance.Template);
            }
            catch (CryptographicException)
            {
                key?.Dispose();
                return PreparedRequest.Failed(IssuanceFailure.RequestNotBuilt);
            }

            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(IssuanceStage.Signing);
            byte[] cms;
            try
            {
                cms = EoboCmsWrapper.Wrap(pkcs10, agent, requesterName, signingTime);
            }
            catch (CryptographicException)
            {
                key.Dispose();
                return PreparedRequest.Failed(IssuanceFailure.AgentKeyUnusable);
            }

            return new PreparedRequest(key, publicKey, cms, null);
        }
        catch
        {
            key?.Dispose();
            throw;
        }
    }

    /// <summary>The certificate of a request the CA reported issued without returning it (one retrieve); null when it still did not come.</summary>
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

    /// <summary>The issued certificate of <see cref="IssueAsync"/> checked against the key and written with the run's sealing password.</summary>
    private Task<IssuanceOutcome> SealIssuedAsync(IssuanceOutcome basis, byte[] der, byte[] publicKey, IssuanceSecrets secrets, IProgress<IssuanceStage>? progress, CancellationToken cancellationToken)
    {
        var issuance = basis.Issuance!;
        var backupTime = issuance.RunTime == default ? _time.GetLocalNow() : issuance.RunTime;
        return SealAsync(basis, der, publicKey, secrets.Key!, secrets.SealingPassword, issuance.RootFolder, issuance.OwnerConfirmed, backupTime, progress, cancellationToken);
    }

    /// <summary>
    /// The issued certificate checked against the key (the CA must have certified this key) and the files written: issued, or
    /// files not written (the caller keeps the key); a certificate that cannot be read or is not of the key fails.
    /// </summary>
    private async Task<IssuanceOutcome> SealAsync(
        IssuanceOutcome basis,
        byte[] der,
        byte[] publicKey,
        HeldPrivateKey key,
        KeyFilePassword password,
        string rootFolder,
        bool ownerConfirmed,
        DateTimeOffset backupTime,
        IProgress<IssuanceStage>? progress,
        CancellationToken cancellationToken)
    {
        progress?.Report(IssuanceStage.Sealing);
        var summary = CertificateSummary.Of(der);
        if (summary is null || !CertifiesKey(der, publicKey))
        {
            return basis with { Status = IssuanceStatus.Failed, Failure = IssuanceFailure.CertificateUnusable, CertificateDer = der, Certificate = summary };
        }

        basis = basis with { CertificateDer = der, Certificate = summary };
        progress?.Report(IssuanceStage.WritingFiles);
        var request = WriteRequest(basis.Issuance!, rootFolder, der, backupTime, ownerConfirmed);
        var files = await WriteFilesAsync(request, key, password, cancellationToken).ConfigureAwait(false);
        return basis with { Status = files.Succeeded ? IssuanceStatus.Issued : IssuanceStatus.FilesNotWritten, Files = files };
    }

    /// <summary>
    /// The write of the files of an issued certificate: whatever goes wrong – also a cancellation or an exception the writer did
    /// not translate – is a failed write, so the key of an issued certificate is never lost.
    /// </summary>
    private async Task<KeyFileWriteOutcome> WriteFilesAsync(KeyFileWriteRequest request, HeldPrivateKey key, KeyFilePassword password, CancellationToken cancellationToken)
    {
        try
        {
            return await _writer.WriteAsync(request, key, password, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return new KeyFileWriteOutcome(false) { Error = KeyFileErrorKind.Cancelled };
        }
        catch (KeyFileException e)
        {
            return new KeyFileWriteOutcome(false) { Error = e.Kind };
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return new KeyFileWriteOutcome(false) { Error = KeyFileErrorKind.Io };
        }
    }

    private static KeyFileWriteRequest WriteRequest(KeyFileIssuance issuance, string rootFolder, byte[] certificateDer, DateTimeOffset backupTime, bool ownerConfirmed) =>
        new(Path.Combine(rootFolder, issuance.Layout.FolderName), issuance.Layout, certificateDer)
        {
            Chain = issuance.Chain,
            Pfx = issuance.PfxEncryption,
            WriteSig = issuance.WriteSig,
            SigForcePasswordChange = issuance.SigForcePasswordChange,
            FriendlyName = issuance.FriendlyName,
            BackupTime = backupTime,
            ExpectedOwner = issuance.Person,
            OwnerConfirmed = ownerConfirmed,
        };

    /// <summary>The certificate's RSA public key is <paramref name="publicKey"/> (PKCS#1 <c>RSAPublicKey</c>).</summary>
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

    /// <summary>The PKCS#1 public key of a held key (imported into an in-memory <see cref="RSA"/> only).</summary>
    private static byte[] PublicKeyOf(HeldPrivateKey key)
    {
        using var rsa = RSA.Create();
        rsa.ImportPkcs8PrivateKey(key.Pkcs8, out _);
        return rsa.ExportRSAPublicKey();
    }

    /// <summary>The kind of a refused request by the CA's status code (3.3: <c>0x80094009</c> is the agent restrictions).</summary>
    private static CaErrorKind Classify(int statusCode, bool denied) => statusCode switch
    {
        CaStatusCodes.RestrictedOfficer => CaErrorKind.RestrictedOfficer,
        CaStatusCodes.UnsupportedCertificateType or CaStatusCodes.TemplateDenied => CaErrorKind.TemplateNotAvailable,
        CaStatusCodes.AccessDenied => CaErrorKind.AccessDenied,
        _ => denied ? CaErrorKind.DeniedByPolicy : CaErrorKind.CaError,
    };

    private static string TrimSeparators(string path) => path.Trim().TrimEnd('\\', '/');

    /// <summary>The key, its public key and the CMS of one request – or why they could not be built.</summary>
    private sealed record PreparedRequest(HeldPrivateKey? Key, byte[]? PublicKey, byte[]? Cms, IssuanceFailure? Failure)
    {
        public static PreparedRequest Failed(IssuanceFailure failure) => new(null, null, null, failure);

        /// <summary>Kinds only.</summary>
        public override string ToString() => $"{nameof(PreparedRequest)}({(Failure is { } failure ? failure.ToString() : "built")})";
    }

    /// <summary>
    /// The secrets of one <see cref="IssueAsync"/> call: the generated password (or the borrowed typed one) and the key. What
    /// <see cref="HandOver"/> gives to the outcome is the caller's; <see cref="Dispose"/> clears and zeroes the rest.
    /// </summary>
    private sealed class IssuanceSecrets : IDisposable
    {
        private readonly KeyFilePassword? _typed;
        private KeyFilePassword? _generated;

        /// <param name="typed">The caller's typed password (borrowed, never cleared here), or null to generate one now.</param>
        /// <param name="passwordLength">The length of a generated password (clamped to 12–64).</param>
        public IssuanceSecrets(KeyFilePassword? typed, int passwordLength)
        {
            _typed = typed;
            _generated = typed is null
                ? KeyFilePassword.Generate(Math.Clamp(passwordLength, KeyFilePassword.MinimumLength, KeyFilePassword.MaximumLength))
                : null;
        }

        /// <summary>The key, once generated (owned here until handed over).</summary>
        public HeldPrivateKey? Key { get; set; }

        /// <summary>The password the files are sealed with: the generated one, else the typed one.</summary>
        public KeyFilePassword SealingPassword => _generated ?? _typed!;

        /// <summary>
        /// The outcome with its secrets (3.12): issued – the generated password as the display copy; pending and files not written
        /// – the display copy, a fresh sealing copy and the key; anything else – none (cleared by <see cref="Dispose"/>).
        /// </summary>
        public IssuanceOutcome HandOver(IssuanceOutcome outcome)
        {
            switch (outcome.Status)
            {
                case IssuanceStatus.Issued:
                    return outcome with { Password = TakeGenerated() };
                case IssuanceStatus.Pending or IssuanceStatus.FilesNotWritten:
                    var sealing = SealingPassword.Clone();
                    var key = Key;
                    Key = null;
                    return outcome with { Password = TakeGenerated(), SealingPassword = sealing, HeldKey = key };
                default:
                    return outcome;
            }
        }

        public void Dispose()
        {
            _generated?.Clear();
            Key?.Dispose();
        }

        /// <summary>Kinds only.</summary>
        public override string ToString() => $"{nameof(IssuanceSecrets)}({(_typed is null ? "generated" : "typed")})";

        private KeyFilePassword? TakeGenerated()
        {
            var generated = _generated;
            _generated = null;
            return generated;
        }
    }
}
