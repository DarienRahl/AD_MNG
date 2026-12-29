using AdMng.Core.Batch.Creation;
using AdMng.Core.Directory;

namespace AdMng.Core.Batch.Copying;

/// <summary>
/// Plans <em>copy user</em> (docs/dev/p3-copy-user.md 5) on top of the bulk creation planner: computes names, checks and the
/// copied values (reads only, rule 4) and builds the change plan (rule 5).
/// </summary>
public interface IUserCopyPlanner
{
    /// <summary>
    /// Computes the accounts of <paramref name="request"/>: the F3 naming rules and checks plus the template's copied
    /// values. Reads only, on <paramref name="session"/>; findings are issues.
    /// </summary>
    /// <exception cref="ArgumentException">The template cannot be copied (<see cref="UserCopyTemplate.CanCopy"/>) or nobody is asked for.</exception>
    Task<UserCopyComputation> ComputeAsync(
        IDirectorySession session,
        UserCopyRequest request,
        BulkCreateLookups lookups,
        IProgress<int>? progress,
        CancellationToken cancellationToken);

    /// <summary>
    /// The change plan of the computation (pure): per account Create (disabled) with the copied attributes, password, enable
    /// with the account options, permissions, manager, memberships and the primary group. A single account takes
    /// <paramref name="sharedPassword"/> (copied into the plan, the caller clears its copy); several accounts get generated
    /// passwords and it is ignored.
    /// </summary>
    ChangePlan BuildPlan(UserCopyComputation computation, string? sharedPassword, string title);
}
