using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.UserMessages;

/// <summary>
/// The time zones of <em>Time zone of dates</em> (design note docs/dev/v5-settings.md D17): listed by display name, stored as
/// IANA ids. Windows lists its own ids, so each zone is mapped with <see cref="TimeZoneInfo.TryConvertWindowsIdToIanaId(string, out string?)"/>
/// (as the Watchdog's TimeZoneResolver does); a stored id that is not one of the IANA ids of the list - a Windows id written
/// by hand, a zone this computer does not know - is listed as its own entry, so opening and saving never changes it.
/// </summary>
internal static class TimeZoneChoices
{
    /// <summary>The zones of this computer by display name, the value an IANA id (each id once, in the system's order).</summary>
    public static List<Option<string>> Create()
    {
        var choices = new List<Option<string>>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        IEnumerable<TimeZoneInfo> zones;
        try
        {
            zones = TimeZoneInfo.GetSystemTimeZones();
        }
        catch (Exception ex) when (ex is InvalidTimeZoneException or System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
            zones = [];
        }

        foreach (var zone in zones)
        {
            var iana = zone.HasIanaId ? zone.Id : TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out var converted) ? converted : null;
            if (iana is { Length: > 0 } && seen.Add(iana))
            {
                choices.Add(new Option<string>(iana, zone.DisplayName));
            }
        }

        return choices;
    }

    /// <summary>
    /// The entry of <paramref name="stored"/> in <paramref name="choices"/>; one is added when the list has no entry with
    /// exactly that id: named after the zone it stands for and the id (<em>(UTC+01:00) … (Central European Standard Time)</em>),
    /// so it never reads like the listed zone it may stand for, or after the id alone for a zone this computer does not know.
    /// </summary>
    public static Option<string> Select(IList<Option<string>> choices, string? stored, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(localizer);
        var id = Id(stored);
        if (choices.FirstOrDefault(c => string.Equals(c.Value, id, StringComparison.Ordinal)) is { } listed)
        {
            return listed;
        }

        var own = new Option<string>(id, Find(id) is { } zone ? localizer.Format(L.Settings.TimeZoneOwnEntry, zone.DisplayName, id) : id);
        choices.Add(own);
        return own;
    }

    /// <summary>
    /// The display name of the zone of <paramref name="stored"/> (the default zone when it is empty), as the list names it;
    /// the id itself for a zone this computer does not know. The tool tips of the card (D9) use it.
    /// </summary>
    public static string DisplayName(string? stored)
    {
        var id = Id(stored);
        return Find(id)?.DisplayName ?? id;
    }

    private static string Id(string? stored) =>
        string.IsNullOrWhiteSpace(stored) ? Core.Messaging.UserMessageFields.DefaultTimeZoneId : stored.Trim();

    private static TimeZoneInfo? Find(string id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException or System.Security.SecurityException or IOException
            or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}
