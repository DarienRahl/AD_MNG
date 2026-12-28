namespace AdMng.Core.DnsZones.Changes;

/// <summary>Why a name is protected: a change of it needs a typed confirmation (docs/dev/n2-dns-writes.md 3.4).</summary>
public enum DnsNameProtection
{
    None,

    /// <summary>The zone itself (<c>@</c>): its NS, SOA and address records.</summary>
    Apex,

    /// <summary>A name by which clients find domain controllers.</summary>
    Locator,

    /// <summary>The host name of a domain controller of the window's domain.</summary>
    DomainController,
}

/// <summary>The protected and the sensitive names of a zone.</summary>
public static class DnsProtectedNames
{
    private static readonly string[] LocatorServices = ["_ldap", "_kerberos", "_kpasswd", "_gc"];

    private static readonly string[] LocatorSubtrees = ["_msdcs", "_sites", "DomainDnsZones", "ForestDnsZones"];

    /// <summary>Why the node <paramref name="nodeName"/> of <paramref name="zoneName"/> is protected.</summary>
    /// <param name="nodeName">The relative node name.</param>
    /// <param name="zoneName">The zone name.</param>
    /// <param name="domainControllers">The host names of the domain controllers, with or without the trailing dot.</param>
    public static DnsNameProtection Of(string nodeName, string zoneName, IEnumerable<string> domainControllers)
    {
        ArgumentNullException.ThrowIfNull(nodeName);
        ArgumentNullException.ThrowIfNull(zoneName);
        ArgumentNullException.ThrowIfNull(domainControllers);
        if (nodeName == "@")
        {
            return DnsNameProtection.Apex;
        }

        var fullName = DnsRecordRules.FullName(nodeName, zoneName);
        if (IsLocator(nodeName, fullName))
        {
            return DnsNameProtection.Locator;
        }

        return domainControllers.Any(dc => fullName.Equals(dc.TrimEnd('.'), StringComparison.OrdinalIgnoreCase))
            ? DnsNameProtection.DomainController
            : DnsNameProtection.None;
    }

    /// <summary>
    /// <c>*</c> (answers every unknown name) and <c>wpad</c> (web proxy auto discovery): the first label of the name.
    /// </summary>
    public static bool IsWildcardOrWpad(string nodeName)
    {
        ArgumentNullException.ThrowIfNull(nodeName);
        var first = nodeName.Split('.')[0];
        return first == "*" || first.Equals("wpad", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsLocator(string nodeName, string fullName)
    {
        if (nodeName.Equals("gc", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var labels = fullName.Split('.');
        for (var i = 0; i < labels.Length; i++)
        {
            if (LocatorSubtrees.Contains(labels[i], StringComparer.OrdinalIgnoreCase))
            {
                return true;
            }

            if (i + 1 < labels.Length
                && LocatorServices.Contains(labels[i], StringComparer.OrdinalIgnoreCase)
                && (labels[i + 1].Equals("_tcp", StringComparison.OrdinalIgnoreCase) || labels[i + 1].Equals("_udp", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }
}
