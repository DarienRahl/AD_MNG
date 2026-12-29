using System.Globalization;
using System.Management.Automation;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Model;
using AdMng.PowerShell.Reading;

namespace AdMng.PowerShell.Commands;

/// <summary><c>New-AdmGroup</c>: adds a new group to the pending plan. Nothing is written to AD.</summary>
[Cmdlet(VerbsCommon.New, "AdmGroup", SupportsShouldProcess = true)]
[OutputType(typeof(PSObject))]
public sealed class NewAdmGroupCommand : AdmNewPlanCmdlet
{
    private static readonly ObjectKind[] ManagerKinds = [ObjectKind.User, ObjectKind.InetOrgPerson, ObjectKind.Contact, ObjectKind.Group];

    /// <summary>DomainLocal, Global or Universal.</summary>
    [Parameter(Mandatory = true, Position = 1, ValueFromPipelineByPropertyName = true)]
    public AdmGroupScope GroupScope { get; set; }

    /// <summary>Security (the default) or Distribution.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    [AdmGroupCategoryCell]
    public AdmGroupCategory GroupCategory { get; set; } = AdmGroupCategory.Security;

    /// <summary>The name for programs before Windows 2000 (<c>sAMAccountName</c>); the name when not given.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    public string? SamAccountName { get; set; }

    /// <summary>The manager of the group (<c>managedBy</c>): a user, contact or group.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    public string? ManagedBy { get; set; }

    private protected override ObjectKind Kind => ObjectKind.Group;

    private protected override bool Collect(IAdmWindowContext context, NewValues values)
    {
        values.Add(Attr.SamAccountName, string.IsNullOrEmpty(SamAccountName) ? Name : SamAccountName);
        var scope = GroupScope switch
        {
            AdmGroupScope.DomainLocal => Core.ActiveDirectory.GroupScope.DomainLocal,
            AdmGroupScope.Universal => Core.ActiveDirectory.GroupScope.Universal,
            _ => Core.ActiveDirectory.GroupScope.Global,
        };
        var groupType = GroupTypes.Compose(scope, GroupCategory == AdmGroupCategory.Security);
        values.Add(Attr.GroupType, groupType.ToString(CultureInfo.InvariantCulture));
        if (!TryResolveManager(context, ManagedBy, ManagerKinds, AdmText.Keys.PlanNewManagedByKind, out var manager))
        {
            return false;
        }

        values.Add(Attr.ManagedBy, manager);
        return true;
    }
}
