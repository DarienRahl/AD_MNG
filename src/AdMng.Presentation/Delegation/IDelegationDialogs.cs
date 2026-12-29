using AdMng.Presentation.Changes;

namespace AdMng.Presentation.Delegation;

/// <summary>
/// The windows of the delegation feature (docs/dev/p6-delegation.md 7 and 8), implemented by the App's dialog service of the
/// connection window (scoped) and found as <c>dialogs is IDelegationDialogs</c>. A host without it offers neither command and
/// no removal. May be called from any thread.
/// </summary>
public interface IDelegationDialogs
{
    /// <summary>
    /// The Delegate Control wizard of the OU or domain at <paramref name="containerDn"/> (modal). True when something was
    /// written to the directory.
    /// </summary>
    Task<bool> ShowDelegateControlAsync(string containerDn);

    /// <summary>
    /// The delegation review (modeless, one per connection window), with <paramref name="containerDn"/> preset as its root
    /// (null: the domain).
    /// </summary>
    Task ShowDelegationReviewAsync(string? containerDn);

    /// <summary>The change plan preview of a removal (modal). True when something was written to the directory.</summary>
    Task<bool> ShowPlanPreviewAsync(ChangePlanPreviewViewModel preview);
}
