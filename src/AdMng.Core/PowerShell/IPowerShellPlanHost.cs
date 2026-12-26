using AdMng.Core.Batch;
using AdMng.Core.Batch.Pending;

namespace AdMng.Core.PowerShell;

/// <summary>
/// All that the PowerShell engine knows of the window's pending change plan (docs/dev/r2-powershell-writes.md 5.1): the set the
/// commands fill, planning some of its entries on the window's session, the localized text of an issue and the request to open
/// the preview. The engine never gets the session, so no command can write (CLAUDE.md rules 4 and 5).
/// </summary>
/// <remarks>
/// The engine calls it on the pipeline thread of the window (never the UI thread) and waits for <see cref="PlanAsync"/> there, so
/// an implementation must not wait for the UI thread.
/// </remarks>
public interface IPowerShellPlanHost
{
    /// <summary>The window's pending plan.</summary>
    PendingChangeSet Changes { get; }

    /// <summary>
    /// Plans <paramref name="changes"/> with fresh values on the window's session and DC (<see cref="IPendingPlanComposer"/>).
    /// It only reads.
    /// </summary>
    Task<ChangePlan> PlanAsync(IReadOnlyList<PendingChange> changes, CancellationToken cancellationToken);

    /// <summary>The localized text of an issue of a plan, in the language of the window.</summary>
    string Describe(ValidationIssue issue);

    /// <summary>
    /// Asks the window to open the preview of the whole pending plan, and returns at once. False when there is nothing to show
    /// or nowhere to show it. Nothing runs before the operator presses Execute in the preview.
    /// </summary>
    bool RequestPreview();
}
