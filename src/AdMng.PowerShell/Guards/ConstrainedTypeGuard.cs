using System.Collections;
using System.Management.Automation;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace AdMng.PowerShell.Guards;

/// <summary>
/// Takes the types that can write to Active Directory past the change plan off the engine's list of core types, the types whose
/// methods and properties a script may use in ConstrainedLanguage (CLAUDE.md rule 5; docs/dev/r2-powershell-writes.md, "as
/// built"). On Windows the engine counts <c>DirectoryEntry</c> (<c>[adsi]</c>), <c>DirectorySearcher</c>, the WMI classes
/// (<c>[wmi]</c>, <c>[wmiclass]</c>, <c>[wmisearcher]</c>) and <c>CimSession</c> as core types: a script of the default mode
/// could change objects of the directory with <c>SetInfo()</c> or through WMI's LDAP provider, with the operator's Windows
/// identity - no preview, no audit, no plan. Afterwards such an object can still be made (the engine converts a text to it
/// without asking), but none of its methods can be called and none of its properties set. The trusted mode
/// (FullLanguage) does not look at the list. It is one list per process; it is restricted once, before the first runspace of
/// the window is made, so that no member access was compiled against the wider one. When the engine has no such list any more
/// (a new version), no session starts: a test fails first.
/// </summary>
internal static class ConstrainedTypeGuard
{
    /// <summary>The full names of the types that are not core types in the window.</summary>
    internal static IReadOnlyList<string> TypeNames { get; } =
    [
        "System.DirectoryServices.DirectoryEntry",
        "System.DirectoryServices.DirectorySearcher",
        "System.Management.ManagementClass",
        "System.Management.ManagementObject",
        "System.Management.ManagementObjectSearcher",
        "Microsoft.Management.Infrastructure.CimSession",
    ];

    private static readonly Lazy<bool> Restricted = new(Restrict, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Restricts the list, once per process.</summary>
    /// <exception cref="InvalidOperationException">The engine has no list of core types.</exception>
    public static void Apply() => _ = Restricted.Value;

    /// <summary>The engine's list: the types (keys) that are core types.</summary>
    internal static IDictionary CoreTypes()
    {
        var items = typeof(PSObject).Assembly.GetType("System.Management.Automation.CoreTypes", throwOnError: false)
            ?.GetField("Items", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
            ?.GetValue(null);
        return items?.GetType().GetProperty("Value")?.GetValue(items) as IDictionary
            ?? throw new InvalidOperationException("The PowerShell engine has no list of core types to restrict: the window does not start.");
    }

    private static bool Restrict()
    {
        // The engine makes the type accelerators ([adsi], [wmiclass], [cimsession]) from the same list, once: before it loses the
        // types, so that the trusted mode still knows their names.
        var accelerators = typeof(PSObject).Assembly.GetType("System.Management.Automation.TypeAccelerators", throwOnError: true)!;
        RuntimeHelpers.RunClassConstructor(accelerators.TypeHandle);

        var types = CoreTypes();
        foreach (var type in types.Keys.Cast<Type>().Where(type => TypeNames.Contains(type.FullName)).ToArray())
        {
            types.Remove(type);
        }

        return true;
    }
}
