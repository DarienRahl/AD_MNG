using System.Management.Automation;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Pending;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Core.PowerShell;
using AdMng.PowerShell.Planning;
using AdMng.PowerShell.Reading;

namespace AdMng.PowerShell.Commands;

/// <summary>
/// Base of the commands of the pending plan (R2a, docs/dev/r2-powershell-writes.md 3 and 4; creations and password resets:
/// R2b, docs/dev/r2b-powershell-create.md 3). No command writes to the directory:
/// a command finds its objects through the window's read-only reader, collects their new operations while the pipeline runs and
/// adds them at the end, all or nothing for the plan: it refuses the changes that conflict with another one, asks the window's
/// plan host to plan only its objects (live values, the batch editor's validation), refuses the objects with errors, drops those
/// with nothing to change and updates the set in one step. A Stop adds nothing. One command takes at most
/// <see cref="MaxObjects"/> objects.
/// </summary>
public abstract class AdmPlanCmdlet : AdmCmdlet
{
    /// <summary>The most objects one command takes.</summary>
    public const int MaxObjects = PendingChangeSet.MaxObjects;

    /// <summary>The attributes read to identify an object.</summary>
    private static readonly string[] IdentityAttributes = [Attr.ObjectClass, Attr.Name, Attr.ObjectGuid];

    private readonly OrderedDictionary<Guid, Queued> _queued = [];
    private int _inputs;

    /// <summary>The window's pending plan.</summary>
    private protected IPowerShellPlanHost RequirePlanHost() =>
        PlanHostOrNull ?? throw new PSInvalidOperationException(Text(AdmText.Keys.PlanMissing));

    protected override void BeginProcessing()
    {
        RequireContext();
        RequirePlanHost();
    }

    protected override void EndProcessing()
    {
        try
        {
            Commit();
        }
        finally
        {
            DisposeUnusedPasswords();
        }
    }

    /// <summary>Counts an object handed to the command; over <see cref="MaxObjects"/> the command ends and adds nothing.</summary>
    private protected void CountInput()
    {
        if (++_inputs > MaxObjects)
        {
            ThrowTerminatingError(new ErrorRecord(
                new InvalidOperationException(Text(AdmText.Keys.PlanTooManyObjects, MaxObjects)),
                "AdmPlanTooManyObjects",
                ErrorCategory.LimitsExceeded,
                null));
        }
    }

    /// <summary>
    /// The one object that <paramref name="text"/> names (a DN, an <c>objectGUID</c>, a SID or an account name), of
    /// <paramref name="kind"/> (<see cref="ObjectKind.Unknown"/>: any). Null after an error record: not found, more than one match -
    /// a command of the plan never picks one of several - or the directory failed.
    /// </summary>
    private protected PendingTarget? ResolveTarget(IAdmWindowContext context, string? text, ObjectKind kind)
    {
        var identity = AdmIdentity.Parse(text);
        if (identity is null)
        {
            WriteError(AdmErrors.InvalidIdentity(UiCulture));
            return null;
        }

        var search = AdmSearchPlan.ForIdentity(context.Reader, identity, kind, IdentityAttributes, searchBase: null, SearchScope.Subtree)
            with { SizeLimit = 2 };
        List<DirectoryObject> found;
        try
        {
            found = Wait(AdmSearchPlan.TakeAsync(context.Reader.SearchAsync(search, StopToken), 2, StopToken));
        }
        catch (DirectoryException error) when (error.Kind == DirectoryErrorKind.NoSuchObject)
        {
            found = [];
        }
        catch (DirectoryException error)
        {
            if (StopToken.IsCancellationRequested)
            {
                throw new PipelineStoppedException();
            }

            WriteError(AdmErrors.FromDirectory(UiCulture, error, identity.Text));
            return null;
        }

        if (found.Count == 0)
        {
            var searched = identity.Kind == AdmIdentityKind.DistinguishedName ? null : context.Reader.Info.DefaultNamingContext;
            WriteError(AdmErrors.NotFound(UiCulture, identity.Text, kind, searched));
            return null;
        }

        if (found.Count > 1)
        {
            WriteError(PlanError("AdmAmbiguousIdentity", ErrorCategory.InvalidArgument, identity.Text,
                Text(AdmText.Keys.PlanAmbiguous, identity.Text, found[0].DistinguishedName, found[1].DistinguishedName)));
            return null;
        }

        var obj = found[0];
        if (obj.ObjectGuid is not { } objectGuid)
        {
            WriteError(PlanError("AdmNoObjectGuid", ErrorCategory.ReadError, identity.Text, Text(AdmText.Keys.PlanNoGuid, identity.Text)));
            return null;
        }

        return new PendingTarget(objectGuid, obj.DistinguishedName, obj.Name, obj.Kind);
    }

    /// <summary>
    /// Asks <c>-WhatIf</c> / <c>-Confirm</c> for this object and, unless refused, adds the operations to what the command
    /// gives it at the end.
    /// </summary>
    private protected void Choose(PendingTarget target, IReadOnlyList<BatchOperation> operations) => Choose(target, () => operations);

    /// <summary>
    /// <see cref="Choose(PendingTarget, IReadOnlyList{BatchOperation})"/> with operations made only once they are wanted, so
    /// that <c>-WhatIf</c> makes no copy of a password.
    /// </summary>
    private protected void Choose(PendingTarget target, Func<IReadOnlyList<BatchOperation>> operations)
    {
        if (!ShouldProcess(target.DistinguishedName, Text(AdmText.Keys.PlanShouldProcess, MyInvocation.MyCommand.Name)))
        {
            return;
        }

        var earlier = _queued.TryGetValue(target.ObjectGuid, out var queued) ? queued.Operations : [];
        _queued[target.ObjectGuid] = new Queued(target, PendingOperations.Append(earlier, operations()));
    }

    private protected static ErrorRecord PlanError(string errorId, ErrorCategory category, object? target, string message) =>
        new(new InvalidOperationException(message), errorId, category, target);

    /// <summary>Adds what the command collected to the pending plan, in one step (nothing on Stop).</summary>
    private void Commit()
    {
        if (_queued.Count == 0)
        {
            return;
        }

        var context = RequireContext();
        var host = RequirePlanHost();
        var proposals = Propose(host.Changes.Snapshot());
        if (proposals.Count == 0)
        {
            return;
        }

        ChangePlan plan;
        try
        {
            plan = Wait(host.PlanAsync(proposals.Select(p => new PendingChange(p.Target, p.Next)).ToList(), StopToken));
        }
        catch (DirectoryException error)
        {
            if (StopToken.IsCancellationRequested)
            {
                throw new PipelineStoppedException();
            }

            // The planning read failed: nothing of the command is added.
            WriteError(AdmErrors.FromDirectory(UiCulture, error, null));
            return;
        }

        // A parent container that is in the plan only for the entry which protects a new object has no objectGUID.
        var planned = plan.Objects.Where(o => o.ObjectGuid is not null).ToDictionary(o => o.ObjectGuid!.Value);
        var updates = new List<PendingUpdate>();
        var unchanged = new List<string>();
        var added = new List<ObjectPlan>();
        foreach (var proposal in proposals)
        {
            var result = planned[proposal.Target.ObjectGuid];
            var issues = result.Issues.Concat(result.Changes.SelectMany(c => c.Issues)).ToList();
            if (result.HasErrors)
            {
                var reasons = string.Join(" ", issues.Where(i => i.Severity == IssueSeverity.Error).Select(host.Describe).Distinct());
                if (RefusalHint(result) is { } hint)
                {
                    reasons = $"{reasons} {hint}";
                }

                WriteError(PlanError("AdmPlanRefused", ErrorCategory.InvalidOperation, proposal.Target.DistinguishedName,
                    Text(AdmText.Keys.PlanRefused, proposal.Target.Name, reasons)));
                continue;
            }

            foreach (var warning in issues.Where(i => i.Severity == IssueSeverity.Warning).Select(host.Describe).Distinct())
            {
                WriteWarning($"'{proposal.Target.Name}': {warning}");
            }

            if (result.IsNoOp)
            {
                unchanged.Add(proposal.Target.Name);
                if (proposal.Previous.Count > 0)
                {
                    updates.Add(new PendingUpdate(proposal.Target, proposal.Previous, []));
                }

                continue;
            }

            updates.Add(new PendingUpdate(proposal.Target, proposal.Previous, proposal.Next));
            added.Add(result);
        }

        if (StopToken.IsCancellationRequested)
        {
            throw new PipelineStoppedException();
        }

        // Every warning is written before the set changes: under -WarningAction Stop a warning ends the command, and a command
        // that ended with an error added nothing.
        if (unchanged.Count > 0)
        {
            WriteWarning(AdmText.Plural(UiCulture, AdmText.Keys.PlanNoChange, unchanged.Count, string.Join(", ", unchanged.Take(3))));
        }

        switch (host.Changes.TryUpdate(updates))
        {
            case PendingUpdateOutcome.Changed:
                WriteError(PlanError("AdmPlanChanged", ErrorCategory.ResourceBusy, null, Text(AdmText.Keys.PlanChanged)));
                return;
            case PendingUpdateOutcome.TooMany:
                WriteError(PlanError("AdmPlanFull", ErrorCategory.LimitsExceeded, null, Text(AdmText.Keys.PlanFull, PendingChangeSet.MaxObjects)));
                return;
        }

        var schema = context.Reader.Schema;
        var operations = updates.Where(u => u.Next.Count > 0).ToDictionary(u => u.Target.ObjectGuid, u => u.Next);

        // The containers the added objects change first, as the plan lists them.
        var names = added.Select(o => o.DistinguishedName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var containers = plan.Objects.Where(o => o.ObjectGuid is null && o.ParentProtection?.Children.Any(names.Contains) == true);
        foreach (var obj in containers.Concat(added))
        {
            var objectOperations = obj.ObjectGuid is { } guid ? operations[guid] : [];
            foreach (var row in AdmPlanRows.Of(obj, objectOperations, schema, UiCulture, host.Describe))
            {
                WriteObject(row);
            }
        }
    }

    /// <summary>What a refusal of the command adds to its reasons (how to get the object anyway); null for nothing.</summary>
    private protected virtual string? RefusalHint(ObjectPlan plan) => null;

    /// <summary>
    /// Disposes the passwords the command made that did not get into the plan (refused, not added, stopped), so that no copy
    /// of a password outlives the command for nothing.
    /// </summary>
    private void DisposeUnusedPasswords()
    {
        var made = _queued.Values.SelectMany(q => q.Operations).Select(PendingOperations.PasswordOf).OfType<PendingPassword>().ToList();
        if (made.Count == 0 || PlanHostOrNull is not { } host)
        {
            return;
        }

        var held = host.Changes.Snapshot()
            .SelectMany(c => c.Operations)
            .Select(PendingOperations.PasswordOf)
            .OfType<PendingPassword>()
            .ToHashSet(ReferenceEqualityComparer.Instance);
        foreach (var password in made.Where(p => !held.Contains(p)))
        {
            password.Dispose();
        }
    }

    /// <summary>
    /// The entries the command would give the plan: its operations after those the object already has. A change that cannot be
    /// combined with them, or that conflicts with another object of the plan, is refused with an error.
    /// </summary>
    private List<Proposal> Propose(IReadOnlyList<PendingChange> current)
    {
        var existing = current.ToDictionary(c => c.Target.ObjectGuid);
        var proposals = new OrderedDictionary<Guid, Proposal>();
        foreach (var queued in _queued.Values)
        {
            var previous = existing.TryGetValue(queued.Target.ObjectGuid, out var entry) ? entry.Operations : [];
            if (!PendingOperations.CanCombine(previous, queued.Operations))
            {
                WriteError(PlanError("AdmPlanDeleteCombined", ErrorCategory.InvalidOperation, queued.Target.DistinguishedName,
                    Text(AdmText.Keys.PlanDeleteCombined, queued.Target.Name)));
                continue;
            }

            proposals[queued.Target.ObjectGuid] = new Proposal(queued.Target, previous, PendingOperations.Append(previous, queued.Operations));
        }

        RefuseConflicts(current, proposals);
        return [.. proposals.Values];
    }

    /// <summary>
    /// Refuses the proposals that would make the plan need an object it deletes, moves or renames (5.2): a new change that
    /// takes away what another object of the plan needs, then a new change that needs what the plan takes away. A refused object
    /// keeps what it had.
    /// </summary>
    private void RefuseConflicts(IReadOnlyList<PendingChange> current, OrderedDictionary<Guid, Proposal> proposals)
    {
        var host = RequirePlanHost();
        var existing = current.ToDictionary(c => c.Target.ObjectGuid);
        var active = new OrderedDictionary<Guid, PendingChange>();
        foreach (var change in current)
        {
            active[change.Target.ObjectGuid] = change;
        }

        foreach (var proposal in proposals.Values)
        {
            active[proposal.Target.ObjectGuid] = new PendingChange(proposal.Target, proposal.Next);
        }

        while (proposals.Count > 0)
        {
            var conflicts = PendingConflicts.Find([.. active.Values]);
            var refused = conflicts.Where(c => proposals.ContainsKey(c.Blocker) && !proposals.ContainsKey(c.Dependent))
                .Select(c => (Refused: c.Blocker, Other: c.Dependent, c.DuplicateAttribute))
                .ToList();
            if (refused.Count == 0)
            {
                refused = conflicts.Where(c => proposals.ContainsKey(c.Dependent))
                    .Select(c => (Refused: c.Dependent, Other: c.Blocker, c.DuplicateAttribute))
                    .ToList();
            }

            if (refused.Count == 0)
            {
                return;
            }

            // A refusal can solve another conflict of this round (two new changes that need each other: one is enough), so
            // a pair whose other side was just refused waits for the next round.
            var reverted = new HashSet<Guid>();
            foreach (var (guid, other, duplicate) in refused)
            {
                if (reverted.Contains(other) || !proposals.TryGetValue(guid, out var proposal))
                {
                    continue;
                }

                var description = host.Describe(duplicate is null
                    ? new ValidationIssue(IssueSeverity.Error, IssueCodes.PendingPlanConflict,
                        "The change conflicts with another change of the plan.")
                    : new ValidationIssue(IssueSeverity.Error, IssueCodes.PendingPlanDuplicate,
                        $"Another object of the plan gets the same {duplicate}.", duplicate));
                WriteError(PlanError("AdmPlanConflict", ErrorCategory.InvalidOperation, proposal.Target.DistinguishedName,
                    Text(AdmText.Keys.PlanRefusedConflict, proposal.Target.Name, description, active[other].Target.Name)));
                proposals.Remove(guid);
                reverted.Add(guid);
                if (existing.TryGetValue(guid, out var previous))
                {
                    active[guid] = previous;
                }
                else
                {
                    active.Remove(guid);
                }
            }
        }
    }

    /// <summary>An object of the command and the operations the command gives it.</summary>
    private sealed record Queued(PendingTarget Target, IReadOnlyList<BatchOperation> Operations);

    /// <summary>What an entry of the plan holds now (<paramref name="Previous"/>, empty: none) and would hold (<paramref name="Next"/>).</summary>
    private sealed record Proposal(PendingTarget Target, IReadOnlyList<BatchOperation> Previous, IReadOnlyList<BatchOperation> Next);
}

/// <summary>A command of the pending plan that changes each object named by <c>-Identity</c> in the same way.</summary>
public abstract class AdmIdentityPlanCmdlet : AdmPlanCmdlet
{
    /// <summary>A distinguished name, an <c>objectGUID</c>, a SID or an account name.</summary>
    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    [Alias("DistinguishedName")]
    public string[] Identity { get; set; } = [];

    /// <summary>What each object gets.</summary>
    private protected abstract IReadOnlyList<BatchOperation> Operations { get; }

    protected override void ProcessRecord()
    {
        var context = RequireContext();
        foreach (var text in Identity)
        {
            if (StopToken.IsCancellationRequested)
            {
                throw new PipelineStoppedException();
            }

            CountInput();
            if (ResolveTarget(context, text, ObjectKind.Unknown) is { } target)
            {
                Choose(target, Operations);
            }
        }
    }
}

/// <summary>A command of the pending plan that changes the membership of the members named by <c>-Members</c> in one group.</summary>
public abstract class AdmGroupMemberPlanCmdlet : AdmPlanCmdlet
{
    private PendingTarget? _group;

    /// <summary>The group: a distinguished name, an <c>objectGUID</c>, a SID or a <c>sAMAccountName</c>.</summary>
    [Parameter(Mandatory = true, Position = 0)]
    public string Identity { get; set; } = string.Empty;

    /// <summary>The members: distinguished names, <c>objectGUID</c>s, SIDs or account names.</summary>
    [Parameter(Mandatory = true, Position = 1, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    [Alias("DistinguishedName")]
    public string[] Members { get; set; } = [];

    /// <summary>The operation on a member for the group with this DN.</summary>
    private protected abstract BatchOperation Operation(string groupDn);

    protected override void BeginProcessing()
    {
        base.BeginProcessing();
        _group = ResolveTarget(RequireContext(), Identity, ObjectKind.Group);
    }

    protected override void ProcessRecord()
    {
        if (_group is null)
        {
            return;
        }

        var context = RequireContext();
        var operations = new[] { Operation(_group.DistinguishedName) };
        foreach (var text in Members)
        {
            if (StopToken.IsCancellationRequested)
            {
                throw new PipelineStoppedException();
            }

            CountInput();
            if (ResolveTarget(context, text, ObjectKind.Unknown) is { } member)
            {
                Choose(member, operations);
            }
        }
    }
}
