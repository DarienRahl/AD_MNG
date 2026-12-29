using System.Management.Automation;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.PowerShell.Planning;
using AdMng.PowerShell.Reading;

namespace AdMng.PowerShell.Commands;

/// <summary>
/// <c>Show-AdmPlan</c>: the rows of the whole pending plan with values read now, warnings and errors included. It changes
/// neither the plan nor AD.
/// </summary>
[Cmdlet(VerbsCommon.Show, "AdmPlan")]
[OutputType(typeof(PSObject))]
public sealed class ShowAdmPlanCommand : AdmPlanCmdlet
{
    protected override void ProcessRecord()
    {
        var context = RequireContext();
        var host = RequirePlanHost();
        var changes = host.Changes.Snapshot();
        if (changes.Count == 0)
        {
            WriteWarning(Text(AdmText.Keys.PlanEmpty));
            return;
        }

        ChangePlan plan;
        try
        {
            plan = Wait(host.PlanAsync(changes, StopToken));
        }
        catch (DirectoryException error)
        {
            if (StopToken.IsCancellationRequested)
            {
                throw new PipelineStoppedException();
            }

            WriteError(AdmErrors.FromDirectory(UiCulture, error, null));
            return;
        }

        var operations = changes.ToDictionary(c => c.Target.ObjectGuid, c => c.Operations);
        foreach (var obj in plan.Objects)
        {
            // A parent container that is only there for the entry which protects a new object is no entry of the pending plan.
            var objectOperations = obj.ObjectGuid is { } guid && operations.TryGetValue(guid, out var found) ? found : [];
            foreach (var row in AdmPlanRows.Of(obj, objectOperations, context.Reader.Schema, UiCulture, host.Describe))
            {
                WriteObject(row);
            }
        }
    }
}
