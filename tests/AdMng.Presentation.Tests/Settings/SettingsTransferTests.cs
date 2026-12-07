using System.Globalization;
using System.Text.Json.Nodes;
using AdMng.Core.Cards;
using AdMng.Core.Messaging;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Settings.Catalog;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.TestDoubles;
using AdMng.Presentation.Tests.UserMessages;

namespace AdMng.Presentation.Tests.Settings;

/// <summary>
/// Export and import of the settings (design note docs/dev/v5-settings.md D15, unit 4): the file holds preferences and
/// configuration only - the operator's own addresses and the SMTP server only when ticked, the saved connections only when
/// ticked, never a library, remembered state, a trust decision, the Watchdog address or a password; an import goes into the
/// draft only, refuses other and large files, never sets trust, falls back to the safe choice where this computer has not
/// confirmed it, and importing the same file twice changes nothing the second time.
/// </summary>
public sealed class SettingsTransferTests : IDisposable
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "admng-transfer-" + Guid.NewGuid().ToString("N"))).FullName;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Export_HasNoLibraryStateTrustPasswordOrWatchdogAddress()
    {
        var saved = SettingsCatalogTests.Different();
        saved.ConnectionProfiles =
        [
            new ConnectionProfile { Name = "Łódź", Domain = "contoso.test", UserName = "Administrator@contoso.test", Authentication = Core.Directory.AuthenticationMode.SimpleBind },
        ];
        saved.CardAssignment.Confirm();
        saved.AddRecentContainer("OU=Gdańsk,DC=contoso,DC=test");

        // Every box ticked: still none of what must never travel.
        var json = SettingsTransfer.Export(saved, SettingsTransfer.Groups(mailSender: true, connections: true), "0.18.0");
        var file = JsonNode.Parse(json)!.AsObject();
        Assert.Equal("AdMng.Settings", (string?)file["format"]);
        Assert.Equal(1, (int?)file["version"]);
        Assert.Equal("0.18.0", (string?)file["app"]);
        Assert.Equal(["Preferences", "MailSender", "Connections"], file["groups"]!.AsArray().Select(g => (string?)g));

        // Each value in the file is one of an exported descriptor: preferences and configuration, the saved connections.
        var leaves = Leaves(file["settings"]!.AsObject(), string.Empty).ToList();
        Assert.NotEmpty(leaves);
        foreach (var leaf in leaves)
        {
            var descriptor = SettingsCatalog.Descriptors.Single(d => d.Paths.Any(p => leaf == p || leaf.StartsWith(p + ".", StringComparison.Ordinal)));
            Assert.NotEqual(ExportGroup.None, descriptor.ExportGroup);
            Assert.True(descriptor.Kind is SettingKind.Preference or SettingKind.Configuration || descriptor.Id == "connections.saved", leaf);
        }

        // Libraries, remembered state, trust, the Watchdog address: never; and no password (rule 2, D20).
        Assert.DoesNotContain("watchdog", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(new string('A', 64), json, StringComparison.Ordinal);
        Assert.DoesNotContain(new string('B', 64), json, StringComparison.Ordinal);
        Assert.DoesNotContain("pinnedSha256", json, StringComparison.Ordinal);
        Assert.DoesNotContain("insecureTlsConfirmed", json, StringComparison.Ordinal);
        Assert.DoesNotContain("confirmed\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Księgowość", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Gdańsk", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Kuba", json, StringComparison.Ordinal);
        Assert.DoesNotContain("rektor", json, StringComparison.Ordinal);
        Assert.DoesNotContain("columnLayouts", json, StringComparison.Ordinal);
        Assert.DoesNotContain("savedViews", json, StringComparison.Ordinal);
        Assert.DoesNotContain("pinnedContainers", json, StringComparison.Ordinal);
        Assert.DoesNotContain("lastProfileName", json, StringComparison.Ordinal);
        Assert.DoesNotContain("password", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("pwd", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret", json, StringComparison.OrdinalIgnoreCase);

        // What does travel: a preference, the configuration, the card attribute, the user name of a saved connection.
        Assert.Contains("\"theme\": \"Dark\"", json, StringComparison.Ordinal);
        Assert.Contains("uLLegPracCSN", json, StringComparison.Ordinal);
        Assert.Contains("Administrator@contoso.test", json, StringComparison.Ordinal);
        Assert.Contains("smtp.contoso.test", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Export_MailSenderOnlyWhenTicked_ConnectionsOnlyWhenTicked()
    {
        var saved = SettingsCatalogTests.Different();
        saved.UserMessages.FromName = null;

        var neither = Settings(SettingsTransfer.Export(saved, SettingsTransfer.Groups(mailSender: false, connections: false), "0.18.0"));
        Assert.Equal("Dark", (string?)neither["theme"]);
        Assert.Equal(120, (int?)neither["inactiveDays"]);
        Assert.Equal("uLLegPracCSN", (string?)neither["cardAssignment"]!["attribute"]);
        Assert.False(neither.ContainsKey("connectionProfiles"));
        Assert.False(neither["userMessages"]!.AsObject().ContainsKey("fromAddress"));
        Assert.False(neither["userMessages"]!.AsObject().ContainsKey("smtp"));
        Assert.False(neither["userMessages"]!.AsObject().ContainsKey("outlookAccount"));

        // E-mail: the sender, the addresses and the SMTP server - an empty one written out, so an import empties it too.
        var mail = Settings(SettingsTransfer.Export(saved, SettingsTransfer.Groups(mailSender: true, connections: false), "0.18.0"));
        Assert.Equal("helpdesk@contoso.test", (string?)mail["userMessages"]!["fromAddress"]);
        Assert.True(mail["userMessages"]!.AsObject().ContainsKey("fromName"));
        Assert.Null(mail["userMessages"]!["fromName"]);
        Assert.Equal("smtp.contoso.test", (string?)mail["userMessages"]!["smtp"]!["host"]);
        Assert.Equal("helpdesk@contoso.test", (string?)mail["userMessages"]!["smtp"]!["userName"]);
        Assert.False(mail.ContainsKey("connectionProfiles"));

        var connections = Settings(SettingsTransfer.Export(saved, SettingsTransfer.Groups(mailSender: false, connections: true), "0.18.0"));
        Assert.Equal("Łódź", (string?)connections["connectionProfiles"]![0]!["name"]);
        Assert.False(connections["userMessages"]!.AsObject().ContainsKey("smtp"));
    }

    [Fact]
    public async Task Import_RefusesOtherFilesAndLargeFiles()
    {
        var views = await WriteAsync("views.json", "{ \"format\": \"AdMng.Views\", \"version\": 1, \"views\": [] }");
        var text = await WriteAsync("notes.json", "To nie jest JSON – zażółć gęślą jaźń.");
        var noSettings = await WriteAsync("empty.json", "{ \"format\": \"AdMng.Settings\", \"version\": 1 }");
        var large = await WriteAsync("large.json",
            "{ \"format\": \"AdMng.Settings\", \"version\": 1, \"settings\": { \"theme\": \"Dark\" }, \"pad\": \"" + new string(' ', (int)SettingsTransfer.MaxFileBytes) + "\" }");

        Assert.Equal(SettingsFileProblem.NotASettingsFile, (await Assert.ThrowsAsync<SettingsFileException>(() => SettingsTransfer.ReadAsync(views, Ct))).Problem);
        Assert.Equal(SettingsFileProblem.NotASettingsFile, (await Assert.ThrowsAsync<SettingsFileException>(() => SettingsTransfer.ReadAsync(text, Ct))).Problem);
        Assert.Equal(SettingsFileProblem.NotASettingsFile, (await Assert.ThrowsAsync<SettingsFileException>(() => SettingsTransfer.ReadAsync(noSettings, Ct))).Problem);
        Assert.Equal(SettingsFileProblem.TooLarge, (await Assert.ThrowsAsync<SettingsFileException>(() => SettingsTransfer.ReadAsync(large, Ct))).Problem);

        // In the window: the line says it, nothing changes.
        var h = await B2Harness.CreateAsync();
        using var settings = h.Factory.CreateSettings();
        foreach (var path in new[] { views, large })
        {
            h.Files.NextOpenPath = path;
            await settings.ImportCommand.ExecuteAsync(null);
            Assert.Equal(PageStatusKind.Error, settings.Status.Current.Kind);
            Assert.Equal("The settings were not imported: This is not a settings file of Sternik AD.", settings.Status.Current.Message);
            Assert.Equal(L.Settings.Transfer.NotASettingsFile, settings.Status.Current.Log.Key);
            Assert.Equal(0, settings.UnsavedCount);
        }
    }

    [Fact]
    public void Import_NeverSetsTrustOrWatchdogAddress()
    {
        // A file made by hand that carries everything that never travels, under every group.
        var file = SettingsTransfer.Parse("""
            {
              "format": "AdMng.Settings", "version": 1, "groups": ["Preferences", "MailSender", "Connections"],
              "settings": {
                "theme": "Dark",
                "watchdog": { "serviceUrl": "https://obcy.example.test/", "pinnedCertificateSha256": "CCCC" },
                "userMessages": { "smtp": { "host": "smtp.contoso.test", "pinnedSha256": "DDDD", "insecureTlsConfirmed": true, "tls": "None" } },
                "cardAssignment": { "attribute": "uLLegPracCSN", "confirmed": { "inputEncoding": "Decimal" } },
                "savedViews": [ { "name": "Obcy widok", "filter": "(objectClass=user)" } ],
                "recentContainers": [ "OU=Obce,DC=contoso,DC=test" ],
                "lastProfileName": "obcy"
              }
            }
            """);
        var draft = Fresh();
        draft.Watchdog.ServiceUrl = "https://watchdog.contoso.test:8443/";
        draft.Watchdog.PinnedCertificateSha256 = "EEEE";

        var result = SettingsTransfer.Apply(file, draft);

        Assert.Equal(ThemePreference.Dark, draft.Theme);
        Assert.Equal("smtp.contoso.test", draft.UserMessages.Smtp.Host);
        Assert.Equal("uLLegPracCSN", draft.CardAssignment.Attribute);
        Assert.Equal("https://watchdog.contoso.test:8443/", draft.Watchdog.ServiceUrl);
        Assert.Equal("EEEE", draft.Watchdog.PinnedCertificateSha256);
        Assert.Null(draft.UserMessages.Smtp.PinnedSha256);
        Assert.False(draft.UserMessages.Smtp.InsecureTlsConfirmed);
        Assert.Equal(SmtpTlsMode.StartTlsRequired, draft.UserMessages.Smtp.Tls);
        Assert.Null(draft.CardAssignment.Confirmed);
        Assert.Empty(draft.SavedViews);
        Assert.Empty(draft.RecentContainers);
        Assert.Null(draft.LastProfileName);
        Assert.True(result.TrustFallback);
        Assert.DoesNotContain(result.Changed, d => d.Kind is not (SettingKind.Preference or SettingKind.Configuration) || d.ExportGroup == ExportGroup.None);

        // The card attribute this computer already has, with its own check scan: the file's confirmation is never taken, and
        // this computer's stays (the same attribute is no change of the attribute).
        var confirmedHere = Fresh();
        confirmedHere.CardAssignment.Attribute = "uLLegPracCSN";
        confirmedHere.CardAssignment.Format.OutputEncoding = CardOutputEncoding.HexLower;
        confirmedHere.CardAssignment.Confirm();
        var ownConfirmation = confirmedHere.CardAssignment.Confirmed!.Clone();
        SettingsTransfer.Apply(file, confirmedHere);
        Assert.Equal("uLLegPracCSN", confirmedHere.CardAssignment.Attribute);
        Assert.NotNull(confirmedHere.CardAssignment.Confirmed);
        Assert.True(ownConfirmation.SameChoicesAs(confirmedHere.CardAssignment.Confirmed));
        Assert.Equal(CardOutputEncoding.HexLower, confirmedHere.CardAssignment.Confirmed!.OutputEncoding);
        Assert.Equal(CardInputEncoding.Hex, confirmedHere.CardAssignment.Confirmed.InputEncoding);
    }

    [Fact]
    public void Parse_TakesGroupNamesOnly()
    {
        // Numbers, a list of flags and unknown names are not group names: only Preferences, which every file has, and the
        // names spelt out (in any case).
        var file = SettingsTransfer.Parse("""
            {
              "format": "AdMng.Settings", "version": 1,
              "groups": ["2", "3", "99", " 1", "MailSender, Connections", "Żadna", "None", "connections"],
              "settings": { "theme": "Dark" }
            }
            """);
        Assert.Equal([ExportGroup.Preferences, ExportGroup.Connections], file.Groups.Order());

        var numbers = SettingsTransfer.Parse("""{ "format": "AdMng.Settings", "version": 1, "groups": ["2", "3"], "settings": {} }""");
        Assert.Equal([ExportGroup.Preferences], numbers.Groups);
    }

    [Fact]
    public void Import_PinnedSmtpCheckWithoutPin_FallsBackToSystemTrust()
    {
        var source = Fresh();
        source.UserMessages.Smtp.Host = "smtp.contoso.test";
        source.UserMessages.Smtp.Certificate = SmtpCertificateCheck.PinnedSha256;
        source.UserMessages.Smtp.PinnedSha256 = new string('A', 64);
        var file = SettingsTransfer.Parse(SettingsTransfer.Export(source, SettingsTransfer.Groups(mailSender: true, connections: false), "0.18.0"));

        // This computer has no pin: the system's trust, and the line says the pin is confirmed on each computer.
        var unpinned = Fresh();
        var result = SettingsTransfer.Apply(file, unpinned);
        Assert.Equal(SmtpCertificateCheck.SystemTrust, unpinned.UserMessages.Smtp.Certificate);
        Assert.Null(unpinned.UserMessages.Smtp.PinnedSha256);
        Assert.Equal("smtp.contoso.test", unpinned.UserMessages.Smtp.Host);
        Assert.True(result.TrustFallback);

        // This computer pinned the server itself: the pinned check stays, with its own pin.
        var pinned = Fresh();
        pinned.UserMessages.Smtp.PinnedSha256 = new string('F', 64);
        result = SettingsTransfer.Apply(file, pinned);
        Assert.Equal(SmtpCertificateCheck.PinnedSha256, pinned.UserMessages.Smtp.Certificate);
        Assert.Equal(new string('F', 64), pinned.UserMessages.Smtp.PinnedSha256);
        Assert.False(result.TrustFallback);
    }

    [Fact]
    public void Import_InsecureTlsWithoutConfirmation_StaysRequired()
    {
        var source = Fresh();
        source.UserMessages.Smtp.Host = "smtp.contoso.test";
        source.UserMessages.Smtp.InsecureTlsConfirmed = true;
        source.UserMessages.Smtp.Tls = SmtpTlsMode.None;
        source.Normalize();
        Assert.Equal(SmtpTlsMode.None, source.UserMessages.Smtp.Tls);
        var file = SettingsTransfer.Parse(SettingsTransfer.Export(source, SettingsTransfer.Groups(mailSender: true, connections: false), "0.18.0"));

        var unconfirmed = Fresh();
        var result = SettingsTransfer.Apply(file, unconfirmed);
        Assert.Equal(SmtpTlsMode.StartTlsRequired, unconfirmed.UserMessages.Smtp.Tls);
        Assert.False(unconfirmed.UserMessages.Smtp.InsecureTlsConfirmed);
        Assert.True(result.TrustFallback);

        var confirmed = Fresh();
        confirmed.UserMessages.Smtp.InsecureTlsConfirmed = true;
        result = SettingsTransfer.Apply(file, confirmed);
        Assert.Equal(SmtpTlsMode.None, confirmed.UserMessages.Smtp.Tls);
        Assert.False(result.TrustFallback);
    }

    [Fact]
    public void ExportThenImport_CarriesEveryExportedValue_AndAddsConnectionsByName()
    {
        var source = SettingsCatalogTests.Different();
        source.ConnectionProfiles.Add(new ConnectionProfile { Name = "Kraków", Domain = "fabrikam.test" });
        var groups = SettingsTransfer.Groups(mailSender: true, connections: true);
        var file = SettingsTransfer.Parse(SettingsTransfer.Export(source, groups, "0.18.0"));
        Assert.Equal(groups, file.Groups);

        var draft = Fresh();
        draft.ConnectionProfiles = [new ConnectionProfile { Name = "łódź", Domain = "contoso.local" }];
        var result = SettingsTransfer.Apply(file, draft);

        // Every exported value arrives - but trust: the source's pin and TLS confirmation stay on the source computer.
        var trustBound = new[] { "messages.smtpTls", "messages.smtpCertificate", "connections.saved" };
        foreach (var descriptor in SettingsTransfer.Exported(groups).Where(d => !trustBound.Contains(d.Id)))
        {
            Assert.True(descriptor.HasSameValue(source, draft), descriptor.Id);
        }

        Assert.Equal(SmtpTlsMode.StartTlsRequired, draft.UserMessages.Smtp.Tls);
        Assert.Equal(SmtpCertificateCheck.SystemTrust, draft.UserMessages.Smtp.Certificate);
        Assert.True(result.TrustFallback);

        // A saved connection of the same name (any case) is this computer's and stays; the others are added after it.
        Assert.Equal(["łódź", "Kraków"], draft.ConnectionProfiles.Select(p => p.Name));
        Assert.Equal("contoso.local", draft.ConnectionProfiles[0].Domain);
        Assert.Contains(result.Changed, d => d.Id == "connections.saved");
        Assert.Equal(result.Changed.Select(d => d.CategoryId).Distinct().Count(), result.CategoryCount);
        Assert.DoesNotContain("helpdesk", result.ToString(), StringComparison.Ordinal);

        // A file of an older version without a value leaves the draft's value alone.
        var older = SettingsTransfer.Parse("""{ "format": "AdMng.Settings", "version": 1, "settings": { "inactiveDays": 45 } }""");
        var kept = Fresh();
        kept.ExpiringDays = 14;
        result = SettingsTransfer.Apply(older, kept);
        Assert.Equal(45, kept.InactiveDays);
        Assert.Equal(14, kept.ExpiringDays);
        Assert.Equal(["lists.inactiveDays"], result.Changed.Select(d => d.Id));
    }

    [Fact]
    public async Task ImportTwice_ChangesNothingTheSecondTime()
    {
        var scenario = await MessageScenario.CreateAsync();
        var h = scenario.Harness;
        var source = SettingsCatalogTests.Different();
        var path = await WriteAsync(SettingsTransfer.DefaultFileName(new DateOnly(2026, 12, 2)),
            SettingsTransfer.Export(source, SettingsTransfer.Groups(mailSender: true, connections: false), "0.18.0"));
        using var settings = scenario.Factory.CreateSettings();
        Assert.Equal(0, settings.UnsavedCount);

        h.Files.NextOpenPath = path;
        await settings.ImportCommand.ExecuteAsync(null);
        var count = settings.UnsavedCount;
        Assert.True(count > 20, $"only {count} values imported");
        Assert.Equal(PageStatusKind.Attention, settings.Status.Current.Kind);
        Assert.StartsWith($"Imported settings: {count} (categories: ", settings.Status.Current.Message, StringComparison.Ordinal);
        Assert.Contains(") – not saved yet. Check them and click Save. The SMTP certificate pin and the TLS warning are confirmed on each computer",
            settings.Status.Current.Message, StringComparison.Ordinal);

        // The fields and the sections show the draft (D10): the window's own, E-mail messages, Computers, the certificates.
        Assert.Equal(ThemePreference.Dark, settings.Theme.Value);
        Assert.Equal(120, settings.InactiveDays);
        Assert.Equal("Pomoc techniczna", settings.Messages!.FromName);
        Assert.Equal(60, settings.Computers.RemoteTimeoutSeconds);
        Assert.Equal(45, settings.Pki.CertificateExpiryWarningDays);
        Assert.Equal(ThemePreference.System, h.Settings.Current.Theme);

        // The same file again: nothing more changes, and the line says so - with the trust it still did not take.
        h.Files.NextOpenPath = path;
        await settings.ImportCommand.ExecuteAsync(null);
        Assert.Equal(count, settings.UnsavedCount);
        Assert.Equal(PageStatusKind.Attention, settings.Status.Current.Kind);
        Assert.StartsWith("Every setting in the file is already as shown here – nothing changed. The SMTP certificate pin",
            settings.Status.Current.Message, StringComparison.Ordinal);

        // A file without the e-mail group: nothing about trust.
        var preferences = await WriteAsync("preferences.json", SettingsTransfer.Export(source, SettingsTransfer.Groups(mailSender: false, connections: false), "0.18.0"));
        h.Files.NextOpenPath = preferences;
        await settings.ImportCommand.ExecuteAsync(null);
        Assert.Equal(count, settings.UnsavedCount);
        Assert.Equal(PageStatusKind.Done, settings.Status.Current.Kind);
        Assert.Equal("Every setting in the file is already as shown here – nothing changed.", settings.Status.Current.Message);

        // Save writes the import.
        await settings.SaveCommand.ExecuteAsync(null);
        Assert.Equal(ThemePreference.Dark, h.Settings.Current.Theme);
        Assert.Equal("uLLegPracCSN", h.Settings.Current.CardAssignment.Attribute);
    }

    [Fact]
    public async Task Import_WaitsWhileASectionHasAValueThatIsNotValid()
    {
        var scenario = await MessageScenario.CreateAsync();
        var h = scenario.Harness;
        await h.Settings.UpdateAsync(s => s.Computers.RemotePort = 5986, Ct);
        var path = await WriteAsync("settings.json",
            SettingsTransfer.Export(SettingsCatalogTests.Different(), SettingsTransfer.Groups(mailSender: false, connections: false), "0.18.0"));
        using var settings = scenario.Factory.CreateSettings();
        var raised = 0;
        settings.ImportCommand.CanExecuteChanged += (_, _) => raised++;
        Assert.True(settings.ImportCommand.CanExecute(null));

        // A port that cannot be read: Import… waits like the resets, and the button hears it (a WPF button re-reads only then).
        settings.Computers.RemotePortText = "59x6";
        Assert.NotNull(settings.Error);
        Assert.False(settings.ImportCommand.CanExecute(null));
        Assert.True(raised > 0, "ImportCommand.CanExecuteChanged was not raised when the error appeared");

        // Mended: Import… is back, and the button hears that too.
        var before = raised;
        settings.Computers.RemotePortText = "5986";
        Assert.Null(settings.Error);
        Assert.True(settings.ImportCommand.CanExecute(null));
        Assert.True(raised > before, "ImportCommand.CanExecuteChanged was not raised when the error went away");

        // And it imports.
        h.Files.NextOpenPath = path;
        await settings.ImportCommand.ExecuteAsync(null);
        Assert.Equal(120, settings.InactiveDays);
        Assert.True(settings.ImportCommand.CanExecute(null));
    }

    [Fact]
    public async Task Import_ThenCancel_ChangesNothing()
    {
        var h = await B2Harness.CreateAsync();
        await h.Settings.UpdateAsync(s => s.InactiveDays = 60, Ct);
        var source = SettingsCatalogTests.Different();
        var path = await WriteAsync("settings.json", SettingsTransfer.Export(source, SettingsTransfer.Groups(mailSender: false, connections: false), "0.18.0"));
        var before = JsonSettingsStore.Serialize(h.Settings.Current);
        var saves = h.Settings.SaveCount;
        using var settings = h.Factory.CreateSettings();
        var closed = new List<bool?>();
        settings.CloseRequested += (_, result) => closed.Add(result);

        h.Files.NextOpenPath = path;
        await settings.ImportCommand.ExecuteAsync(null);
        Assert.True(settings.UnsavedCount > 0);
        Assert.Equal(120, settings.InactiveDays);

        // Cancel asks (D10); Yes drops the import, nothing is written.
        h.Dialogs.ConfirmAnswers.Enqueue(true);
        await settings.CancelCommand.ExecuteAsync(null);
        Assert.Equal([false], closed);
        Assert.Equal(saves, h.Settings.SaveCount);
        Assert.Equal(before, JsonSettingsStore.Serialize(h.Settings.Current));
    }

    [Fact]
    public async Task Export_WaitsForUnsavedChanges_AndWritesTheSavedSettings()
    {
        var h = await B2Harness.CreateAsync();
        await h.Settings.UpdateAsync(s =>
        {
            s.InactiveDays = 60;
            s.UserMessages.FromAddress = "helpdesk@contoso.test";
        }, Ct);
        using var settings = h.Factory.CreateSettings();
        Assert.True(settings.ExportMailSender);
        Assert.False(settings.ExportConnections);
        Assert.True(settings.ExportCommand.CanExecute(null));
        Assert.Null(settings.ExportBlockedText);

        // An unsaved change: Export writes the saved settings, so it waits for Save or Cancel and says so.
        settings.InactiveDays = 75;
        Assert.False(settings.ExportCommand.CanExecute(null));
        Assert.Equal("Save or cancel your changes first.", settings.ExportBlockedText);
        settings.InactiveDays = 60;
        Assert.True(settings.ExportCommand.CanExecute(null));

        // Cancelled in the file dialog: nothing.
        h.Files.NextSavePath = null;
        await settings.ExportCommand.ExecuteAsync(null);
        Assert.StartsWith("AdMng-settings-", h.Files.LastDefaultFileName, StringComparison.Ordinal);
        Assert.Matches(@"^AdMng-settings-\d{4}-\d{2}-\d{2}\.json$", h.Files.LastDefaultFileName);

        var path = Path.Combine(_folder, "ustawienia – kopia.json");
        h.Files.NextSavePath = path;
        settings.ExportMailSender = false;
        await settings.ExportCommand.ExecuteAsync(null);
        Assert.Equal(0, settings.UnsavedCount);
        Assert.Equal(PageStatusKind.Done, settings.Status.Current.Kind);
        Assert.Equal("Settings exported to ustawienia – kopia.json.", settings.Status.Current.Message);
        Assert.DoesNotContain("ustawienia", settings.Status.Current.Log.ToString(), StringComparison.Ordinal);
        var file = SettingsTransfer.Parse(await File.ReadAllTextAsync(path, Ct));
        Assert.Equal([ExportGroup.Preferences], file.Groups);
        var json = await File.ReadAllTextAsync(path, Ct);
        Assert.Contains("\"inactiveDays\": 60", json, StringComparison.Ordinal);
        Assert.DoesNotContain("helpdesk", json, StringComparison.Ordinal);

        // A file that cannot be written: the line says why.
        h.Files.NextSavePath = Path.Combine(_folder, "brak", "folderu", "ustawienia.json");
        await settings.ExportCommand.ExecuteAsync(null);
        Assert.Equal(PageStatusKind.Error, settings.Status.Current.Kind);
        Assert.StartsWith("The settings were not exported: ", settings.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SettingsFolder_IsShown_AndOpened()
    {
        var h = await B2Harness.CreateAsync();
        using var paths = new TempAppPaths();
        var folders = new RecordingFolderLauncher();
        using var settings = new SettingsViewModel(h.Services, h.Theme, paths: paths, folders: folders);
        Assert.Equal(paths.SettingsDirectory, settings.SettingsFolder);
        Assert.True(settings.OpenSettingsFolderCommand.CanExecute(null));

        settings.OpenSettingsFolderCommand.Execute(null);
        Assert.Equal([paths.SettingsDirectory], folders.Opened);
        Assert.Equal(0, settings.UnsavedCount);

        folders.Answer = false;
        settings.OpenSettingsFolderCommand.Execute(null);
        Assert.Equal(PageStatusKind.Error, settings.Status.Current.Kind);
        Assert.Equal("The settings folder could not be opened.", settings.Status.Current.Message);

        // A host without the folder or the launcher: no Open folder.
        using var plain = h.Factory.CreateSettings();
        Assert.Null(plain.SettingsFolder);
        Assert.False(plain.OpenSettingsFolderCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(1, 1, "Zaimportowane ustawienia: 1 (kategorie: 1) – jeszcze niezapisane. Sprawdź je i kliknij Zapisz.")]
    [InlineData(2, 2, "Zaimportowane ustawienia: 2 (kategorie: 2) – jeszcze niezapisane. Sprawdź je i kliknij Zapisz.")]
    [InlineData(5, 3, "Zaimportowane ustawienia: 5 (kategorie: 3) – jeszcze niezapisane. Sprawdź je i kliknij Zapisz.")]
    [InlineData(22, 5, "Zaimportowane ustawienia: 22 (kategorie: 5) – jeszcze niezapisane. Sprawdź je i kliknij Zapisz.")]
    public void PolishImportLine_ReadsRight_For1_2_5_22(int values, int categories, string expected)
    {
        var localizer = new ResxLocalizer(Polish);
        Assert.Equal(expected, localizer.Format(L.Settings.Transfer.Imported, values, categories));
    }

    private static AppSettings Fresh()
    {
        var settings = new AppSettings();
        settings.Normalize();
        return settings;
    }

    private static JsonObject Settings(string json) => JsonNode.Parse(json)!["settings"]!.AsObject();

    private static IEnumerable<string> Leaves(JsonObject node, string prefix)
    {
        foreach (var (name, child) in node)
        {
            var path = prefix.Length == 0 ? name : prefix + "." + name;
            if (child is JsonObject obj && obj.Count > 0 && !path.StartsWith("cardAssignment.format", StringComparison.Ordinal))
            {
                foreach (var leaf in Leaves(obj, path))
                {
                    yield return leaf;
                }
            }
            else
            {
                yield return path;
            }
        }
    }

    private async Task<string> WriteAsync(string name, string content)
    {
        var path = Path.Combine(_folder, name);
        await File.WriteAllTextAsync(path, content, Ct);
        return path;
    }

    private sealed class RecordingFolderLauncher : IFolderLauncher
    {
        public List<string> Opened { get; } = [];

        public bool Answer { get; set; } = true;

        public bool Open(string folder)
        {
            Opened.Add(folder);
            return Answer;
        }
    }
}
