using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.DnsZones;

/// <summary>
/// Finds the DNS partitions of the forest and reads their zones over LDAP from the session's DC (docs/dev/n-dns-dhcp.md
/// 2.1, 2.2). No referrals are followed; a partition the DC does not hold or the account may not read is reported in
/// <see cref="DnsZoneCatalog.Partitions"/>. Other directory errors propagate.
/// </summary>
public static class DnsZoneCatalogReader
{
    /// <summary><c>FLAG_CR_NTDS_NC</c>: the cross reference of a naming context of the forest.</summary>
    private const int NamingContextFlag = 0x1;

    /// <summary><c>FLAG_CR_NTDS_DOMAIN</c>: the naming context is a domain.</summary>
    private const int DomainFlag = 0x2;

    private static readonly string[] PartitionAttributes =
        [DnsAttributes.NamingContext, Attr.SystemFlags, DnsAttributes.ReplicaLocations];

    private static readonly string[] ExistenceAttributes = [Attr.ObjectClass];

    private static readonly string[] ZoneAttributes = [Attr.Name, DnsAttributes.DnsProperty, Attr.NtSecurityDescriptor];

    /// <summary>Reads the partitions and zones. Zones are ordered by name.</summary>
    public static Task<DnsZoneCatalog> ReadAsync(IDirectoryReader reader, int pageSize, CancellationToken cancellationToken) =>
        ReadAsync(reader, pageSize, SecurityDescriptorRights.Owner, cancellationToken);

    /// <summary>
    /// As the public read, with the parts of each zone's security descriptor to ask for: the security review needs the DACL
    /// too (<see cref="DnsZone.Aces"/>).
    /// </summary>
    internal static async Task<DnsZoneCatalog> ReadAsync(
        IDirectoryReader reader,
        int pageSize,
        SecurityDescriptorRights securityParts,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        cancellationToken.ThrowIfCancellationRequested();

        var partitions = new List<DnsPartition>();
        foreach (var (namingContext, replicas) in await ApplicationPartitionsAsync(reader, pageSize, cancellationToken).ConfigureAwait(false))
        {
            var partition = await ProbeAsync(reader, namingContext, replicas, cancellationToken).ConfigureAwait(false);
            if (partition is not null)
            {
                partitions.Add(partition);
            }
        }

        var system = await ProbeSystemContainerAsync(reader, cancellationToken).ConfigureAwait(false);
        if (system is not null)
        {
            partitions.Add(system);
        }

        var zones = new List<DnsZone>();
        for (var i = 0; i < partitions.Count; i++)
        {
            if (partitions[i].Status == DnsPartitionStatus.Read)
            {
                var (status, found) = await ZonesAsync(reader, partitions[i], pageSize, securityParts, cancellationToken).ConfigureAwait(false);
                if (status == DnsPartitionStatus.Read)
                {
                    zones.AddRange(found);
                }
                else
                {
                    partitions[i] = partitions[i] with { Status = status, ContainerDn = null };
                }
            }
        }

        var ordered = zones
            .OrderBy(zone => zone.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(zone => zone.Dn, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new DnsZoneCatalog(partitions, ordered);
    }

    /// <summary>
    /// Reads one zone again by its DN (null when it no longer exists or is not a zone). Its partition is derived from the
    /// DN, without replica names.
    /// </summary>
    public static async Task<DnsZone?> ReadZoneAsync(IDirectoryReader reader, string zoneDn, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var dn = DistinguishedName.Parse(zoneDn);
        if (dn.Parent is not { } container || container.Parent is not { } aboveContainer)
        {
            return null;
        }

        var system = aboveContainer.Leaf.Value.Equals("System", StringComparison.OrdinalIgnoreCase)
            && aboveContainer.Leaf.Type.Equals("CN", StringComparison.OrdinalIgnoreCase);
        var namingContext = system ? aboveContainer.Parent! : aboveContainer;
        var partition = new DnsPartition
        {
            NamingContextDn = namingContext.ToString(),
            Kind = system ? DnsPartitionKind.System : KindOf(namingContext),
            Status = DnsPartitionStatus.Read,
            ContainerDn = container.ToString(),
            HasDnsContainer = true,
        };

        try
        {
            await foreach (var obj in reader.SearchAsync(
                ZoneSearch(dn.ToString(), SearchScope.Base, pageSize: 1, SecurityDescriptorRights.Owner),
                cancellationToken).ConfigureAwait(false))
            {
                return ToZone(obj, partition);
            }
        }
        catch (DirectoryException ex) when (ex.Kind is DirectoryErrorKind.NoSuchObject or DirectoryErrorKind.Referral)
        {
            return null;
        }

        return null;
    }

    /// <summary>The application partitions of <c>CN=Partitions</c> with their replica servers.</summary>
    private static async Task<List<(DistinguishedName NamingContext, IReadOnlyList<string> Replicas)>> ApplicationPartitionsAsync(
        IDirectoryReader reader,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var search = new DirectorySearch
        {
            BaseDn = DistinguishedName.Parse(reader.Info.ConfigurationNamingContext).Child("CN", "Partitions").ToString(),
            Scope = SearchScope.OneLevel,
            Filter = LdapFilter.And(
                LdapFilter.Equal(Attr.ObjectClass, DnsAttributes.CrossRefClass),
                LdapFilter.BitAnd(Attr.SystemFlags, NamingContextFlag)),
            Attributes = PartitionAttributes,
            PageSize = pageSize,
        };
        var result = new List<(DistinguishedName, IReadOnlyList<string>)>();
        try
        {
            await foreach (var crossRef in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
            {
                if (((crossRef.GetInt32(Attr.SystemFlags) ?? 0) & DomainFlag) != 0
                    || !DistinguishedName.TryParse(crossRef.GetString(DnsAttributes.NamingContext), out var namingContext)
                    || namingContext.IsRoot
                    || DistinguishedName.AreEqual(namingContext.ToString(), reader.Info.ConfigurationNamingContext)
                    || DistinguishedName.AreEqual(namingContext.ToString(), reader.Info.SchemaNamingContext))
                {
                    continue;
                }

                result.Add((namingContext, ReplicaServers(crossRef)));
            }
        }
        catch (DirectoryException ex) when (ex.Kind is DirectoryErrorKind.NoSuchObject or DirectoryErrorKind.AccessDenied)
        {
            // Without the list of partitions only the CN=System container can be shown.
        }

        return [.. result
            .OrderBy(p => KindOf(p.Item1))
            .ThenBy(p => p.Item1.DnsDomain, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The names of the servers of <c>msDS-NC-Replica-Locations</c> (the parent of each NTDS Settings object).</summary>
    private static IReadOnlyList<string> ReplicaServers(DirectoryObject crossRef) => [.. crossRef
        .GetStrings(DnsAttributes.ReplicaLocations)
        .Select(value => DistinguishedName.TryParse(value, out var dn) && dn.Parent is { IsRoot: false } server ? server.Name : null)
        .OfType<string>()
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Order(StringComparer.OrdinalIgnoreCase)];

    private static DnsPartitionKind KindOf(DistinguishedName namingContext)
    {
        var first = namingContext.Leaf;
        if (first.Type.Equals("DC", StringComparison.OrdinalIgnoreCase))
        {
            if (first.Value.Equals("DomainDnsZones", StringComparison.OrdinalIgnoreCase))
            {
                return DnsPartitionKind.Domain;
            }

            if (first.Value.Equals("ForestDnsZones", StringComparison.OrdinalIgnoreCase))
            {
                return DnsPartitionKind.Forest;
            }
        }

        return DnsPartitionKind.Custom;
    }

    /// <summary>
    /// The state of one application partition: its head, then <c>CN=MicrosoftDNS</c>. Null when it is held and has no such
    /// container (not a DNS partition).
    /// </summary>
    private static async Task<DnsPartition?> ProbeAsync(
        IDirectoryReader reader,
        DistinguishedName namingContext,
        IReadOnlyList<string> replicas,
        CancellationToken cancellationToken)
    {
        var partition = new DnsPartition
        {
            NamingContextDn = namingContext.ToString(),
            Kind = KindOf(namingContext),
            Status = DnsPartitionStatus.Read,
            ReplicaServers = replicas,
        };

        var head = await ExistsAsync(reader, namingContext.ToString(), cancellationToken).ConfigureAwait(false);
        if (head != ObjectState.Found)
        {
            return partition with { Status = head == ObjectState.Denied ? DnsPartitionStatus.AccessDenied : DnsPartitionStatus.NotHeld };
        }

        var container = namingContext.Child("CN", DnsAttributes.MicrosoftDns).ToString();
        return await ExistsAsync(reader, container, cancellationToken).ConfigureAwait(false) switch
        {
            ObjectState.Found => partition with { ContainerDn = container, HasDnsContainer = true },
            ObjectState.Denied => partition with { Status = DnsPartitionStatus.AccessDenied },
            _ => null,
        };
    }

    /// <summary>The older container below <c>CN=System</c>; null when it does not exist.</summary>
    private static async Task<DnsPartition?> ProbeSystemContainerAsync(IDirectoryReader reader, CancellationToken cancellationToken)
    {
        var domain = DistinguishedName.Parse(reader.Info.DefaultNamingContext);
        var container = domain.Child("CN", "System").Child("CN", DnsAttributes.MicrosoftDns).ToString();
        var state = await ExistsAsync(reader, container, cancellationToken).ConfigureAwait(false);
        return state == ObjectState.Missing
            ? null
            : new DnsPartition
            {
                NamingContextDn = domain.ToString(),
                Kind = DnsPartitionKind.System,
                Status = state == ObjectState.Found ? DnsPartitionStatus.Read : DnsPartitionStatus.AccessDenied,
                ContainerDn = state == ObjectState.Found ? container : null,
            };
    }

    private enum ObjectState
    {
        Found,
        Missing,
        Denied,
    }

    private static async Task<ObjectState> ExistsAsync(IDirectoryReader reader, string dn, CancellationToken cancellationToken)
    {
        try
        {
            var found = await reader.GetAsync(dn, ExistenceAttributes, cancellationToken).ConfigureAwait(false);
            return found is null ? ObjectState.Missing : ObjectState.Found;
        }
        catch (DirectoryException ex) when (ex.Kind is DirectoryErrorKind.NoSuchObject or DirectoryErrorKind.Referral)
        {
            return ObjectState.Missing;
        }
        catch (DirectoryException ex) when (ex.Kind == DirectoryErrorKind.AccessDenied)
        {
            return ObjectState.Denied;
        }
    }

    private static DirectorySearch ZoneSearch(string baseDn, SearchScope scope, int pageSize, SecurityDescriptorRights securityParts) => new()
    {
        BaseDn = baseDn,
        Scope = scope,
        Filter = LdapFilter.Equal(Attr.ObjectClass, DnsAttributes.DnsZoneClass),
        Attributes = ZoneAttributes,
        PageSize = pageSize,
        ReadSecurityDescriptor = true,
        SecurityDescriptorParts = securityParts,
    };

    private static async Task<(DnsPartitionStatus Status, List<DnsZone> Zones)> ZonesAsync(
        IDirectoryReader reader,
        DnsPartition partition,
        int pageSize,
        SecurityDescriptorRights securityParts,
        CancellationToken cancellationToken)
    {
        var zones = new List<DnsZone>();
        try
        {
            await foreach (var obj in reader.SearchAsync(
                ZoneSearch(partition.ContainerDn!, SearchScope.OneLevel, pageSize, securityParts),
                cancellationToken).ConfigureAwait(false))
            {
                zones.Add(ToZone(obj, partition));
            }
        }
        catch (DirectoryException ex) when (ex.Kind == DirectoryErrorKind.AccessDenied)
        {
            return (DnsPartitionStatus.AccessDenied, []);
        }
        catch (DirectoryException ex) when (ex.Kind is DirectoryErrorKind.NoSuchObject or DirectoryErrorKind.Referral)
        {
            return (DnsPartitionStatus.NotHeld, []);
        }

        return (DnsPartitionStatus.Read, zones);
    }

    private static DnsZone ToZone(DirectoryObject obj, DnsPartition partition)
    {
        var rawName = obj.GetString(Attr.Name) ?? obj.Dn.Name;
        var values = obj.TryGet(DnsAttributes.DnsProperty, out var property)
            ? property.Select(value => (ReadOnlyMemory<byte>)(value as byte[] ?? []))
            : [];
        var properties = DnsZoneProperties.Parse(values);
        var (owner, aces) = DnsOwner.Read(obj);
        return new DnsZone
        {
            Dn = obj.DistinguishedName,
            Name = DnsText.Printable(rawName),
            Kind = DnsZone.KindOf(rawName, properties.ZoneType),
            Partition = partition,
            Properties = properties,
            OwnerSid = owner,
            Aces = aces,
        };
    }
}
