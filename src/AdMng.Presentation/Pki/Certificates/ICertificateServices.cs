using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Inventory;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.Pki.Requests;
using AdMng.Presentation.Changes;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// The issuance services of one connection window (docs/dev/p-certificate-services.md 3.3; scoped, implementation
/// <c>IssuanceService</c> over the Core readers and planner and the App's <see cref="ICertificateIssuer"/>,
/// <see cref="IEnrollmentAgentStore"/>, <see cref="IKeyFileStore"/> and <see cref="IKeyFileWriter"/>; every directory read on the
/// window's session – the address lookup on its DC's global catalog). Plans execute through <c>IChangeCoordinator</c> (rule 5);
/// <i>Utwórz .sig</i> writes no directory or CA value and is no plan action. Every call is cancellable (rule 6).
/// <para><b>The hand-over</b> (3.12): this scoped service – never a window – passes what a run, <i>Odbierz</i> or <i>Zapisz
/// ponownie…</i> returns to the <see cref="IIssuanceSession"/> (<see cref="IIssuanceSession.Add"/>,
/// <see cref="IIssuanceSession.Complete"/>, <see cref="IIssuanceSession.Replace"/>) before it returns, so a window that closed
/// meanwhile loses nothing, and the connection window's close guard sees every password and key.</para>
/// </summary>
public interface IIssuanceService
{
    /// <summary>The address lookup is forest-wide (the session DC is a GC); false: the window's domain only (the step says so).</summary>
    bool IsForestWideLookup { get; }

    /// <summary>The host can plan and run an issuance (the App's issuer, key-file store and agent store are there).</summary>
    bool CanIssue { get; }

    /// <summary>The host can read and write key files (<i>Utwórz .sig z pliku .pfx…</i>).</summary>
    bool CanWriteKeyFiles { get; }

    /// <summary>The accounts of DNs (the main window's selection; users only).</summary>
    Task<IReadOnlyList<KeyFilePerson>> ReadPeopleAsync(IReadOnlyList<string> distinguishedNames, CancellationToken cancellationToken);

    /// <summary>The users of a group (nested) or an OU subtree.</summary>
    Task<IReadOnlyList<string>> ExpandAsync(string groupOrContainerDn, CancellationToken cancellationToken);

    /// <summary>One typed or pasted address looked up by <c>mail</c>, <c>userPrincipalName</c> and <c>proxyAddresses</c>.</summary>
    Task<PersonLookup> FindByAddressAsync(string address, CancellationToken cancellationToken);

    /// <summary>The fit of the snapshot's templates for issuance on behalf of others (step <i>Urząd i szablon</i>).</summary>
    Task<IReadOnlyList<SigningTemplateFitResult>> GetTemplatesAsync(bool refresh, CancellationToken cancellationToken);

    /// <summary>The operator's enrollment-agent certificates (step <i>Agent</i>), the automatic choice first when there is one.</summary>
    Task<IReadOnlyList<EnrollmentAgentCandidate>> GetAgentsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// <see cref="GetAgentsAsync"/> with the automatic choice named (<see cref="EnrollmentAgentSelection.Choose"/>; null when none or
    /// several match – the picker then asks), so that the step does not take the first candidate for a choice.
    /// </summary>
    Task<EnrollmentAgentList> ListAgentsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The plan of a run (reads the person folders live and the CA's enrollment-agent restrictions once; passes
    /// <see cref="ICaDatabaseService.Availability"/> and the roles of every enterprise CA of the snapshot to the planner –
    /// <see cref="IssuancePlanContext.Availability"/>, <see cref="IssuancePlanContext.Roles"/>).
    /// </summary>
    Task<ChangePlan> PlanAsync(IssuancePlanRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Runs an issuance plan the operator confirmed in its preview: <c>IChangeCoordinator.ExecutePlanAsync</c> in
    /// <paramref name="session"/>, the session the plan was made in (a session that ended writes nothing:
    /// <c>SessionEndedException</c>), then every <see cref="IssuanceOutcome"/> of the <see cref="BatchResult"/>
    /// (<c>ChangeResult.CertificateAuthority.Issuance</c>, plan order) to <see cref="IIssuanceSession.Add"/> – also when the run
    /// was stopped, and whatever happened to the window meanwhile – and only then returns the result.
    /// <paramref name="started"/> receives the run's activity (the window's line and Stop, <see cref="IChangeCoordinator"/>);
    /// <paramref name="cancellationToken"/> stops the run like the activity's Stop (the person in progress is finished). During
    /// the run the activity shows the counts and the last person finished; the result rows arrive when the run ends. The window
    /// counts the run as a write of its own (<c>OperationScope.Writes</c> with its <c>IWindowRun</c>), so its close question
    /// asks about it and may offer <i>Zamknij i kontynuuj w tle</i>: the outcomes reach the session through this service
    /// anyway, and the window opened again shows them on <i>Wyniki</i>.
    /// </summary>
    Task<BatchResult> ExecuteAsync(ChangePlan plan, string title, IDirectorySession session, Action<ActivityViewModel>? started, CancellationToken cancellationToken);

    /// <summary>
    /// <i>Odbierz</i>: retrieves a pending request and writes its files (the borrowing rule of
    /// <see cref="ICertificateIssuer.RetrieveAsync"/>), then calls <see cref="IIssuanceSession.Complete"/> before it returns.
    /// </summary>
    Task<IssuanceOutcome> RetrieveAsync(PendingIssuance pending, CancellationToken cancellationToken);

    /// <summary>
    /// <i>Zapisz ponownie…</i>: writes the files of an outcome whose files were not written below another root (the borrowing rule
    /// of <see cref="ICertificateIssuer.WriteAgainAsync"/>), then calls <see cref="IIssuanceSession.Replace"/> before it returns.
    /// </summary>
    Task<IssuanceOutcome> WriteAgainAsync(IssuanceOutcome outcome, string rootFolder, CancellationToken cancellationToken);

    /// <summary>
    /// The <i>zastąpiony</i> revocation of <see cref="KeyFileIssuance.Previous"/> that the plan run could not send (decision 7: the
    /// issuance pended – its <c>AfterIssuance</c> step was <c>Deferred</c> – or its files were not written): the previous
    /// certificate's row read again by its serial on its CA (a <see cref="CaViewQuery"/> without a view), then
    /// <see cref="ICaDatabaseService.PlanAsync"/> with <see cref="CaRevocationReason.Superseded"/>. Null when the issuance names no
    /// previous certificate, or its CA no longer lists it as issued. The window calls it after a successful <i>Odbierz</i> or
    /// <i>Zapisz ponownie…</i> and runs the plan through <c>IChangeCoordinator</c> with its preview (rule 5) – a CA action, not an
    /// issuance, so no hand-over.
    /// </summary>
    Task<ChangePlan?> PlanPreviousRevocationAsync(KeyFileIssuance issuance, CancellationToken cancellationToken);

    /// <summary>
    /// Whom the folder of a <c>.pfx</c> belongs to for <paramref name="person"/> (<see cref="KeyFileOwner"/>, the rule of an
    /// issuance: an existing <c>.sig</c> or <c>_owner.txt</c> names the owner), read live through the key-file store;
    /// <see cref="KeyFileOwnerVerdict.NoProof"/> when the host cannot read folders.
    /// </summary>
    Task<KeyFileOwnerResult> CheckPfxFolderAsync(string pfxPath, KeyFilePerson person, CancellationToken cancellationToken);

    /// <summary>Reads a <c>.pfx</c> with its password (<i>Utwórz .sig z pliku .pfx…</i>); the caller disposes the content.</summary>
    Task<PfxContent> ReadPfxAsync(string path, KeyFilePassword password, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the <c>.sig</c> (and, when asked, a new <c>.pfx</c>) of a read <c>.pfx</c> next to it. A generated password of a
    /// successful write is handed to the <see cref="IIssuanceSession"/> (<c>IIssuanceSession.Hold</c>, a copy), so that a
    /// window that closes meanwhile does not lose it and the close guard sees it.
    /// Throws <see cref="InvalidOperationException"/> while the program offers no <c>.sig</c> files
    /// (<see cref="CertificateFeatures.SigFiles"/>).
    /// </summary>
    Task<KeyFileWriteOutcome> WriteSigFromPfxAsync(PfxContent pfx, SigFromPfxRequest request, CancellationToken cancellationToken);
}

/// <summary>The operator's agent certificates and the automatic choice among them (<see cref="IIssuanceService.ListAgentsAsync"/>).</summary>
/// <param name="Candidates">Every candidate, the chosen one first.</param>
/// <param name="Chosen">The automatic choice (the remembered or the matching one), null when the picker must ask.</param>
public sealed record EnrollmentAgentList(IReadOnlyList<EnrollmentAgentCandidate> Candidates, EnrollmentAgentCandidate? Chosen)
{
    /// <summary>Counts and flags only.</summary>
    public override string ToString() => $"{nameof(EnrollmentAgentList)}({Candidates.Count} candidates, chosen {Chosen is not null})";
}

/// <summary>
/// What <i>Utwórz .sig z pliku .pfx…</i> writes (3.3): the <c>.sig</c> next to the <c>.pfx</c> under the same base name, sealed
/// with <see cref="Password"/> (the <c>.pfx</c>'s own or a new one), optionally a new <c>.pfx</c> with it; existing files are
/// renamed to <c>.bak_&lt;time&gt;</c> first. <see cref="ToString"/> prints flags only.
/// </summary>
/// <param name="PfxPath">The <c>.pfx</c> that was read.</param>
/// <param name="Password">The password of the new files (the caller owns and clears it).</param>
public sealed record SigFromPfxRequest(string PfxPath, KeyFilePassword Password)
{
    /// <summary>Write a new <c>.pfx</c> with <see cref="Password"/> in this encryption; null keeps the <c>.pfx</c>.</summary>
    public KeyFilePfxEncryption? NewPfx { get; init; }

    /// <summary>The <c>.sig</c> flag <c>00</c>.</summary>
    public bool SigForcePasswordChange { get; init; }

    /// <summary>The operator's local time (the <c>.bak</c> names).</summary>
    public DateTimeOffset RunTime { get; init; }

    /// <summary>Flags only.</summary>
    public override string ToString() => $"{nameof(SigFromPfxRequest)}(new pfx {NewPfx?.ToString() ?? "none"}, force change {SigForcePasswordChange})";
}

/// <summary>
/// The inventory of one connection window (3.6; scoped, implementation <c>CertificateInventoryService</c>): the CRL index built
/// from the window's snapshot, <i>W katalogu</i> from the session DC, <i>W folderze</i> scanned live, and <i>Kontrole</i> over what
/// the pages read – all in memory, dropped on <c>SessionChanged</c> and <see cref="Invalidate"/> (F5); nothing on disk (rule 1).
/// </summary>
public interface ICertificateInventoryService
{
    /// <summary>The last rows of <i>W katalogu</i>, null before a read.</summary>
    IReadOnlyList<DirectoryCertificateRow>? DirectoryRows { get; }

    /// <summary>The container <see cref="DirectoryRows"/> were read from; null for the whole domain (and before a read).</summary>
    string? DirectoryBaseDn { get; }

    /// <summary>The host has a key-file store: <see cref="ScanFolderAsync"/> can run.</summary>
    bool CanScanFolders { get; }

    /// <summary>The last rows of <i>W folderze</i>, null before a scan.</summary>
    IReadOnlyList<FolderKeyFileRow>? FolderRows { get; }

    /// <summary>Raised (on the UI dispatcher) when rows were replaced or dropped.</summary>
    event EventHandler? Changed;

    /// <summary>The CRL index of the window's snapshot (one build shared by the callers).</summary>
    Task<CrlRevocationIndex> GetRevocationIndexAsync(bool refresh, CancellationToken cancellationToken);

    /// <summary>Streams <i>W katalogu</i> (the domain, or the OU <paramref name="baseDn"/>); the rows are kept as <see cref="DirectoryRows"/>.</summary>
    IAsyncEnumerable<IReadOnlyList<DirectoryCertificateRow>> ReadDirectoryAsync(string? baseDn, CancellationToken cancellationToken);

    /// <summary>Streams <i>W folderze</i> of <paramref name="root"/>, then the owner pass; the rows are kept as <see cref="FolderRows"/>.</summary>
    IAsyncEnumerable<IReadOnlyList<FolderKeyFileRow>> ScanFolderAsync(string root, bool includeBackups, CancellationToken cancellationToken);

    /// <summary>
    /// <i>Kontrole</i> over what was read (and the CA databases through <see cref="ICaDatabaseService"/> when available), with the
    /// requesters resolved through <see cref="CaRequesterResolver"/> (<see cref="PkiCheckInput.Requesters"/>; the GC session of
    /// the same DC when it is one, as the address lookup).
    /// </summary>
    Task<IReadOnlyList<PkiCheckRow>> RunChecksAsync(CancellationToken cancellationToken);

    /// <summary>Drops every row and the index (F5, another DC, reconnect, disconnect).</summary>
    void Invalidate();
}

/// <summary>
/// The CA work of one connection window (3.5; scoped, implementation <c>CaDatabaseService</c> over the App's
/// <see cref="ICertificateAuthorityClient"/>): one CA session per CA and connection (the <c>CaSessionCache</c> of 3.4, closed with
/// the scope – each close bounded by the session's <c>DisposeAsync</c> rule), the operator's roles per CA, the streamed views, a
/// row read again by its ID after an action, the person's history
/// across the enterprise CAs (decision 13), the enrollment-agent restrictions and the plans of the CA actions (executed through
/// <c>IChangeCoordinator</c>, rule 5). Rule 4: DCOM/RPC only to the CA the operator chose.
/// </summary>
public interface ICaDatabaseService
{
    /// <summary>Whether the CA can be reached from this window, and with which account (3.3, <i>The transport</i>).</summary>
    CaClientAvailability Availability { get; }

    /// <summary>The enterprise CAs of the window's snapshot.</summary>
    Task<IReadOnlyList<CaTarget>> GetCasAsync(CancellationToken cancellationToken);

    /// <summary>The operator's roles on a CA (cached per connection; <paramref name="refresh"/> asks again).</summary>
    Task<CaRoles> GetRolesAsync(CaTarget ca, bool refresh, CancellationToken cancellationToken);

    /// <summary>Streams a view of a CA's database.</summary>
    IAsyncEnumerable<IReadOnlyList<CaRow>> ReadAsync(CaTarget ca, CaViewQuery query, CancellationToken cancellationToken);

    /// <summary>One request read again by its ID, whatever its disposition now (a <see cref="CaViewQuery"/> without a view), null when the CA does not know it.</summary>
    Task<CaRow?> ReadRowAsync(CaTarget ca, int requestId, CancellationToken cancellationToken);

    /// <summary>The issued and pending rows whose <c>Request.RequesterName</c> is <paramref name="requesterName"/> on every enterprise CA.</summary>
    Task<IReadOnlyList<CaDatabaseRow>> ReadHistoryAsync(string requesterName, CancellationToken cancellationToken);

    /// <summary>A CA's enrollment-agent restrictions (<see cref="CaAgentRestrictions.NotReadable"/> when the role does not allow reading them).</summary>
    Task<CaAgentRestrictions> GetAgentRestrictionsAsync(CaTarget ca, CancellationToken cancellationToken);

    /// <summary>
    /// The plan of a CA action: every row of the request read again by its ID (<see cref="ReadRowAsync"/>) and the roles read now
    /// (<see cref="GetRolesAsync"/> with refresh), then the Core <see cref="CertificateAuthorityPlanner"/> with
    /// <see cref="Availability"/> (<see cref="CaPlanContext.Availability"/>) – which re-reads nothing itself, so the plan validates
    /// the dispositions as they are now.
    /// </summary>
    Task<ChangePlan> PlanAsync(CaActionRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// The plan of a certificate request (P2b, docs/dev/p2b-certificate-issuance.md 6): the operator's roles read now, the
    /// window's snapshot, the domain controllers of its domain (the names a certificate must not carry), the ESC
    /// <paramref name="findings"/> of the templates and the local time, then the Core <see cref="CertificateRequestPlanner"/>.
    /// The only write is the temporary file of the <c>.pfx</c> folder check; nothing is sent to the CA.
    /// </summary>
    Task<CertificateRequestPlan> PlanRequestAsync(CertificateRequestPlanRequest request, PkiEscResult? findings, CancellationToken cancellationToken);

    /// <summary>Closes the CA sessions and forgets the roles (F5, another DC, reconnect, disconnect).</summary>
    void Invalidate();
}
