using System.Management.Automation;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Model;
using AdMng.PowerShell.Reading;

namespace AdMng.PowerShell.Commands;

/// <summary>
/// <c>New-AdmOrganizationalUnit</c>: adds a new organizational unit to the pending plan. Like <c>New-ADOrganizationalUnit</c>
/// it protects the unit from accidental deletion unless <c>-ProtectedFromAccidentalDeletion $false</c> is given; the plan
/// then also changes the parent container. Nothing is written to AD.
/// </summary>
[Cmdlet(VerbsCommon.New, "AdmOrganizationalUnit", SupportsShouldProcess = true)]
[OutputType(typeof(PSObject))]
public sealed class NewAdmOrganizationalUnitCommand : AdmNewPlanCmdlet
{
    private static readonly ObjectKind[] ManagerKinds = [ObjectKind.User, ObjectKind.InetOrgPerson, ObjectKind.Contact, ObjectKind.Group];

    /// <summary>The manager of the OU (<c>managedBy</c>): a user, contact or group.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    public string? ManagedBy { get; set; }

    /// <summary>Protection from accidental deletion: <c>$true</c> unless <c>$false</c> is given (an empty CSV cell is not given).</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    [AdmYesNoCell]
    public bool? ProtectedFromAccidentalDeletion { get; set; }

    private protected override ObjectKind Kind => ObjectKind.OrganizationalUnit;

    private protected override string RdnType => "OU";

    private protected override bool ProtectFromDeletion => ProtectedFromAccidentalDeletion != false;

    private protected override bool Collect(IAdmWindowContext context, NewValues values)
    {
        if (!TryResolveManager(context, ManagedBy, ManagerKinds, AdmText.Keys.PlanNewManagedByKind, out var manager))
        {
            return false;
        }

        values.Add(Attr.ManagedBy, manager);
        return true;
    }

    private protected override string? RefusalHint(ObjectPlan plan) =>
        ProtectFromDeletion && plan.Issues.Any(i => i.Code is IssueCodes.ParentSecurityNotReadable or IssueCodes.ParentSecurityNotWritable)
            ? Text(AdmText.Keys.PlanOuUnprotectedHint)
            : null;
}
