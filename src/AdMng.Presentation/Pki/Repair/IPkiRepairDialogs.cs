using AdMng.Presentation.Changes;

namespace AdMng.Presentation.Pki.Repair;

/// <summary>
/// The windows of the AD CS repairs (docs/dev/p3-pki-remediation.md 5), implemented by the App's dialog service of the
/// connection window (scoped) and found as <c>Ui.Dialogs is IPkiRepairDialogs</c>, owned by the window the operator works in.
/// A host without it offers no repair. May be called from any thread.
/// </summary>
public interface IPkiRepairDialogs
{
    /// <summary>
    /// The repair dialog of one finding (modal). It completes when the window closed; true when a plan was prepared
    /// (<see cref="PkiRepairViewModel.Plan"/>). The window disposes <paramref name="dialog"/> when it closes (the caller
    /// disposes it again, which is safe).
    /// </summary>
    Task<bool> ShowRepairAsync(PkiRepairViewModel dialog);

    /// <summary>The change plan preview of the repair (modal). True when something was written to the directory.</summary>
    Task<bool> ShowPlanPreviewAsync(ChangePlanPreviewViewModel preview);
}
