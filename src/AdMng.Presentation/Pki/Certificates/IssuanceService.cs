using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Session;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// The issuance services of one connection window (docs/dev/p-certificate-services.md 3.3, 3.12; scoped): the implementation of
/// <see cref="IIssuanceService"/> – read its summary. The people come from <see cref="IssuancePeopleReader"/> on the window's session
/// (an address on the global catalog of the same DC, <see cref="CertificateLookups"/>); the plan from
/// <see cref="KeyFileIssuancePlanner"/> with the context of 3.14.1 (the restrictions of the chosen CA read once, the roles of every
/// enterprise CA, <see cref="ICaDatabaseService.Availability"/>, the agent certificates listed right before planning, the SIDs of the
/// window's account as the agent's, the P1 findings, the CRL index, the clock); the run through the change coordinator with the
/// App's executor and issuer, and <b>the hand-over</b>: every outcome of the run reaches the <see cref="IssuanceSession"/> with the
/// generation the run started in, also after a Stop, whatever happened to the window. After a run the settings remember the template,
/// the agent certificate and – when none was set – the root folder (3.4).
/// </summary>
public sealed class IssuanceService : IIssuanceService
{
    /// <summary>The message of an <i>Odbierz</i> whose request is not held, or is being retrieved (<c>ErrorTranslator</c> translates it).</summary>
    public const string RequestNotHeldMessage = "The request is not held, or it is being retrieved already.";

    /// <summary>The message of a <i>Zapisz ponownie…</i> whose row holds no key, or is being written (<c>ErrorTranslator</c> translates it).</summary>
    public const string KeyNotHeldMessage = "The row holds no key, or its files are being written already.";

    private readonly DialogServices _ui;
    private readonly IPkiSnapshotService _snapshot;
    private readonly IssuanceSession _session;
    private readonly CaDatabaseService _ca;
    private readonly ICertificateInventoryService _inventory;
    private readonly CertificateLookups _lookups;
    private readonly ICertificateIssuer? _issuer;
    private readonly IEnrollmentAgentStore? _agents;
    private readonly IKeyFileStore? _files;
    private readonly IKeyFileWriter? _writer;
    private readonly CertificateFeatures _features;

    /// <param name="ui">The window's services (the session, the change coordinator, the settings, the clock, the texts).</param>
    /// <param name="snapshot">The window's PKI snapshot.</param>
    /// <param name="session">The window's issuance state (the hand-over).</param>
    /// <param name="ca">The window's CA work (sessions, roles, restrictions, the revocation plans).</param>
    /// <param name="inventory">The window's inventory (the CRL index).</param>
    /// <param name="lookups">The forest-wide reader, the window's account and the findings.</param>
    /// <param name="issuer">The App's issuer (null in hosts without one: <i>Odbierz</i> and <i>Zapisz ponownie…</i> are not available).</param>
    /// <param name="agents">The operator's agent certificates (null: none are listed and the planner does not check them).</param>
    /// <param name="files">The key-file store the planner reads the person folders through (null: no plan).</param>
    /// <param name="writer">The key-file writer of <i>Utwórz .sig z pliku .pfx…</i> (null: not available).</param>
    /// <param name="features">What the program offers (without <c>.sig</c> files no plan writes one); null: the default.</param>
    public IssuanceService(
        DialogServices ui,
        IPkiSnapshotService snapshot,
        IssuanceSession session,
        CaDatabaseService ca,
        ICertificateInventoryService inventory,
        CertificateLookups lookups,
        ICertificateIssuer? issuer = null,
        IEnrollmentAgentStore? agents = null,
        IKeyFileStore? files = null,
        IKeyFileWriter? writer = null,
        CertificateFeatures? features = null)
    {
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        _snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _ca = ca ?? throw new ArgumentNullException(nameof(ca));
        _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
        _lookups = lookups ?? throw new ArgumentNullException(nameof(lookups));
        _issuer = issuer;
        _agents = agents;
        _files = files;
        _writer = writer;
        _features = features ?? CertificateFeatures.Default;
    }

    public bool IsForestWideLookup => _lookups.IsForestWide;

    /// <summary>The host can plan and run an issuance (the App's issuer, key-file store and agent store are there).</summary>
    public bool CanIssue => _issuer is not null && _files is not null && _agents is not null;

    /// <summary>The host can read and write key files (<i>Utwórz .sig z pliku .pfx…</i>).</summary>
    public bool CanWriteKeyFiles => _writer is not null;

    /// <summary>
    /// <i>Sprawdź w bazie urzędu</i> of an outcome whose submit got no answer (3.3, 3.12): the CA database page on the issuing CA, by
    /// the request ID when it is known, else the requester's requests submitted from <see cref="IssuanceOutcome.SubmittedAt"/> (else the
    /// run's start; the page subtracts its clock margin) in every disposition. Null when the outcome names no issuance.
    /// </summary>
    public static PkiPageRequest? CheckInCaDatabase(IssuanceOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        if (outcome.Issuance is not { } issuance)
        {
            return null;
        }

        var requestId = outcome.Submit?.RequestId is > 0 and var id ? id : (int?)null;
        return new PkiPageRequest(PkiPageKind.CaDatabase)
        {
            CaDn = issuance.Ca.EnrollmentServiceDn,
            RequestId = requestId,
            RequesterName = issuance.Person.RequesterName,
            SubmittedFrom = requestId is null ? outcome.SubmittedAt ?? issuance.RunTime : null,
        };
    }

    public Task<IReadOnlyList<KeyFilePerson>> ReadPeopleAsync(IReadOnlyList<string> distinguishedNames, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(distinguishedNames);
        var session = RequireSession();
        return Task.Run(() => IssuancePeopleReader.ReadAsync(session, distinguishedNames, cancellationToken), cancellationToken);
    }

    public Task<IReadOnlyList<string>> ExpandAsync(string groupOrContainerDn, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupOrContainerDn);
        var session = RequireSession();
        return Task.Run(() => IssuancePeopleReader.ExpandAsync(session, groupOrContainerDn, cancellationToken), cancellationToken);
    }

    public async Task<PersonLookup> FindByAddressAsync(string address, CancellationToken cancellationToken)
    {
        var session = RequireSession();
        var reader = await _lookups.GetForestReaderAsync(session, cancellationToken).ConfigureAwait(false);
        return await Task.Run(() => IssuancePeopleReader.FindByAddressAsync(reader, address, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<SigningTemplateFitResult>> GetTemplatesAsync(bool refresh, CancellationToken cancellationToken)
    {
        var session = RequireSession();
        var snapshot = await _snapshot.GetAsync(refresh, null, cancellationToken).ConfigureAwait(false);
        var findings = await _lookups.GetFindingsAsync(session, refresh, cancellationToken).ConfigureAwait(false);
        return SigningTemplateFit.Evaluate(snapshot, findings);
    }

    public async Task<IReadOnlyList<EnrollmentAgentCandidate>> GetAgentsAsync(CancellationToken cancellationToken) =>
        (await ListAgentsAsync(cancellationToken).ConfigureAwait(false)).Candidates;

    public async Task<EnrollmentAgentList> ListAgentsAsync(CancellationToken cancellationToken)
    {
        if (_agents is null)
        {
            return new EnrollmentAgentList([], null);
        }

        var session = RequireSession();
        var snapshot = await _snapshot.GetAsync(false, null, cancellationToken).ConfigureAwait(false);
        var index = await _inventory.GetRevocationIndexAsync(false, cancellationToken).ConfigureAwait(false);
        var candidates = await _agents.ListAsync(snapshot.TrustMaterial, index, _ui.Time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        var account = await _lookups.GetOperatorAsync(session, cancellationToken).ConfigureAwait(false);
        var chosen = EnrollmentAgentSelection.Choose(candidates, _ui.Settings.Current.Pki.EnrollmentAgentThumbprint, account.Mail, account.UserPrincipalName);
        return new EnrollmentAgentList(chosen is null ? candidates : [chosen, .. candidates.Where(c => !ReferenceEquals(c, chosen))], chosen);
    }

    public async Task<ChangePlan> PlanAsync(IssuancePlanRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var files = _files ?? throw new InvalidOperationException("This host has no key-file store.");
        var session = RequireSession();
        var snapshot = await _snapshot.GetAsync(false, null, cancellationToken).ConfigureAwait(false);
        var now = _ui.Time.GetUtcNow();
        var availability = _ca.Availability;
        var restrictions = CaAgentRestrictions.NotReadable;
        var roles = new Dictionary<CaTarget, CaRoles>();
        if (availability.State == CaClientState.Available)
        {
            // The chosen CA's restrictions once per run; the roles of every enterprise CA (the CAs of the previous certificates are
            // known only once the planner has read the folders). A CA that cannot be asked is left out of the map (not checked).
            try
            {
                restrictions = await _ca.GetAgentRestrictionsAsync(request.Ca, cancellationToken).ConfigureAwait(false);
            }
            catch (CertificateAuthorityException)
            {
                restrictions = CaAgentRestrictions.NotReadable;
            }

            foreach (var ca in await _ca.GetCasAsync(cancellationToken).ConfigureAwait(false))
            {
                try
                {
                    roles[ca] = await _ca.GetRolesAsync(ca, refresh: false, cancellationToken).ConfigureAwait(false);
                }
                catch (CertificateAuthorityException)
                {
                    // Not in the map: the CA's answer stays the final word.
                }
            }
        }

        var index = await _inventory.GetRevocationIndexAsync(false, cancellationToken).ConfigureAwait(false);
        var agents = _agents is null ? null : await _agents.ListAsync(snapshot.TrustMaterial, index, now, cancellationToken).ConfigureAwait(false);
        var account = await _lookups.GetOperatorAsync(session, cancellationToken).ConfigureAwait(false);
        var findings = await _lookups.GetFindingsAsync(session, refresh: false, cancellationToken).ConfigureAwait(false);
        var context = new IssuancePlanContext(snapshot, restrictions, now)
        {
            Roles = roles,
            Availability = availability,
            AgentSids = account.Sids,
            AgentCandidates = agents,
            Findings = findings,
            Revocation = index,
            LocalNow = _ui.Time.GetLocalNow(),
        };
        var planned = request with
        {
            FriendlyNamePrefix = _ui.Localizer[L.CertificatesIssue.FriendlyNamePrefix],
            Title = string.IsNullOrWhiteSpace(request.Title) ? _ui.Localizer[L.CertificatesIssue.PlanTitle] : request.Title,
            // The code's switch holds here too: whatever a caller asked for, no plan writes a .sig while they are not offered.
            WriteSig = _features.SigFiles && request.WriteSig,
            SigForcePasswordChange = _features.SigFiles && request.SigForcePasswordChange,
        };
        return await Task.Run(() => KeyFileIssuancePlanner.PlanAsync(session, files, planned, context, null, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    public async Task<BatchResult> ExecuteAsync(ChangePlan plan, string title, IDirectorySession session, Action<ActivityViewModel>? started, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(session);
        var generation = _session.Generation;
        using var run = _session.BeginRun();
        await RememberAsync(plan).ConfigureAwait(true);
        var result = await _ui.Coordinator.ExecutePlanAsync(plan, title, session, started, cancellationToken).ConfigureAwait(true);

        // The hand-over (3.12): every outcome, in plan order, also after a Stop – the window may be gone.
        foreach (var obj in result.Objects)
        {
            foreach (var outcome in obj.Changes.Select(c => c.CertificateAuthority?.Issuance).OfType<IssuanceOutcome>())
            {
                _session.Add(outcome, generation);

                // Issued, but the zastąpiony revocation of the plan did not succeed: the window offers it again.
                if (outcome is { Status: IssuanceStatus.Issued, Issuance.Previous: not null }
                    && obj.Changes.Any(c => c.Change.Action == ChangeAction.RevokeCertificate && !c.Succeeded))
                {
                    _session.MarkPreviousRevocationOwed(outcome);
                }
            }
        }

        return result;
    }

    public async Task<IssuanceOutcome> RetrieveAsync(PendingIssuance pending, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pending);
        var issuer = _issuer ?? throw new InvalidOperationException("This host has no issuer.");
        if (!_session.TryLease(pending))
        {
            throw new InvalidOperationException(RequestNotHeldMessage);
        }

        IssuanceOutcome retrieved;
        try
        {
            var caSession = await _ca.GetSessionAsync(pending.Issuance.Ca, cancellationToken).ConfigureAwait(true);
            retrieved = await issuer.RetrieveAsync(caSession, pending, cancellationToken).ConfigureAwait(true);
        }
        catch (CertificateAuthorityException ex)
        {
            // No CA session: nothing changes (a transport error never drops a held key).
            _session.EndLease(pending);
            return new IssuanceOutcome(IssuanceStatus.Pending) { Error = ex.Kind, Issuance = pending.Issuance, SubmittedAt = pending.SubmittedAt };
        }
        catch
        {
            _session.EndLease(pending);
            throw;
        }

        var row = _session.CompleteRow(pending, retrieved);
        return retrieved.Status == IssuanceStatus.Pending ? retrieved : row ?? retrieved;
    }

    public async Task<IssuanceOutcome> WriteAgainAsync(IssuanceOutcome outcome, string rootFolder, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentException.ThrowIfNullOrWhiteSpace(rootFolder);
        var issuer = _issuer ?? throw new InvalidOperationException("This host has no issuer.");
        if (!_session.TryLease(outcome))
        {
            throw new InvalidOperationException(KeyNotHeldMessage);
        }

        IssuanceOutcome next;
        try
        {
            next = await issuer.WriteAgainAsync(outcome, rootFolder, cancellationToken).ConfigureAwait(true);
        }
        catch
        {
            _session.EndLease(outcome);
            throw;
        }

        return _session.ReplaceRow(outcome, next) ?? next;
    }

    public async Task<ChangePlan?> PlanPreviousRevocationAsync(KeyFileIssuance issuance, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(issuance);
        if (issuance.Previous is not { } previous)
        {
            return null;
        }

        var row = await _ca.ReadBySerialAsync(previous.Ca, previous.SerialNumber, cancellationToken).ConfigureAwait(false);

        // Still valid: issued, or on hold (a hold can be released – the revocation makes it final, 3.14.1).
        if (row is null || !(row.Disposition == CaRowDisposition.Issued
            || (row.Disposition == CaRowDisposition.Revoked && row.RevokedReason == CaRevocationReason.CertificateHold)))
        {
            return null;
        }

        var request = new CaActionRequest(previous.Ca, ChangeAction.RevokeCertificate, [row])
        {
            Reason = CaRevocationReason.Superseded,
            Title = _ui.Localizer[L.CertificatesIssue.PreviousRevocationTitle],
        };
        return await _ca.PlanAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public async Task<KeyFileOwnerResult> CheckPfxFolderAsync(string pfxPath, KeyFilePerson person, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pfxPath);
        ArgumentNullException.ThrowIfNull(person);
        var folder = Path.GetDirectoryName(pfxPath);
        if (_files is null || string.IsNullOrEmpty(folder))
        {
            return new KeyFileOwnerResult(KeyFileOwnerVerdict.NoProof, KeyFileOwnerEvidence.None);
        }

        var state = await KeyFileOwner.ReadFolderAsync(_files, folder, cancellationToken).ConfigureAwait(false);
        return KeyFileOwner.Check(state, new KeyFileLayout(Path.GetFileName(folder), Path.GetFileNameWithoutExtension(pfxPath)), person);
    }

    public Task<PfxContent> ReadPfxAsync(string path, KeyFilePassword password, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(password);
        var writer = _writer ?? throw new InvalidOperationException("This host has no key-file writer.");
        return writer.ReadPfxAsync(path, password, cancellationToken);
    }

    public async Task<KeyFileWriteOutcome> WriteSigFromPfxAsync(PfxContent pfx, SigFromPfxRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pfx);
        ArgumentNullException.ThrowIfNull(request);
        if (!_features.SigFiles)
        {
            throw new InvalidOperationException("The program does not write .sig files.");
        }

        var writer = _writer ?? throw new InvalidOperationException("This host has no key-file writer.");
        if (pfx is not { Status: PfxReadStatus.Ok, Key: { } key, CertificateDer: { } certificate })
        {
            throw new ArgumentException("The .pfx was not read.", nameof(pfx));
        }

        var folder = Path.GetDirectoryName(request.PfxPath);
        if (string.IsNullOrEmpty(folder))
        {
            throw new ArgumentException("The .pfx has no folder.", nameof(request));
        }

        // The .sig goes next to the .pfx under the same base name; existing files are renamed to .bak_<time> first.
        var write = new KeyFileWriteRequest(folder, new KeyFileLayout(Path.GetFileName(folder), Path.GetFileNameWithoutExtension(request.PfxPath)), certificate)
        {
            Chain = pfx.Chain,
            Pfx = request.NewPfx,
            WriteSig = true,
            SigForcePasswordChange = request.SigForcePasswordChange,
            BackupTime = request.RunTime == default ? _ui.Time.GetLocalNow() : request.RunTime,
        };
        var generation = _session.Generation;
        using var run = _session.BeginRun();
        var outcome = await writer.WriteAsync(write, key, request.Password, cancellationToken).ConfigureAwait(true);

        // A generated password is the only one of its .sig: the session keeps a copy, whatever happened to the window.
        if (outcome.Succeeded && request.Password.IsGenerated)
        {
            var sig = outcome.WrittenFiles.FirstOrDefault(f => f.EndsWith(KeyFileNames.SigExtension, StringComparison.OrdinalIgnoreCase));
            if (sig is not null)
            {
                _session.Hold(request.Password.Clone(), sig, generation);
            }
        }

        return outcome;
    }

    /// <summary>The type and what the host offers.</summary>
    public override string ToString() => $"{nameof(IssuanceService)}(issue {CanIssue}, key files {CanWriteKeyFiles})";

    /// <summary>The settings of 3.4 after a run: the template and the agent certificate used, the root folder when none was set.</summary>
    private Task RememberAsync(ChangePlan plan)
    {
        var issuance = plan.Objects.SelectMany(o => o.Changes)
            .Where(c => c.Action == ChangeAction.IssueCertificate)
            .Select(c => c.CertificateAuthority?.Issuance)
            .OfType<KeyFileIssuance>()
            .FirstOrDefault();
        if (issuance is null)
        {
            return Task.CompletedTask;
        }

        return _ui.Settings.UpdateAsync(s =>
        {
            s.Pki.SigningTemplate = issuance.Template.Cn;
            s.Pki.EnrollmentAgentThumbprint = issuance.Agent.Thumbprint;
            if (string.IsNullOrWhiteSpace(s.Pki.KeyFileRoot))
            {
                s.Pki.KeyFileRoot = issuance.RootFolder;
            }
        });
    }

    private IDirectorySession RequireSession() => _ui.Sessions.Current ?? throw new SessionEndedException();
}
