using System.Management.Automation;
using AdMng.PowerShell.Reading;

namespace AdMng.PowerShell.Commands;

/// <summary><c>Clear-AdmPlan</c>: empties the pending plan. Nothing is written to AD.</summary>
[Cmdlet(VerbsCommon.Clear, "AdmPlan", SupportsShouldProcess = true)]
public sealed class ClearAdmPlanCommand : AdmPlanCmdlet
{
    protected override void ProcessRecord()
    {
        var host = RequirePlanHost();
        var count = host.Changes.Count;
        if (count > 0 && ShouldProcess(AdmText.Plural(UiCulture, AdmText.Keys.PlanClearTarget, count), Text(AdmText.Keys.PlanClearAction)))
        {
            host.Changes.Clear();
        }
    }
}
