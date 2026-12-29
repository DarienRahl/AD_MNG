using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;

namespace AdMng.Core.Batch.Copying;

/// <summary>
/// Plans <em>copy memberships</em> (docs/dev/p3-wizards.md 5, 7): the accounts are added to groups of the source, nothing is
/// ever removed.
/// </summary>
public interface IMembershipCopyPlanner
{
    /// <summary>
    /// One <see cref="AddToGroupsOperation"/> over the targets: the chosen groups of the source. An existing membership is no
    /// change. A privileged group that an account joins is a warning on that account.
    /// </summary>
    /// <param name="session">The window's session.</param>
    /// <param name="source">The source as read.</param>
    /// <param name="targets">The targets as read; one that cannot receive, and the source itself, are not planned.</param>
    /// <param name="groupDns">The chosen groups; only those in <see cref="MembershipSource.Groups"/> count.</param>
    /// <param name="options">Planning options.</param>
    /// <param name="title">The title of the plan.</param>
    /// <param name="progress">The number of accounts planned so far.</param>
    /// <param name="cancellationToken">Stops the planning.</param>
    /// <exception cref="ArgumentException">The source cannot be copied, or no target or no group is left.</exception>
    Task<ChangePlan> PlanAsync(
        IDirectorySession session,
        MembershipSource source,
        IReadOnlyList<MembershipTarget> targets,
        IReadOnlyList<string> groupDns,
        PlanningOptions? options,
        string title,
        IProgress<int>? progress,
        CancellationToken cancellationToken);
}

/// <summary>The default <see cref="IMembershipCopyPlanner"/>. Stateless.</summary>
/// <param name="planner">The change planner.</param>
public sealed class MembershipCopyPlanner(IChangePlanner planner) : IMembershipCopyPlanner
{
    private readonly IChangePlanner _planner = planner ?? throw new ArgumentNullException(nameof(planner));

    public async Task<ChangePlan> PlanAsync(
        IDirectorySession session,
        MembershipSource source,
        IReadOnlyList<MembershipTarget> targets,
        IReadOnlyList<string> groupDns,
        PlanningOptions? options,
        string title,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(groupDns);
        ArgumentNullException.ThrowIfNull(title);
        if (!source.CanCopy)
        {
            throw new ArgumentException("The source cannot be copied.", nameof(source));
        }

        var groups = source.Groups.Where(g => groupDns.Any(dn => DistinguishedName.AreEqual(dn, g.DistinguishedName))).ToList();
        if (groups.Count == 0)
        {
            throw new ArgumentException("No group to add the accounts to.", nameof(groupDns));
        }

        var accounts = targets
            .Where(t => t.CanReceive && !DistinguishedName.AreEqual(t.DistinguishedName, source.DistinguishedName))
            .Select(t => t.DistinguishedName)
            .ToList();
        if (accounts.Count == 0)
        {
            throw new ArgumentException("No account to add to the groups.", nameof(targets));
        }

        var request = new BatchRequest(accounts, [new AddToGroupsOperation([.. groups.Select(g => g.DistinguishedName)])]) { Title = title };
        var plan = await _planner.PlanAsync(session, request, options, progress, cancellationToken).ConfigureAwait(false);
        var privileged = groups.Where(g => g.IsPrivileged).ToList();
        return privileged.Count == 0 ? plan : plan with { Objects = [.. plan.Objects.Select(o => Warn(o, privileged))] };
    }

    /// <summary>The object plan with a warning for every privileged group it joins.</summary>
    private static ObjectPlan Warn(ObjectPlan plan, IReadOnlyList<UserCopyGroup> privileged)
    {
        var joined = privileged
            .Where(g => plan.Changes.Any(c => c.Action == ChangeAction.AddMember && DistinguishedName.AreEqual(c.TargetDn, g.DistinguishedName)))
            .Select(g => new ValidationIssue(IssueSeverity.Warning, UserCopyIssueCodes.PrivilegedGroupIncluded,
                "The account joins a privileged group.", Attr.MemberOf) { Arguments = [g.Name] })
            .ToList();
        return joined.Count == 0 ? plan : plan with { Issues = [.. plan.Issues, .. joined] };
    }
}
