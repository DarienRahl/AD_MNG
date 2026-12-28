using AdMng.Presentation.Changes;

namespace AdMng.App.Services;

/// <summary>
/// The preview of a PowerShell window's pending change plan (track R, stage R2a; docs/dev/r2-powershell-writes.md 6) is the change
/// plan preview of the Group Policy windows (<c>ShowPlanPreviewAsync</c>): modal, over the window the operator works in - the
/// PowerShell window after its <i>Preview</i> button or <c>Invoke-AdmPlan</c>. Its Execute is no default button there.
/// </summary>
public sealed partial class DialogService : IPendingPlanDialogs;
