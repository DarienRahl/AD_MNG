using AdMng.Core.Helpdesk;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.Helpdesk;

/// <summary>One setting of a password policy (label, value).</summary>
public sealed record PolicySettingViewModel(string Label, string Value);

/// <summary>Texts shared by the helpdesk pages and windows.</summary>
internal static class HelpdeskText
{
    /// <summary>A moment in local time with seconds ("3.11.2026 08:34:01"), empty for null.</summary>
    public static string Moment(ILocalizer localizer, DateTimeOffset? time, TimeZoneInfo zone) =>
        time is { } t ? TimeZoneInfo.ConvertTime(t, zone).ToString("G", localizer.Culture) : string.Empty;

    /// <summary>The settings of a policy in the order of the Group Policy editor.</summary>
    public static IReadOnlyList<PolicySettingViewModel> Settings(ILocalizer localizer, PasswordPolicy policy)
    {
        PolicySettingViewModel Row(string key, string value) => new(localizer[key], value);
        string OnOff(bool value) => localizer[value ? L.Helpdesk.PolicyEnabled : L.Helpdesk.PolicyDisabled];
        return
        [
            Row(L.Helpdesk.PolicyMinimumLength, PageStatusText.Count(
                localizer, policy.MinimumLength, L.Helpdesk.PolicyCharactersOne, L.Helpdesk.PolicyCharactersFew, L.Helpdesk.PolicyCharactersMany)),
            Row(L.Helpdesk.PolicyHistory, PageStatusText.Count(
                localizer, policy.HistoryLength, L.Helpdesk.PolicyPasswordsOne, L.Helpdesk.PolicyPasswordsFew, L.Helpdesk.PolicyPasswordsMany)),
            Row(L.Helpdesk.PolicyComplexity, OnOff(policy.ComplexityRequired)),
            Row(L.Helpdesk.PolicyReversible, OnOff(policy.ReversibleEncryption)),
            Row(L.Helpdesk.PolicyMinimumAge, policy.MinimumAge == TimeSpan.Zero ? localizer[L.Helpdesk.PolicyNoMinimumAge] : Span(localizer, policy.MinimumAge)),
            Row(L.Helpdesk.PolicyMaximumAge, policy.MaximumAge is { } maximum ? Span(localizer, maximum) : localizer[L.Helpdesk.PolicyNeverExpires]),
            Row(L.Helpdesk.PolicyThreshold, policy.LockoutThreshold == 0
                ? localizer[L.Helpdesk.PolicyNeverLocked]
                : PageStatusText.Count(
                    localizer, policy.LockoutThreshold, L.Helpdesk.PolicyAttemptsOne, L.Helpdesk.PolicyAttemptsFew, L.Helpdesk.PolicyAttemptsMany)),
            Row(L.Helpdesk.PolicyDuration, policy.LockoutDuration is { } duration ? Span(localizer, duration) : localizer[L.Helpdesk.PolicyUntilUnlocked]),
            Row(L.Helpdesk.PolicyWindow, Span(localizer, policy.LockoutObservationWindow)),
        ];
    }

    /// <summary>A span in the largest unit that holds it exactly: days, hours or minutes, in the plural forms.</summary>
    public static string Span(ILocalizer localizer, TimeSpan span)
    {
        if (span > TimeSpan.Zero && span.Ticks % TimeSpan.TicksPerDay == 0)
        {
            return PageStatusText.Count(localizer, (int)span.TotalDays, L.Helpdesk.DaysOne, L.Helpdesk.DaysFew, L.Helpdesk.DaysMany);
        }

        if (span > TimeSpan.Zero && span.Ticks % TimeSpan.TicksPerHour == 0)
        {
            return PageStatusText.Count(localizer, (int)span.TotalHours, L.Helpdesk.HoursOne, L.Helpdesk.HoursFew, L.Helpdesk.HoursMany);
        }

        return PageStatusText.Count(
            localizer, (int)Math.Round(span.TotalMinutes), L.Helpdesk.MinutesOne, L.Helpdesk.MinutesFew, L.Helpdesk.MinutesMany);
    }
}
