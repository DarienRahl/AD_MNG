using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.SecurityView;

namespace AdMng.Core.Delegation;

/// <summary>
/// A principal picked in the Delegate Control wizard. It holds directory values: memory only, and <see cref="ToString"/>
/// shows none.
/// </summary>
public sealed record DelegationPrincipal
{
    /// <summary>The DN as read (as picked when the object is gone).</summary>
    public required string DistinguishedName { get; init; }

    /// <summary>The <c>name</c> of the object.</summary>
    public required string Name { get; init; }

    /// <summary><c>sAMAccountName</c>, when there is one.</summary>
    public string? SamAccountName { get; init; }

    /// <summary>The SID; null for an object without one (a contact).</summary>
    public string? Sid { get; init; }

    public ObjectKind Kind { get; init; }

    /// <summary>The object was found.</summary>
    public bool Found { get; init; } = true;

    /// <summary>A group without the security flag: it has no place in an access list.</summary>
    public bool IsDistributionGroup { get; init; }

    /// <summary>A user or computer account rather than a group.</summary>
    public bool IsAccount => Kind is ObjectKind.User or ObjectKind.InetOrgPerson or ObjectKind.Computer
        or ObjectKind.ManagedServiceAccount or ObjectKind.GroupManagedServiceAccount;

    /// <summary>Tier 0 itself or a member of a Tier 0 group.</summary>
    public bool IsTier0 { get; init; }

    /// <summary>False when the Tier 0 checks could not run; <see cref="IsTier0"/> then says nothing.</summary>
    public bool Tier0Checked { get; init; } = true;

    /// <summary>A principal that nearly everybody is (<see cref="PermissionRiskRules.IsBroadPrincipal"/>).</summary>
    public bool IsBroad { get; init; }

    /// <summary>The name shown with the entries: <c>DOMAIN\account</c> (never written to the directory).</summary>
    public string? TrusteeName { get; init; }

    /// <summary>The type name only.</summary>
    public override string ToString() => nameof(DelegationPrincipal);
}

/// <summary>
/// Reads the picked principals on the session's DC: their SID and kind, and whether they are Tier 0 (also through nested
/// membership: <c>tokenGroups</c> for an account, the groups that hold it for a group or when <c>tokenGroups</c> does not come
/// back).
/// </summary>
public sealed class DelegationPrincipalReader
{
    private static readonly string[] Attributes =
    [
        Attr.ObjectClass, Attr.Name, Attr.SamAccountName, Attr.ObjectSid, Attr.GroupType, Attr.AdminCount,
        Attr.UserAccountControl, Attr.PrimaryGroupId, Attr.TokenGroups,
    ];

    private readonly IDirectoryReader _reader;

    public DelegationPrincipalReader(IDirectoryReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _reader = reader;
    }

    /// <summary>One principal per DN (each DN once), in the order given.</summary>
    public async Task<IReadOnlyList<DelegationPrincipal>> ReadAsync(
        IReadOnlyList<string> distinguishedNames, DelegationDomain domain, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(distinguishedNames);
        ArgumentNullException.ThrowIfNull(domain);
        var principals = new List<DelegationPrincipal>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        IReadOnlySet<string>? named = null;
        foreach (var dn in distinguishedNames.Where(dn => seen.Add(DistinguishedName.KeyOf(dn))))
        {
            var found = await ReadOneAsync(dn, cancellationToken).ConfigureAwait(false);
            if (found is null)
            {
                principals.Add(new DelegationPrincipal
                {
                    DistinguishedName = dn,
                    Name = DistinguishedName.TryParse(dn, out var asked) && !asked.IsRoot ? asked.Name : dn,
                    Found = false,
                });
                continue;
            }

            var principal = Describe(found, domain);
            if (principal.Sid is null || principal.IsDistributionGroup)
            {
                principals.Add(principal);
                continue;
            }

            var tier0 = DelegationTier0.IsBuiltInTier0Account(principal.Sid, domain)
                || found.GetInt32(Attr.AdminCount) == 1
                || DelegationTier0.IsDomainController(found)
                || (principal.Kind == ObjectKind.Group && DelegationTier0.IsTier0Group(principal.Sid, principal.SamAccountName, domain));
            var checkedMembership = domain.DomainSid is not null;
            if (!tier0)
            {
                try
                {
                    named ??= await ReadNamedGroupSidsAsync(domain, cancellationToken).ConfigureAwait(false);
                    tier0 = await IsMemberOfTier0Async(found, principal.Kind, domain, named, cancellationToken).ConfigureAwait(false);
                }
                catch (DirectoryException)
                {
                    cancellationToken.ThrowIfCancellationRequested(); // a failure after Stop is the stop
                    checkedMembership = false;
                }
            }

            principals.Add(principal with { IsTier0 = tier0, Tier0Checked = tier0 || checkedMembership });
        }

        return principals;
    }

    private async Task<DirectoryObject?> ReadOneAsync(string distinguishedName, CancellationToken cancellationToken)
    {
        try
        {
            return await _reader.GetAsync(distinguishedName, Attributes, cancellationToken).ConfigureAwait(false);
        }
        catch (DirectoryException ex) when (ex.Kind == DirectoryErrorKind.NoSuchObject)
        {
            return null;
        }
    }

    private DelegationPrincipal Describe(DirectoryObject found, DelegationDomain domain)
    {
        var kind = found.Kind;
        var sid = found.ObjectSid;
        var sam = found.GetString(Attr.SamAccountName);
        var netBios = string.IsNullOrEmpty(_reader.Info.DomainNetBiosName) ? _reader.Info.DomainDnsName : _reader.Info.DomainNetBiosName;
        var account = sam ?? found.Name;
        return new DelegationPrincipal
        {
            DistinguishedName = found.DistinguishedName,
            Name = found.Name,
            SamAccountName = sam,
            Sid = sid,
            Kind = kind,
            IsDistributionGroup = kind == ObjectKind.Group
                && !GroupTypes.IsSecurity(found.GetInt32(Attr.GroupType) ?? 0),
            IsBroad = PermissionRiskRules.IsBroadPrincipal(sid),
            Tier0Checked = domain.DomainSid is not null,
            TrusteeName = sid?.StartsWith("S-1-5-32-", StringComparison.OrdinalIgnoreCase) == true
                ? @"BUILTIN\" + account
                : netBios + "\\" + account,
        };
    }

    private async Task<IReadOnlySet<string>> ReadNamedGroupSidsAsync(DelegationDomain domain, CancellationToken cancellationToken)
    {
        var sids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var search = new DirectorySearch
        {
            BaseDn = domain.DomainDn,
            Filter = DelegationTier0.NamedGroupFilter(),
            Attributes = [Attr.ObjectSid],
        };
        await foreach (var group in _reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            if (group.ObjectSid is { } sid)
            {
                sids.Add(sid);
            }
        }

        return sids;
    }

    private async Task<bool> IsMemberOfTier0Async(
        DirectoryObject found, ObjectKind kind, DelegationDomain domain, IReadOnlySet<string> named, CancellationToken cancellationToken)
    {
        bool Tier0(string sid, string? sam) => named.Contains(sid) || DelegationTier0.IsTier0Group(sid, sam, domain);

        if (kind != ObjectKind.Group && found.TryGet(Attr.TokenGroups, out var token) && token.Count > 0)
        {
            return token.OfType<byte[]>().Where(b => b.Length >= 8).Any(b => Tier0(AdConvert.SidToString(b), null));
        }

        // The primary group is not a member value.
        if (kind != ObjectKind.Group && domain.DomainSid is { } own && found.GetInt32(Attr.PrimaryGroupId) is { } rid
            && Tier0(string.Create(CultureInfo.InvariantCulture, $"{own}-{rid}"), null))
        {
            return true;
        }

        var search = new DirectorySearch
        {
            BaseDn = domain.DomainDn,
            Filter = LdapFilter.And(ObjectKind.Group.ToLdapFilter(), LdapFilter.InChain(Attr.Member, found.DistinguishedName)),
            Attributes = [Attr.ObjectSid, Attr.SamAccountName],
        };
        var tier0 = false;
        await foreach (var group in _reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            tier0 |= group.ObjectSid is { } sid && Tier0(sid, group.GetString(Attr.SamAccountName));
        }

        return tier0;
    }
}
