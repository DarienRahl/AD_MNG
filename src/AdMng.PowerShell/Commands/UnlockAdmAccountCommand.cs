using System.Management.Automation;
using AdMng.Core.Batch;

namespace AdMng.PowerShell.Commands;

/// <summary><c>Unlock-AdmAccount</c>: adds "unlock the account" to the pending plan (nothing for an account that is not locked). Nothing is written to AD.</summary>
[Cmdlet(VerbsCommon.Unlock, "AdmAccount", SupportsShouldProcess = true)]
[OutputType(typeof(PSObject))]
public sealed class UnlockAdmAccountCommand : AdmIdentityPlanCmdlet
{
    private protected override IReadOnlyList<BatchOperation> Operations { get; } = [new UnlockAccountOperation()];
}
