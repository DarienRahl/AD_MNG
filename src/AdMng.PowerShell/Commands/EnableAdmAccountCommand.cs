using System.Management.Automation;
using AdMng.Core.Batch;

namespace AdMng.PowerShell.Commands;

/// <summary><c>Enable-AdmAccount</c>: adds "enable the account" to the pending plan. Nothing is written to AD.</summary>
[Cmdlet(VerbsLifecycle.Enable, "AdmAccount", SupportsShouldProcess = true)]
[OutputType(typeof(PSObject))]
public sealed class EnableAdmAccountCommand : AdmIdentityPlanCmdlet
{
    private protected override IReadOnlyList<BatchOperation> Operations { get; } = [new SetAccountEnabledOperation(true)];
}
