using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Schema;
using AdMng.Core.Security;
using AdMng.Core.SecurityView;
using AdMng.Presentation.Delegation;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.Computers;

/// <summary>
/// What an object type is used for in one right of an ACE. It decides which of the directory's names a GUID has: the GUID of
/// the <c>member</c> attribute is also that of the validated write <em>add or remove self as member</em>.
/// </summary>
public enum AceObjectTypeUse
{
    /// <summary>Control access: an extended right.</summary>
    ExtendedRight,

    /// <summary>Read or write property: an attribute or a property set.</summary>
    Property,

    /// <summary>Self (validated write).</summary>
    ValidatedWrite,

    /// <summary>Create or delete child objects: a class.</summary>
    ChildClass,
}

/// <summary>
/// Localized text of one ACE of a <see cref="Core.Batch.ChangeAction.ModifySecurity"/> step for the preview: allow/deny,
/// the rights (known extended rights, validated writes and property sets by name, others by their schema name or GUID)
/// and the inheritance. The trustee is shown in its own column.
/// </summary>
public static class AceText
{
    private const int GenericRead = 0x20094;
    private const int GenericWrite = 0x20028;
    private const int FullControl = 0xF01FF;

    /// <summary>The names of the rights ADUC grants, valid only with exactly that mask (control access, read+write, validated write).</summary>
    private static readonly Dictionary<Guid, (string Key, int Mask)> KnownObjectTypes = new()
    {
        [ExtendedRightIds.ResetPassword] = (L.Computers.AclRightResetPassword, 0x100),
        [ExtendedRightIds.AccountRestrictions] = (L.Computers.AclRightAccountRestrictions, 0x30),
        [ExtendedRightIds.ValidatedWriteDnsHostName] = (L.Computers.AclRightDnsHostName, 0x08),
        [ExtendedRightIds.ValidatedWriteServicePrincipalName] = (L.Computers.AclRightServicePrincipalName, 0x08),
        [ExtendedRightIds.ApplyGroupPolicy] = (L.Computers.AclRightApplyGroupPolicy, 0x100),
        [ExtendedRights.ChangePassword] = (L.PermissionOptions.RightChangePassword, DirectoryAccessMask.ControlAccess),
        [PermissionOptionRules.MemberAttribute] = (L.PermissionOptions.RightWriteMembers, DirectoryAccessMask.WriteProperty),
    };

    private static readonly (int Bit, string Key, string? KeyOf)[] Bits =
    [
        (0x100, L.Computers.AclRightExtendedRight, L.Computers.AclRightExtendedRightOf),
        (0x10, L.Computers.AclRightReadProperty, L.Computers.AclRightReadPropertyOf),
        (0x20, L.Computers.AclRightWriteProperty, L.Computers.AclRightWritePropertyOf),
        (0x08, L.Computers.AclRightSelf, L.Computers.AclRightSelfOf),
        (0x01, L.Computers.AclRightCreateChild, null),
        (0x02, L.Computers.AclRightDeleteChild, null),
        (0x04, L.Computers.AclRightListChildren, null),
        (0x80, L.Computers.AclRightListObject, null),
        (0x40, L.Computers.AclRightDeleteTree, null),
        (0x10000, L.Computers.AclRightDelete, null),
        (0x20000, L.Computers.AclRightReadControl, null),
        (0x40000, L.Computers.AclRightWriteDacl, null),
        (0x80000, L.Computers.AclRightWriteOwner, null),
    ];

    /// <summary>
    /// <c>Zezwalaj – resetowanie hasła</c>, <c>Odmawiaj – zapis description (także dla obiektów podrzędnych)</c>. An entry
    /// for the descendant objects of one class names the class (<c>tylko obiekty podrzędne klasy „Użytkownik”</c>).
    /// </summary>
    /// <param name="ace">The entry.</param>
    /// <param name="localizer">The UI language.</param>
    /// <param name="schema">The display names of attributes, when the caller has them.</param>
    /// <param name="objectTypeName">
    /// Names of the object types of the caller (the delegation review). Without them the classes and attributes the
    /// delegation tasks write are named (<see cref="DelegationText"/>), and anything else reads as before.
    /// </param>
    public static string Describe(
        AceSpec ace, ILocalizer localizer, ISchemaCatalog? schema = null, Func<Guid, AceObjectTypeUse, string?>? objectTypeName = null)
    {
        ArgumentNullException.ThrowIfNull(ace);
        ArgumentNullException.ThrowIfNull(localizer);
        var names = objectTypeName;
        if (names is null && ace.ObjectType is { } objectType && DelegationText.IsTaskType(objectType))
        {
            names = (type, use) => use switch
            {
                AceObjectTypeUse.ChildClass => DelegationText.ClassName(localizer, type),
                AceObjectTypeUse.Property => DelegationText.AttributeName(localizer, type, schema),
                _ => null,
            };
        }

        var rights = Rights(ace, localizer, names);
        if (Inheritance(ace, localizer, objectTypeName) is { } inheritance)
        {
            rights += " " + inheritance;
        }

        return localizer.Format(ace.Qualifier == AceQualifier.Allow ? L.Computers.AclAllow : L.Computers.AclDeny, rights);
    }

    /// <summary>
    /// What the entry applies to beside or instead of the object itself, as <see cref="PermissionScope"/> reads its flags:
    /// "(also for child objects)", "(child objects only)" for an inherit-only entry, the direct ones when it does not
    /// propagate further, the class it is restricted to. Null for an entry of the object alone.
    /// </summary>
    private static string? Inheritance(AceSpec ace, ILocalizer localizer, Func<Guid, AceObjectTypeUse, string?>? objectTypeName)
    {
        var scope = PermissionScope.Of(ace.Flags, ace.InheritedObjectType);
        var className = scope.ClassType is { } type
            ? objectTypeName?.Invoke(type, AceObjectTypeUse.ChildClass) ?? DelegationText.ClassName(localizer, type) ?? type.ToString("D")
            : null;
        var key = (scope.ThisObject, scope.Descendants) switch
        {
            (true, PermissionDescendants.None) => null,
            (true, PermissionDescendants.All) => className is null ? L.Computers.AclInherited : L.Delegation.AceThisAndDescendantsOf,
            (false, PermissionDescendants.All) => className is null ? L.Delegation.AceDescendants : L.Delegation.AceDescendantsOf,
            (true, PermissionDescendants.Children) => className is null ? L.Delegation.AceThisAndChildren : L.Delegation.AceThisAndChildrenOf,
            (false, PermissionDescendants.Children) => className is null ? L.Delegation.AceChildren : L.Delegation.AceChildrenOf,
            _ => L.Delegation.AceNoObject,
        };
        return key is null ? null : className is null ? localizer[key] : localizer.Format(key, className);
    }

    /// <summary>
    /// The trustee of an ACE as the preview shows it: its display name; Everyone and SELF, which have none, by their
    /// localized names; else the SID.
    /// </summary>
    public static string Trustee(AceSpec ace, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(ace);
        ArgumentNullException.ThrowIfNull(localizer);
        return ace.TrusteeName ?? ace.TrusteeSid switch
        {
            PermissionOptionRules.EveryoneSid => localizer[L.PermissionOptions.TrusteeEveryone],
            PermissionOptionRules.SelfSid => localizer[L.PermissionOptions.TrusteeSelf],
            var sid => sid,
        };
    }

    /// <summary>The rights of the mask, separated by commas.</summary>
    /// <param name="ace">The entry.</param>
    /// <param name="localizer">The UI language.</param>
    /// <param name="objectTypeName">
    /// Optional names of the object types (the Security view of an object): what a GUID is called for one use, or null when it
    /// is not known. With it, create and delete child objects name the class. Without it the well-known names of
    /// <see cref="SecurityDescriptorSummary.KnownRightName"/> and the GUID are used and child objects are not told apart.
    /// </param>
    public static string Rights(AceSpec ace, ILocalizer localizer, Func<Guid, AceObjectTypeUse, string?>? objectTypeName = null)
    {
        ArgumentNullException.ThrowIfNull(ace);
        ArgumentNullException.ThrowIfNull(localizer);
        var mask = ace.Mask;

        // An object ACE limits the rights to its object type: the full mask then is not full control of the object.
        if (ace.ObjectType is null && ((mask & FullControl) == FullControl || (mask & 0x10000000) != 0))
        {
            return localizer[L.Computers.AclRightFullControl];
        }

        if (ace.ObjectType is { } objectType && KnownObjectTypes.TryGetValue(objectType, out var known) && mask == known.Mask)
        {
            // The rights ADUC grants for the right/property set (control access, read+write, validated write); any
            // other mask (read only, write only …) is described bit by bit below.
            return localizer[known.Key];
        }

        var parts = new List<string>();
        if (ace.ObjectType is null && (mask & GenericRead) == GenericRead)
        {
            parts.Add(localizer[L.Computers.AclRightGenericRead]);
            mask &= ~GenericRead;
        }

        if (ace.ObjectType is null && (mask & GenericWrite) == GenericWrite)
        {
            parts.Add(localizer[L.Computers.AclRightGenericWrite]);
            mask &= ~GenericWrite;
        }

        foreach (var (bit, key, keyOf) in Bits)
        {
            if ((mask & bit) == 0)
            {
                continue;
            }

            parts.Add(Right(ace.ObjectType, bit, key, keyOf, localizer, objectTypeName));
            mask &= ~bit;
        }

        if (mask != 0)
        {
            parts.Add(localizer.Format(L.Computers.AclRightOther, mask.ToString("X8", CultureInfo.InvariantCulture)));
        }

        return string.Join(", ", parts);
    }

    /// <summary>One right of the mask, with the object type when the right takes one.</summary>
    private static string Right(
        Guid? objectType,
        int bit,
        string key,
        string? keyOf,
        ILocalizer localizer,
        Func<Guid, AceObjectTypeUse, string?>? objectTypeName)
    {
        if (objectType is not { } type)
        {
            return localizer[key];
        }

        if (keyOf is null)
        {
            // Create and delete child name the class only for a caller that can name it.
            if (objectTypeName is null || bit is not (0x01 or 0x02))
            {
                return localizer[key];
            }

            return localizer.Format(
                bit == 0x01 ? L.SecurityView.RightCreateChildOf : L.SecurityView.RightDeleteChildOf,
                objectTypeName(type, AceObjectTypeUse.ChildClass) ?? type.ToString("D"));
        }

        var use = bit switch
        {
            0x100 => AceObjectTypeUse.ExtendedRight,
            0x08 => AceObjectTypeUse.ValidatedWrite,
            _ => AceObjectTypeUse.Property,
        };
        return localizer.Format(
            keyOf,
            objectTypeName?.Invoke(type, use) ?? SecurityDescriptorSummary.KnownRightName(type) ?? type.ToString("D"));
    }
}
