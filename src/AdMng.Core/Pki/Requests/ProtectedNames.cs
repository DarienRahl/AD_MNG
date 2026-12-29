using System.Globalization;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;

namespace AdMng.Core.Pki.Requests;

/// <summary>
/// The names a certificate of this stage must not carry (docs/dev/p2b-certificate-issuance.md 3): the domain controllers of
/// the window's domain (DNS host name, short name and object name) and the DNS names of the domain and the forest root.
/// Names compare case-insensitively, without a trailing dot, and in their punycode form. <see cref="ToString"/> prints counts.
/// </summary>
public sealed record ProtectedNames
{
    public ProtectedNames(IEnumerable<string> hosts, IEnumerable<string> domains)
    {
        ArgumentNullException.ThrowIfNull(hosts);
        ArgumentNullException.ThrowIfNull(domains);
        Hosts = Distinct(hosts);
        Domains = Distinct(domains);
    }

    /// <summary>No protected name (tests).</summary>
    public static ProtectedNames None { get; } = new([], []);

    /// <summary>The DC names.</summary>
    public IReadOnlyList<string> Hosts { get; }

    /// <summary>The domain DNS names.</summary>
    public IReadOnlyList<string> Domains { get; }

    /// <summary>The names of the window's domain controllers and domains.</summary>
    public static ProtectedNames Of(SessionInfo info, IEnumerable<PkiDomainController> controllers)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(controllers);
        var hosts = new List<string>();
        foreach (var controller in controllers)
        {
            if (controller.HostName is { Length: > 0 } host)
            {
                hosts.Add(host);
                var dot = host.IndexOf('.', StringComparison.Ordinal);
                if (dot > 0)
                {
                    hosts.Add(host[..dot]);
                }
            }

            if (DistinguishedName.TryParse(controller.Dn, out var dn) && !dn.IsRoot)
            {
                hosts.Add(dn.Name);
            }
        }

        var domains = new List<string> { info.DomainDnsName };
        if (info.RootDomainNamingContext is { Length: > 0 } root && DistinguishedName.TryParse(root, out var rootDn))
        {
            domains.Add(rootDn.DnsDomain);
        }

        return new ProtectedNames(hosts, domains);
    }

    /// <summary><paramref name="name"/> is a DC name or a domain name.</summary>
    public bool Matches(string? name)
    {
        var normalized = Normalize(name);
        return normalized.Length > 0
            && (Hosts.Contains(normalized, StringComparer.Ordinal) || Domains.Contains(normalized, StringComparer.Ordinal));
    }

    /// <summary>
    /// The wildcard <paramref name="name"/> (<c>*.rest</c>) stands for a domain controller's DNS name: a server with its key
    /// could answer as that DC.
    /// </summary>
    public bool WildcardCovers(string? name)
    {
        var normalized = Normalize(name);
        if (!normalized.StartsWith("*.", StringComparison.Ordinal))
        {
            return false;
        }

        var parent = normalized[2..];
        return Hosts.Any(h => h.IndexOf('.', StringComparison.Ordinal) is > 0 and var dot
            && string.Equals(h[(dot + 1)..], parent, StringComparison.Ordinal));
    }

    /// <summary>Counts only (directory data).</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(ProtectedNames)}({Hosts.Count} hosts, {Domains.Count} domains)");

    /// <summary>The comparison form: trimmed, without a trailing dot, punycode, lower case (empty when it is no name).</summary>
    internal static string Normalize(string? name)
    {
        var trimmed = name?.Trim().TrimEnd('.') ?? string.Empty;
        if (trimmed.Length == 0 || System.Text.Ascii.IsValid(trimmed))
        {
            return trimmed.ToLowerInvariant();
        }

        try
        {
            return new IdnMapping().GetAscii(trimmed).ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            return trimmed.ToLowerInvariant();
        }
    }

    private static List<string> Distinct(IEnumerable<string> names) =>
        [.. names.Select(Normalize).Where(n => n.Length > 0).Distinct(StringComparer.Ordinal)];
}
