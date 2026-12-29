using System.Management.Automation;
using AdMng.Core.Batch;

namespace AdMng.PowerShell.Commands;

/// <summary><c>Add-AdmGroupMember</c>: adds to the pending plan that the members join the group. Nothing is written to AD.</summary>
[Cmdlet(VerbsCommon.Add, "AdmGroupMember", SupportsShouldProcess = true)]
[OutputType(typeof(PSObject))]
public sealed class AddAdmGroupMemberCommand : AdmGroupMemberPlanCmdlet
{
    private protected override BatchOperation Operation(string groupDn) => new AddToGroupsOperation([groupDn]);
}
