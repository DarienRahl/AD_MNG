using AdMng.Presentation.Infrastructure;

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
    /// The entry of <paramref name="stored"/> in <paramref name="choices"/>; one is added (named after the zone it stands for,
    /// or after itself) when the list has no entry with exactly that id.
    /// </summary>
    public static Option<string> Select(IList<Option<string>> choices, string? stored)
    {
        ArgumentNullException.ThrowIfNull(choices);
        var id = string.IsNullOrWhiteSpace(stored) ? Core.Messaging.UserMessageFields.DefaultTimeZoneId : stored.Trim();
        if (choices.FirstOrDefault(c => string.Equals(c.Value, id, StringComparison.Ordinal)) is { } listed)
        {
            return listed;
        }

        string name;
        try
        {
            name = TimeZoneInfo.FindSystemTimeZoneById(id).DisplayName;
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException or System.Security.SecurityException)
        {
            name = id;
        }

        var own = new Option<string>(id, name);
        choices.Add(own);
        return own;
    }
}
