using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;

namespace AdMng.Core.Batch.Quarantine;

/// <summary>The quarantined accounts the operator checked (docs/dev/p3-inactive-delete.md 5).</summary>
/// <param name="Candidates">The checked accounts, as read just before.</param>
/// <param name="QuarantineContainerDn">The quarantine OU or container they must still be in.</param>
/// <param name="Today">The operator's local date.</param>
/// <param name="Days">How old the note must be, in days (more than that).</param>
public sealed record QuarantineDeletePlanRequest(
    IReadOnlyList<QuarantineDeleteCandidate> Candidates,
    string QuarantineContainerDn,
    DateOnly Today,
    int Days)
{
    public string Title { get; init; } = string.Empty;

    /// <summary>Counts only (no names or DNs).</summary>
    public override string ToString() => $"{nameof(QuarantineDeletePlanRequest)} {{ Candidates = {Candidates?.Count ?? 0}, Days = {Days} }}";
}

/// <summary>Plans stage 2 of the inactive accounts wizard: delete after the quarantine.</summary>
public interface IQuarantineDeletePlanner
{
    /// <summary>
    /// The plan of <paramref name="request"/>, one delete per account (in the request's order, duplicates once).
    /// <paramref name="progress"/> gets the number of accounts planned so far.
    /// </summary>
    Task<ChangePlan> PlanAsync(
        IDirectorySession session,
        QuarantineDeletePlanRequest request,
        PlanningOptions? options,
        IProgress<int>? progress,
        CancellationToken cancellationToken);
}

/// <summary>
/// Default <see cref="IQuarantineDeletePlanner"/>: the change planner computes the deletes. An account with child objects
/// is deleted with its subtree and gets a warning with their number (when nothing else is wrong with it); every other account without the subtree, so that a
/// child added since then is an error instead of a silent tree delete. An account that <see cref="QuarantineDeleteRules"/>
/// blocks, that is never offered, is enabled, outside the OU or whose note is not old enough gets an error.
/// </summary>
public sealed class QuarantineDeletePlanner : IQuarantineDeletePlanner
{
    private readonly IChangePlanner _planner;

    public QuarantineDeletePlanner(IChangePlanner planner)
    {
        ArgumentNullException.ThrowIfNull(planner);
        _planner = planner;
    }

    /// <inheritdoc />
    public async Task<ChangePlan> PlanAsync(
        IDirectorySession session,
        QuarantineDeletePlanRequest request,
        PlanningOptions? options,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Candidates);
        ArgumentNullException.ThrowIfNull(request.QuarantineContainerDn);

        var seen = new HashSet<string>(StringComparer.Ordinal);
        List<QuarantineDeleteCandidate> candidates =
            [.. request.Candidates.Where(c => seen.Add(DistinguishedName.KeyOf(c.DistinguishedName)))];
        var quarantine = await QuarantineTarget.IsAllowedAsync(session, request.QuarantineContainerDn, cancellationToken)
            .ConfigureAwait(false)
            ? DistinguishedName.Parse(request.QuarantineContainerDn)
            : null;

        var single = candidates.Where(c => c.Children.Count == 0).ToList();
        var trees = candidates.Where(c => c.Children.Count > 0).ToList();
        var singlePlan = await PlanGroupAsync(session, request.Title, single, includeSubtree: false, options, progress, 0, cancellationToken)
            .ConfigureAwait(false);
        var treePlan = trees.Count == 0
            ? null
            : await PlanGroupAsync(session, request.Title, trees, includeSubtree: true, options, progress, single.Count, cancellationToken)
                .ConfigureAwait(false);

        var planned = new Dictionary<string, ObjectPlan>(StringComparer.Ordinal);
        for (var i = 0; i < single.Count; i++)
        {
            planned[DistinguishedName.KeyOf(single[i].DistinguishedName)] = singlePlan.Objects[i];
        }

        for (var i = 0; i < trees.Count; i++)
        {
            planned[DistinguishedName.KeyOf(trees[i].DistinguishedName)] = treePlan!.Objects[i];
        }

        return singlePlan with
        {
            Objects =
            [
                .. candidates.Select(c => Annotate(planned[DistinguishedName.KeyOf(c.DistinguishedName)], c, session.Info, quarantine, request)),
            ],
        };
    }

    private Task<ChangePlan> PlanGroupAsync(
        IDirectorySession session,
        string title,
        IReadOnlyList<QuarantineDeleteCandidate> candidates,
        bool includeSubtree,
        PlanningOptions? options,
        IProgress<int>? progress,
        int before,
        CancellationToken cancellationToken)
    {
        var request = new BatchRequest([.. candidates.Select(c => c.DistinguishedName)], [new DeleteOperation(includeSubtree)])
        {
            Title = title,
        };
        return _planner.PlanAsync(
            session, request, options, progress is null ? null : new OffsetProgress(progress, before), cancellationToken);
    }

    private static ObjectPlan Annotate(
        ObjectPlan plan,
        QuarantineDeleteCandidate candidate,
        SessionInfo info,
        DistinguishedName? quarantine,
        QuarantineDeletePlanRequest request)
    {
        ValidationIssue issue;
        if (quarantine is null)
        {
            issue = new ValidationIssue(IssueSeverity.Error, QuarantineIssueCodes.QuarantineTargetInvalid,
                "The quarantine must be an organizational unit or container of the domain, outside OU=Domain Controllers.");
        }
        else if (IsRefused(candidate, info, quarantine, request))
        {
            issue = new ValidationIssue(IssueSeverity.Error, QuarantineIssueCodes.QuarantineNotDeletable,
                "The account is not deleted here: it is enabled, outside the quarantine, noted too recently or blocked.");
        }
        else if (candidate.Children.Count > 0 && !plan.HasErrors)
        {
            var count = candidate.Children.Count.ToString(CultureInfo.InvariantCulture);
            issue = new ValidationIssue(IssueSeverity.Warning, QuarantineIssueCodes.QuarantineDeletesChildren,
                $"{count} child object(s) are deleted with the account.")
            {
                Arguments = [count],
            };
        }
        else
        {
            return plan;
        }

        return plan with { Issues = [.. plan.Issues, issue] };
    }

    /// <summary>The rules of chapter 4 of the design note, checked again for the plan.</summary>
    private static bool IsRefused(
        QuarantineDeleteCandidate candidate, SessionInfo info, DistinguishedName quarantine, QuarantineDeletePlanRequest request) =>
        !DistinguishedName.TryParse(candidate.DistinguishedName, out var dn)
        || !dn.IsDescendantOf(quarantine)
        || !candidate.Account.Control.HasFlag(UserAccountControl.AccountDisable)
        || QuarantineNote.NewestDate(candidate.Account.Descriptions) != candidate.NoteDate
        || !QuarantineDeleteRules.IsOldEnough(candidate.NoteDate, request.Today, request.Days)
        || QuarantineRules.ExclusionOf(candidate.Account, info) != QuarantineExclusion.None
        || QuarantineDeleteRules.BlocksOf(candidate) != QuarantineDeleteBlocks.None;
}
