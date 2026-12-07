using System.Text.Json;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Settings;
using AdMng.Presentation.UserMessages;
using AdMng.Presentation.Tests.TestDoubles;
using AdMng.Presentation.Tests.UserMessages;

namespace AdMng.Presentation.Tests.Settings;

/// <summary>
/// The new settings N1–N10 of the settings renewal (design note docs/dev/v5-settings.md section 5): their defaults, how a
/// hand-edited or newer file reads (an unknown name is the default and leaves the rest of the file alone) and the clamps.
/// </summary>
public sealed class NewSettingsTests : IDisposable
{
    private readonly TempAppPaths _paths = new();

    public void Dispose() => _paths.Dispose();

    [Fact]
    public void NewSettings_HaveTheirDefaults()
    {
        var settings = new AppSettings();

        Assert.Equal(StartupChoice.ShowConnectWindow, settings.Startup);
        Assert.Equal(NotificationDurationChoice.Normal, settings.NotificationDuration);
        Assert.Equal(60, settings.Connection.RequestTimeoutSeconds);
        Assert.Equal(10, settings.Connection.ConnectTimeoutSeconds);
        Assert.Equal(30, settings.ExpiringDays);
        Assert.True(settings.ShowFilterChips);
        Assert.Equal(StartLocationChoice.Domain, settings.StartLocation);
        Assert.Null(settings.StartPinnedDn);
        Assert.Equal(CsvSeparatorChoice.Automatic, settings.CsvSeparator);
        Assert.Equal(CsvEncodingChoice.Utf8Bom, settings.CsvEncoding);
        Assert.Equal(MailSeparatorChoice.Semicolon, settings.MailSeparator);
    }

    [Fact]
    public async Task NewSettings_NormalizeHandEditedValues()
    {
        Directory.CreateDirectory(_paths.SettingsDirectory);
        var path = Path.Combine(_paths.SettingsDirectory, JsonSettingsStore.FileName);
        await File.WriteAllTextAsync(
            path,
            """
            {
              "language": "pl",
              "startup": "ConnectToEverything",
              "notificationDuration": 7,
              "connection": { "requestTimeoutSeconds": 5000, "connectTimeoutSeconds": 0 },
              "expiringDays": 1,
              "showFilterChips": false,
              "startLocation": "Pinned",
              "startPinnedDn": "   ",
              "csvSeparator": "Pipe",
              "csvEncoding": null,
              "mailSeparator": "Comma",
              "savedViews": [ { "id": "v1", "name": "Księgowość", "baseDn": "OU=Księgowość,{domain}" } ]
            }
            """,
            TestContext.Current.CancellationToken);
        var store = new JsonSettingsStore(_paths);

        await store.LoadAsync(TestContext.Current.CancellationToken);
        var settings = store.Current;

        // Unknown names read as the defaults; the rest of the file is kept.
        Assert.Equal("pl", settings.Language);
        Assert.Equal("Księgowość", Assert.Single(settings.SavedViews).Name);
        Assert.Equal(StartupChoice.ShowConnectWindow, settings.Startup);
        Assert.Equal(NotificationDurationChoice.Normal, settings.NotificationDuration);
        Assert.Equal(CsvSeparatorChoice.Automatic, settings.CsvSeparator);
        Assert.Equal(CsvEncodingChoice.Utf8Bom, settings.CsvEncoding);
        Assert.Equal(MailSeparatorChoice.Comma, settings.MailSeparator);
        Assert.False(settings.ShowFilterChips);

        // Clamps: 15–120 s, 3–60 s, 2–365 days (2 keeps "w ciągu {0} dni" grammatical).
        Assert.Equal(ConnectionTimeSettings.MaxRequestTimeoutSeconds, settings.Connection.RequestTimeoutSeconds);
        Assert.Equal(ConnectionTimeSettings.MinConnectTimeoutSeconds, settings.Connection.ConnectTimeoutSeconds);
        Assert.Equal(AppSettings.MinExpiringDays, settings.ExpiringDays);
        Assert.Equal(120, ConnectionTimeSettings.MaxRequestTimeoutSeconds);
        Assert.Equal(15, ConnectionTimeSettings.MinRequestTimeoutSeconds);
        Assert.Equal(3, ConnectionTimeSettings.MinConnectTimeoutSeconds);
        Assert.Equal(60, ConnectionTimeSettings.MaxConnectTimeoutSeconds);
        Assert.Equal(2, AppSettings.MinExpiringDays);
        Assert.Equal(365, AppSettings.MaxExpiringDays);

        // "A pinned container" without a container opens the domain.
        Assert.Equal(StartLocationChoice.Domain, settings.StartLocation);
        Assert.Null(settings.StartPinnedDn);

        // A missing "connection" object and other locations: the defaults, a DN only with "pinned", a DN that is not one dropped.
        var other = new AppSettings { Connection = null!, StartLocation = StartLocationChoice.LastContainer, StartPinnedDn = "OU=Kraków,DC=contoso,DC=test" };
        other.Normalize();
        Assert.Equal(60, other.Connection.RequestTimeoutSeconds);
        Assert.Null(other.StartPinnedDn);
        var pinned = new AppSettings { StartLocation = StartLocationChoice.Pinned, StartPinnedDn = " OU=Kraków,DC=contoso,DC=test " };
        pinned.Normalize();
        Assert.Equal("OU=Kraków,DC=contoso,DC=test", pinned.StartPinnedDn);
        Assert.Equal(StartLocationChoice.Pinned, pinned.StartLocation);
        var broken = new AppSettings { StartLocation = StartLocationChoice.Pinned, StartPinnedDn = "to nie jest DN" };
        broken.Normalize();
        Assert.Equal(StartLocationChoice.Domain, broken.StartLocation);
        Assert.Null(broken.StartPinnedDn);
        var outOfRange = new AppSettings { ExpiringDays = 10_000, Startup = (StartupChoice)42 };
        outOfRange.Connection.RequestTimeoutSeconds = 1;
        outOfRange.Connection.ConnectTimeoutSeconds = 1000;
        outOfRange.Normalize();
        Assert.Equal(365, outOfRange.ExpiringDays);
        Assert.Equal(15, outOfRange.Connection.RequestTimeoutSeconds);
        Assert.Equal(60, outOfRange.Connection.ConnectTimeoutSeconds);
        Assert.Equal(StartupChoice.ShowConnectWindow, outOfRange.Startup);

        // The names are written, never numbers.
        var json = JsonSettingsStore.Serialize(new AppSettings { CsvSeparator = CsvSeparatorChoice.Tab, MailSeparator = MailSeparatorChoice.NewLine });
        using var document = JsonDocument.Parse(json);
        Assert.Equal("Tab", document.RootElement.GetProperty("csvSeparator").GetString());
        Assert.Equal("NewLine", document.RootElement.GetProperty("mailSeparator").GetString());
        Assert.Equal("ShowConnectWindow", document.RootElement.GetProperty("startup").GetString());
        Assert.Equal(60, document.RootElement.GetProperty("connection").GetProperty("requestTimeoutSeconds").GetInt32());
    }

    [Fact]
    public async Task TimeZone_DefaultIsTheListedEntry_AndNoChange()
    {
        // D17: the list holds this computer's zones by display name, the value an IANA id. On Windows the system ids are
        // Windows ids ("Central European Standard Time"), so the stored default Europe/Warsaw must be the entry the list
        // made from them - not an entry of its own - and opening the window is no change. The Windows job runs this test.
        var scenario = await MessageScenario.CreateAsync();
        using var settings = scenario.Factory.CreateSettings();
        var messages = settings.Messages!;

        Assert.Equal("Europe/Warsaw", messages.TimeZone.Value);
        Assert.Single(messages.TimeZones, z => z.Value == messages.TimeZone.Value);
        Assert.Equal(TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw").DisplayName, messages.TimeZone.Text);
        Assert.DoesNotContain("(Europe/Warsaw)", messages.TimeZone.Text, StringComparison.Ordinal);
        Assert.Equal(0, settings.UnsavedCount);
        Assert.False(settings.Cards["messages.timeZone"].IsCustom);
    }

    [Fact]
    public void TimeZone_OwnEntryCarriesItsId_SoTheListNeverShowsTwoEqualLines()
    {
        var localizer = new ResxLocalizer(System.Globalization.CultureInfo.GetCultureInfo("en-US"));
        var warsaw = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw").DisplayName;

        // A listed id is the listed entry.
        var choices = new List<Option<string>> { new("Europe/Warsaw", warsaw) };
        Assert.Same(choices[0], TimeZoneChoices.Select(choices, "Europe/Warsaw", localizer));
        Assert.Same(choices[0], TimeZoneChoices.Select(choices, null, localizer));

        // A stored id the list lacks - a Windows id written by hand, another spelling of a listed zone - is its own entry,
        // named after the zone it stands for and the id, so it never reads like the listed zone.
        var own = TimeZoneChoices.Select(choices, "Europe/Berlin", localizer);
        Assert.Equal("Europe/Berlin", own.Value);
        Assert.Equal($"{TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin").DisplayName} (Europe/Berlin)", own.Text);
        Assert.Equal(2, choices.Count);

        // A zone this computer does not know is named after its id alone.
        var unknown = TimeZoneChoices.Select(choices, "Mars/Olympus_Mons", localizer);
        Assert.Equal("Mars/Olympus_Mons", unknown.Text);

        // The tool tips of the card name a zone as the list does.
        Assert.Equal(warsaw, TimeZoneChoices.DisplayName("Europe/Warsaw"));
        Assert.Equal(warsaw, TimeZoneChoices.DisplayName(null));
        Assert.Equal("Mars/Olympus_Mons", TimeZoneChoices.DisplayName("Mars/Olympus_Mons"));
    }
}
