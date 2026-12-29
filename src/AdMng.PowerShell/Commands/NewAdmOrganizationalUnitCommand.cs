using System.Management.Automation;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Model;
using AdMng.PowerShell.Reading;

namespace AdMng.PowerShell.Commands;

/// <summary>
/// <c>New-AdmOrganizationalUnit</c>: adds a new organizational unit to the pending plan. The new OU is not protected from
/// accidental deletion (a warning says so); asking for protection is refused. Nothing is written to AD.
/// </summary>
[Cmdlet(VerbsCommon.New, "AdmOrganizationalUnit", SupportsShouldProcess = true)]
[OutputType(typeof(PSObject))]
public sealed class NewAdmOrganizationalUnitCommand : AdmNewPlanCmdlet
{
    private static readonly ObjectKind[] ManagerKinds = [ObjectKind.User, ObjectKind.InetOrgPerson, ObjectKind.Contact, ObjectKind.Group];

    /// <summary>The manager of the OU (<c>managedBy</c>): a user, contact or group.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    public string? ManagedBy { get; set; }

    /// <summary>Protection from accidental deletion: <c>$true</c> is refused; <c>$false</c> says that the warning is not needed.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    [AdmYesNoCell]
    public bool? ProtectedFromAccidentalDeletion { get; set; }

    private protected override ObjectKind Kind => ObjectKind.OrganizationalUnit;

    private protected override string RdnType => "OU";

    private protected override bool Collect(IAdmWindowContext context, NewValues values)
    {
        if (ProtectedFromAccidentalDeletion == true)
        {
            Refuse(Text(AdmText.Keys.PlanOuProtectRefused), Name);
            return false;
        }

        if (!TryResolveManager(context, ManagedBy, ManagerKinds, AdmText.Keys.PlanNewManagedByKind, out var manager))
        {
            return false;
        }

        values.Add(Attr.ManagedBy, manager);
        if (ProtectedFromAccidentalDeletion is null)
        {
            WriteWarning(Text(AdmText.Keys.PlanOuNotProtected, Name));
        }

        return true;
    }
}
