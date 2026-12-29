using System.Globalization;
using AdMng.Core.Computers.Remote;
using AdMng.Core.Dhcp;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.Dhcp;

/// <summary>The display rules of the DHCP documents: numbers, percentages, dates, durations and the errors of a server.</summary>
internal static class DhcpDisplay
{
    public static string NoValue(ILocalizer localizer) => localizer[L.Dhcp.NoValue];

    public static string Number(ILocalizer localizer, long? value) =>
        value is { } number ? number.ToString("N0", localizer.Culture) : NoValue(localizer);

    /// <summary>"90%"; rounded down, so that a scope with a free address never shows 100%.</summary>
    public static string Percent(ILocalizer localizer, double? value) => value is { } percent && double.IsFinite(percent)
        ? localizer.Format(L.Dhcp.Percent, Math.Floor(percent).ToString("N0", localizer.Culture))
        : NoValue(localizer);

    /// <summary>A date and time, local, or "–".</summary>
    public static string Date(ILocalizer localizer, DateTimeOffset? value) =>
        value is { } date ? date.ToLocalTime().ToString("g", localizer.Culture) : NoValue(localizer);

    /// <summary>A lease duration: whole days, else whole hours, else minutes.</summary>
    public static string Duration(ILocalizer localizer, TimeSpan? value)
    {
        if (value is not { } duration || duration < TimeSpan.Zero)
        {
            return NoValue(localizer);
        }

        var minutes = (long)duration.TotalMinutes;
        if (minutes > 0 && minutes % (24 * 60) == 0)
        {
            return localizer.Format(L.Dhcp.Days, (minutes / (24 * 60)).ToString("N0", localizer.Culture));
        }

        return minutes > 0 && minutes % 60 == 0
            ? localizer.Format(L.Dhcp.Hours, (minutes / 60).ToString("N0", localizer.Culture))
            : localizer.Format(L.Dhcp.Minutes, minutes.ToString("N0", localizer.Culture));
    }

    /// <summary>The value of an option: the lease time (standard option 51) is a number of seconds, shown as a duration.</summary>
    public static string OptionValue(ILocalizer localizer, DhcpOptionValue option)
    {
        if (option.OptionId == DhcpOptions.LeaseTime && DhcpOptions.IsStandard(option) && option.Values.Count == 1
            && uint.TryParse(option.Values[0], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
        {
            return Duration(localizer, TimeSpan.FromSeconds(seconds));
        }

        return string.Join(", ", option.Values);
    }

    /// <summary>The error of a server read in one sentence.</summary>
    public static string Error(ILocalizer localizer, RemoteErrorKind kind) => localizer[L.Dhcp.ErrorKey(kind)];

    /// <summary>What to do about it; empty for a cancellation.</summary>
    public static string Hint(ILocalizer localizer, RemoteErrorKind kind) =>
        kind == RemoteErrorKind.Cancelled ? string.Empty : localizer[L.Dhcp.HintKey(kind)];

    /// <summary>The error and the hint: "Access denied. The account needs…".</summary>
    public static string ErrorWithHint(ILocalizer localizer, RemoteErrorKind kind)
    {
        var hint = Hint(localizer, kind);
        return hint.Length == 0 ? Error(localizer, kind) : $"{Error(localizer, kind)} {hint}";
    }
}
