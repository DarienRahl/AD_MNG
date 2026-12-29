using System.Globalization;
using AdMng.Core.PrivilegedAccess;

namespace AdMng.Core.DnsZones.Review;

/// <summary>The settings of one run of the DNS security review (docs/dev/n1b-dns-security.md 4.1).</summary>
public sealed record DnsReviewOptions
{
    /// <summary>LDAP page size.</summary>
    public int PageSize { get; init; } = 500;

    /// <summary>"Inactive for more than N days" (K1's rule, from the settings): a computer counts as inactive after it.</summary>
    public int InactiveDays { get; init; } = 90;

    /// <summary>How many stale-looking records make a zone with aging off a finding (at least 1).</summary>
    public int StaleThreshold { get; init; } = 1;

    /// <summary>At most this many example names, group members or records are kept per finding.</summary>
    public int ExampleLimit { get; init; } = 20;

    /// <summary>The operator's level overrides of the privileged groups (the trustee classification uses them).</summary>
    public IReadOnlyDictionary<string, PrivilegeLevel> LevelOverrides { get; init; } =
        new Dictionary<string, PrivilegeLevel>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The values brought into range.</summary>
    public DnsReviewOptions Normalized() => this with
    {
        PageSize = Math.Clamp(PageSize, 1, 5000),
        InactiveDays = Math.Clamp(InactiveDays, 1, 3650),
        StaleThreshold = Math.Max(1, StaleThreshold),
        ExampleLimit = Math.Clamp(ExampleLimit, 1, 1000),
    };
}

/// <summary>What the review is doing.</summary>
public enum DnsReviewStage
{
    /// <summary>Partitions, zones and the zones' access lists.</summary>
    Zones,

    /// <summary>Object types, domain SIDs, the group graph.</summary>
    Principals,

    /// <summary>The computer accounts (only when a zone has aging off).</summary>
    Computers,

    /// <summary>The records of the forward and reverse zones.</summary>
    Records,

    /// <summary>The members of DnsAdmins and DnsUpdateProxy and the accounts named in access lists.</summary>
    Groups,
}

/// <summary>Where a run is. Counts only.</summary>
/// <param name="Stage">The stage.</param>
/// <param name="ZonesDone">Zones whose records were read (stage <see cref="DnsReviewStage.Records"/>).</param>
/// <param name="ZoneCount">Zones whose records are to be read.</param>
/// <param name="RecordsRead">Records read so far.</param>
public sealed record DnsReviewProgress(DnsReviewStage Stage, int ZonesDone = 0, int ZoneCount = 0, int RecordsRead = 0)
{
    public override string ToString() => string.Create(
        CultureInfo.InvariantCulture,
        $"{nameof(DnsReviewProgress)}({Stage} {ZonesDone}/{ZoneCount}, {RecordsRead} records)");
}
