using AdMng.Core.Batch.Planning;
using AdMng.Core.Directory;
using AdMng.Core.Security;
using AdMng.Core.Templates;

namespace AdMng.Core.Batch.Pending;

/// <summary>Turns the objects of a pending plan into a <see cref="ChangePlan"/> (docs/dev/r2-powershell-writes.md 5.2).</summary>
public interface IPendingPlanComposer
{
    /// <summary>
    /// Plans every change with fresh values of the session's DC. It only reads. Each object has its own operations; the object
    /// is found by its distinguished name and objectGUID, and searched for by objectGUID when it moved. The plan runs one
    /// object at a time (<see cref="ChangePlan.OneAtATime"/>), in the order of <paramref name="changes"/>, and every
    /// <see cref="ObjectPlan.ObjectGuid"/> is set, so a result can be matched to the entry of the pending set.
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
/// permissions, uniqueness and protection rules, plus the conflicts between the objects (<see cref="PendingConflicts"/>).
/// </summary>
public sealed class PendingPlanComposer : IPendingPlanComposer
{
    private readonly ChangePlanner _planner;
    private readonly TimeProvider _timeProvider;

    public PendingPlanComposer(ITemplateEngine templates, PasswordGenerator passwords, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _planner = new ChangePlanner(templates, passwords, timeProvider);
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
        }

        var context = new PlanningContext(session, options ?? new PlanningOptions(), cancellationToken);
        var createdAt = _timeProvider.GetUtcNow();
        var targets = changes
            .Select(c => new ChangePlanner.PlanTarget(c.Target.DistinguishedName, c.Target.ObjectGuid, c.Operations))
            .ToList();
        var drafts = await _planner.PlanTargetsAsync(context, targets, progress).ConfigureAwait(false);
        AddConflicts(changes, drafts);

        var objects = new ObjectPlan[drafts.Length];
        for (var i = 0; i < drafts.Length; i++)
        {
            var target = changes[i].Target;
            var plan = drafts[i].Build() with { ObjectGuid = target.ObjectGuid };
            objects[i] = drafts[i].Current is null ? plan with { DisplayName = target.Name, Kind = target.Kind } : plan;
        }

        return new ChangePlan
        {
            Objects = objects,
            OneAtATime = true,
            CreatedAt = createdAt,
            Server = session.Info.Server,
        };
    }

    /// <summary>The conflicts, with the objects where they are now.</summary>
    private static void AddConflicts(IReadOnlyList<PendingChange> changes, ObjectPlanDraft[] drafts)
    {
        var current = changes
            .Select((change, i) => drafts[i].Current is { } obj
                ? change with { Target = change.Target with { DistinguishedName = obj.DistinguishedName } }
                : change)
            .ToList();
        var byGuid = changes.Select((change, i) => (change.Target.ObjectGuid, i)).ToDictionary(x => x.ObjectGuid, x => x.i);
        foreach (var conflict in PendingConflicts.Find(current).GroupBy(c => c.Dependent))
        {
            var blocker = drafts[byGuid[conflict.First().Blocker]].DistinguishedName;
            drafts[byGuid[conflict.Key]].Issues.Add(PlanValidation.Error(IssueCodes.PendingPlanConflict,
                $"This change needs '{blocker}', which another change of the plan deletes, moves or renames."));
        }
    }
}
