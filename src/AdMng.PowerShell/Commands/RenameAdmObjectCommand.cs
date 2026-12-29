using System.Management.Automation;
using AdMng.Core.Batch;
using AdMng.Core.Model;
using AdMng.Core.Templates;
using AdMng.PowerShell.Reading;

namespace AdMng.PowerShell.Commands;

/// <summary>
/// <c>Rename-AdmObject</c>: adds to the pending plan a new name (the RDN value; the display name is left as it is, like
/// <c>Rename-ADObject</c>) for one object. Nothing is written to AD.
/// </summary>
[Cmdlet(VerbsCommon.Rename, "AdmObject", SupportsShouldProcess = true)]
[OutputType(typeof(PSObject))]
public sealed class RenameAdmObjectCommand : AdmPlanCmdlet
{
    private int _objects;

    /// <summary>A distinguished name, an <c>objectGUID</c>, a SID or an account name.</summary>
    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    [Alias("DistinguishedName")]
    public string Identity { get; set; } = string.Empty;

    /// <summary>The new name.</summary>
    [Parameter(Mandatory = true, Position = 1)]
    [AllowEmptyString]
    public string NewName { get; set; } = string.Empty;

    protected override void BeginProcessing()
    {
        base.BeginProcessing();
        if (string.IsNullOrWhiteSpace(NewName))
        {
            ThrowTerminatingError(AdmErrors.InvalidArgument(Text(AdmText.Keys.PlanNameEmpty), "AdmPlanEmptyName", NewName));
        }
    }

    protected override void ProcessRecord()
    {
        if (++_objects > 1)
        {
            // One name is for one object: nothing is added.
            ThrowTerminatingError(PlanError("AdmPlanRenameOne", ErrorCategory.InvalidOperation, Identity, Text(AdmText.Keys.PlanRenameOne)));
        }

        CountInput();
        if (ResolveTarget(RequireContext(), Identity, ObjectKind.Unknown) is { } target)
        {
            // RenameOperation renders a template: the braces of a name stay braces.
            Choose(target, [new RenameOperation(TemplateLiteral.Escape(NewName))]);
        }
    }
}
