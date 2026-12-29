using System.Management.Automation.Runspaces;

namespace AdMng.PowerShell.Commands;

/// <summary>
/// The catalogs of Sternik AD's commands (docs/dev/r1-powershell-window.md 4.5, 4.8; R2a: docs/dev/r2-powershell-writes.md 4;
/// R2b: docs/dev/r2b-powershell-create.md 3):
/// name and class. Every session registers <see cref="Catalog"/>; only a session whose window has a pending plan
/// (<see cref="PowerShellSessionOptions.PlanHost"/>) registers <see cref="PlanCatalog"/> too. Tests compare both lists with the
/// expected ones, with the assembly's <c>[Cmdlet]</c> types and with live sessions; <see cref="Catalog"/> may not hold a write
/// verb (D9), and no command of either list writes to the directory.
/// </summary>
public static class AdmCommands
{
    /// <summary>Command name and its class, in the order they are registered.</summary>
    public static IReadOnlyList<(string Name, Type Type)> Catalog { get; } =
    [
        ("Get-AdmVersion", typeof(GetAdmVersionCommand)),
        ("Get-AdmObject", typeof(GetAdmObjectCommand)),
        ("Get-AdmUser", typeof(GetAdmUserCommand)),
        ("Get-AdmGroup", typeof(GetAdmGroupCommand)),
        ("Get-AdmComputer", typeof(GetAdmComputerCommand)),
        ("Get-AdmGroupMember", typeof(GetAdmGroupMemberCommand)),
        ("Search-AdmObject", typeof(SearchAdmObjectCommand)),
        ("Out-AdmGrid", typeof(OutAdmGridCommand)),
        ("Open-AdmObject", typeof(OpenAdmObjectCommand)),
        ("Export-AdmList", typeof(ExportAdmListCommand)),
    ];

    /// <summary>
    /// The commands that fill the window's pending plan (R2a, R2b): they add operations to it or show and empty it; they never write to
    /// the directory, and <c>Invoke-AdmPlan</c> only opens the preview. Registered only in a session with a plan host.
    /// </summary>
    public static IReadOnlyList<(string Name, Type Type)> PlanCatalog { get; } =
    [
        ("Set-AdmObject", typeof(SetAdmObjectCommand)),
        ("Enable-AdmAccount", typeof(EnableAdmAccountCommand)),
        ("Disable-AdmAccount", typeof(DisableAdmAccountCommand)),
        ("Unlock-AdmAccount", typeof(UnlockAdmAccountCommand)),
        ("Add-AdmGroupMember", typeof(AddAdmGroupMemberCommand)),
        ("Remove-AdmGroupMember", typeof(RemoveAdmGroupMemberCommand)),
        ("Move-AdmObject", typeof(MoveAdmObjectCommand)),
        ("Rename-AdmObject", typeof(RenameAdmObjectCommand)),
        ("Remove-AdmObject", typeof(RemoveAdmObjectCommand)),
        ("New-AdmUser", typeof(NewAdmUserCommand)),
        ("New-AdmGroup", typeof(NewAdmGroupCommand)),
        ("New-AdmOrganizationalUnit", typeof(NewAdmOrganizationalUnitCommand)),
        ("New-AdmContact", typeof(NewAdmContactCommand)),
        ("Set-AdmAccountPassword", typeof(SetAdmAccountPasswordCommand)),
        ("Show-AdmPlan", typeof(ShowAdmPlanCommand)),
        ("Clear-AdmPlan", typeof(ClearAdmPlanCommand)),
        ("Invoke-AdmPlan", typeof(InvokeAdmPlanCommand)),
    ];

    /// <summary>The MAML help file of the commands (English), beside the assembly.</summary>
    public const string HelpFileName = "AdMng.PowerShell.dll-Help.xml";

    /// <summary>The names of the commands of <see cref="Catalog"/>.</summary>
    public static IReadOnlyList<string> Names { get; } = [.. Catalog.Select(entry => entry.Name)];

    /// <summary>The names of the commands of <see cref="PlanCatalog"/>.</summary>
    public static IReadOnlyList<string> PlanNames { get; } = [.. PlanCatalog.Select(entry => entry.Name)];

    /// <summary>The session state entries of the catalog.</summary>
    internal static IEnumerable<SessionStateCommandEntry> Entries() => Entries(Catalog);

    /// <summary>The session state entries of the plan commands.</summary>
    internal static IEnumerable<SessionStateCommandEntry> PlanEntries() => Entries(PlanCatalog);

    private static IEnumerable<SessionStateCommandEntry> Entries(IReadOnlyList<(string Name, Type Type)> catalog)
    {
        var help = HelpFilePath();
        return catalog.Select(entry => new SessionStateCmdletEntry(entry.Name, entry.Type, help));
    }

    /// <summary>
    /// The help file beside the program (<see cref="AppContext.BaseDirectory"/>: the folder of the test or of <c>AdMng.exe</c>, where the
    /// build and the publish put it), or null when there is none. Not <c>Assembly.Location</c>: it is empty in a single-file app.
    /// </summary>
    private static string? HelpFilePath()
    {
        var path = Path.Combine(AppContext.BaseDirectory, HelpFileName);
        return File.Exists(path) ? path : null;
    }
}
