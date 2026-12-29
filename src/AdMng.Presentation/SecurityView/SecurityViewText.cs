using System.Globalization;
using AdMng.Core.Model;
using AdMng.Core.PrivilegedAccess;
using AdMng.Core.Schema;
using AdMng.Core.Security;
using AdMng.Core.SecurityView;
using AdMng.Presentation.Computers;
using AdMng.Presentation.GroupPolicy;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Permissions;

namespace AdMng.Presentation.SecurityView;

/// <summary>
/// The texts of the Security view (docs/dev/p5-security-view.md section 4): principals, rights, scope, risk and setting. The
/// directory's own names (attributes, classes, extended rights) are used where the program has no localized one.
/// </summary>
internal static class SecurityViewText
{
    /// <summary>Well-known SIDs that no object names, besides those of <see cref="TrusteeNames.WellKnown"/>.</summary>
    private static readonly Dictionary<string, string> MoreWellKnown = new(StringComparer.OrdinalIgnoreCase)
    {
        ["S-1-3-1"] = L.SecurityView.TrusteeCreatorGroup,
        ["S-1-3-4"] = L.SecurityView.TrusteeOwnerRights,
        ["S-1-5-2"] = L.SecurityView.TrusteeNetwork,
        ["S-1-5-4"] = L.SecurityView.TrusteeInteractive,
        ["S-1-5-6"] = L.SecurityView.TrusteeService,
        ["S-1-5-7"] = L.SecurityView.TrusteeAnonymous,
        [PermissionOptionRules.SelfSid] = L.PermissionOptions.TrusteeSelf,
        ["S-1-5-14"] = L.SecurityView.TrusteeRemoteInteractive,
        ["S-1-5-15"] = L.SecurityView.TrusteeThisOrganization,
        ["S-1-5-19"] = L.SecurityView.TrusteeLocalService,
        ["S-1-5-20"] = L.SecurityView.TrusteeNetworkService,
        ["S-1-5-1000"] = L.SecurityView.TrusteeOtherOrganization,
    };

    /// <summary>The localized names of the common extended rights, validated writes and property sets (by rightsGuid).</summary>
    private static readonly Dictionary<Guid, string> CommonRights = new()
    {
        [new("00299570-246d-11d0-a768-00aa006e0529")] = L.SecurityView.SetResetPassword,
        [new("ab721a53-1e2f-11d0-9819-00aa0040529b")] = L.SecurityView.SetChangePassword,
        [new("ab721a54-1e2f-11d0-9819-00aa0040529b")] = L.SecurityView.SetSendAs,
        [new("ab721a56-1e2f-11d0-9819-00aa0040529b")] = L.SecurityView.SetReceiveAs,
        [new("ab721a55-1e2f-11d0-9819-00aa0040529b")] = L.SecurityView.SetSendTo,
        [new("1131f6aa-9c07-11d1-f79f-00c04fc2dcd2")] = L.SecurityView.SetGetChanges,
        [new("1131f6ad-9c07-11d1-f79f-00c04fc2dcd2")] = L.SecurityView.SetGetChangesAll,
        [new("89e95b76-444d-4c62-991a-0facbeda640c")] = L.SecurityView.SetGetChangesFiltered,
        [new("1131f6ab-9c07-11d1-f79f-00c04fc2dcd2")] = L.SecurityView.SetReplicationSynchronize,
        [new("1131f6ac-9c07-11d1-f79f-00c04fc2dcd2")] = L.SecurityView.SetReplicationTopology,
        [new("45ec5156-db7e-47bb-b53f-dbeb2d03c40f")] = L.SecurityView.SetReanimateTombstones,
        [new("0e10c968-78fb-11d2-90d4-00c04f79dc55")] = L.SecurityView.SetEnroll,
        [new("a05b8cc2-17bc-4802-a710-e7c15ab866a2")] = L.SecurityView.SetAutoEnroll,
        [new("edacfd8f-ffb3-11d1-b41d-00a0c968f939")] = L.SecurityView.SetApplyGroupPolicy,
        [new("ccc2dc7d-a6ad-4a7a-8846-c04e3cc53501")] = L.SecurityView.SetUnexpirePassword,
        [new("f3a64788-5306-11d1-a9c5-0000f80367c1")] = L.SecurityView.SetValidatedSpn,
        [new("72e39547-7b18-11d1-adef-00c04fd8d5cd")] = L.SecurityView.SetValidatedDnsHostName,
        [new("bf9679c0-0de6-11d0-a285-00aa003049e2")] = L.SecurityView.SetSelfMembership,
        [new("4c164200-20c0-11d0-a768-00aa006e0529")] = L.SecurityView.SetAccountRestrictions,
        [new("bc0ac240-79a9-11d0-9020-00c04fc2d4cf")] = L.SecurityView.SetMembership,
        [new("59ba2f42-79a2-11d0-9020-00c04fc2d3cf")] = L.SecurityView.SetGeneralInformation,
        [new("77b5b886-944a-11d1-aebd-0000f80367c1")] = L.SecurityView.SetPersonalInformation,
        [new("e48d0154-bcf8-11d1-8702-00c04fb96050")] = L.SecurityView.SetPublicInformation,
        [new("5f202010-79a5-11d0-9020-00c04fc2d4cf")] = L.SecurityView.SetLogonInformation,
        [new("e45795b3-9455-11d1-aebd-0000f80367c1")] = L.SecurityView.SetWebInformation,
        [new("e45795b2-9455-11d1-aebd-0000f80367c1")] = L.SecurityView.SetEmailInformation,
        [new("037088f8-0ae1-11d2-b422-00a0c968f939")] = L.SecurityView.SetRemoteAccessInformation,
    };

    /// <summary>Classes the program calls by the name of their object kind; others keep the directory's name.</summary>
    private static readonly Dictionary<string, ObjectKind> ClassKinds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["user"] = ObjectKind.User,
        ["inetOrgPerson"] = ObjectKind.InetOrgPerson,
        ["computer"] = ObjectKind.Computer,
        ["group"] = ObjectKind.Group,
        ["contact"] = ObjectKind.Contact,
        ["organizationalUnit"] = ObjectKind.OrganizationalUnit,
        ["container"] = ObjectKind.Container,
        ["domainDNS"] = ObjectKind.Domain,
        ["printQueue"] = ObjectKind.PrintQueue,
        ["volume"] = ObjectKind.SharedFolder,
        ["msDS-ManagedServiceAccount"] = ObjectKind.ManagedServiceAccount,
        ["msDS-GroupManagedServiceAccount"] = ObjectKind.GroupManagedServiceAccount,
        ["foreignSecurityPrincipal"] = ObjectKind.ForeignSecurityPrincipal,
        ["groupPolicyContainer"] = ObjectKind.GroupPolicyContainer,
        ["msFVE-RecoveryInformation"] = ObjectKind.BitLockerRecovery,
    };

    /// <summary>
    /// The name of a trustee: a well-known SID by its localized name, a resolved one as <c>DOMAIN\account</c>, anything else
    /// the SID.
    /// </summary>
    public static string Principal(ILocalizer localizer, string sid, PrincipalNames? names)
    {
        if (TrusteeNames.WellKnown(localizer, sid) is { } wellKnown)
        {
            return wellKnown;
        }

        if (MoreWellKnown.TryGetValue(sid, out var key))
        {
            return localizer[key];
        }

        if (names is null || !names.Names.TryGetValue(sid, out var principal))
        {
            return sid;
        }

        var account = principal.AccountName ?? principal.Name;
        return principal.Domain.Length == 0 ? account : principal.Domain + "\\" + account;
    }

    /// <summary>Allow or deny (and that the entry has a condition).</summary>
    public static string Access(ILocalizer localizer, PermissionEntry entry)
    {
        var access = entry.Qualifier switch
        {
            AceQualifier.Allow => localizer[L.SecurityView.Allow],
            AceQualifier.Deny => localizer[L.SecurityView.Deny],
            _ => localizer.Format(L.SecurityView.OtherType, "0x" + entry.Ace.Type.ToString("X2", CultureInfo.InvariantCulture)),
        };
        return entry.IsConditional ? localizer.Format(L.SecurityView.Conditional, access) : access;
    }

    /// <summary>The rights in words (<see cref="AceText.Rights"/>), with the object types named.</summary>
    public static string Rights(ILocalizer localizer, PermissionEntry entry, AclObjectTypes types, ISchemaCatalog schema)
    {
        var spec = new AceSpec
        {
            Qualifier = entry.Qualifier ?? AceQualifier.Allow,
            Mask = entry.Rights,
            TrusteeSid = entry.Sid,
            ObjectType = entry.ObjectType,
            InheritedObjectType = entry.InheritedObjectType,
        };
        return AceText.Rights(spec, localizer, (type, use) => ObjectTypeName(localizer, type, use, types, schema));
    }

    /// <summary>
    /// What the object type of one right is called, set apart from the sentence; the GUID when nothing names it. A class is
    /// also the object type of rights other than create and delete child (dsacls <c>GA;computer</c>): it is named as a class.
    /// </summary>
    public static string ObjectTypeName(ILocalizer localizer, Guid type, AceObjectTypeUse use, AclObjectTypes types, ISchemaCatalog schema)
    {
        var name = use switch
        {
            AceObjectTypeUse.ChildClass => types.ClassName(type) is { } definition ? ClassLabel(localizer, definition) : null,
            AceObjectTypeUse.Property => types.AttributeName(type) is { } attribute
                ? AttributeLabel(localizer, attribute, schema)
                : RightLabel(localizer, type, types.PropertySetName(type), types),
            _ => RightLabel(localizer, type, types.RightName(type), types),
        };
        if (name is not null)
        {
            return localizer.Format(L.SecurityView.Quoted, name);
        }

        return types.ClassName(type) is { } ofClass
            ? localizer.Format(L.SecurityView.ClassObjectType, localizer.Format(L.SecurityView.Quoted, ClassLabel(localizer, ofClass)))
            : type.ToString("D");
    }

    /// <summary>The schema's display name with the LDAP name (<c>Department (department)</c>), or the LDAP name alone.</summary>
    public static string AttributeLabel(ILocalizer localizer, string ldapName, ISchemaCatalog schema)
    {
        var display = localizer.AttributeName(ldapName, schema);
        return string.Equals(display, ldapName, StringComparison.Ordinal) ? ldapName : $"{display} ({ldapName})";
    }

    /// <summary>What an entry applies to.</summary>
    public static string AppliesTo(ILocalizer localizer, PermissionScope scope, AclObjectTypes types)
    {
        var className = scope.ClassType is { } type
            ? localizer.Format(L.SecurityView.Quoted, types.ClassName(type) is { } definition ? ClassLabel(localizer, definition) : type.ToString("D"))
            : null;
        var key = (scope.ThisObject, scope.Descendants) switch
        {
            (true, PermissionDescendants.None) => L.SecurityView.ScopeThis,
            (true, PermissionDescendants.All) => className is null ? L.SecurityView.ScopeThisAndAll : L.SecurityView.ScopeThisAndAllOf,
            (false, PermissionDescendants.All) => className is null ? L.SecurityView.ScopeAll : L.SecurityView.ScopeAllOf,
            (true, PermissionDescendants.Children) => className is null
                ? L.SecurityView.ScopeThisAndChildren
                : L.SecurityView.ScopeThisAndChildrenOf,
            (false, PermissionDescendants.Children) => className is null ? L.SecurityView.ScopeChildren : L.SecurityView.ScopeChildrenOf,
            _ => L.SecurityView.ScopeNothing,
        };
        return className is null ? localizer[key] : localizer.Format(key, className);
    }

    /// <summary>"High" or "Warning"; empty when not marked.</summary>
    public static string RiskLevel(ILocalizer localizer, PermissionRiskLevel level) => level switch
    {
        PermissionRiskLevel.High => localizer[L.SecurityView.RiskHigh],
        PermissionRiskLevel.Warning => localizer[L.SecurityView.RiskWarning],
        _ => string.Empty,
    };

    /// <summary>"High: may change permissions"; empty when not marked.</summary>
    public static string Risk(ILocalizer localizer, PermissionRisk risk, ISchemaCatalog schema) =>
        risk.Level == PermissionRiskLevel.None
            ? string.Empty
            : localizer.Format(L.SecurityView.RiskText, RiskLevel(localizer, risk.Level), RiskReason(localizer, risk, schema));

    /// <summary>Why it is marked ("may change permissions"); empty when not marked.</summary>
    public static string RiskReason(ILocalizer localizer, PermissionRisk risk, ISchemaCatalog schema)
    {
        if (risk.Level == PermissionRiskLevel.None)
        {
            return string.Empty;
        }

        return risk.Reason switch
        {
            PermissionRiskReason.FullControl => localizer[L.SecurityView.ReasonFullControl],
            PermissionRiskReason.ChangePermissions => localizer[L.SecurityView.ReasonChangePermissions],
            PermissionRiskReason.ChangeOwner => localizer[L.SecurityView.ReasonChangeOwner],
            PermissionRiskReason.ResetPassword => localizer[L.SecurityView.ReasonResetPassword],
            PermissionRiskReason.Replication => localizer[L.SecurityView.ReasonReplication],
            PermissionRiskReason.AllExtendedRights => localizer[L.SecurityView.ReasonAllExtendedRights],
            PermissionRiskReason.WriteAllProperties => localizer[L.SecurityView.ReasonWriteAllProperties],
            PermissionRiskReason.SensitiveAttribute => localizer.Format(
                L.SecurityView.ReasonSensitiveAttribute,
                localizer.Format(L.SecurityView.Quoted, AttributeLabel(localizer, risk.Attribute!, schema))),
            PermissionRiskReason.CreateOrDeleteChildren => localizer[L.SecurityView.ReasonCreateOrDeleteChildren],
            PermissionRiskReason.DeleteSubtree => localizer[L.SecurityView.ReasonDeleteSubtree],
            PermissionRiskReason.Delete => localizer[L.SecurityView.ReasonDelete],
            PermissionRiskReason.WriteProperty => localizer[L.SecurityView.ReasonWriteProperty],
            PermissionRiskReason.ValidatedWrite => localizer[L.SecurityView.ReasonValidatedWrite],
            PermissionRiskReason.BroadOwner => localizer[L.SecurityView.ReasonBroadOwner],
            _ => throw new ArgumentOutOfRangeException(nameof(risk), risk.Reason, "Unknown reason."),
        };
    }

    /// <summary>The name of a managed setting.</summary>
    public static string Setting(ILocalizer localizer, ManagedSetting setting) => setting switch
    {
        ManagedSetting.ProtectFromDeletion => PermissionText.Option(localizer, PermissionOption.ProtectFromDeletion),
        ManagedSetting.ProtectChildren => localizer[L.SecurityView.SettingProtectChildren],
        ManagedSetting.CannotChangePassword => PermissionText.Option(localizer, PermissionOption.CannotChangePassword),
        ManagedSetting.ManagerCanUpdateMembership => PermissionText.Option(localizer, PermissionOption.ManagerCanUpdateMembership),
        _ => throw new ArgumentOutOfRangeException(nameof(setting), setting, "Unknown setting."),
    };

    private static string ClassLabel(ILocalizer localizer, string ldapName) =>
        ClassKinds.TryGetValue(ldapName, out var kind) ? localizer.ObjectKindName(kind) : ldapName;

    /// <summary>A localized name of the common ones, else the name the directory gives (English), else its cn; null when unknown.</summary>
    private static string? RightLabel(ILocalizer localizer, Guid type, string? cn, AclObjectTypes types) =>
        CommonRights.TryGetValue(type, out var key) ? localizer[key] : types.DisplayName(type) ?? cn;
}
