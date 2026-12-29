using System.Management.Automation;
using AdMng.PowerShell.Reading;

namespace AdMng.PowerShell.Commands;

/// <summary>
/// <c>Invoke-AdmPlan</c>: asks the window to open the preview of the pending plan. It executes nothing: the operator does, in the
/// preview.
/// </summary>
[Cmdlet(VerbsLifecycle.Invoke, "AdmPlan")]
public sealed class InvokeAdmPlanCommand : AdmPlanCmdlet
{
    protected override void ProcessRecord()
    {
        var host = RequirePlanHost();
        if (host.Changes.Count == 0)
        {
            WriteWarning(Text(AdmText.Keys.PlanEmpty));
            return;
        }

        if (!host.RequestPreview())
        {
            WriteError(PlanError("AdmPlanNoPreview", ErrorCategory.InvalidOperation, null, Text(AdmText.Keys.PlanPreviewUnavailable)));
        }
    }
}
