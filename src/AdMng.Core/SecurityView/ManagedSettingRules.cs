using AdMng.Core.Model;
using AdMng.Core.Security;

namespace AdMng.Core.SecurityView;

/// <summary>The settings the program manages that an entry can be a part of (docs/dev/p5-acl.md).</summary>
public enum ManagedSetting
{
    /// <summary>Protection from accidental deletion: a deny of Delete or Delete subtree for Everyone on the object.</summary>
    ProtectFromDeletion,

    /// <summary>The parent side of the protection: a deny of Delete all child objects for Everyone on a container.</summary>
    ProtectChildren,

    /// <summary>User cannot change password: a deny of the password change for Everyone or SELF.</summary>
    CannotChangePassword,

    /// <summary>Manager can update the membership list: an allow of write <c>member</c> for the group's manager.</summary>
    ManagerCanUpdateMembership,
}

/// <summary>
/// Which entries belong to a managed setting (docs/dev/p5-security-view.md section 3), pure and on top of
/// <see cref="PermissionOptionRules"/>. Only explicit allow and deny entries that apply to the object itself are marked;
/// whether a setting is on, partial or off is what <see cref="PermissionOptionReader"/> says, not the marks.
/// </summary>
public static class ManagedSettingRules
{
    /// <summary>The settings <paramref name="ace"/> is a part of, on an object of <paramref name="kind"/>.</summary>
    /// <param name="ace">An entry of the object's DACL.</param>
    /// <param name="kind">The object's kind.</param>
    /// <param name="isPartitionHead">The object is a domain or partition head (it cannot be protected from deletion).</param>
    /// <param name="managerSid">The SID of the group's manager, or null.</param>
    public static IReadOnlyList<ManagedSetting> Evaluate(SecurityDescriptorAce ace, ObjectKind kind, bool isPartitionHead, string? managerSid)
    {
        ArgumentNullException.ThrowIfNull(ace);
        if (AceSpec.FromAce(ace) is not { } spec)
        {
            return [];
        }

        var settings = new List<ManagedSetting>();
        if (Applies(PermissionOption.ProtectFromDeletion)
            && PermissionOptionRules.ForObject(PermissionOption.ProtectFromDeletion, enabled: true).Any(r => PermissionOptionRules.Touches(spec, r)))
        {
            settings.Add(ManagedSetting.ProtectFromDeletion);
        }

        if (kind.IsContainer()
            && PermissionOptionRules.ForParent(PermissionOption.ProtectFromDeletion, enabled: true).Any(r => PermissionOptionRules.Touches(spec, r)))
        {
            settings.Add(ManagedSetting.ProtectChildren);
        }

        if (Applies(PermissionOption.CannotChangePassword)
            && PermissionOptionRules.ForObject(PermissionOption.CannotChangePassword, enabled: true)
                .Any(r => r.Qualifier == AceQualifier.Deny && PermissionOptionRules.Touches(spec, r)))
        {
            settings.Add(ManagedSetting.CannotChangePassword);
        }

        if (!string.IsNullOrWhiteSpace(managerSid) && Applies(PermissionOption.ManagerCanUpdateMembership)
            && PermissionOptionRules.ForObject(PermissionOption.ManagerCanUpdateMembership, enabled: true, managerSid)
                .Any(r => PermissionOptionRules.Touches(spec, r)))
        {
            settings.Add(ManagedSetting.ManagerCanUpdateMembership);
        }

        return settings;

        bool Applies(PermissionOption option) => PermissionOptionRules.Inapplicable(option, kind, isPartitionHead) == PermissionOptionReason.None;
    }
}
