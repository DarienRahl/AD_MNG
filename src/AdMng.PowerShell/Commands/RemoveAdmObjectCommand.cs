using System.Management.Automation;
using AdMng.Core.Batch;

namespace AdMng.PowerShell.Commands;

/// <summary>
/// <c>Remove-AdmObject</c>: adds to the pending plan that the objects are deleted (<c>-Recursive</c>: with what they hold).
/// Nothing is written to AD.
/// </summary>
[Cmdlet(VerbsCommon.Remove, "AdmObject", SupportsShouldProcess = true)]
[OutputType(typeof(PSObject))]
public sealed class RemoveAdmObjectCommand : AdmIdentityPlanCmdlet
{
    private IReadOnlyList<BatchOperation> _operations = [];

    /// <summary>Delete the objects inside a container with it.</summary>
    [Parameter]
    public SwitchParameter Recursive { get; set; }

    private protected override IReadOnlyList<BatchOperation> Operations => _operations;

    protected override void BeginProcessing()
    {
        base.BeginProcessing();
        _operations = [new DeleteOperation(Recursive.IsPresent)];
    }
}
