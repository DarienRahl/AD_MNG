using System.Globalization;
using AdMng.Core.ActiveDirectory;

namespace AdMng.Core.DnsZones.Review;

/// <summary>What the stale rule says about one name.</summary>
internal enum DnsHostJudgement
{
    /// <summary>The apex, a service name, <c>gc</c>, <c>DomainDnsZones</c> and the like.</summary>
    NotJudged,

    /// <summary>A name of another domain (also of a child domain of the forest) or outside the window's.</summary>
    OutsideDomain,

    /// <summary>An enabled, active computer has the name.</summary>
    Served,

    /// <summary>No enabled, active computer has it.</summary>
    LooksStale,
}

/// <summary>The computer names of the window's domain and whether an enabled, active computer has them.</summary>
internal sealed class DnsComputerIndex
{
    private readonly Dictionary<string, bool> _byHost = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, bool> _bySam = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>How many computer accounts were added.</summary>
    public int Count { get; private set; }

    /// <summary>Adds a computer; <paramref name="active"/> = enabled and not inactive.</summary>
    public void Add(string? dnsHostName, string? samAccountName, bool active)
    {
        Count++;
        if (dnsHostName is { Length: > 0 })
        {
            Merge(_byHost, dnsHostName.TrimEnd('.'), active);
        }

        if (samAccountName is { Length: > 0 })
        {
            Merge(_bySam, samAccountName, active);
        }
    }

    public bool HasActiveHost(string name) => _byHost.TryGetValue(name, out var active) && active;

    /// <summary><c>sAMAccountName</c> is the label with a <c>$</c>.</summary>
    public bool HasActiveAccount(string label) => _bySam.TryGetValue(label + "$", out var active) && active;

    private static void Merge(Dictionary<string, bool> map, string key, bool active) =>
        map[key] = active || (map.TryGetValue(key, out var existing) && existing);

    /// <summary>The count only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{nameof(DnsComputerIndex)}({Count} computers)");
}

/// <summary>
/// "Looks stale" with aging off (docs/dev/n1b-dns-security.md 3.2): time stamps are not refreshed then, so their age proves
/// nothing - a dynamic record looks stale when no enabled, active computer of the window's domain has the name it stands
/// for.
/// </summary>
internal static class DnsStaleRule
{
    private static readonly string[] ServiceNames = ["gc", "DomainDnsZones", "ForestDnsZones", "@"];

    /// <summary>K1's "inactive": enabled and no logon for more than N days, or never and created N days ago or longer.</summary>
    public static bool IsActive(
        UserAccountControl accountControl,
        DateTimeOffset? lastLogon,
        DateTimeOffset? created,
        int inactiveDays,
        DateTimeOffset now)
    {
        if ((accountControl & UserAccountControl.AccountDisable) != 0)
        {
            return false;
        }

        var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (lastLogon is { } logon)
        {
            return today.DayNumber - DateOnly.FromDateTime(logon.UtcDateTime).DayNumber <= inactiveDays;
        }

        return created is not { } made || today.DayNumber - DateOnly.FromDateTime(made.UtcDateTime).DayNumber < inactiveDays;
    }

    /// <summary>Judges the host name a record stands for.</summary>
    /// <param name="name">A fully qualified name, with or without the trailing dot.</param>
    /// <param name="domain">The window's DNS domain name.</param>
    /// <param name="otherDomains">The DNS names of the other domains of the forest.</param>
    /// <param name="computers">The computer accounts of the window's domain.</param>
    public static DnsHostJudgement Judge(string name, string domain, IReadOnlyCollection<string> otherDomains, DnsComputerIndex computers)
    {
        var host = name.TrimEnd('.');
        if (string.Equals(host, domain, StringComparison.OrdinalIgnoreCase))
        {
            return DnsHostJudgement.NotJudged;
        }

        if (!IsBelow(host, domain)
            || otherDomains.Any(other => other.Length > domain.Length && (IsBelow(host, other) || string.Equals(host, other, StringComparison.OrdinalIgnoreCase))))
        {
            return DnsHostJudgement.OutsideDomain;
        }

        var relative = host[..^(domain.Length + 1)];
        if (ServiceNames.Contains(relative, StringComparer.OrdinalIgnoreCase)
            || relative.Split('.').Any(label => label.StartsWith('_')))
        {
            return DnsHostJudgement.NotJudged;
        }

        return computers.HasActiveHost(host) || (!relative.Contains('.', StringComparison.Ordinal) && computers.HasActiveAccount(relative))
            ? DnsHostJudgement.Served
            : DnsHostJudgement.LooksStale;
    }

    private static bool IsBelow(string name, string domain) =>
        name.Length > domain.Length + 1
        && name.EndsWith(domain, StringComparison.OrdinalIgnoreCase)
        && name[name.Length - domain.Length - 1] == '.';
}
