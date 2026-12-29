using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Security;

namespace AdMng.Core.Delegation;

/// <summary>
/// What the delegation review and the wizard know of the window's domain: its SIDs and the containers whose entries or
/// objects count specially. Read on the session's DC. Directory values: <see cref="ToString"/> shows none.
/// </summary>
public sealed record DelegationDomain
{
    private DelegationDomain()
    {
    }

    /// <summary>The domain head.</summary>
    public required string DomainDn { get; init; }

    /// <summary>The domain's SID, null when it could not be read.</summary>
    public string? DomainSid { get; init; }

    /// <summary>The forest root domain's SID, null when it could not be read.</summary>
    public string? RootDomainSid { get; init; }

    /// <summary>The Domain Controllers OU (<c>wellKnownObjects</c>).</summary>
    public required string DomainControllersDn { get; init; }

    /// <summary>CN=Users (<c>wellKnownObjects</c>).</summary>
    public required string UsersDn { get; init; }

    /// <summary>CN=Computers (<c>wellKnownObjects</c>).</summary>
    public required string ComputersDn { get; init; }

    /// <summary>CN=AdminSDHolder,CN=System.</summary>
    public required string AdminSdHolderDn { get; init; }

    /// <summary>CN=Policies,CN=System.</summary>
    public required string PoliciesDn { get; init; }

    /// <summary>Reads the domain head and, when it is another domain, the forest root's head.</summary>
    public static async Task<DelegationDomain> ReadAsync(IDirectoryReader reader, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var domainDn = reader.Info.DefaultNamingContext;
        var head = await reader.GetAsync(domainDn, [Attr.ObjectSid, WellKnownObjects.WellKnownObjectsAttribute], cancellationToken)
            .ConfigureAwait(false);
        var wellKnown = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var value in head?.GetStrings(WellKnownObjects.WellKnownObjectsAttribute) ?? [])
        {
            if (WellKnownObjects.TryParseValue(value, out var guid, out var dn))
            {
                wellKnown[guid] = dn;
            }
        }

        var domain = DistinguishedName.Parse(domainDn);
        var system = domain.Child("CN", "System");
        var domainSid = head?.ObjectSid;
        return new DelegationDomain
        {
            DomainDn = domainDn,
            DomainSid = domainSid,
            RootDomainSid = await ReadRootSidAsync(reader, domainSid, cancellationToken).ConfigureAwait(false),
            DomainControllersDn = wellKnown.GetValueOrDefault(WellKnownGuids.DomainControllers) ?? domain.Child("OU", "Domain Controllers").ToString(),
            UsersDn = wellKnown.GetValueOrDefault(WellKnownGuids.Users) ?? domain.Child("CN", "Users").ToString(),
            ComputersDn = wellKnown.GetValueOrDefault(WellKnownGuids.Computers) ?? domain.Child("CN", "Computers").ToString(),
            AdminSdHolderDn = system.Child("CN", "AdminSDHolder").ToString(),
            PoliciesDn = system.Child("CN", "Policies").ToString(),
        };
    }

    /// <summary>
    /// A trustee AD sets up on this container at provisioning: Account and Print Operators on CN=Users and CN=Computers,
    /// Group Policy Creator Owners on CN=Policies.
    /// </summary>
    public bool IsProvisioningTrustee(string objectDn, string sid)
    {
        ArgumentNullException.ThrowIfNull(objectDn);
        ArgumentNullException.ThrowIfNull(sid);
        if (string.Equals(sid, DefaultAccessRules.AccountOperatorsSid, StringComparison.OrdinalIgnoreCase)
            || string.Equals(sid, DefaultAccessRules.PrintOperatorsSid, StringComparison.OrdinalIgnoreCase))
        {
            return DistinguishedName.AreEqual(objectDn, UsersDn) || DistinguishedName.AreEqual(objectDn, ComputersDn);
        }

        return DomainSid is not null
            && string.Equals(sid, string.Create(CultureInfo.InvariantCulture, $"{DomainSid}-{WellKnownRids.GroupPolicyCreatorOwners}"), StringComparison.OrdinalIgnoreCase)
            && DistinguishedName.AreEqual(objectDn, PoliciesDn);
    }

    /// <summary>The type name only.</summary>
    public override string ToString() => nameof(DelegationDomain);

    /// <summary>Null when the root domain cannot be read (another DC's partition, no right).</summary>
    private static async Task<string?> ReadRootSidAsync(IDirectoryReader reader, string? domainSid, CancellationToken cancellationToken)
    {
        if (reader.Info.RootDomainNamingContext is not { Length: > 0 } root)
        {
            return null;
        }

        if (DistinguishedName.AreEqual(root, reader.Info.DefaultNamingContext))
        {
            return domainSid;
        }

        try
        {
            return (await reader.GetAsync(root, [Attr.ObjectSid], cancellationToken).ConfigureAwait(false))?.ObjectSid;
        }
        catch (DirectoryException ex) when (ex.Kind is DirectoryErrorKind.NoSuchObject or DirectoryErrorKind.Referral or DirectoryErrorKind.AccessDenied)
        {
            return null;
        }
    }
}
