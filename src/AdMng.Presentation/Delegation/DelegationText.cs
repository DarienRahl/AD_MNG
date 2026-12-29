using AdMng.Core.Delegation;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Core.Security;
using AdMng.Core.SecurityView;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.Delegation;

/// <summary>
/// The localized texts of the delegation windows (docs/dev/p6-delegation.md 7): the tasks, the classes of entries, why a row
/// cannot be removed, and the names of the classes and attributes the tasks write (fixed GUIDs of the base schema, so no read
/// is needed for them).
/// </summary>
internal static class DelegationText
{
    /// <summary>The classes the seven tasks name.</summary>
    private static readonly Dictionary<Guid, ObjectKind> Classes = new()
    {
        [SchemaIds.User] = ObjectKind.User,
        [SchemaIds.Group] = ObjectKind.Group,
        [SchemaIds.Computer] = ObjectKind.Computer,
    };

    /// <summary>The attributes the seven tasks name.</summary>
    private static readonly Dictionary<Guid, string> Attributes = new()
    {
        [SchemaIds.Member] = "member",
        [SchemaIds.PwdLastSet] = "pwdLastSet",
        [SchemaIds.GpLink] = "gPLink",
        [SchemaIds.GpOptions] = "gPOptions",
    };

    /// <summary>The object type is one of the classes or attributes of the tasks.</summary>
    public static bool IsTaskType(Guid type) => Classes.ContainsKey(type) || Attributes.ContainsKey(type);

    /// <summary>The quoted name of a class of the tasks, else null.</summary>
    public static string? ClassName(ILocalizer localizer, Guid type) =>
        Classes.TryGetValue(type, out var kind) ? localizer.Format(L.SecurityView.Quoted, localizer.ObjectKindName(kind)) : null;

    /// <summary>The quoted name of an attribute of the tasks (<c>“Members (member)”</c>), else null.</summary>
    public static string? AttributeName(ILocalizer localizer, Guid type, ISchemaCatalog? schema)
    {
        if (!Attributes.TryGetValue(type, out var ldapName))
        {
            return null;
        }

        var display = localizer.AttributeName(ldapName, schema);
        var label = string.Equals(display, ldapName, StringComparison.Ordinal) ? ldapName : $"{display} ({ldapName})";
        return localizer.Format(L.SecurityView.Quoted, label);
    }

    public static string TaskName(ILocalizer localizer, DelegationTask task) => localizer[task switch
    {
        DelegationTask.ManageUsers => L.Delegation.TaskManageUsers,
        DelegationTask.ResetPasswords => L.Delegation.TaskResetPasswords,
        DelegationTask.ReadUsers => L.Delegation.TaskReadUsers,
        DelegationTask.ManageGroups => L.Delegation.TaskManageGroups,
        DelegationTask.ModifyMembership => L.Delegation.TaskModifyMembership,
        DelegationTask.JoinComputers => L.Delegation.TaskJoinComputers,
        DelegationTask.LinkPolicies => L.Delegation.TaskLinkPolicies,
        _ => throw new ArgumentOutOfRangeException(nameof(task), task, "Unknown task."),
    }];

    public static string Class(ILocalizer localizer, DelegationEntryClass entryClass) => localizer[entryClass switch
    {
        DelegationEntryClass.Delegation => L.Delegation.ClassDelegation,
        DelegationEntryClass.InheritedFromAbove => L.Delegation.ClassInheritedFromAbove,
        DelegationEntryClass.ManagedSetting => L.Delegation.ClassManagedSetting,
        DelegationEntryClass.SchemaDefault => L.Delegation.ClassSchemaDefault,
        DelegationEntryClass.Provisioning => L.Delegation.ClassProvisioning,
        DelegationEntryClass.BuiltInTrustee => L.Delegation.ClassBuiltInTrustee,
        _ => throw new ArgumentOutOfRangeException(nameof(entryClass), entryClass, "Unknown class."),
    }];

    /// <summary>Why the planner does not remove the entry of a row; empty for a removable one.</summary>
    public static string Blocked(ILocalizer localizer, DelegationEntry entry)
    {
        if (entry.Removable)
        {
            return string.Empty;
        }

        if (entry.IsOwner)
        {
            return localizer[L.Delegation.BlockedOwner];
        }

        if (entry.ObjectKind == ObjectKind.GroupPolicyContainer && entry.Class == DelegationEntryClass.Delegation)
        {
            return localizer[L.Delegation.BlockedGroupPolicy];
        }

        return localizer[entry.Class switch
        {
            DelegationEntryClass.InheritedFromAbove => L.Delegation.BlockedInherited,
            DelegationEntryClass.ManagedSetting => L.Delegation.BlockedSetting,
            DelegationEntryClass.SchemaDefault or DelegationEntryClass.Provisioning or DelegationEntryClass.BuiltInTrustee => L.Delegation.BlockedDefault,
            _ => L.Delegation.BlockedUnsupported,
        }];
    }

    /// <summary>What an entry of a task applies to, with the classes the tasks name (no schema read).</summary>
    public static string AppliesTo(ILocalizer localizer, AceSpec ace)
    {
        var scope = PermissionScope.Of(ace.Flags, ace.InheritedObjectType);
        var className = scope.ClassType is { } type ? ClassName(localizer, type) ?? type.ToString("D") : null;
        var key = (scope.ThisObject, scope.Descendants) switch
        {
            (true, PermissionDescendants.None) => L.SecurityView.ScopeThis,
            (true, PermissionDescendants.All) => className is null ? L.SecurityView.ScopeThisAndAll : L.SecurityView.ScopeThisAndAllOf,
            (false, PermissionDescendants.All) => className is null ? L.SecurityView.ScopeAll : L.SecurityView.ScopeAllOf,
            (true, PermissionDescendants.Children) => className is null ? L.SecurityView.ScopeThisAndChildren : L.SecurityView.ScopeThisAndChildrenOf,
            (false, PermissionDescendants.Children) => className is null ? L.SecurityView.ScopeChildren : L.SecurityView.ScopeChildrenOf,
            _ => L.SecurityView.ScopeNothing,
        };
        return className is null ? localizer[key] : localizer.Format(key, className);
    }
}
