using AdMng.Core.ActiveDirectory;
using AdMng.Core.Model;
using AdMng.Core.PrivilegedAccess;

namespace AdMng.Core.RareTabs;

/// <summary>
/// Which principals of a read-only domain controller's password replication policy deserve a warning
/// (docs/dev/p6-aduc-tabs.md 3.3). Groups are recognised by SID or RID, never by name.
/// </summary>
public static class PasswordReplicationRules
{
    private const string BuiltinAdministratorsSid = "S-1-5-32-544";
    private const string BuiltinUsersSid = "S-1-5-32-545";
    private const string AccountOperatorsSid = "S-1-5-32-548";
    private const string ServerOperatorsSid = "S-1-5-32-549";
    private const string BackupOperatorsSid = "S-1-5-32-551";

    /// <summary><i>Denied RODC Password Replication Group</i> of a domain.</summary>
    private const uint DeniedRodcReplicationGroupRid = 572;

    /// <summary>The attributes the checks below read from a principal.</summary>
    public static IReadOnlyList<string> PrincipalAttributes { get; } =
        [Attr.ObjectClass, Attr.Name, Attr.SamAccountName, Attr.ObjectSid, Attr.AdminCount, Attr.UserAccountControl];

    /// <summary>A read-only domain controller's computer account (<c>PARTIAL_SECRETS_ACCOUNT</c>).</summary>
    public static bool IsReadOnlyDomainController(DirectoryObject computer)
    {
        ArgumentNullException.ThrowIfNull(computer);
        return HasFlag(computer, UserAccountControl.PartialSecretsAccount);
    }

    /// <summary>
    /// <c>adminCount=1</c>, a Tier 0 group of <see cref="PrivilegedGroupCatalog"/>, the built-in Administrator, krbtgt or
    /// the account of a writable domain controller.
    /// </summary>
    public static bool IsPrivileged(DirectoryObject principal)
    {
        ArgumentNullException.ThrowIfNull(principal);
        if (principal.GetInt32(Attr.AdminCount) == 1 || HasFlag(principal, UserAccountControl.ServerTrustAccount))
        {
            return true;
        }

        var sid = principal.ObjectSid;
        if (sid is null)
        {
            return false;
        }

        if (DomainRid(sid) is WellKnownRids.Administrator or WellKnownRids.Krbtgt)
        {
            return true;
        }

        // Each principal's own domain: a Domain Admins group of another domain is privileged too.
        var domainSid = DomainRid(sid) is null ? null : sid[..sid.LastIndexOf('-')];
        var samAccountName = principal.Kind == ObjectKind.Group ? principal.GetString(Attr.SamAccountName) : null;
        return PrivilegedGroupCatalog.Match(sid, samAccountName, domainSid, rootDomainSid: null)?.DefaultLevel == PrivilegeLevel.Tier0;
    }

    /// <summary>A group that covers most accounts: Domain Users, Domain Computers, Users, Authenticated Users or Everyone.</summary>
    public static bool IsBroad(DirectoryObject principal)
    {
        ArgumentNullException.ThrowIfNull(principal);
        var sid = principal.ObjectSid;
        return sid is not null
            && (DomainRid(sid) is WellKnownRids.DomainUsers or WellKnownRids.DomainComputers
                || Is(sid, PrivilegedGroupCatalog.EveryoneSid)
                || Is(sid, PrivilegedGroupCatalog.AuthenticatedUsersSid)
                || Is(sid, BuiltinUsersSid));
    }

    /// <summary>A member of a new RODC's default deny list: Administrators, the three operator groups and the deny group.</summary>
    public static bool IsDefaultDeny(DirectoryObject principal)
    {
        ArgumentNullException.ThrowIfNull(principal);
        var sid = principal.ObjectSid;
        return sid is not null
            && (DomainRid(sid) == DeniedRodcReplicationGroupRid
                || Is(sid, BuiltinAdministratorsSid)
                || Is(sid, ServerOperatorsSid)
                || Is(sid, BackupOperatorsSid)
                || Is(sid, AccountOperatorsSid));
    }

    /// <summary>The RID of a SID of a domain (S-1-5-21-…-RID), else null.</summary>
    private static uint? DomainRid(string sid) =>
        sid.StartsWith("S-1-5-21-", StringComparison.OrdinalIgnoreCase) ? AdConvert.GetRid(sid) : null;

    private static bool Is(string sid, string wellKnown) => string.Equals(sid, wellKnown, StringComparison.OrdinalIgnoreCase);

    private static bool HasFlag(DirectoryObject obj, UserAccountControl flag) =>
        ((UserAccountControl)(obj.GetInt32(Attr.UserAccountControl) ?? 0) & flag) != 0;
}
