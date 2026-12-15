using System.Globalization;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Core.Pki.Issuance;

/// <summary>
/// The specification of one <see cref="Batch.ChangeAction.IssueCertificate"/> step (docs/dev/p-certificate-services.md 3.3): the
/// person, the CA and template, the key size, the agent certificate, where and how the files are written. Built by
/// <see cref="KeyFileIssuancePlanner"/>; carried by <c>CertificateAuthorityChange.Issuance</c>, whose <c>Ca</c> is the same
/// <see cref="Ca"/> (the executor refuses a step where they differ). A typed password is not here (it is
/// <c>PlannedChange.Password</c>); a generated one is made at execution, before the submit (<see cref="ICertificateIssuer"/>).
/// <see cref="ToString"/> prints flags only.
/// </summary>
/// <param name="Person">The person.</param>
/// <param name="Ca">The CA that issues.</param>
/// <param name="Template">The template.</param>
/// <param name="Agent">The agent certificate that signs the CMS.</param>
/// <param name="RootFolder">The root folder the operator chose (the <c>KeyFileRoot</c> setting or a folder of the run).</param>
/// <param name="Layout">The person's folder and base name below the root.</param>
public sealed record KeyFileIssuance(
    KeyFilePerson Person,
    CaTarget Ca,
    EoboTemplateRef Template,
    EnrollmentAgentRef Agent,
    string RootFolder,
    KeyFileLayout Layout)
{
    /// <summary>The RSA key size (<c>EoboRequestBuilder.KeySize</c> of the template).</summary>
    public int KeySize { get; init; } = EoboRequestBuilder.MinimumKeySize;

    /// <summary>The <c>.pfx</c> encryption (a per-run choice; 3DES only explicitly, with a warning).</summary>
    public KeyFilePfxEncryption PfxEncryption { get; init; } = KeyFilePfxEncryption.Aes256Sha256;

    /// <summary>Write the <c>.sig</c> beside the <c>.pfx</c> (decision 9).</summary>
    public bool WriteSig { get; init; } = true;

    /// <summary>The <c>.sig</c> flag <c>00</c> (the per-run switch <i>Wymuś zmianę hasła przy pierwszym użyciu</i>).</summary>
    public bool SigForcePasswordChange { get; init; }

    /// <summary>The length of a generated password (the <c>KeyFilePasswordLength</c> setting, 12–64).</summary>
    public int PasswordLength { get; init; } = KeyFilePassword.DefaultLength;

    /// <summary>The <c>.pfx</c> friendly name (<c>EOBO - &lt;displayName&gt;</c>, the prefix from the resources).</summary>
    public string? FriendlyName { get; init; }

    /// <summary>The issuing CA and its parents from the snapshot (DER, issuer first) – the <c>.pfx</c> chain, no downloads.</summary>
    public IReadOnlyList<byte[]> Chain { get; init; } = [];

    /// <summary>The operator ticked a folder without ownership proof (<see cref="KeyFileOwnerVerdict.NoProof"/>).</summary>
    public bool OwnerConfirmed { get; init; }

    /// <summary>The operator's local time of the run (the <c>.bak_&lt;time&gt;</c> names).</summary>
    public DateTimeOffset RunTime { get; init; }

    /// <summary>
    /// The previous certificate this issuance supersedes (decision 7), set by the planner exactly when it adds the object's
    /// <c>AfterIssuance</c> revocation step (null when the row's revocation is unticked or there is none). When that step could not
    /// run in the plan – the issuance pended (the step is <c>Deferred</c>) or its files were not written – the window plans the
    /// revocation from this after a successful <i>Odbierz</i> or <i>Zapisz ponownie…</i> (<c>IIssuanceService</c>), so the
    /// previous certificate never stays valid next to the new one unnoticed.
    /// </summary>
    public SupersededCertificate? Previous { get; init; }

    /// <summary>Flags only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(KeyFileIssuance)}({PfxEncryption}, sig {WriteSig}, key {KeySize}, {Chain.Count} chain certificates, owner confirmed {OwnerConfirmed}, supersedes {Previous is not null})");
}

/// <summary>
/// The previous certificate of a re-issue (decision 7): the CA of the snapshot that issued it and its serial (upper-case hex) – what
/// the <i>zastąpiony</i> revocation is sent with (<see cref="KeyFileIssuance.Previous"/>). In memory only; <see cref="ToString"/>
/// prints neither.
/// </summary>
/// <param name="Ca">The CA that issued the previous certificate.</param>
/// <param name="SerialNumber">Its serial, upper-case hex.</param>
public sealed record SupersededCertificate(CaTarget Ca, string SerialNumber)
{
    /// <summary>The type only (never the CA or the serial).</summary>
    public override string ToString() => nameof(SupersededCertificate);
}

/// <summary>Where an issuance ended (3.3, <i>Pending, cancelled and failed requests</i>).</summary>
public enum IssuanceStatus
{
    /// <summary>Issued, and the key files are in place.</summary>
    Issued,

    /// <summary>
    /// The CA holds the request (manager approval), or it issued the request but the certificate did not come back
    /// (<see cref="IssuanceOutcome.IssuedNotRetrieved"/>): the key stays in memory until <i>Odbierz</i>.
    /// </summary>
    Pending,

    /// <summary>The CA denied the request (or <c>0x80094009</c>, the template, the policy – <see cref="IssuanceOutcome.Error"/>).</summary>
    Denied,

    /// <summary>The issuance failed before or at the CA (the agent certificate, the request, the transport).</summary>
    Failed,

    /// <summary>
    /// Cancelled on the client side (a direct call's token – the executor passes none); the CA may have issued when the submit was
    /// sent (<see cref="IssuanceOutcome.MayHaveIssued"/>).
    /// </summary>
    Cancelled,

    /// <summary>The CA issued, but the files were not written: the key stays in memory for <i>Zapisz ponownie…</i>.</summary>
    FilesNotWritten,
}

/// <summary>
/// Why an issuance failed on the program's side, without a CA error (<see cref="IssuanceOutcome.Failure"/>; the window shows a
/// text per value – the executor reports such a step with <c>BatchExecutor.IssuanceFailureMessage</c>, never as a CA error).
/// </summary>
public enum IssuanceFailure
{
    /// <summary>The NetBIOS name of the person's domain is not resolved: there is no <c>RequesterName</c> to send.</summary>
    RequesterUnknown,

    /// <summary>The agent certificate is no longer in the operator's store (<see cref="IEnrollmentAgentStore.Open"/> found none).</summary>
    AgentNotFound,

    /// <summary>The agent certificate's key could not sign the request (no key, a smart card missing, the PIN refused or cancelled).</summary>
    AgentKeyUnusable,

    /// <summary>The key or the request could not be built (e.g. a key size the platform refuses).</summary>
    RequestNotBuilt,

    /// <summary>The CA answered with a certificate that cannot be read or is not of the generated key: nothing could be sealed.</summary>
    CertificateUnusable,
}

/// <summary>
/// The stage an issuance is in (progress of a direct <see cref="ICertificateIssuer.IssueAsync"/> call). A plan run passes no
/// progress: during the run its activity shows the counts and the last person finished (<c>BatchProgress</c>), and the result
/// rows – with their passwords – arrive when the run ends (<c>IIssuanceService.ExecuteAsync</c> hands them to the
/// <c>IssuanceSession</c>). These stages are for direct callers and tests.
/// </summary>
public enum IssuanceStage
{
    GeneratingKey,
    BuildingRequest,
    Signing,
    Submitting,
    Retrieving,
    Sealing,
    WritingFiles,
}

/// <summary>
/// What an issuance did (3.3) – the result row's data. The secrets in an outcome that <see cref="ICertificateIssuer.IssueAsync"/>
/// returns are <b>fresh instances the caller owns</b> from then on (the <c>IssuanceSession</c>), shared with nothing else:
/// <list type="bullet">
/// <item><see cref="Password"/> – the <b>display copy</b> of a generated password, for <see cref="IssuanceStatus.Issued"/>,
/// <see cref="IssuanceStatus.Pending"/> and <see cref="IssuanceStatus.FilesNotWritten"/>: shown masked, copied through
/// <c>SetSecret</c>, cleared by <i>Wyczyść hasła</i>. Null for a typed password (never shown back) and for
/// <see cref="IssuanceStatus.Denied"/>, <see cref="IssuanceStatus.Failed"/> and <see cref="IssuanceStatus.Cancelled"/> (the issuer
/// clears what it generated).</item>
/// <item><see cref="SealingPassword"/> – <see cref="IssuanceStatus.Pending"/> and <see cref="IssuanceStatus.FilesNotWritten"/>
/// only: the issuer's own copy of the password the files are (to be) sealed with, typed or generated, for <i>Odbierz</i> and
/// <i>Zapisz ponownie…</i>. Never shown, never cleared by <i>Wyczyść hasła</i>; it lives and is cleared together with
/// <see cref="HeldKey"/>.</item>
/// <item><see cref="HeldKey"/> – <see cref="IssuanceStatus.Pending"/> and <see cref="IssuanceStatus.FilesNotWritten"/> only.</item>
/// </list>
/// The outcomes of <see cref="ICertificateIssuer.RetrieveAsync"/> and <see cref="ICertificateIssuer.WriteAgainAsync"/> hold none
/// of the three (they borrow their input's). <see cref="ToString"/> prints the status and kinds only.
/// </summary>
/// <param name="Status">Where it ended.</param>
public sealed record IssuanceOutcome(IssuanceStatus Status)
{
    /// <summary>The CA's answer (request ID, disposition, message), null when nothing was submitted.</summary>
    public CaSubmitResult? Submit { get; init; }

    /// <summary>The issued certificate's DER.</summary>
    public byte[]? CertificateDer { get; init; }

    /// <summary>The issued certificate's fields (serial, validity, template).</summary>
    public CertificateSummary? Certificate { get; init; }

    /// <summary>The files written and the earlier files renamed.</summary>
    public KeyFileWriteOutcome? Files { get; init; }

    /// <summary>The display copy of a generated password (see the type's summary); null for a typed one, which is never shown back.</summary>
    public KeyFilePassword? Password { get; init; }

    /// <summary>
    /// The sealing copy of a <see cref="IssuanceStatus.Pending"/> or <see cref="IssuanceStatus.FilesNotWritten"/> outcome (typed
    /// or generated; never shown, never cleared by <i>Wyczyść hasła</i>; zeroed with <see cref="HeldKey"/>).
    /// </summary>
    public KeyFilePassword? SealingPassword { get; init; }

    /// <summary>The key, held for a pending request or a failed write; null once sealed (zeroed).</summary>
    public HeldPrivateKey? HeldKey { get; init; }

    /// <summary>The CA error of a denied, failed or cancelled issuance.</summary>
    public CaErrorKind? Error { get; init; }

    /// <summary>
    /// A submit that got no answer – <see cref="IssuanceStatus.Cancelled"/> on the client side, or <see cref="IssuanceStatus.Failed"/>
    /// with <see cref="CaErrorKind.Timeout"/> – after it may have reached the CA: <i>urząd mógł wystawić certyfikat</i> (offer
    /// <i>Sprawdź w bazie urzędu</i>; the key is not held – a certificate issued for it is useless and should be revoked). False
    /// for a time-out the client reports as never sent (<see cref="CertificateAuthorityException.NotSent"/>: it waited in the
    /// queue behind a hung call and never reached the CA).
    /// </summary>
    public bool MayHaveIssued { get; init; }

    /// <summary>Why a <see cref="IssuanceStatus.Failed"/> issuance failed on the program's side (then <see cref="Error"/> is null).</summary>
    public IssuanceFailure? Failure { get; init; }

    /// <summary>
    /// When the request was handed to the CA client (UTC; null when nothing was submitted): the <c>SubmittedAt</c> of a
    /// <see cref="PendingIssuance"/> and, for a submit without an answer and without a request ID, the start of
    /// <i>Sprawdź w bazie urzędu</i> by requester and time.
    /// </summary>
    public DateTimeOffset? SubmittedAt { get; init; }

    /// <summary>The specification it ran (for <i>Odbierz</i>, <i>Zapisz ponownie…</i>, <i>Wystaw kolejne</i>, the deferred revocation).</summary>
    public KeyFileIssuance? Issuance { get; init; }

    /// <summary>
    /// A <see cref="IssuanceStatus.Pending"/> outcome whose request the CA has <b>already issued</b> (<see cref="Submit"/> says
    /// <see cref="CaSubmitDisposition.Issued"/> or <see cref="CaSubmitDisposition.IssuedOutOfBand"/>), but whose certificate did not
    /// come back – the one retrieve after the submit failed. The key is held as for a pending request and <i>Odbierz</i> fetches
    /// the certificate; the request <b>cannot be denied</b> (the CA refuses a denial of an issued request), so neither the rollback
    /// nor <i>Odrzuć te żądania</i> plans one – a certificate whose key is dropped is revoked once it is fetched or found in the
    /// CA database.
    /// </summary>
    public bool IssuedNotRetrieved => Status == IssuanceStatus.Pending && Submit is { IsIssued: true };

    /// <summary>The status and kinds only.</summary>
    public override string ToString() =>
        $"{nameof(IssuanceOutcome)}({Status}{(Error is { } error ? ", " + error : string.Empty)}{(Failure is { } failure ? ", " + failure : string.Empty)}, password shown {Password is { IsCleared: false }}, sealing copy {SealingPassword is { IsCleared: false }}, key held {HeldKey is { IsDisposed: false }})";
}

/// <summary>
/// A pending request whose key the <c>IssuanceSession</c> holds (3.3): the specification, the request ID, the key and the
/// sealing password, until it is retrieved (the files are written) or dropped (<i>Odrzuć te żądania</i> – a certificate issued
/// later for a lost key should be denied or revoked). <c>IIssuanceSession.Add</c> builds it from a
/// <see cref="IssuanceStatus.Pending"/> outcome with that outcome's <see cref="IssuanceOutcome.HeldKey"/> and
/// <see cref="IssuanceOutcome.SealingPassword"/> – the same instances, not copies – and owns them from then on (the outcome's
/// display <see cref="IssuanceOutcome.Password"/> stays with its row). The password is the one fixed at the submit: the files are
/// sealed with what the row showed. <see cref="Dispose"/> zeroes the key and clears the sealing password.
/// <see cref="ToString"/> prints flags only.
/// </summary>
public sealed class PendingIssuance : IDisposable
{
    public PendingIssuance(KeyFileIssuance issuance, int requestId, HeldPrivateKey key, KeyFilePassword password, DateTimeOffset submittedAt)
    {
        Issuance = issuance ?? throw new ArgumentNullException(nameof(issuance));
        RequestId = requestId;
        Key = key ?? throw new ArgumentNullException(nameof(key));
        Password = password ?? throw new ArgumentNullException(nameof(password));
        SubmittedAt = submittedAt;
    }

    public KeyFileIssuance Issuance { get; }

    /// <summary>The CA's request ID.</summary>
    public int RequestId { get; }

    public HeldPrivateKey Key { get; }

    /// <summary>The password the files will be sealed with (the outcome's <see cref="IssuanceOutcome.SealingPassword"/>; never shown).</summary>
    public KeyFilePassword Password { get; }

    public DateTimeOffset SubmittedAt { get; }

    /// <summary>
    /// The CA already issued the request, only its certificate did not come back (the outcome's
    /// <see cref="IssuanceOutcome.IssuedNotRetrieved"/>, which <c>IIssuanceSession.Add</c> copies): <i>Odbierz</i> fetches it, and
    /// <i>Odrzuć te żądania</i> must not plan a denial of it (the CA refuses one) – the certificate of a dropped key is revoked
    /// once fetched.
    /// </summary>
    public bool IssuedNotRetrieved { get; init; }

    /// <summary>Zeroes the key and clears the password.</summary>
    public void Dispose()
    {
        Key.Dispose();
        Password.Clear();
    }

    /// <summary>Flags only.</summary>
    public override string ToString() => $"{nameof(PendingIssuance)}(key held {!Key.IsDisposed})";
}

/// <summary>
/// Issues one certificate on behalf of a person and seals it into the key files (3.3; implementation
/// <c>CertificateIssuer</c> in <c>AdMng.Pki</c>): key in memory → PKCS#10 → CMS signed by the agent with
/// <c>RequesterName</c> → MS-WCCE submit → seal (<c>.pfx</c>, <c>.sig</c>) → files (<see cref="IKeyFileWriter"/>, with the
/// ownership re-check). Never throws for a CA or file failure – the outcome says it; only programming errors throw (the executor
/// still turns those into a failed step). Every key buffer is zeroed once sealed; nothing touches a Windows key store. The
/// ownership of the secrets an outcome carries is fixed by <see cref="IssuanceOutcome"/>.
/// </summary>
public interface ICertificateIssuer
{
    /// <summary>
    /// Issues for <paramref name="issuance"/> through <paramref name="ca"/>. <paramref name="typedPassword"/> null: a password of
    /// <see cref="KeyFileIssuance.PasswordLength"/> is generated <b>before the submit</b> and fixed from then on (a pending
    /// request is sealed at <i>Odbierz</i> with the password its row already showed). A typed password stays the caller's (it may
    /// clear it when the call returns): the issuer copies it into <see cref="IssuanceOutcome.SealingPassword"/> where it must
    /// outlive the call. The outcome's secrets are fresh instances the caller owns. <paramref name="progress"/>: the stages of a
    /// direct call (the executor passes null).
    /// </summary>
    Task<IssuanceOutcome> IssueAsync(ICertificateAuthoritySession ca, KeyFileIssuance issuance, KeyFilePassword? typedPassword, IProgress<IssuanceStage>? progress, CancellationToken cancellationToken);

    /// <summary>
    /// <i>Odbierz</i>: retrieves a pending request by its ID and, when issued, seals it with <see cref="PendingIssuance.Password"/>
    /// and writes its files. It <b>borrows</b> the pending's key and password and disposes nothing; the outcome holds no
    /// <see cref="IssuanceOutcome.Password"/>, <see cref="IssuanceOutcome.SealingPassword"/> or <see cref="IssuanceOutcome.HeldKey"/>.
    /// The caller decides: <see cref="IssuanceStatus.Issued"/> – the pending is disposed (<c>IIssuanceSession.Complete</c>);
    /// <see cref="IssuanceStatus.Pending"/> – nothing changes; <see cref="IssuanceStatus.FilesNotWritten"/> – the key and the
    /// sealing password move to the row for <i>Zapisz ponownie…</i>; <see cref="IssuanceStatus.Denied"/> or
    /// <see cref="IssuanceStatus.Failed"/> – the pending is dropped. A retrieve that got no answer (the CA unreachable, a time-out,
    /// access denied, the token cancelled) changes nothing either: it is <see cref="IssuanceStatus.Pending"/> with
    /// <see cref="IssuanceOutcome.Error"/> saying why – a transport error never drops a held key. <see cref="IssuanceStatus.Failed"/>
    /// is the CA's own answer (the request failed, or <see cref="CaErrorKind.NotFound"/>: the CA does not know the request ID).
    /// </summary>
    Task<IssuanceOutcome> RetrieveAsync(ICertificateAuthoritySession ca, PendingIssuance pending, CancellationToken cancellationToken);

    /// <summary>
    /// <i>Zapisz ponownie…</i>: writes the files of a <see cref="IssuanceStatus.FilesNotWritten"/> outcome (which carries
    /// <see cref="IssuanceOutcome.CertificateDer"/>, <see cref="IssuanceOutcome.HeldKey"/>, <see cref="IssuanceOutcome.SealingPassword"/>
    /// and <see cref="IssuanceOutcome.Issuance"/>) below <paramref name="rootFolder"/>, sealed with its sealing password. It
    /// <b>borrows</b> them and disposes nothing; the result holds none: <see cref="IssuanceStatus.Issued"/> – the caller zeroes
    /// the input's key and sealing password (<c>IIssuanceSession.Replace</c>); <see cref="IssuanceStatus.FilesNotWritten"/>
    /// again – the caller keeps them.
    /// </summary>
    Task<IssuanceOutcome> WriteAgainAsync(IssuanceOutcome outcome, string rootFolder, CancellationToken cancellationToken);
}
