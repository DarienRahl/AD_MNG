using AdMng.Core.Directory;
using AdMng.Core.Ldap;

namespace AdMng.Core.Batch.Quarantine;

/// <summary>What to do with the accounts the operator checked (docs/dev/p3-inactive-wizard.md 6).</summary>
/// <param name="Accounts">The checked accounts, as read just before (their reasons decide what is done).</param>
/// <param name="QuarantineContainerDn">The quarantine OU or container.</param>
/// <param name="NoteText">The operator's note text.</param>
/// <param name="Date">The date of the marker: the operator's local date.</param>
public sealed record QuarantinePlanRequest(
    IReadOnlyList<QuarantineAccount> Accounts,
    string QuarantineContainerDn,
    string NoteText,
    DateOnly Date)
{
    /// <summary>Note the container of each object in the marker.</summary>
    public bool RecordOrigin { get; init; } = true;

    public string Title { get; init; } = string.Empty;

    /// <summary>Counts only (no names, DNs or text).</summary>
    public override string ToString() => $"{nameof(QuarantinePlanRequest)} {{ Accounts = {Accounts?.Count ?? 0}, RecordOrigin = {RecordOrigin} }}";
}

/// <summary>Plans stage 1 of the inactive accounts wizard: disable, note, move.</summary>
public interface IQuarantinePlanner
{
    /// <summary>
    /// The plan of <paramref name="request"/>, one object per account (in the request's order, duplicates once).
    /// <paramref name="progress"/> gets the number of accounts planned so far.
    /// </summary>
    Task<ChangePlan> PlanAsync(
        IDirectorySession session,
        QuarantinePlanRequest request,
        PlanningOptions? options,
        IProgress<int>? progress,
        CancellationToken cancellationToken);
}

/// <summary>
/// Default <see cref="IQuarantinePlanner"/>: the change planner computes the steps (disable and note in one modify, then the
/// move). A protected object is planned without the move (the protection is never removed), a privileged one gets a warning,
/// and an account the wizard never offers or an invalid target gets an error, so that nothing of it runs.
/// </summary>
public sealed class QuarantinePlanner : IQuarantinePlanner
{
    private readonly IChangePlanner _planner;

    public QuarantinePlanner(IChangePlanner planner)
    {
        ArgumentNullException.ThrowIfNull(planner);
        _planner = planner;
    }

    /// <inheritdoc />
    public async Task<ChangePlan> PlanAsync(
        IDirectorySession session,
        QuarantinePlanRequest request,
        PlanningOptions? options,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Accounts);
        ArgumentNullException.ThrowIfNull(request.QuarantineContainerDn);
        ArgumentNullException.ThrowIfNull(request.NoteText);

        var accounts = Distinct(request.Accounts);
        var targetError = await QuarantineTarget.IsAllowedAsync(session, request.QuarantineContainerDn, cancellationToken)
            .ConfigureAwait(false)
            ? null
            : new ValidationIssue(IssueSeverity.Error, QuarantineIssueCodes.QuarantineTargetInvalid,
                "The quarantine target must be an organizational unit or container of the domain, outside OU=Domain Controllers.");

        // One run for the objects that move and one for those that stay: a name collision is checked among the movers only.
        var movers = accounts.Where(a => a.Protection != QuarantineProtection.Protected).ToList();
        var stayers = accounts.Where(a => a.Protection == QuarantineProtection.Protected).ToList();
        BatchOperation[] stay =
        [
            new SetAccountEnabledOperation(false),
            new MarkQuarantineOperation(request.NoteText, request.Date, request.RecordOrigin),
        ];
        BatchOperation[] move = [.. stay, new MoveOperation(request.QuarantineContainerDn)];

        var moved = await PlanGroupAsync(session, request.Title, movers, move, options, progress, 0, cancellationToken)
            .ConfigureAwait(false);
        var kept = stayers.Count == 0
            ? null
            : await PlanGroupAsync(session, request.Title, stayers, stay, options, progress, movers.Count, cancellationToken)
                .ConfigureAwait(false);

        var planned = new Dictionary<string, ObjectPlan>(StringComparer.Ordinal);
        for (var i = 0; i < movers.Count; i++)
        {
            planned[DistinguishedName.KeyOf(movers[i].DistinguishedName)] = moved.Objects[i];
        }

        for (var i = 0; i < stayers.Count; i++)
        {
            planned[DistinguishedName.KeyOf(stayers[i].DistinguishedName)] = kept!.Objects[i];
        }

        return moved with
        {
            Objects = [.. accounts.Select(a => Annotate(planned[DistinguishedName.KeyOf(a.DistinguishedName)], a, session.Info, targetError))],
        };
    }

    private Task<ChangePlan> PlanGroupAsync(
        IDirectorySession session,
        string title,
        IReadOnlyList<QuarantineAccount> accounts,
        IReadOnlyList<BatchOperation> operations,
        PlanningOptions? options,
        IProgress<int>? progress,
        int before,
        CancellationToken cancellationToken)
    {
        var request = new BatchRequest([.. accounts.Select(a => a.DistinguishedName)], operations) { Title = title };
        return _planner.PlanAsync(
            session, request, options, progress is null ? null : new OffsetProgress(progress, before), cancellationToken);
    }

    private static List<QuarantineAccount> Distinct(IReadOnlyList<QuarantineAccount> accounts)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return [.. accounts.Where(a => seen.Add(DistinguishedName.KeyOf(a.DistinguishedName)))];
    }

    private static ObjectPlan Annotate(ObjectPlan plan, QuarantineAccount account, SessionInfo info, ValidationIssue? targetError)
    {
        var issues = new List<ValidationIssue>(plan.Issues);
        if (targetError is not null)
        {
            issues.Add(targetError);
        }

        if (QuarantineRules.ExclusionOf(account, info) != QuarantineExclusion.None)
        {
            issues.Add(new ValidationIssue(IssueSeverity.Error, QuarantineIssueCodes.QuarantineNeverOffered,
                "The account is never offered by the wizard (own account, critical system object, domain controller …)."));
        }

        if (account.Protection == QuarantineProtection.Protected)
        {
            issues.Add(new ValidationIssue(IssueSeverity.Warning, QuarantineIssueCodes.QuarantineStaysInPlace,
                "The object is protected from accidental deletion: it is disabled and noted, but not moved."));
        }

        if (account.IsPrivileged)
        {
            issues.Add(new ValidationIssue(IssueSeverity.Warning, QuarantineIssueCodes.QuarantinePrivileged,
                "The account is privileged (adminCount=1 or a member of a protected group)."));
        }

        return issues.Count == plan.Issues.Count ? plan : plan with { Issues = issues };
    }
}

/// <summary>The counts of a second planning run follow those of the first.</summary>
internal sealed class OffsetProgress(IProgress<int> progress, int before) : IProgress<int>
{
    public void Report(int value) => progress.Report(before + value);
}
