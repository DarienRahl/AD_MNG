using AdMng.Core.Directory;
using AdMng.Core.Schema;

namespace AdMng.Core.Batch;

/// <summary>What the operator asked for: target objects and the operations to apply to each of them.</summary>
public sealed record BatchRequest(IReadOnlyList<string> TargetDns, IReadOnlyList<BatchOperation> Operations)
{
    public string Title { get; init; } = string.Empty;

    /// <summary>
    /// Objects that get no change of their own, only the entry their parent container needs to protect them from deletion:
    /// the retry of a container whose write failed. Used only when the operations turn that protection on.
    /// </summary>
    public IReadOnlyList<string> ParentEntryDns { get; init; } = [];
}

/// <summary>Options of the planning step.</summary>
public sealed record PlanningOptions
{
    /// <summary>Evaluate allowedAttributesEffective per object (one extra read per object).</summary>
    public bool CheckPermissions { get; init; } = true;

    /// <summary>Query the directory for uniqueness of sAMAccountName / userPrincipalName / mail values being set.</summary>
    public bool CheckUniqueness { get; init; } = true;

    /// <summary>Parallel reads while planning.</summary>
    public int MaxDegreeOfParallelism { get; init; } = 4;

    /// <summary>
    /// A delete or move step warns when its object, or an object deleted with its content, is protected from accidental
    /// deletion (docs/dev/p5-protection.md 4): the DACL of each target, and of everything below a deleted subtree, is read. A
    /// caller that has already checked and told the operator sets it to false.
    /// </summary>
    public bool CheckDeletionProtection { get; init; } = true;

    /// <summary>
    /// The address checks (docs/dev/p3-mail-addresses.md 7, p3-exchange-attributes.md 4) of the values a plan writes: one
    /// primary address, valid addresses, uniqueness of new addresses and aliases in the forest (with
    /// <see cref="CheckUniqueness"/>) and the warnings. The change planner always runs them for a request with a mail
    /// operation; this turns them on for every other operation, for the sheet and for CSV import. A caller sets it when
    /// <see cref="MailAddresses.MailAddressRules.NeedsChecks(IEnumerable{BatchOperation})"/> is true.
    /// </summary>
    public bool CheckMailAddresses { get; init; }

    /// <summary>
    /// The new <c>userPrincipalName</c> values of a plan are also searched in the whole forest through <see cref="ForestReader"/>
    /// (with <see cref="CheckUniqueness"/>; docs/dev/p3-wizards.md 7). With several domains and no reader the objects get the
    /// finding <see cref="WizardIssueCodes.UpnCheckedInDomainOnly"/>. Off: the UPN is checked in this domain only, as before.
    /// </summary>
    public bool CheckUpnForest { get; init; }

    /// <summary>
    /// The global catalog of the window's DC (<see cref="IDirectoryConnector.ConnectGlobalCatalogAsync"/>), read only: the
    /// address checks (and with <see cref="CheckUpnForest"/> the UPN check) search the whole forest through it when the
    /// forest has several domains. Null: this domain only.
    /// </summary>
    public IDirectoryReader? ForestReader { get; init; }
}

/// <summary>Turns a <see cref="BatchRequest"/> into a <see cref="ChangePlan"/> (reads current values live, computes diffs, validates).</summary>
public interface IChangePlanner
{
    /// <summary>
    /// Builds the plan. For every target the current values of all involved attributes are read from the
    /// session's DC (never from a cache), templates are rendered, unchanged values are dropped (no-op) and
    /// every change is validated against the schema and the operator's effective permissions.
    /// Steps per object are ordered: ResetPassword, Modify, AddMember/RemoveMember, ModifySecurity (permission options),
    /// Rename, Move (Delete alone). Protecting from deletion adds the parent containers as objects of the plan, before the
    /// targets: the entry a container gets is a ModifySecurity step of its own and its first one, also when the container is a
    /// target too (<see cref="PlannedChange.IsParentEntry"/>).
    /// </summary>
    Task<ChangePlan> PlanAsync(
        IDirectorySession session,
        BatchRequest request,
        PlanningOptions? options,
        IProgress<int>? progress,
        CancellationToken cancellationToken);
}

/// <summary>Execution options.</summary>
public sealed record BatchOptions
{
    /// <summary>Objects processed in parallel (each object's steps run sequentially). 1-16.</summary>
    public int MaxDegreeOfParallelism { get; init; } = 4;

    /// <summary>Retries for transient errors (busy / unavailable / timeout) with exponential back-off.</summary>
    public int MaxRetries { get; init; } = 3;

    public TimeSpan InitialRetryDelay { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>Stop scheduling new objects after the first failure.</summary>
    public bool StopOnFirstError { get; init; }

    /// <summary>
    /// Optimistic concurrency: replace operations are sent as delete(old values) + add(new values) in one
    /// atomic modify, so they fail with a conflict when somebody changed the attribute after planning.
    /// Not applied to write-only/special attributes (pwdLastSet, lockoutTime, unicodePwd).
    /// </summary>
    public bool OptimisticConcurrency { get; init; } = true;

    /// <summary>Optional pause between objects to limit DC load and replication bursts on very large batches.</summary>
    public TimeSpan DelayBetweenObjects { get; init; } = TimeSpan.Zero;
}

/// <summary>Outcome of one object.</summary>
public enum ObjectResultStatus
{
    Succeeded,

    /// <summary>
    /// Some steps succeeded, a later step failed (e.g. attributes set, move denied). A Stop alone never makes it; a Stop
    /// during an outage ends the retries of a request that got no answer, and the object ends here with that error.
    /// </summary>
    PartiallySucceeded,
    Failed,

    /// <summary>Not executed: validation error, no-op, or stopped after an earlier error.</summary>
    Skipped,

    /// <summary>
    /// Not started: the Stop came before the first change of the object began (nothing of it was changed). An object whose
    /// first change succeeded is carried through to its last change whatever the Stop, so a stop leaves no object half done.
    /// </summary>
    Cancelled,
}

/// <summary>Outcome of one step.</summary>
public sealed record ChangeResult(
    PlannedChange Change,
    bool Succeeded,
    DirectoryErrorKind? ErrorKind = null,
    string? ErrorMessage = null,
    int Attempts = 1)
{
    /// <summary>
    /// A succeeded <see cref="ChangeAction.ModifySecurity"/>: the part of the step's delta that changed the DACL as it was
    /// at execution (empty when everything was already there). The audit and the rollback use it, so an ACE another
    /// administrator added meanwhile is neither claimed nor removed. Null for other steps.
    /// </summary>
    public Security.AclChange? AppliedAcl { get; init; }

    /// <summary>
    /// A CA step (<see cref="ChangeAction.IssueCertificate"/> … <see cref="ChangeAction.PublishCrl"/>, and
    /// <see cref="ChangeAction.SubmitCertificateRequest"/>): what the CA answered – the request ID, the disposition, the serial,
    /// the CA error kind and, for an issuance, the <see cref="CaStepOutcome.Issuance"/> with the generated password and a held
    /// key (the caller owns them); for a submitted request its certificate or <see cref="CaStepOutcome.ServerCertificate"/>.
    /// Null for other steps.
    /// </summary>
    public CaStepOutcome? CertificateAuthority { get; init; }
}

/// <summary>Outcome of one object.</summary>
public sealed record ObjectResult(
    ObjectPlan Plan,
    ObjectResultStatus Status,
    IReadOnlyList<ChangeResult> Changes,
    string FinalDn,
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt);

/// <summary>Result of executing a plan - basis for the report, CSV export and rollback.</summary>
/// <param name="Plan">The executed plan.</param>
/// <param name="Objects">One result per object of the plan, in plan order.</param>
/// <param name="Server">The DC the plan was executed on.</param>
/// <param name="Operator">The identity the session was bound with.</param>
/// <param name="StartedAt">When the execution began.</param>
/// <param name="FinishedAt">When it ended.</param>
/// <param name="WasCancelled">
/// A Stop was asked for while the run went on (or an object was cancelled). It does not say that anything was left
/// undone: a Stop that comes while the last objects run changes nothing, because they are carried through - ask
/// <see cref="WasCutShort"/> for what the operator is told.
/// </param>
public sealed record BatchResult(
    ChangePlan Plan,
    IReadOnlyList<ObjectResult> Objects,
    string Server,
    string Operator,
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt,
    bool WasCancelled)
{
    /// <summary>
    /// The objects that a Stop found running and that were carried through to the end all the same (every change of them
    /// made): Stop finishes the object in progress. Zero for an execution that was not stopped, or one whose Stop came
    /// between two objects. The status line of a run that was cut short says it - "the one that ran was finished".
    /// </summary>
    public int FinishedAfterStopCount { get; init; }

    /// <summary>
    /// The Stop left something of the plan undone: an object that was not started, or a step that was cancelled. False
    /// for a run that was not stopped and for one whose Stop came too late to keep anything from running (every object
    /// was carried through): that plan was executed completely and its result is an ordinary one - it must not read
    /// "stopped: 1 of 1 object done".
    /// </summary>
    public bool WasCutShort => Objects.Any(o => o.Status == ObjectResultStatus.Cancelled
        || o.Changes.Any(c => c.ErrorKind == DirectoryErrorKind.Cancelled));

    public int SucceededCount => Objects.Count(o => o.Status == ObjectResultStatus.Succeeded);

    public int FailedCount => Objects.Count(o => o.Status is ObjectResultStatus.Failed or ObjectResultStatus.PartiallySucceeded);

    public int SkippedCount => Objects.Count(o => o.Status == ObjectResultStatus.Skipped);
}

/// <summary>Progress notification for the UI.</summary>
public sealed record BatchProgress(int Completed, int Total, int Failed, ObjectResult? Last);

/// <summary>Executes plans against one DC with bounded parallelism, retries, cancellation and auditing.</summary>
public interface IBatchExecutor
{
    /// <summary>
    /// Executes all objects without errors that are not no-ops. Never throws for per-object failures -
    /// they are reported in the result. Cancellation (Stop) starts no new object and <b>finishes the object in
    /// progress</b>: an object whose first change has succeeded gets all its remaining changes (the objects that run in
    /// parallel each finish), an object whose first change has not begun is reported as
    /// <see cref="ObjectResultStatus.Cancelled"/>, and a failed change still ends its object. Every executed step is
    /// written to the audit log (without passwords).
    /// </summary>
    Task<BatchResult> ExecuteAsync(
        IDirectorySession session,
        ChangePlan plan,
        BatchOptions? options,
        IProgress<BatchProgress>? progress,
        CancellationToken cancellationToken);
}

/// <summary>Creates the inverse plan of an executed batch ("undo").</summary>
public interface IRollbackPlanner
{
    /// <summary>
    /// For each successfully executed step: Modify -> restore old values (with optimistic concurrency, so
    /// values changed by somebody else in the meantime are reported as conflicts), AddMember and RemoveMember swap,
    /// Rename/Move -> back to the original name/parent. ResetPassword, Delete and Restore (deleting the restored object again
    /// is not an undo the tool offers automatically) are reported with <see cref="IssueCodes.NotReversible"/>.
    /// </summary>
    ChangePlan CreateRollbackPlan(BatchResult result);
}

/// <summary>Generates an equivalent PowerShell (ActiveDirectory module) script - for review, documentation or automation.</summary>
public interface IPowerShellExporter
{
    /// <summary>
    /// Produces a script using Set-ADObject/-Replace/-Clear/-Add/-Remove, Move-ADObject, Rename-ADObject,
    /// Add-ADGroupMember/Remove-ADGroupMember, Unlock-ADAccount, Set-ADAccountPassword (password read with
    /// Read-Host -AsSecureString, never embedded), Remove-ADObject and Restore-ADObject, all with -Server pinned to the DC.
    /// Values of secret attributes (<see cref="SecretAttributes"/>, including the confidential attributes of
    /// <paramref name="schema"/>) are never embedded either: the script prompts for them with Read-Host -AsSecureString.
    /// Objects with errors are emitted as comments.
    /// </summary>
    string Export(ChangePlan plan, string? server, ISchemaCatalog? schema = null);
}
