using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.PrivilegedAccess;
using AdMng.Core.Security;

namespace AdMng.Core.SecurityView;

/// <summary>How much an entry gives a broad principal.</summary>
public enum PermissionRiskLevel
{
    /// <summary>Not marked.</summary>
    None,

    /// <summary>Worth a look: a write of an ordinary property or property set, or a validated write.</summary>
    Warning,

    /// <summary>Control of the object, of what is below it, or of a security relevant attribute.</summary>
    High,
}

/// <summary>Why an entry (or the owner) is marked: one reason, the first of these that applies.</summary>
public enum PermissionRiskReason
{
    None,
    FullControl,
    ChangePermissions,
    ChangeOwner,
    ResetPassword,

    /// <summary>DS-Replication-Get-Changes, -All or -In-Filtered-Set.</summary>
    Replication,
    AllExtendedRights,
    WriteAllProperties,

    /// <summary>A write of a sensitive attribute, alone or through its property set (<see cref="PermissionRisk.Attribute"/>).</summary>
    SensitiveAttribute,
    CreateOrDeleteChildren,
    DeleteSubtree,
    Delete,
    WriteProperty,
    ValidatedWrite,

    /// <summary>A broad principal owns the object (it may always change the permissions).</summary>
    BroadOwner,
}

/// <summary>The mark of an entry or of the owner.</summary>
/// <param name="Level">The level; <see cref="PermissionRiskLevel.None"/> = not marked.</param>
/// <param name="Reason">The first reason that applies.</param>
/// <param name="Attribute">For <see cref="PermissionRiskReason.SensitiveAttribute"/>: the LDAP name of the attribute.</param>
public readonly record struct PermissionRisk(PermissionRiskLevel Level, PermissionRiskReason Reason, string? Attribute = null)
{
    /// <summary>Not marked.</summary>
    public static PermissionRisk None => default;
}

/// <summary>
/// The risk marks (docs/dev/p5-security-view.md section 3), pure: only allow entries whose trustee is a broad principal
/// count (also those that apply to descendants only), and a broad owner. Read rights, <em>Change password</em>, other single
/// extended rights and deny entries are not marked, so that the default entries of users, computers and the domain head
/// stay quiet.
/// </summary>
public static class PermissionRiskRules
{
    /// <summary>The attributes whose write is a way to take over an account, a group or what a GPO does.</summary>
    public static IReadOnlyList<string> SensitiveAttributes { get; } =
    [
        Attr.Member, Attr.UserAccountControl, Attr.ServicePrincipalName, AclObjectTypes.KeyCredentialLink,
        Attr.AllowedToActOnBehalfOfOtherIdentity, "msDS-GroupMSAMembership", AclObjectTypes.AltSecurityIdentities, Attr.GpLink,
        Attr.ScriptPath,
    ];

    /// <summary>Everyone, Network, Anonymous, Authenticated Users and the built-in groups that hold nearly everybody.</summary>
    private static readonly HashSet<string> BroadSids = new(StringComparer.OrdinalIgnoreCase)
    {
        "S-1-1-0",      // Everyone
        "S-1-5-2",      // Network
        "S-1-5-7",      // Anonymous
        "S-1-5-11",     // Authenticated Users
        "S-1-5-32-545", // Users
        "S-1-5-32-546", // Guests
        "S-1-5-32-554", // Pre-Windows 2000 Compatible Access
    };

    /// <summary>Domain RIDs of broad groups: Domain Users, Domain Guests, Domain Computers (of any domain).</summary>
    private static readonly uint[] BroadDomainRids = [WellKnownRids.DomainUsers, WellKnownRids.DomainGuests, WellKnownRids.DomainComputers];

    private static readonly string[] ReplicationRights =
        [AclObjectTypes.GetChanges, AclObjectTypes.GetChangesAll, AclObjectTypes.GetChangesInFilteredSet];

    /// <summary>A principal that nearly everybody is.</summary>
    public static bool IsBroadPrincipal(string? sid)
    {
        if (sid is null)
        {
            return false;
        }

        if (BroadSids.Contains(sid))
        {
            return true;
        }

        return sid.StartsWith("S-1-5-21-", StringComparison.OrdinalIgnoreCase)
            && uint.TryParse(sid.AsSpan(sid.LastIndexOf('-') + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var rid)
            && BroadDomainRids.Contains(rid);
    }

    /// <summary>The mark of the owner: High for a broad principal.</summary>
    public static PermissionRisk Owner(string? sid) =>
        IsBroadPrincipal(sid) ? new PermissionRisk(PermissionRiskLevel.High, PermissionRiskReason.BroadOwner) : PermissionRisk.None;

    /// <summary>The mark of one entry of the DACL.</summary>
    /// <param name="ace">The entry.</param>
    /// <param name="types">What the object-type GUIDs mean (property sets, extended rights).</param>
    public static PermissionRisk Evaluate(SecurityDescriptorAce ace, AclObjectTypes types)
    {
        ArgumentNullException.ThrowIfNull(ace);
        ArgumentNullException.ThrowIfNull(types);
        if (!ace.IsAllow || !IsBroadPrincipal(ace.Sid) || PermissionScope.Of(ace).AppliesToNothing)
        {
            return PermissionRisk.None;
        }

        var mask = DirectoryAccessMask.Normalize(ace.Mask);
        var objectType = ace.ObjectType;
        bool Has(int bits) => (mask & bits) != 0;

        if (objectType is null && DirectoryAccessMask.IsFullControl(mask))
        {
            return High(PermissionRiskReason.FullControl);
        }

        if (Has(DirectoryAccessMask.WriteDacl))
        {
            return High(PermissionRiskReason.ChangePermissions);
        }

        if (Has(DirectoryAccessMask.WriteOwner))
        {
            return High(PermissionRiskReason.ChangeOwner);
        }

        if (Has(DirectoryAccessMask.ControlAccess))
        {
            if (objectType is not { } right)
            {
                return High(PermissionRiskReason.AllExtendedRights);
            }

            if (types.IsRight(right, AclObjectTypes.ForceChangePassword))
            {
                return High(PermissionRiskReason.ResetPassword);
            }

            if (ReplicationRights.Any(name => types.IsRight(right, name)))
            {
                return High(PermissionRiskReason.Replication);
            }
        }

        if (Has(DirectoryAccessMask.WriteProperty))
        {
            if (objectType is not { } property)
            {
                return High(PermissionRiskReason.WriteAllProperties);
            }

            if (SensitiveAttributes.FirstOrDefault(a => types.Covers(property, a)) is { } sensitive)
            {
                return High(PermissionRiskReason.SensitiveAttribute, sensitive);
            }
        }

        if (Has(DirectoryAccessMask.CreateChild | DirectoryAccessMask.DeleteChild))
        {
            return High(PermissionRiskReason.CreateOrDeleteChildren);
        }

        if (Has(DirectoryAccessMask.DeleteTree))
        {
            return High(PermissionRiskReason.DeleteSubtree);
        }

        if (Has(DirectoryAccessMask.Delete))
        {
            return High(PermissionRiskReason.Delete);
        }

        if (Has(DirectoryAccessMask.WriteProperty))
        {
            return new PermissionRisk(PermissionRiskLevel.Warning, PermissionRiskReason.WriteProperty);
        }

        return Has(DirectoryAccessMask.Self)
            ? new PermissionRisk(PermissionRiskLevel.Warning, PermissionRiskReason.ValidatedWrite)
            : PermissionRisk.None;

        static PermissionRisk High(PermissionRiskReason reason, string? attribute = null) =>
            new(PermissionRiskLevel.High, reason, attribute);
    }
}
