using System.Management.Automation;
using AdMng.Core.Batch;

namespace AdMng.PowerShell.Commands;

/// <summary><c>Remove-AdmGroupMember</c>: adds to the pending plan that the members leave the group. Nothing is written to AD.</summary>
[Cmdlet(VerbsCommon.Remove, "AdmGroupMember", SupportsShouldProcess = true)]
[OutputType(typeof(PSObject))]
public sealed class RemoveAdmGroupMemberCommand : AdmGroupMemberPlanCmdlet
{
    private protected override BatchOperation Operation(string groupDn) => new RemoveFromGroupsOperation([groupDn]);
}
