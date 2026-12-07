using System.Globalization;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;

namespace AdMng.Presentation.Tests.Settings;

/// <summary>
/// N2 of the settings renewal (docs/dev/v5-settings.md): how long a notice in the corner of the window stays. Errors stay
/// longest, <em>Longer</em> doubles every time, <em>Until I close them</em> sets no time at all (the fifth notice still
/// pushes out the oldest - the Windows UI test of the toast service keeps that).
/// </summary>
public class NotificationDurationsTests
{
    [Theory]
    [InlineData(NotificationSeverity.Error, 12)]
    [InlineData(NotificationSeverity.Warning, 8)]
    [InlineData(NotificationSeverity.Success, 5)]
    [InlineData(NotificationSeverity.Info, 5)]
    public void Normal_KeepsErrorsLongest(NotificationSeverity severity, int seconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(seconds), NotificationDurations.Of(severity, NotificationDurationChoice.Normal));
    }

    [Theory]
    [InlineData(NotificationSeverity.Error, 24)]
    [InlineData(NotificationSeverity.Warning, 16)]
    [InlineData(NotificationSeverity.Success, 10)]
    [InlineData(NotificationSeverity.Info, 10)]
    public void Longer_DoublesEachTime(NotificationSeverity severity, int seconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(seconds), NotificationDurations.Of(severity, NotificationDurationChoice.Longer));
    }

    [Theory]
    [InlineData(NotificationSeverity.Error)]
    [InlineData(NotificationSeverity.Warning)]
    [InlineData(NotificationSeverity.Success)]
    [InlineData(NotificationSeverity.Info)]
    public void UntilClosed_SetsNoTime(NotificationSeverity severity)
    {
        Assert.Null(NotificationDurations.Of(severity, NotificationDurationChoice.UntilClosed));
    }

    [Fact]
    public void NewSettings_KeepTheNormalTimes()
    {
        Assert.Equal(NotificationDurationChoice.Normal, new AppSettings().NotificationDuration);
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("pl-PL")]
    public void TheComboNamesTheTimesOfEachChoice(string culture)
    {
        // "Normal (5–12 s)", "Dłużej (10–24 s)": the shortest and the longest time of each choice, in both languages.
        var localizer = new ResxLocalizer(CultureInfo.GetCultureInfo(culture));
        foreach (var choice in new[] { NotificationDurationChoice.Normal, NotificationDurationChoice.Longer })
        {
            var times = Enum.GetValues<NotificationSeverity>().Select(s => NotificationDurations.Of(s, choice)!.Value.TotalSeconds).ToList();
            Assert.Contains($"({times.Min()}–{times.Max()} s)", localizer[DisplayNames.NotificationDurationKey(choice)], StringComparison.Ordinal);
        }
    }
}
