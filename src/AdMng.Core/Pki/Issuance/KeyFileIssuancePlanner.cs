using System.Globalization;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Core.Pki.Issuance;

/// <summary>
/// What the wizard <i>Wystaw dla wielu osób…</i> asks for (docs/dev/p-certificate-services.md 3.3): the people, the CA and
/// template, the agent, the root folder and the run's options. A typed password (a run with one person only) is carried to
/// <c>PlannedChange.Password</c>. <see cref="ToString"/> prints counts and flags only.
/// </summary>
/// <param name="People">The people (read live, <see cref="IssuancePeopleReader"/>).</param>
/// <param name="Ca">The CA.</param>
/// <param name="Template">The template (from the snapshot).</param>
/// <param name="Agent">The agent certificate.</param>
/// <param name="RootFolder">The root folder.</param>
public sealed record IssuancePlanRequest(
    IReadOnlyList<KeyFilePerson> People,
    CaTarget Ca,
    CertificateTemplate Template,
    EnrollmentAgentRef Agent,
    string RootFolder)
{
    /// <summary>The <c>.pfx</c> encryption of the run.</summary>
    public KeyFilePfxEncryption PfxEncryption { get; init; } = KeyFilePfxEncryption.Aes256Sha256;

    /// <summary>Write the <c>.sig</c> files.</summary>
    public bool WriteSig { get; init; } = true;

    /// <summary>The <c>.sig</c> flag <c>00</c> for the run (the default from the <c>SigForcePasswordChange</c> setting).</summary>
    public bool SigForcePasswordChange { get; init; }

    /// <summary>The length of generated passwords.</summary>
    public int PasswordLength { get; init; } = KeyFilePassword.DefaultLength;

    /// <summary>A typed password (one person only; at least 12 printable ASCII characters without spaces). Sensitive.</summary>
    public string? TypedPassword { get; init; }

    /// <summary>Revoke the previous valid certificate of a person's folder as <i>zastąpiony</i> after the issuance (decision 7; per row).</summary>
    public bool RevokePrevious { get; init; } = true;

    /// <summary>The people (DNs) whose previous certificate is not revoked although <see cref="RevokePrevious"/> is set (unticked rows).</summary>
    public IReadOnlySet<string> KeepPreviousFor { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The people (DNs) whose folder without ownership proof the operator ticked.</summary>
    public IReadOnlySet<string> ConfirmedOwners { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The prefix of the <c>.pfx</c> friendly name (<c>EOBO - </c>, from the resources).</summary>
    public string FriendlyNamePrefix { get; init; } = "EOBO - ";

    /// <summary>The plan's title (from the resources).</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>Counts and flags only (never a password, name or path).</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(IssuancePlanRequest)}({People.Count} people, {PfxEncryption}, sig {WriteSig}, typed password {TypedPassword is not null}, revoke previous {RevokePrevious})");
}

/// <summary>
/// What the issuance planner reads besides the request (3.3): the snapshot (the chain, the CA of an old certificate), the
/// CA's enrollment-agent restrictions read once per run, whether the CAs can be reached, the operator's roles on the CAs
/// involved, the agent's SIDs, the P1 findings and the clock.
/// </summary>
/// <param name="Snapshot">The window's PKI snapshot.</param>
/// <param name="Restrictions">The CA's restrictions (<see cref="CaAgentRestrictions.NotReadable"/> when they could not be read).</param>
/// <param name="Now">The window's clock (UTC) – and <see cref="LocalNow"/> for the <c>.bak</c> names.</param>
public sealed record IssuancePlanContext(PkiSnapshot Snapshot, CaAgentRestrictions Restrictions, DateTimeOffset Now)
{
    /// <summary>
    /// The operator's roles per CA (<c>GetMyRoles</c>, read before planning). The caller cannot know which CAs issued the previous
    /// certificates before the planner has read the person folders, so it passes the roles of <b>every enterprise CA of the
    /// snapshot</b> (<c>ICaDatabaseService.GetCasAsync</c>, then <c>GetRolesAsync</c> for each – cached per connection).
    /// Checked before any CA call: without <see cref="CaRoles.Enroll"/> on the issuing CA every
    /// <see cref="ChangeAction.IssueCertificate"/> step gets the error <see cref="CaIssueCodes.RoleMissing"/>; without
    /// <see cref="CaRoles.Officer"/> on the CA of a person's previous certificate the planner adds no revocation step for that
    /// person (and leaves <see cref="KeyFileIssuance.Previous"/> null) and warns on the issuance step with
    /// <see cref="CaIssueCodes.RoleMissing"/> – the new certificate is issued, the previous one stays valid (<i>Kontrole</i> lists
    /// it). A CA missing from the map – its roles could not be read (unreachable) – is not checked (the CA's answer stays the final
    /// word).
    /// </summary>
    public IReadOnlyDictionary<CaTarget, CaRoles> Roles { get; init; } = new Dictionary<CaTarget, CaRoles>();

    /// <summary>
    /// Whether the CAs can be reached from this window (<c>ICaDatabaseService.Availability</c>, which the caller passes). Not
    /// <see cref="CaClientState.Available"/>: every <see cref="ChangeAction.IssueCertificate"/> and revocation step gets the error
    /// <see cref="CaIssueCodes.Unavailable"/> (the preview says why; nothing is sent). Default: available.
    /// </summary>
    public CaClientAvailability Availability { get; init; } = new(CaClientState.Available);

    /// <summary>The agent's SID and its groups' SIDs (the restriction check), empty when not known.</summary>
    public IReadOnlySet<string> AgentSids { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The P1 findings (the template's ESC warnings), null when not evaluated.</summary>
    public PkiEscResult? Findings { get; init; }

    /// <summary>The CRL index (whether a previous certificate is still valid).</summary>
    public CrlRevocationIndex? Revocation { get; init; }

    /// <summary>The operator's local time of the run.</summary>
    public DateTimeOffset LocalNow { get; init; }

    /// <summary>The restriction state and the client state only.</summary>
    public override string ToString() => $"{nameof(IssuancePlanContext)}({Restrictions.State}, {Availability.State})";
}

/// <summary>
/// Builds the issuance plan (3.3, 3.5; rule 5): one <see cref="ObjectPlan"/> per person (the account's DN) with an
/// <see cref="ChangeAction.IssueCertificate"/> step (<see cref="CertificateAuthorityChange.Issuance"/>, a typed password in
/// <see cref="PlannedChange.Password"/>) and, for a re-issue, a <see cref="ChangeAction.RevokeCertificate"/> step of the old
/// certificate (<i>zastąpiony</i>, to the CA of the snapshot that issued it, <see cref="CertificateAuthorityChange.AfterIssuance"/>).
/// Validation before any CA call: the template's fit, the file names and path checks, the folder ownership
/// (<see cref="KeyFileOwner"/>), the enrollment-agent restrictions, the account checks (disabled, no mail and UPN, Tier 0,
/// another domain, no NetBIOS name), whether the CA can be reached (<see cref="IssuancePlanContext.Availability"/>), the
/// operator's roles (<see cref="IssuancePlanContext.Roles"/>); the codes are <see cref="KeyFileIssueCodes"/>,
/// <see cref="CaIssueCodes.Unavailable"/> and <see cref="CaIssueCodes.RoleMissing"/>. Whenever it adds the revocation step it sets
/// <see cref="KeyFileIssuance.Previous"/> to the same CA and serial. The semantic PowerShell of each object is
/// the <c>certreq</c> INF of 3.5 with the note that it leaves the key in the operator's store. The plan runs one person at a
/// time (<see cref="ChangePlan.OneAtATime"/>) and is not <see cref="ChangePlan.Sequential"/>.
/// </summary>
public static class KeyFileIssuancePlanner
{
    /// <summary>The plan of <paramref name="request"/> (reads each person folder live through <paramref name="files"/>).</summary>
    public static Task<ChangePlan> PlanAsync(
        IDirectorySession session,
        IKeyFileStore files,
        IssuancePlanRequest request,
        IssuancePlanContext context,
        IProgress<int>? progress,
        CancellationToken cancellationToken) =>
        throw new NotImplementedException("P2a A: KeyFileIssuancePlanner.PlanAsync (3.3).");
}

/// <summary>
/// The validation codes of the issuance plans (3.3); the UI shows <c>Issue.&lt;code&gt;</c> (both languages, a test checks
/// <see cref="All"/>). Arguments as documented; never a password or a path.
/// </summary>
public static class KeyFileIssueCodes
{
    /// <summary>The template cannot be used ({0}: the blocker).</summary>
    public const string TemplateNotUsable = "KeyFileTemplateNotUsable";

    /// <summary>The subject is supplied in the request: anyone with <i>Rejestruj</i> may get a signing certificate in any name.</summary>
    public const string SubjectSuppliedInRequest = "KeyFileSubjectSuppliedInRequest";

    /// <summary>CA certificate manager approval: the request will pend until an officer approves it.</summary>
    public const string ManagerApproval = "KeyFileManagerApproval";

    /// <summary>The template's key usage includes <i>keyEncipherment</i>.</summary>
    public const string KeyEncipherment = "KeyFileKeyEncipherment";

    /// <summary>The template has neither <i>Document Signing</i> nor <i>Secure Email</i>.</summary>
    public const string NoSigningEku = "KeyFileNoSigningEku";

    /// <summary>The template has a P1 ESC finding ({0}: the finding code).</summary>
    public const string TemplateFinding = "KeyFileTemplateFinding";

    /// <summary>The enrollment-agent restrictions exclude the person.</summary>
    public const string AgentRestricted = "KeyFileAgentRestricted";

    /// <summary>The restrictions could not be read (<i>nie sprawdzono</i>).</summary>
    public const string AgentRestrictionsNotChecked = "KeyFileAgentRestrictionsNotChecked";

    /// <summary>The CA has no enrollment-agent restrictions (the P1 ESC3 note).</summary>
    public const string NoAgentRestrictions = "KeyFileNoAgentRestrictions";

    /// <summary>The person's folder belongs to another account.</summary>
    public const string OwnerMismatch = "KeyFileOwnerMismatch";

    /// <summary>The folder has files but no ownership proof (<i>nie można potwierdzić właściciela folderu</i>; an error until ticked).</summary>
    public const string OwnerUnconfirmed = "KeyFileOwnerUnconfirmed";

    /// <summary>A folder or file name derived from the account cannot be used ({0}: the problem).</summary>
    public const string InvalidName = "KeyFileInvalidName";

    /// <summary>The existing files are renamed to <c>.bak_&lt;time&gt;</c>.</summary>
    public const string ReplacesFiles = "KeyFileReplacesFiles";

    /// <summary>The previous certificate is revoked as <i>zastąpiony</i> after the issuance.</summary>
    public const string RevokesPrevious = "KeyFileRevokesPrevious";

    /// <summary>The previous certificate's CA is not in the snapshot: <i>nie można odwołać</i>.</summary>
    public const string PreviousNotRevocable = "KeyFilePreviousNotRevocable";

    /// <summary>The account is disabled.</summary>
    public const string AccountDisabled = "KeyFileAccountDisabled";

    /// <summary>The account has neither <c>mail</c> nor a UPN.</summary>
    public const string NoMailOrUpn = "KeyFileNoMailOrUpn";

    /// <summary>A Tier 0 account (AdminSDHolder: the certificate is not published to AD, KB 281271).</summary>
    public const string Tier0Account = "KeyFileTier0Account";

    /// <summary>An account of another domain of the forest ({0}: its DNS name).</summary>
    public const string OtherDomain = "KeyFileOtherDomain";

    /// <summary>The NetBIOS name of the account's domain could not be read (no <c>RequesterName</c>).</summary>
    public const string NoNetBiosName = "KeyFileNoNetBiosName";

    /// <summary>The <c>.pfx</c> is written with 3DES for old readers.</summary>
    public const string TripleDes = "KeyFileTripleDes";

    /// <summary>Every code, for the localization tests.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        TemplateNotUsable, SubjectSuppliedInRequest, ManagerApproval, KeyEncipherment, NoSigningEku, TemplateFinding, AgentRestricted,
        AgentRestrictionsNotChecked, NoAgentRestrictions, OwnerMismatch, OwnerUnconfirmed, InvalidName, ReplacesFiles, RevokesPrevious,
        PreviousNotRevocable, AccountDisabled, NoMailOrUpn, Tier0Account, OtherDomain, NoNetBiosName, TripleDes,
    ];
}
