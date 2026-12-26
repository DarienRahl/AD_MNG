namespace AdMng.Presentation.Changes;

/// <summary>
/// The window of the pending change plan of a PowerShell window (track R, stage R2; docs/dev/r2-powershell-writes.md 6):
/// implemented by the App's dialog service of the connection window (scoped), owned by the PowerShell window. A host
/// registers none until it has that window: the engine then gets no write command at all.
/// </summary>
public interface IPendingPlanDialogs
{
    /// <summary>
    /// The change plan preview of the whole pending plan (modal). It completes when the window closed; true when something
    /// was written to the directory. May be called from any thread; the window disposes <paramref name="preview"/> when it
    /// closes (the caller disposes it again, which is safe).
    /// </summary>
    Task<bool> ShowPlanPreviewAsync(ChangePlanPreviewViewModel preview);
}
