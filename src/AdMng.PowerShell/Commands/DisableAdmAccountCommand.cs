using System.Management.Automation;
using AdMng.Core.Batch;

namespace AdMng.PowerShell.Commands;

/// <summary><c>Disable-AdmAccount</c>: adds "disable the account" to the pending plan. Nothing is written to AD.</summary>
[Cmdlet(VerbsLifecycle.Disable, "AdmAccount", SupportsShouldProcess = true)]
[OutputType(typeof(PSObject))]
public sealed class DisableAdmAccountCommand : AdmIdentityPlanCmdlet
{
    private protected override IReadOnlyList<BatchOperation> Operations { get; } = [new SetAccountEnabledOperation(false)];
}
