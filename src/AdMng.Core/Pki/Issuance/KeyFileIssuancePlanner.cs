using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Inventory;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.PrivilegedAccess;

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

    /// <summary>
    /// Write the <c>.sig</c> files. Off: an existing <c>.sig</c> stays as it is (not renamed), so a re-issue revokes no previous
    /// certificate (<see cref="KeyFileIssueCodes.SigKeepsPrevious"/>).
    /// </summary>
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

    /// <summary>
    /// The agent certificates the operator's stores hold right before planning (<c>IEnrollmentAgentStore.ListAsync</c> – expired and
    /// not yet valid ones included, with their <see cref="EnrollmentAgentCandidate.Validity"/>), null when not read. When given, the
    /// request's agent must be among them (<see cref="KeyFileIssueCodes.AgentNotFound"/>: gone from the store), valid at
    /// <see cref="IssuancePlanContext.Now"/> and usable (<see cref="EnrollmentAgentSelection.IsUsable"/>; else
    /// <see cref="KeyFileIssueCodes.AgentNotUsable"/> with <c>NotYetValid</c>, <c>Expired</c>, <c>Untrusted</c>, <c>Revoked</c> or
    /// <c>NeedsElevation</c>) – an error on every issuance step, before any CA call.
    /// </summary>
    public IReadOnlyList<EnrollmentAgentCandidate>? AgentCandidates { get; init; }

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
    /// <summary>The native tool of the request in the PowerShell equivalent.</summary>
    internal const string Certreq = "certreq";

    /// <summary>The page size of the group graph (the restriction check).</summary>
    private const int GroupGraphPageSize = 1000;

    /// <summary>The longest chain the <c>.pfx</c> gets (the issuing CA and its parents).</summary>
    private const int MaxChainLength = 8;

    /// <summary>The plan of <paramref name="request"/> (reads each person folder live through <paramref name="files"/>).</summary>
    /// <remarks>
    /// <para>One object per person in the request's order, each with the <see cref="ChangeAction.IssueCertificate"/> step and, for
    /// a re-issue, the <see cref="ChangeAction.RevokeCertificate"/> step after it. Nothing is sent to a CA and nothing is
    /// written; <paramref name="progress"/> gets the number of people planned.</para>
    /// <para><b>Object issues</b> (the account and its folder): a DN or folder listed twice (<see cref="IssueCodes.DuplicateInBatch"/>
    /// – the same <c>sAMAccountName</c> in two domains would share a folder), disabled, no <c>mail</c> and no UPN, Tier 0 (warnings),
    /// another domain (info), no NetBIOS name, a folder or file name that cannot be used (<see cref="KeyFileNames.CheckName"/> and
    /// <see cref="KeyFileNames.CheckPath"/> of every final, temporary and <c>.bak</c> path the write may create), a folder that
    /// cannot be read, and the ownership of an existing folder (<see cref="KeyFileOwner"/>: another person's is an error; one
    /// without proof an error until the operator ticks it in <see cref="IssuancePlanRequest.ConfirmedOwners"/>, then a warning
    /// and <see cref="KeyFileIssuance.OwnerConfirmed"/>).</para>
    /// <para><b>Issuance step issues</b>: the template (every <see cref="SigningTemplateBlocker"/>, a CA that does not publish it,
    /// its warnings and P1 findings), the CA (<see cref="IssuancePlanContext.Availability"/>; no <see cref="CaRoles.Enroll"/> in
    /// <see cref="IssuancePlanContext.Roles"/>), the agent (<see cref="IssuancePlanContext.AgentCandidates"/>), the enrollment-agent
    /// restrictions per person (<see cref="EnrollmentAgentRestrictionCheck"/> with the person's groups from the
    /// <see cref="GroupGraph"/> of the session's domain, read once when the CA has entries), a typed password (one person,
    /// <see cref="KeyFilePassword.Check"/>), 3DES, the files the step renames, and that an issuance cannot be undone.</para>
    /// <para><b>Re-issue</b> (decision 7): the folder's own <c>&lt;base&gt;.sig</c> – else the <c>.sig</c> that proved the owner – whose
    /// certificate names the person and is valid now, not revoked by <see cref="IssuancePlanContext.Revocation"/> (a certificate on
    /// hold counts as valid: a hold can be released, so it is superseded too and the hold becomes final). A run that writes
    /// no <c>.sig</c> (<see cref="IssuancePlanRequest.WriteSig"/> off) leaves that <c>.sig</c> in place and so revokes nothing – a
    /// <see cref="KeyFileIssueCodes.SigKeepsPrevious"/> warning says so. Otherwise, unless the request unticks it, the
    /// step revokes it as <see cref="CaRevocationReason.Superseded"/> on the enterprise CA of the snapshot that issued it (its
    /// certificate's subject and key identifier, else its signature), with <see cref="CertificateAuthorityChange.AfterIssuance"/>,
    /// and <see cref="KeyFileIssuance.Previous"/> is set to the same CA and serial – exactly then. A CA the snapshot does not know
    /// is <see cref="KeyFileIssueCodes.PreviousNotRevocable"/>, one where <see cref="IssuancePlanContext.Roles"/> lacks
    /// <see cref="CaRoles.Officer"/> a <see cref="CaIssueCodes.RoleMissing"/> warning; neither adds the step.</para>
    /// <para>The issuance carries the <c>.pfx</c> chain from the snapshot (the issuing CA's newest certificate and its parents, by
    /// subject and key identifier – no downloads), the key size of the template, the friendly name and the run's local time.</para>
    /// </remarks>
    public static async Task<ChangePlan> PlanAsync(
        IDirectorySession session,
        IKeyFileStore files,
        IssuancePlanRequest request,
        IssuancePlanContext context,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();
        var run = new Run(session, files, request, context);
        if (context.Restrictions.State == CaAgentRestrictionState.Entries && context.AgentSids.Count > 0 && request.People.Count > 0)
        {
            run.Groups = await GroupGraph.ReadAsync(session, null, GroupGraphPageSize, cancellationToken).ConfigureAwait(false);
        }

        var objects = new List<ObjectPlan>(request.People.Count);
        foreach (var person in request.People)
        {
            cancellationToken.ThrowIfCancellationRequested();
            objects.Add(await PlanPersonAsync(run, person, cancellationToken).ConfigureAwait(false));
            progress?.Report(objects.Count);
        }

        return new ChangePlan
        {
            Objects = objects,
            Title = request.Title,
            CreatedAt = context.Now,
            Server = session.Info.Server,
            OneAtATime = true,
        };
    }

    private static async Task<ObjectPlan> PlanPersonAsync(Run run, KeyFilePerson person, CancellationToken cancellationToken)
    {
        var request = run.Request;
        var context = run.Context;
        var layout = KeyFileNames.Layout(person);
        var folderPath = Path.Combine(request.RootFolder, layout.FolderName);
        var objectIssues = new List<ValidationIssue>();
        var stepIssues = new List<ValidationIssue>(run.SharedStepIssues);

        if (!run.SeenPeople.Add(DistinguishedName.KeyOf(person.DistinguishedName)))
        {
            objectIssues.Add(Error(IssueCodes.DuplicateInBatch, "The person is listed twice; the certificate is issued once."));
        }
        else if (!run.SeenFolders.Add(layout.FolderName))
        {
            objectIssues.Add(Error(IssueCodes.DuplicateInBatch, "Another person of the run has the same folder (the same sAMAccountName in another domain)."));
        }

        AccountIssues(run, person, objectIssues);
        var nameProblem = NameProblem(request, layout, folderPath, run.RunTime);
        if (nameProblem != KeyFilePathProblem.None)
        {
            objectIssues.Add(Error(KeyFileIssueCodes.InvalidName, "A folder or file name derived from the account cannot be used.", nameProblem.ToString()));
        }

        var ownerConfirmed = false;
        (string Name, SigFile Sig)? previousSig = null;
        if (nameProblem == KeyFilePathProblem.None)
        {
            var folder = await ReadFolderAsync(run.Files, folderPath, objectIssues, cancellationToken).ConfigureAwait(false);
            if (folder is not null)
            {
                var verdict = KeyFileOwner.Check(folder, layout, person);
                switch (verdict.Verdict)
                {
                    case KeyFileOwnerVerdict.Mismatch:
                        objectIssues.Add(Error(KeyFileIssueCodes.OwnerMismatch, "The person's folder belongs to another account."));
                        break;
                    case KeyFileOwnerVerdict.NoProof when request.ConfirmedOwners.Contains(person.DistinguishedName):
                        ownerConfirmed = true;
                        objectIssues.Add(Warning(KeyFileIssueCodes.OwnerUnconfirmed, "The folder's owner cannot be confirmed; the operator ticked the folder for this run."));
                        break;
                    case KeyFileOwnerVerdict.NoProof:
                        objectIssues.Add(Error(KeyFileIssueCodes.OwnerUnconfirmed, "The folder has files but no proof of its owner; tick the row to write into it."));
                        break;
                    case KeyFileOwnerVerdict.Matches:
                        previousSig = PreviousSig(folder, layout, verdict, person);
                        break;
                }

                if (folder.FileNames.Any(n => string.Equals(n, layout.PfxFileName, StringComparison.OrdinalIgnoreCase)
                    || (request.WriteSig && string.Equals(n, layout.SigFileName, StringComparison.OrdinalIgnoreCase))))
                {
                    stepIssues.Add(Info(KeyFileIssueCodes.ReplacesFiles, "The existing key files are renamed to .bak_<time> copies."));
                }
            }
        }

        stepIssues.AddRange(await RestrictionIssuesAsync(run, person, cancellationToken).ConfigureAwait(false));
        var revoke = PreviousRevocation(run, person, previousSig, stepIssues);
        var issuance = new KeyFileIssuance(person, request.Ca, run.TemplateRef, request.Agent, request.RootFolder, layout)
        {
            KeySize = EoboRequestBuilder.KeySize(request.Template),
            PfxEncryption = request.PfxEncryption,
            WriteSig = request.WriteSig,
            SigForcePasswordChange = request.SigForcePasswordChange,
            PasswordLength = Math.Clamp(request.PasswordLength, KeyFilePassword.MinimumLength, KeyFilePassword.MaximumLength),
            FriendlyName = request.FriendlyNamePrefix + (person.DisplayName ?? person.SamAccountName),
            Chain = run.Chain,
            OwnerConfirmed = ownerConfirmed,
            RunTime = run.RunTime,
            Previous = revoke?.Previous,
        };
        var issue = new PlannedChange
        {
            Action = ChangeAction.IssueCertificate,
            Password = request.People.Count == 1 ? request.TypedPassword : null,
            CertificateAuthority = new CertificateAuthorityChange
            {
                Ca = request.Ca,
                TemplateCn = request.Template.Cn,
                RequesterName = person.RequesterName,
                Issuance = issuance,
            },
            Issues = stepIssues,
        };

        var commands = IssuanceEquivalent(request, person, layout, run.TemplateRef);
        if (revoke is { Change: var superseded })
        {
            // The same certutil -revoke the CA actions export (one builder): '<serial>' '4', no comment (it takes effect now).
            commands.Add(CertificateAuthorityPlanner.Equivalent(superseded.Ca, ChangeAction.RevokeCertificate, superseded));
        }

        return new ObjectPlan
        {
            DistinguishedName = person.DistinguishedName,
            DisplayName = person.DisplayName ?? person.SamAccountName,
            Kind = ObjectKind.User,
            ObjectClasses = [ObjectClasses.User],
            Changes = revoke is { } step ? [issue, step.Step] : [issue],
            Issues = objectIssues,
            PowerShell = new PowerShellEquivalent(commands),
        };
    }

    /// <summary>The account checks of 3.3 (the row's pre-checks).</summary>
    private static void AccountIssues(Run run, KeyFilePerson person, List<ValidationIssue> issues)
    {
        if (person.IsDisabled)
        {
            issues.Add(Warning(KeyFileIssueCodes.AccountDisabled, "The account is disabled."));
        }

        if (string.IsNullOrWhiteSpace(person.Mail) && string.IsNullOrWhiteSpace(person.UserPrincipalName))
        {
            issues.Add(Warning(KeyFileIssueCodes.NoMailOrUpn, "The account has neither an e-mail address nor a user principal name."));
        }

        if (person.IsTier0)
        {
            issues.Add(Warning(KeyFileIssueCodes.Tier0Account,
                "A Tier 0 account: AdminSDHolder keeps the certificate from being published to the account."));
        }

        if (DistinguishedName.TryParse(person.DistinguishedName, out var dn)
            && DistinguishedName.TryParse(run.Session.Info.DefaultNamingContext, out var domain)
            && !dn.DomainComponent.IsRoot && dn.DomainComponent != domain)
        {
            issues.Add(Info(KeyFileIssueCodes.OtherDomain, "An account of another domain of the forest.", person.DomainDnsName ?? dn.DnsDomain));
        }

        if (string.IsNullOrWhiteSpace(person.NetBiosDomain))
        {
            issues.Add(Error(KeyFileIssueCodes.NoNetBiosName, "The NetBIOS name of the account's domain is not known, so the request cannot name the person."));
        }
    }

    /// <summary>
    /// The first problem of the folder name or of a path the write may create (the final, temporary and <c>.bak</c> name of each
    /// file – the checks the writer repeats before it writes).
    /// </summary>
    private static KeyFilePathProblem NameProblem(IssuancePlanRequest request, KeyFileLayout layout, string folderPath, DateTimeOffset runTime)
    {
        var folderProblem = KeyFileNames.CheckName(layout.FolderName);
        if (folderProblem != KeyFilePathProblem.None)
        {
            return folderProblem;
        }

        var names = request.WriteSig ? new[] { layout.PfxFileName, layout.SigFileName } : [layout.PfxFileName];
        return names
            .SelectMany(n => new[] { n, KeyFileNames.TemporaryFileName(n), KeyFileNames.BackupFileName(n, runTime) })
            .Select(n => KeyFileNames.CheckPath(Path.Combine(folderPath, n)))
            .FirstOrDefault(p => p != KeyFilePathProblem.None);
    }

    /// <summary>The folder as it is now; a folder that cannot be read is an object error (its owner is not known).</summary>
    private static async Task<KeyFolderState?> ReadFolderAsync(IKeyFileStore files, string folderPath, List<ValidationIssue> issues, CancellationToken cancellationToken)
    {
        try
        {
            return await KeyFileOwner.ReadFolderAsync(files, folderPath, cancellationToken).ConfigureAwait(false);
        }
        catch (KeyFileException e) when (e.Kind == KeyFileErrorKind.Cancelled)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (KeyFileException e)
        {
            issues.Add(Error(KeyFileIssueCodes.FolderUnreadable, "The person's folder could not be read, so its owner is not known.", e.Kind.ToString()));
            return null;
        }
    }

    /// <summary>
    /// The certificate a re-issue supersedes: the folder's own <c>&lt;base&gt;.sig</c>, else the <c>.sig</c> that proved the owner –
    /// only one whose certificate itself names the person (<see cref="KeyFileOwner.CheckCertificate"/>); an old marker proves the
    /// folder but names no certificate. With the file's name (the preview's warning of a run that keeps it names it).
    /// </summary>
    private static (string Name, SigFile Sig)? PreviousSig(KeyFolderState folder, KeyFileLayout layout, KeyFileOwnerResult verdict, KeyFilePerson person)
    {
        foreach (var name in new[] { layout.SigFileName, verdict.EvidenceFileName })
        {
            if (name is not null && folder.SigFiles.TryGetValue(name, out var sig) && sig.CertificateDer is not null
                && KeyFileOwner.CheckCertificate(sig, person)?.Verdict == KeyFileOwnerVerdict.Matches)
            {
                return (name, sig);
            }
        }

        return null;
    }

    /// <summary>The verdict of the CA's enrollment-agent restrictions for one person, as issues of the issuance step.</summary>
    private static async Task<IReadOnlyList<ValidationIssue>> RestrictionIssuesAsync(Run run, KeyFilePerson person, CancellationToken cancellationToken)
    {
        var restrictions = run.Context.Restrictions;
        var verdict = restrictions.State switch
        {
            CaAgentRestrictionState.None => AgentRestrictionVerdict.NoRestrictions,
            CaAgentRestrictionState.NotReadable => AgentRestrictionVerdict.NotChecked,
            _ => EnrollmentAgentRestrictionCheck.Decide(restrictions, run.Context.AgentSids, run.Request.Template.Cn, run.Request.Template.Oid,
                await PersonSidsAsync(run, person, cancellationToken).ConfigureAwait(false)),
        };
        return verdict switch
        {
            AgentRestrictionVerdict.Excluded =>
                [Error(KeyFileIssueCodes.AgentRestricted, "The certification authority's enrollment-agent restrictions exclude this person for this template.")],
            AgentRestrictionVerdict.NotChecked =>
                [Warning(KeyFileIssueCodes.AgentRestrictionsNotChecked, "The enrollment-agent restrictions were not checked; the certification authority decides.")],
            AgentRestrictionVerdict.NoRestrictions =>
                [Info(KeyFileIssueCodes.NoAgentRestrictions, "The certification authority has no enrollment-agent restrictions: an agent may enroll for anyone.")],
            _ => [],
        };
    }

    /// <summary>
    /// The person's SID and the SIDs of the groups they reach (nested, the primary group) in the session domain's graph; empty
    /// for an account of another domain or one that cannot be read (the restrictions are then not checked).
    /// </summary>
    private static async Task<IReadOnlySet<string>> PersonSidsAsync(Run run, KeyFilePerson person, CancellationToken cancellationToken)
    {
        var sids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (run.Groups is not { } graph
            || !DistinguishedName.TryParse(person.DistinguishedName, out var dn)
            || !DistinguishedName.TryParse(run.Session.Info.DefaultNamingContext, out var domain)
            || dn.DomainComponent != domain)
        {
            return sids;
        }

        var account = await run.Session.GetAsync(person.DistinguishedName, [Attr.ObjectSid, Attr.MemberOf, Attr.PrimaryGroupId, Attr.ObjectClass], cancellationToken)
            .ConfigureAwait(false);
        if (account?.ObjectSid is not { } sid)
        {
            return sids;
        }

        sids.Add(sid);
        var domainSid = IssuancePeopleReader.DomainSidOf(sid);
        var primary = domainSid is not null && account.GetInt64(Attr.PrimaryGroupId) is { } rid and > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{domainSid}-{rid}")
            : null;
        var paths = graph.Reach(new PrivilegePathStep(account.DistinguishedName, account.Name, PrivilegePathStepKind.Account), account.GetStrings(Attr.MemberOf), primary);
        foreach (var group in paths.Groups)
        {
            if (group.Sid is { } groupSid)
            {
                sids.Add(groupSid);
            }
        }

        return sids;
    }

    /// <summary>
    /// The <c>AfterIssuance</c> revocation of the previous certificate (decision 7), or null when there is none, the row is
    /// unticked, its CA is not known (a warning) or the operator is no officer there (a warning).
    /// </summary>
    private static (PlannedChange Step, CertificateAuthorityChange Change, SupersededCertificate Previous)? PreviousRevocation(
        Run run, KeyFilePerson person, (string Name, SigFile Sig)? previousSig, List<ValidationIssue> stepIssues)
    {
        var context = run.Context;
        if (previousSig is not (var sigName, { Certificate: { } certificate, CertificateDer: { } der }))
        {
            return null;
        }

        var revocation = context.Revocation?.Check(der);
        if (revocation is { State: RevocationState.Revoked, Reason: CaRevocationReason.CertificateHold })
        {
            // A hold is not final (3.5): an officer may release it, and the old key would be valid again next to the new one. The
            // previous certificate is superseded like a valid one – the CA turns the hold into the final reason.
            revocation = null;
        }

        if (CertificateStates.Evaluate(certificate, revocation, context.Now, 0) is not (CertificateState.Valid or CertificateState.Expiring))
        {
            return null;
        }

        // A run without .sig files leaves the folder's .sig in place: revoking its certificate would break the key file the
        // person keeps using, so the previous certificate stays valid (the preview says so; Kontrole lists it).
        if (!run.Request.WriteSig)
        {
            stepIssues.Add(Warning(KeyFileIssueCodes.SigKeepsPrevious,
                "The run leaves an older key file in the folder, which still holds an earlier certificate: that certificate stays valid and is not revoked.",
                sigName));
            return null;
        }

        if (!run.Request.RevokePrevious || run.Request.KeepPreviousFor.Contains(person.DistinguishedName))
        {
            return null;
        }

        if (IssuingCa(context.Snapshot, der, certificate) is not { } ca || string.IsNullOrEmpty(certificate.SerialNumber))
        {
            stepIssues.Add(Warning(KeyFileIssueCodes.PreviousNotRevocable,
                "The previous certificate's certification authority is not in the forest's PKI: it cannot be revoked from here."));
            return null;
        }

        if (context.Roles.TryGetValue(ca, out var roles) && !CaPermissions.Allows(roles, ChangeAction.RevokeCertificate))
        {
            stepIssues.Add(Warning(CaIssueCodes.RoleMissing,
                "The operator is no officer of the previous certificate's certification authority: it stays valid.",
                CaPermissions.Required(ChangeAction.RevokeCertificate).ToString()));
            return null;
        }

        var serial = certificate.SerialNumber.ToUpperInvariant();
        var change = new CertificateAuthorityChange
        {
            Ca = ca,
            SerialNumber = serial,
            Reason = CaRevocationReason.Superseded,
            TemplateCn = TemplateCn(certificate, context.Snapshot),
            RequesterName = person.RequesterName,
            AfterIssuance = true,
        };
        var issues = new List<ValidationIssue>
        {
            Warning(KeyFileIssueCodes.RevokesPrevious, "The previous certificate is revoked as superseded once the new one is issued and written."),
            Warning(IssueCodes.NotReversible, "Only a revocation with the reason certificateHold can be undone."),
        };
        if (context.Availability.State != CaClientState.Available)
        {
            issues.Add(Unavailable(context.Availability));
        }

        var step = new PlannedChange { Action = ChangeAction.RevokeCertificate, CertificateAuthority = change, Issues = issues };
        return (step, change, new SupersededCertificate(ca, serial));
    }

    /// <summary>The issues every issuance step of the run shares: the template, the CA, the agent, the typed password, 3DES.</summary>
    private static List<ValidationIssue> SharedStepIssues(IssuancePlanRequest request, IssuancePlanContext context)
    {
        var issues = new List<ValidationIssue>();
        var template = request.Template;
        var fit = SigningTemplateFit.Evaluate(template);
        foreach (var blocker in fit.Blockers)
        {
            issues.Add(Error(KeyFileIssueCodes.TemplateNotUsable, "The template cannot be used for issuance on behalf of others.", blocker.ToString()));
        }

        if (EoboTemplateRef.Of(template) is null && !fit.Blockers.Contains(SigningTemplateBlocker.SchemaVersion))
        {
            issues.Add(Error(KeyFileIssueCodes.TemplateNotUsable, "The template has no OID.", nameof(SigningTemplateBlocker.SchemaVersion)));
        }

        var service = context.Snapshot.EnterpriseCas.FirstOrDefault(s => CaTarget.Of(s) == request.Ca);
        if (service is null || !service.PublishedTemplates.Contains(template.Cn, StringComparer.OrdinalIgnoreCase))
        {
            issues.Add(Error(KeyFileIssueCodes.TemplateNotUsable, "The certification authority does not publish the template.",
                nameof(SigningTemplateBlocker.NotPublished)));
        }

        if (fit.Warnings.HasFlag(SigningTemplateWarnings.SubjectSuppliedInRequest))
        {
            issues.Add(Warning(KeyFileIssueCodes.SubjectSuppliedInRequest,
                "The subject is supplied in the request: anyone who may enroll for this template can get a signing certificate in any name."));
        }

        if (fit.Warnings.HasFlag(SigningTemplateWarnings.ManagerApproval))
        {
            issues.Add(Warning(KeyFileIssueCodes.ManagerApproval, "The template needs certificate manager approval: the request pends until an officer approves it."));
        }

        if (fit.Warnings.HasFlag(SigningTemplateWarnings.KeyEncipherment))
        {
            issues.Add(Warning(KeyFileIssueCodes.KeyEncipherment,
                "The key usage includes keyEncipherment: mail may be encrypted to a key the person may lose; a signature-only key is recommended."));
        }

        if (fit.Warnings.HasFlag(SigningTemplateWarnings.NoSigningEku))
        {
            issues.Add(Warning(KeyFileIssueCodes.NoSigningEku, "The template has neither Document Signing nor Secure Email."));
        }

        foreach (var code in (context.Findings?.Findings ?? [])
            .Where(f => f.Area == PkiFindingArea.Template && f.ObjectId == template.ObjectGuid)
            .Select(f => f.Code)
            .Distinct(StringComparer.Ordinal))
        {
            issues.Add(Warning(KeyFileIssueCodes.TemplateFinding, "The template has a finding of the PKI security review.", code));
        }

        if (context.Availability.State != CaClientState.Available)
        {
            issues.Add(Unavailable(context.Availability));
        }

        if (context.Roles.TryGetValue(request.Ca, out var roles) && !CaPermissions.Allows(roles, ChangeAction.IssueCertificate))
        {
            issues.Add(Error(CaIssueCodes.RoleMissing, "The operator may not request certificates from this certification authority.",
                CaPermissions.Required(ChangeAction.IssueCertificate).ToString()));
        }

        if (AgentProblem(request.Agent, context) is { } agent)
        {
            issues.Add(agent);
        }

        if (request.TypedPassword is { } typed)
        {
            var problem = request.People.Count != 1 ? "SeveralPeople"
                : KeyFilePassword.Check(typed) is var check && check != KeyFilePasswordProblem.None ? check.ToString()
                : null;
            if (problem is not null)
            {
                issues.Add(Error(KeyFileIssueCodes.TypedPasswordRefused, "The typed password cannot be used.", problem));
            }
        }

        if (request.PfxEncryption == KeyFilePfxEncryption.TripleDesSha1)
        {
            issues.Add(Warning(KeyFileIssueCodes.TripleDes, "The .pfx is written with 3DES and SHA-1 for old software."));
        }

        issues.Add(Warning(IssueCodes.NotReversible, "An issued certificate cannot be withdrawn; it can only be revoked."));
        return issues;
    }

    /// <summary>The agent certificate is still in the operator's stores, usable and valid now (when the context lists the stores).</summary>
    private static ValidationIssue? AgentProblem(EnrollmentAgentRef agent, IssuancePlanContext context)
    {
        if (context.AgentCandidates is not { } candidates)
        {
            return null;
        }

        var candidate = candidates
            .Where(c => c.Agent.Location == agent.Location && string.Equals(c.Agent.Thumbprint, agent.Thumbprint, StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault();
        if (candidate is null)
        {
            return Error(KeyFileIssueCodes.AgentNotFound, "The enrollment-agent certificate is no longer in the operator's certificate store.");
        }

        // The validity first (the store lists an expired agent certificate with its state, at its own clock – checked again here).
        var reason = candidate.Validity == EnrollmentAgentValidity.NotYetValid || context.Now < candidate.Certificate.NotBefore ? "NotYetValid"
            : candidate.Validity == EnrollmentAgentValidity.Expired || context.Now > candidate.Certificate.NotAfter ? "Expired"
            : candidate.Chain == EnrollmentAgentChain.Untrusted ? "Untrusted"
            : candidate.Revocation?.State == RevocationState.Revoked ? "Revoked"
            : candidate.NeedsElevation ? "NeedsElevation"
            : null;
        return reason is null ? null : Error(KeyFileIssueCodes.AgentNotUsable, "The enrollment-agent certificate cannot sign the requests.", reason);
    }

    /// <summary>
    /// The enterprise CA of the snapshot that issued a certificate: one of its certificates has the certificate's issuer as subject
    /// and, when both carry them, the matching key identifier – else its key verifies the certificate's signature.
    /// </summary>
    internal static CaTarget? IssuingCa(PkiSnapshot snapshot, byte[] certificateDer, CertificateSummary certificate)
    {
        foreach (var service in snapshot.EnterpriseCas)
        {
            foreach (var caCertificate in service.Certificates)
            {
                if (caCertificate.Summary is not { } ca || !string.Equals(ca.Subject, certificate.Issuer, StringComparison.Ordinal))
                {
                    continue;
                }

                var keyIdentified = certificate.AuthorityKeyIdentifier is not null && ca.SubjectKeyIdentifier is not null;
                if (keyIdentified
                    ? string.Equals(certificate.AuthorityKeyIdentifier, ca.SubjectKeyIdentifier, StringComparison.OrdinalIgnoreCase)
                    : Verifies(certificateDer, caCertificate.Der))
                {
                    return CaTarget.Of(service);
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The <c>.pfx</c> chain of the CA from the snapshot (DER, issuer first): the CA's newest certificate, then each parent among
    /// the certificates of the roots, <c>CN=AIA</c> and the enterprise CAs by subject and key identifier, up to a self-signed one.
    /// </summary>
    internal static IReadOnlyList<byte[]> Chain(PkiSnapshot snapshot, CaTarget ca)
    {
        var service = snapshot.EnterpriseCas.FirstOrDefault(s => CaTarget.Of(s) == ca);
        if (service?.Certificates.FirstOrDefault(c => c.Summary is not null) is not { } current)
        {
            return [];
        }

        var known = snapshot.RootCas.Concat(snapshot.AiaObjects).SelectMany(o => o.Certificates)
            .Concat(snapshot.EnterpriseCas.SelectMany(s => s.Certificates))
            .Where(c => c.Summary is not null)
            .ToList();
        var chain = new List<byte[]> { current.Der };
        var summary = current.Summary!;
        while (!summary.IsSelfSigned && chain.Count < MaxChainLength)
        {
            var child = summary;
            var parent = known.FirstOrDefault(c => string.Equals(c.Summary!.Subject, child.Issuer, StringComparison.Ordinal)
                && (child.AuthorityKeyIdentifier is null || c.Summary.SubjectKeyIdentifier is null
                    || string.Equals(child.AuthorityKeyIdentifier, c.Summary.SubjectKeyIdentifier, StringComparison.OrdinalIgnoreCase))
                && !chain.Any(d => d.AsSpan().SequenceEqual(c.Der)));
            if (parent is null)
            {
                break;
            }

            chain.Add(parent.Der);
            summary = parent.Summary!;
        }

        return chain;
    }

    /// <summary>The template's <c>cn</c> of a certificate from the snapshot (by the template OID, else the v1 name), null when unknown.</summary>
    private static string? TemplateCn(CertificateSummary certificate, PkiSnapshot snapshot) =>
        (certificate.TemplateOid is { } oid ? snapshot.Templates.FirstOrDefault(t => string.Equals(t.Oid, oid, StringComparison.Ordinal)) : null)?.Cn
        ?? (certificate.TemplateName is { } name ? snapshot.Templates.FirstOrDefault(t => string.Equals(t.Cn, name, StringComparison.OrdinalIgnoreCase))?.Cn : null);

    /// <summary>
    /// The semantic PowerShell of an issuance (3.5): the <c>certreq</c> INF with <c>RequesterName</c>, then <c>certreq -new -cert</c>
    /// with the agent and <c>certreq -submit</c> to the CA – native tools (no module), no password (<c>certreq</c> asks for none).
    /// </summary>
    private static List<PowerShellCommand> IssuanceEquivalent(IssuancePlanRequest request, KeyFilePerson person, KeyFileLayout layout, EoboTemplateRef template)
    {
        var inf = layout.BaseName + ".inf";
        var req = layout.BaseName + ".req";
        var cer = layout.BaseName + ".cer";
        IReadOnlyList<string> lines =
        [
            "[NewRequest]",
            "Subject = " + InfString(EoboRequestBuilder.BuildSubject(person).Name),
            "RequesterName = " + InfString(person.RequesterName ?? person.SamAccountName),
            "RequestType = PKCS7",
            "Exportable = TRUE",
            string.Create(CultureInfo.InvariantCulture, $"KeyLength = {EoboRequestBuilder.KeySize(request.Template)}"),
            "[RequestAttributes]",
            "CertificateTemplate = " + template.Cn,
        ];
        return
        [
            new PowerShellCommand("Set-Content",
            [
                PowerShellParameter.Literal("Path", inf),
                PowerShellParameter.Literals("Value", lines),
                PowerShellParameter.Literal("Encoding", "Unicode"),
            ])
            {
                Module = string.Empty,
                Comment = "certreq creates the key in the operator's certificate store and writes no key file; "
                    + "Sternik AD generates the key in memory and seals it into the person's files.",
            },
            new PowerShellCommand(Certreq,
            [
                PowerShellParameter.Switch("new"),
                PowerShellParameter.Literal("cert", request.Agent.Thumbprint),
                PowerShellParameter.Positional("inf", inf),
                PowerShellParameter.Positional("request", req),
            ]) { Module = string.Empty },
            new PowerShellCommand(Certreq,
            [
                PowerShellParameter.Switch("submit"),
                PowerShellParameter.Literal("config", request.Ca.ConfigString),
                PowerShellParameter.Positional("request", req),
                PowerShellParameter.Positional("certificate", cer),
            ]) { Module = string.Empty },
        ];
    }

    /// <summary>An INF string value: quoted, an inner quote doubled.</summary>
    private static string InfString(string value) => "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    private static bool Verifies(byte[] certificateDer, byte[] issuerDer)
    {
        try
        {
            using var issuer = X509CertificateLoader.LoadCertificate(issuerDer);
            return PkiDer.VerifySignature(certificateDer, issuer) == true;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    private static ValidationIssue Unavailable(CaClientAvailability availability) =>
        Error(CaIssueCodes.Unavailable, "The certification authority cannot be reached from this window; nothing is sent.", availability.State.ToString());

    private static ValidationIssue Error(string code, string message, params string[] arguments) =>
        new(IssueSeverity.Error, code, message) { Arguments = arguments };

    private static ValidationIssue Warning(string code, string message, params string[] arguments) =>
        new(IssueSeverity.Warning, code, message) { Arguments = arguments };

    private static ValidationIssue Info(string code, string message, params string[] arguments) =>
        new(IssueSeverity.Info, code, message) { Arguments = arguments };

    /// <summary>What one planning run shares between the people.</summary>
    private sealed class Run(IDirectorySession session, IKeyFileStore files, IssuancePlanRequest request, IssuancePlanContext context)
    {
        public IDirectorySession Session { get; } = session;

        public IKeyFileStore Files { get; } = files;

        public IssuancePlanRequest Request { get; } = request;

        public IssuancePlanContext Context { get; } = context;

        public IReadOnlyList<ValidationIssue> SharedStepIssues { get; } = SharedStepIssues(request, context);

        public EoboTemplateRef TemplateRef { get; } = EoboTemplateRef.Of(request.Template)
            ?? new EoboTemplateRef(request.Template.Cn, string.Empty, request.Template.Revision, request.Template.MinorRevision);

        public IReadOnlyList<byte[]> Chain { get; } = Chain(context.Snapshot, request.Ca);

        /// <summary>The operator's local time of the run (the <c>.bak</c> names): the context's, else the clock's local time.</summary>
        public DateTimeOffset RunTime { get; } = context.LocalNow == default ? context.Now.ToLocalTime() : context.LocalNow;

        public HashSet<string> SeenPeople { get; } = new(StringComparer.Ordinal);

        public HashSet<string> SeenFolders { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The session domain's group graph, read when the CA has restriction entries.</summary>
        public GroupGraph? Groups { get; set; }
    }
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

    /// <summary>
    /// The run writes no <c>.sig</c> (<see cref="IssuancePlanRequest.WriteSig"/> off): the folder's <c>.sig</c> with the previous
    /// certificate stays in place and that certificate is not revoked (a warning on the issuance step of a re-issue).
    /// </summary>
    public const string SigKeepsPrevious = "KeyFileSigKeepsPrevious";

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

    /// <summary>The agent certificate of the run is no longer in the operator's stores (<see cref="IssuancePlanContext.AgentCandidates"/>).</summary>
    public const string AgentNotFound = "KeyFileAgentNotFound";

    /// <summary>
    /// The agent certificate cannot sign ({0}: <c>Untrusted</c> – no chain to a CA in AD, <c>Revoked</c>, <c>NeedsElevation</c> – a
    /// <c>LocalMachine</c> key without elevation, <c>Expired</c> or <c>NotYetValid</c>).
    /// </summary>
    public const string AgentNotUsable = "KeyFileAgentNotUsable";

    /// <summary>
    /// The typed password cannot be used ({0}: <c>SeveralPeople</c> – a typed password is for a run with one person – or the
    /// <see cref="KeyFilePasswordProblem"/>). Never the password itself.
    /// </summary>
    public const string TypedPasswordRefused = "KeyFileTypedPasswordRefused";

    /// <summary>The person's folder could not be read, so its owner is not known ({0}: the <see cref="KeyFileErrorKind"/>).</summary>
    public const string FolderUnreadable = "KeyFileFolderUnreadable";

    /// <summary>Every code, for the localization tests.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        TemplateNotUsable, SubjectSuppliedInRequest, ManagerApproval, KeyEncipherment, NoSigningEku, TemplateFinding, AgentRestricted,
        AgentRestrictionsNotChecked, NoAgentRestrictions, OwnerMismatch, OwnerUnconfirmed, InvalidName, ReplacesFiles, RevokesPrevious,
        PreviousNotRevocable, AccountDisabled, NoMailOrUpn, Tier0Account, OtherDomain, NoNetBiosName, TripleDes, AgentNotFound,
        AgentNotUsable, TypedPasswordRefused, FolderUnreadable, SigKeepsPrevious,
    ];
}
