using AdMng.Presentation.Settings;

namespace AdMng.Presentation.Services;

/// <summary>
/// How long a notice in the corner of a window stays (settings renewal N2, docs/dev/v5-settings.md; WCAG 2.2.1 Timing
/// Adjustable): errors longest, warnings longer than confirmations. <em>Longer</em> doubles each time, <em>Until I close
/// them</em> sets none - such a notice is still pushed out by the fifth one, as every notice is.
/// </summary>
public static class NotificationDurations
{
    /// <summary>The time on screen of a notice of <paramref name="severity"/>, or null when it stays until it is closed.</summary>
    public static TimeSpan? Of(NotificationSeverity severity, NotificationDurationChoice choice)
    {
        var normal = severity switch
        {
            NotificationSeverity.Error => TimeSpan.FromSeconds(12),
            NotificationSeverity.Warning => TimeSpan.FromSeconds(8),
            _ => TimeSpan.FromSeconds(5),
        };
        return choice switch
        {
            NotificationDurationChoice.UntilClosed => null,
            NotificationDurationChoice.Longer => normal * 2,
            _ => normal,
        };
    }
}
