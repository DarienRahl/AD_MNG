using AdMng.Core.Batch.Creation;
using AdMng.Core.Batch.Planning;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Core.Security;
using AdMng.Core.Templates;

namespace AdMng.Core.Batch.Pending;

/// <summary>Turns the objects of a pending plan into a <see cref="ChangePlan"/> (docs/dev/r2-powershell-writes.md 5.2).</summary>
public interface IPendingPlanComposer
{
    /// <summary>
    /// Plans every change with fresh values of the session's DC. It only reads. Each object has its own operations; an
    /// existing object is found by its distinguished name and objectGUID, and searched for by objectGUID when it moved; a new
    /// object (<see cref="NewObjectOperation"/>) is planned from the entry. The plan runs one object at a time
    /// (<see cref="ChangePlan.OneAtATime"/>), in the order of <paramref name="changes"/>, and every
    /// <see cref="ObjectPlan.ObjectGuid"/> of an entry is set, so a result can be matched to the entry of the pending set; a
    /// parent container that is only there to get the entry which protects a new organizational unit has none and comes
    /// first. Passwords are read (typed) or generated only here, for the steps of this plan.
    /// </summary>
    Task<ChangePlan> ComposeAsync(
        IDirectorySession session,
        IReadOnlyList<PendingChange> changes,
        PlanningOptions? options,
        IProgress<int>? progress,
        CancellationToken cancellationToken);
}

/// <summary>
/// Default <see cref="IPendingPlanComposer"/>, over the planner of the batch editor: the same live values, validation,
/// permissions, uniqueness and protection rules, plus the conflicts and duplicates between the objects
/// (<see cref="PendingConflicts"/>). New users, groups and contacts are planned by the planner of the bulk creation wizard
/// (docs/dev/r2b-powershell-create.md 4).
/// </summary>
public sealed class PendingPlanComposer : IPendingPlanComposer
{
    private readonly ChangePlanner _planner;
    private readonly PendingCreationPlanner _creation;
    private readonly TimeProvider _timeProvider;

    public PendingPlanComposer(ITemplateEngine templates, PasswordGenerator passwords, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _planner = new ChangePlanner(templates, passwords, timeProvider);
        _creation = new PendingCreationPlanner(new BulkCreatePlanner(passwords, timeProvider));
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public async Task<ChangePlan> ComposeAsync(
        IDirectorySession session,
        IReadOnlyList<PendingChange> changes,
        PlanningOptions? options,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(changes);
        var guids = new HashSet<Guid>();
        foreach (var change in changes)
        {
            ArgumentNullException.ThrowIfNull(change, nameof(changes));
            if (!guids.Add(change.Target.ObjectGuid))
            {
                throw new ArgumentException("An object appears twice in the pending plan.", nameof(changes));
            }

            if (!change.Operations.All(PendingOperations.IsAllowed))
            {
                throw new ArgumentException("A pending plan holds no password reset and no secret value.", nameof(changes));
            }

            if (change.Operations.Count > 1 && change.Operations.Any(o => o is NewObjectOperation))
            {
                throw new ArgumentException("A new object is the only operation of its entry.", nameof(changes));
            }

            if (change.Operations.Any(o => o is NewObjectOperation { ProtectFromDeletion: true, Kind: not ObjectKind.OrganizationalUnit }))
            {
                throw new ArgumentException("Only an organizational unit is protected from accidental deletion.", nameof(changes));
            }
        }

        var context = new PlanningContext(session, options ?? new PlanningOptions(), cancellationToken);
        var createdAt = _timeProvider.GetUtcNow();
        var existing = new List<int>();
        var created = new List<int>();
        for (var i = 0; i < changes.Count; i++)
        {
            (changes[i].Operations is [NewObjectOperation] ? created : existing).Add(i);
        }

        var drafts = await PlanExistingAsync(context, changes, existing, progress).ConfigureAwait(false);
        var newObjects = await _creation.PlanAsync(context, changes, created, done => progress?.Report(existing.Count + done))
            .ConfigureAwait(false);
        AddConflicts(changes, drafts, newObjects);

        var objects = new ObjectPlan[changes.Count];
        for (var i = 0; i < changes.Count; i++)
        {
            if (newObjects.TryGetValue(i, out var added))
            {
                objects[i] = added;
                continue;
            }

            var draft = drafts[i];
            var target = changes[i].Target;
            var plan = draft.Build() with { ObjectGuid = target.ObjectGuid };
            objects[i] = draft.Current is null ? plan with { DisplayName = target.Name, Kind = target.Kind } : plan;
        }

        var composed = new ChangePlan
        {
            Objects = objects,
            OneAtATime = true,
            CreatedAt = createdAt,
            Server = session.Info.Server,
        };

        // Last, so that only objects that will run get an entry on their parent; the parents' plan objects come first.
        return await NewObjectPermissions.AddParentEntriesAsync(session, composed, context.Options.CheckPermissions, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// The drafts of the existing objects, keyed by their index in <paramref name="changes"/>. A password reset becomes the
    /// planner's <see cref="ResetPasswordOperation"/> here, so its clear text exists only from planning on.
    /// </summary>
    private async Task<Dictionary<int, ObjectPlanDraft>> PlanExistingAsync(
        PlanningContext context,
        IReadOnlyList<PendingChange> changes,
        IReadOnlyList<int> indexes,
        IProgress<int>? progress)
    {
        var targets = new List<ChangePlanner.PlanTarget>(indexes.Count);
        var discarded = new HashSet<int>();
        var resets = new HashSet<int>();
        foreach (var index in indexes)
        {
            var change = changes[index];
            var operations = new List<BatchOperation>(change.Operations.Count);
            foreach (var operation in change.Operations)
            {
                if (operation is not PendingPasswordResetOperation reset)
                {
                    operations.Add(operation);
                    continue;
                }

                resets.Add(index);
                if (reset.Password.IsGenerated)
                {
                    operations.Add(new ResetPasswordOperation(PasswordMode.GenerateUnique, null, reset.ChangeAtLogon, reset.Unlock, reset.Password.Length));
                }
                else if (reset.Password.Reveal() is { } password)
                {
                    operations.Add(new ResetPasswordOperation(PasswordMode.Fixed, password, reset.ChangeAtLogon, reset.Unlock));
                }
                else
                {
                    discarded.Add(index);
                }
            }

            targets.Add(new ChangePlanner.PlanTarget(change.Target.DistinguishedName, change.Target.ObjectGuid, operations));
        }

        var planned = await _planner.PlanTargetsAsync(context, targets, progress).ConfigureAwait(false);
        var drafts = new Dictionary<int, ObjectPlanDraft>(indexes.Count);
        for (var i = 0; i < indexes.Count; i++)
        {
            var index = indexes[i];
            drafts[index] = planned[i];
            if (discarded.Contains(index))
            {
                planned[i].Issues.Add(PlanValidation.Error(IssueCodes.PendingPasswordDiscarded, "The password was discarded."));
            }

            if (resets.Contains(index) && !context.Session.Info.IsChannelEncrypted)
            {
                planned[i].Issues.Add(PlanValidation.Error(BulkCreateIssueCodes.PasswordsNeedEncryptedChannel,
                    "Passwords can only be set over an encrypted connection."));
            }
        }

        return drafts;
    }

    /// <summary>The conflicts and duplicates, with the objects where they are now.</summary>
    private static void AddConflicts(
        IReadOnlyList<PendingChange> changes,
        Dictionary<int, ObjectPlanDraft> drafts,
        Dictionary<int, ObjectPlan> newObjects)
    {
        var current = changes
            .Select((change, i) => drafts.TryGetValue(i, out var draft) && draft.Current is { } obj
                ? change with { Target = change.Target with { DistinguishedName = obj.DistinguishedName } }
                : change)
            .ToList();
        var byGuid = changes.Select((change, i) => (change.Target.ObjectGuid, i)).ToDictionary(x => x.ObjectGuid, x => x.i);
        foreach (var conflicts in PendingConflicts.Find(current).GroupBy(c => c.Dependent))
        {
            var index = byGuid[conflicts.Key];
            var issues = new List<ValidationIssue>();
            foreach (var conflict in conflicts)
            {
                if (conflict.DuplicateAttribute is { } attribute)
                {
                    issues.Add(PlanValidation.Error(IssueCodes.PendingPlanDuplicate,
                        $"Another object of the plan gets the same {attribute}.", attribute));
                }
                else if (!issues.Any(i => i.Code == IssueCodes.PendingPlanConflict))
                {
                    var blocker = current[byGuid[conflict.Blocker]].Target.DistinguishedName;
                    issues.Add(PlanValidation.Error(IssueCodes.PendingPlanConflict,
                        $"This change needs '{blocker}', which another change of the plan deletes, moves or renames."));
                }
            }

            if (drafts.TryGetValue(index, out var draft))
            {
                draft.Issues.AddRange(issues);
            }
            else
            {
                // The computation of the new objects may have found the same duplicate already.
                var found = newObjects[index];
                var added = issues.Where(i => !found.Issues.Any(f => f.Code == i.Code && f.Attribute == i.Attribute));
                newObjects[index] = found with { Issues = [.. found.Issues, .. added] };
            }
        }
    }
}
