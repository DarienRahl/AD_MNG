using System.Net;
using AdMng.Core.DnsZones;
using AdMng.Presentation.GroupPolicy;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.DnsZones;

/// <summary>The display rules of the DNS documents: dates in the UI culture, aging intervals, addresses.</summary>
internal static class DnsDisplay
{
    /// <summary>A date and time, local, or "–".</summary>
    public static string Date(ILocalizer localizer, DateTimeOffset? value) =>
        value is { } date ? date.ToLocalTime().ToString("g", localizer.Culture) : localizer[L.DnsZones.NoValue];

    /// <summary>An interval of aging: whole days, else hours.</summary>
    public static string Interval(ILocalizer localizer, TimeSpan value)
    {
        var hours = (long)value.TotalHours;
        return hours % 24 == 0 && hours > 0
            ? localizer.Format(L.DnsZones.IntervalDays, (hours / 24).ToString("N0", localizer.Culture))
            : localizer.Format(L.DnsZones.IntervalHours, hours.ToString("N0", localizer.Culture));
    }

    /// <summary>
    /// The owner of a zone or name: a well-known principal by its name in the current language, an account by the name that
    /// was resolved, else its SID; "–" when the account may not read it.
    /// </summary>
    public static string Owner(ILocalizer localizer, IReadOnlyDictionary<string, string> names, string? sid) =>
        sid is not null && TrusteeNames.WellKnown(localizer, sid) is { } known ? known : TrusteeNames.NameOf(names, sid);

    public static string Addresses(IReadOnlyList<IPAddress> addresses) => string.Join(", ", addresses);

    /// <summary>"DomainDnsZones.contoso.test (domain partition)".</summary>
    public static string Partition(ILocalizer localizer, DnsPartition partition) =>
        localizer.Format(L.DnsZones.PartitionText, partition.Name, localizer[L.DnsZones.PartitionKindKey(partition.Kind)]);
}
