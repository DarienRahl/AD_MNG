using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.PrivilegedAccess;

namespace AdMng.Core.Security;

/// <summary>
/// What the access list of a new object holds by itself, shared by the privileged access review (U4b,
/// docs/dev/u4-privileged-access.md section 6) and the delegation review (docs/dev/p6-delegation.md 4.3): the trustees
/// every domain gives rights to, and the entries of the class's <c>defaultSecurityDescriptor</c> in the schema.
/// </summary>
public static class DefaultAccessRules
{
    /// <summary>Account Operators: AD lets them create and delete accounts in CN=Users and CN=Computers.</summary>
    public const string AccountOperatorsSid = "S-1-5-32-548";

    /// <summary>Print Operators: AD lets them create and delete printers in CN=Users and CN=Computers.</summary>
    public const string PrintOperatorsSid = "S-1-5-32-550";

    private const string CreatorOwnerSid = "S-1-3-0";
    private const string DefaultSecurityDescriptorAttribute = "defaultSecurityDescriptor";
    private const string LdapDisplayNameAttribute = "lDAPDisplayName";

    /// <summary>Trustees whose rights are the defaults of every domain.</summary>
    private static readonly HashSet<string> TrusteeSids = new(StringComparer.OrdinalIgnoreCase)
    {
        "S-1-5-18",     // SYSTEM
        "S-1-5-10",     // PRINCIPAL SELF
        CreatorOwnerSid,
        "S-1-3-1",      // CREATOR GROUP
        "S-1-3-4",      // OWNER RIGHTS
        "S-1-5-9",      // Enterprise Domain Controllers
        "S-1-5-32-544", // Administrators
    };

    /// <summary>Domain RIDs of default trustees: Domain Admins, Domain Controllers, Read-only DCs, Key Admins.</summary>
    private static readonly uint[] DomainRids =
        [WellKnownRids.DomainAdmins, WellKnownRids.DomainControllers, WellKnownRids.ReadOnlyDomainControllers, WellKnownRids.KeyAdmins];

    /// <summary>Forest root RIDs of default trustees: Schema/Enterprise Admins, Enterprise Read-only DCs, Enterprise Key Admins.</summary>
    private static readonly uint[] RootRids =
        [WellKnownRids.SchemaAdmins, WellKnownRids.EnterpriseAdmins, WellKnownRids.EnterpriseReadOnlyDomainControllers, WellKnownRids.EnterpriseKeyAdmins];

    /// <summary>
    /// SYSTEM, SELF, the creator and owner identities, Administrators, the domain controllers, the Domain, Enterprise and
    /// Schema Admins and Key Admins groups. The object itself and the trustees AD sets up on particular objects at
    /// provisioning are the caller's to add.
    /// </summary>
    /// <param name="sid">The trustee.</param>
    /// <param name="domainSid">SID of the domain, null when unknown.</param>
    /// <param name="rootDomainSid">SID of the forest root domain; null when unknown (its groups of any domain then count).</param>
    public static bool IsDefaultTrustee(string sid, string? domainSid, string? rootDomainSid)
    {
        ArgumentNullException.ThrowIfNull(sid);
        if (TrusteeSids.Contains(sid))
        {
            return true;
        }

        if (!sid.StartsWith("S-1-5-21-", StringComparison.OrdinalIgnoreCase) || AdConvert.GetRid(sid) is not { } rid)
        {
            return false;
        }

        var prefix = sid[..sid.LastIndexOf('-')];
        if (domainSid is not null && string.Equals(prefix, domainSid, StringComparison.OrdinalIgnoreCase) && DomainRids.Contains(rid))
        {
            return true;
        }

        return RootRids.Contains(rid)
            && (rootDomainSid is null ? PrivilegedGroupCatalog.IsDomainSid(prefix) : string.Equals(prefix, rootDomainSid, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// An explicit ACE the class's defaultSecurityDescriptor gives every new object (CREATOR OWNER there is the owner
    /// here - AD puts the creator in - or the joiner of a computer created through the quota): same trustee, type, object
    /// types, no more rights and no wider inheritance.
    /// </summary>
    /// <param name="defaults">The class's default entries (<see cref="ReadClassDefaultsAsync"/>).</param>
    /// <param name="ace">The entry of the object.</param>
    /// <param name="ownerSid">The owner of the object.</param>
    /// <param name="creatorSid">The account that joined a computer through the quota (mS-DS-CreatorSID).</param>
    public static bool MatchesSchemaDefault(
        IReadOnlyList<SecurityDescriptorAce> defaults, SecurityDescriptorAce ace, string? ownerSid, string? creatorSid)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(ace);
        var mask = DirectoryAccessMask.Normalize(ace.Mask);
        foreach (var candidate in defaults)
        {
            var creator = candidate.Sid == CreatorOwnerSid;
            if (candidate.IsAllow != ace.IsAllow
                || !(string.Equals(candidate.Sid, ace.Sid, StringComparison.OrdinalIgnoreCase)
                    || (creator && (string.Equals(ownerSid, ace.Sid, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(creatorSid, ace.Sid, StringComparison.OrdinalIgnoreCase))))
                || candidate.ObjectType != ace.ObjectType
                || candidate.InheritedObjectType != ace.InheritedObjectType
                || (mask & ~DirectoryAccessMask.Normalize(candidate.Mask)) != 0)
            {
                continue;
            }

            if (creator || ((ace.IsInheritOnly || !candidate.IsInheritOnly) && (!ace.IsContainerInherit || candidate.IsContainerInherit)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The entries of the <c>defaultSecurityDescriptor</c> of each class, by lDAPDisplayName (one search of the schema). A
    /// class the schema does not return is not in the result; without a schema the result is empty.
    /// </summary>
    public static async Task<IReadOnlyDictionary<string, IReadOnlyList<SecurityDescriptorAce>>> ReadClassDefaultsAsync(
        IDirectoryReader reader,
        IReadOnlyCollection<string> classes,
        string? domainSid,
        string? rootDomainSid,
        int pageSize,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(classes);
        var defaults = new Dictionary<string, IReadOnlyList<SecurityDescriptorAce>>(StringComparer.OrdinalIgnoreCase);
        if (classes.Count == 0)
        {
            return defaults;
        }

        var search = new DirectorySearch
        {
            BaseDn = reader.Info.SchemaNamingContext,
            Scope = SearchScope.OneLevel,
            Filter = LdapFilter.And(
                LdapFilter.Equal(Attr.ObjectClass, "classSchema"),
                LdapFilter.Or(classes.Order(StringComparer.OrdinalIgnoreCase).Select(c => LdapFilter.Equal(LdapDisplayNameAttribute, c)))),
            Attributes = [LdapDisplayNameAttribute, DefaultSecurityDescriptorAttribute],
            PageSize = pageSize,
        };
        try
        {
            await foreach (var definition in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
            {
                if (definition.GetString(LdapDisplayNameAttribute) is { Length: > 0 } name)
                {
                    defaults[name] = Sddl.ParseDacl(definition.GetString(DefaultSecurityDescriptorAttribute), domainSid, rootDomainSid);
                }
            }
        }
        catch (DirectoryException ex) when (ex.Kind == DirectoryErrorKind.NoSuchObject)
        {
            // No schema to read: only the default trustees are left out.
        }

        return defaults;
    }
}
