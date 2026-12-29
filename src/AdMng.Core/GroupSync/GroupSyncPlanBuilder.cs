using AdMng.Core.Batch;
using AdMng.Core.Directory;

namespace AdMng.Core.GroupSync;

/// <summary>
/// Turns a comparison into a change plan (docs/dev/p3-group-sync.md 9): single <em>add member</em> and <em>remove member</em>
/// steps of the batch editor's planner, the adds first. No step replaces <c>member</c>. The planner reads every object again, so
/// what is done already is a no-op and a member added after the comparison stays.
/// </summary>
public static class GroupSyncPlanBuilder
{
    /// <summary>The plan of the adds of <paramref name="comparison"/> and, when asked, of its removals. Nothing is written.</summary>
    /// <param name="session">The session the comparison was read from.</param>
    /// <param name="planner">The planner of the batch editor.</param>
    /// <param name="comparison">The difference.</param>
    /// <param name="removeMissing">The operator chose to remove the members that are not wanted (off by default).</param>
    /// <param name="acknowledged">The operator acknowledged what of the source is unresolved or left out.</param>
    /// <param name="options">Planning options.</param>
    /// <param name="title">The title of the plan.</param>
    /// <param name="progress">Objects planned so far.</param>
    /// <param name="cancellationToken">Stops the planning.</param>
    /// <exception cref="InvalidOperationException">Removals are asked for and the comparison does not allow them.</exception>
    public static Task<ChangePlan> BuildAsync(
        IDirectorySession session,
        IChangePlanner planner,
        GroupSyncComparison comparison,
        bool removeMissing,
        bool acknowledged,
        PlanningOptions? options,
        string title,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(planner);
        ArgumentNullException.ThrowIfNull(comparison);
        ArgumentNullException.ThrowIfNull(title);
        if (removeMissing && comparison.Removal == GroupSyncRemovalState.Blocked)
        {
            throw new InvalidOperationException("Removing is blocked: the source of the wanted members is incomplete or empty.");
        }

        if (removeMissing && comparison.Removal == GroupSyncRemovalState.NeedsAcknowledgement && !acknowledged)
        {
            throw new InvalidOperationException("Removing needs an acknowledgement of what is unresolved or was left out.");
        }

        return JoinAsync(session, planner, comparison, removeMissing, options, title, progress, cancellationToken);
    }

    private static async Task<ChangePlan> JoinAsync(
        IDirectorySession session,
        IChangePlanner planner,
        GroupSyncComparison comparison,
        bool removeMissing,
        PlanningOptions? options,
        string title,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        string[] group = [comparison.Target.DistinguishedName];
        string[] additions = [.. comparison.Add.Select(a => a.DistinguishedName)];

        // Also without adds: the empty plan of the planner has its time and server.
        var plan = await planner.PlanAsync(
            session, new BatchRequest(additions, [new AddToGroupsOperation(group)]) { Title = title }, options, progress, cancellationToken)
            .ConfigureAwait(false);
        if (!removeMissing || comparison.Remove.Count == 0)
        {
            return plan;
        }

        var removals = await planner.PlanAsync(
            session,
            new BatchRequest([.. comparison.Remove.Select(m => m.DistinguishedName)], [new RemoveFromGroupsOperation(group)]) { Title = title },
            options,
            progress is null ? null : new OffsetProgress(progress, additions.Length),
            cancellationToken).ConfigureAwait(false);
        return plan with { Objects = [.. plan.Objects, .. removals.Objects] };
    }

    /// <summary>The count of the second planning run, after the first.</summary>
    private sealed class OffsetProgress(IProgress<int> inner, int offset) : IProgress<int>
    {
        public void Report(int value) => inner.Report(offset + value);
    }
}
