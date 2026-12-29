using System.Management.Automation;
using AdMng.Core.Model;

namespace AdMng.PowerShell.Commands;

/// <summary><c>New-AdmContact</c>: adds a new contact to the pending plan. Nothing is written to AD.</summary>
[Cmdlet(VerbsCommon.New, "AdmContact", SupportsShouldProcess = true)]
[OutputType(typeof(PSObject))]
public sealed class NewAdmContactCommand : AdmNewPersonPlanCmdlet
{
    private protected override ObjectKind Kind => ObjectKind.Contact;
}
