using System.Management.Automation;
using AdMng.Core.Batch;
using AdMng.Core.Ldap;
using AdMng.PowerShell.Completion;
using AdMng.PowerShell.Reading;

namespace AdMng.PowerShell.Commands;

/// <summary><c>Move-AdmObject</c>: adds to the pending plan that the objects move into another container. Nothing is written to AD.</summary>
[Cmdlet(VerbsCommon.Move, "AdmObject", SupportsShouldProcess = true)]
[OutputType(typeof(PSObject))]
public sealed class MoveAdmObjectCommand : AdmIdentityPlanCmdlet
{
    private IReadOnlyList<BatchOperation> _operations = [];

    /// <summary>The target container: the DN of an OU, a container or the domain.</summary>
    [Parameter(Mandatory = true, Position = 1)]
    [ArgumentCompleter(typeof(AdmContainerCompleter))]
    public string TargetPath { get; set; } = string.Empty;

    private protected override IReadOnlyList<BatchOperation> Operations => _operations;

    protected override void BeginProcessing()
    {
        base.BeginProcessing();
        if (!DistinguishedName.TryParse(TargetPath, out var target) || target.IsRoot)
        {
            ThrowTerminatingError(AdmErrors.InvalidArgument(Text(AdmText.Keys.PlanTargetInvalid, TargetPath), "AdmInvalidTargetPath", TargetPath));
        }

        _operations = [new MoveOperation(TargetPath)];
    }
}
