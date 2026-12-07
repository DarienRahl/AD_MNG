using System.Globalization;
using AdMng.Core.Messaging;
using AdMng.Core.Messaging.Salutations;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Settings.Catalog;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.TestDoubles;
using AdMng.Presentation.Tests.UserMessages;

namespace AdMng.Presentation.Tests.Settings;

/// <summary>
/// The draft of the settings window (design note docs/dev/v5-settings.md D6, D9, D10, D11): changes wait for Save, Save writes
/// only what changed, Cancel with unsaved changes asks, the resets never wipe the configuration, libraries, remembered state,
/// trust or the Watchdog address, and the sections reload in place.
/// </summary>
public sealed class SettingsDraftTests : IDisposable
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    private readonly TempAppPaths _paths = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _paths.Dispose();

    [Fact]
    public async Task Save_WritesOnlyWhatChanged_AndKeepsAValueAnotherWindowWrote()
    {
        var h = await B2Harness.CreateAsync();
        using var settings = h.Factory.CreateSettings();
        var closed = new List<bool?>();
        settings.CloseRequested += (_, result) => closed.Add(result);

        // Another window writes while the settings are open: Ctrl+D there, a GPO backup that finished, a container opened.
        await h.Settings.UpdateAsync(s =>
        {
            s.ShowDetailsPane = false;
            s.GroupPolicy.LastBackupFolder = @"D:\Kopie GPO\Łódź";
            s.AddRecentContainer("OU=Łódź,DC=contoso,DC=test");
        }, Ct);
        settings.InactiveDays = 120;
        Assert.Equal(1, settings.UnsavedCount);
        var saves = h.Settings.SaveCount;

        await settings.SaveCommand.ExecuteAsync(null);

        Assert.Equal(saves + 1, h.Settings.SaveCount);
        Assert.Equal(120, h.Settings.Current.InactiveDays);
        Assert.False(h.Settings.Current.ShowDetailsPane);
        Assert.Equal(@"D:\Kopie GPO\Łódź", h.Settings.Current.GroupPolicy.LastBackupFolder);
        Assert.Equal(["OU=Łódź,DC=contoso,DC=test"], h.Settings.Current.RecentContainers);

        // Saved: nothing is unsaved any more, so the window closes without a question.
        Assert.Equal(0, settings.UnsavedCount);
        Assert.Equal([true], closed);
        Assert.DoesNotContain(h.Dialogs.Shown, s => s.StartsWith("confirm:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task FreshSettings_ShowNoPill_NoUnsavedChange_AndSaveWritesNothing()
    {
        var scenario = await MessageScenario.CreateAsync();
        var h = scenario.Harness;

        // A fresh settings file: the defaults, written once.
        var store = new JsonSettingsStore(_paths);
        await store.LoadAsync(Ct);
        await store.UpdateAsync(_ => { }, Ct);
        var fresh = await File.ReadAllBytesAsync(store.FilePath, Ct);
        var services = new DialogServices(h.Sessions, h.Localizer, h.Dispatcher, store, h.Errors, h.Changes, h.Time, h.Dialogs, h.Files, h.Clipboard,
            h.Notifications, h.Coordinator, h.Activities, h.Lists, h.Regional);
        var writes = 0;
        store.Changed += (_, _) => writes++;
        using (var settings = new SettingsViewModel(services, h.Theme, scenario.Services))
        {
            Assert.NotNull(settings.Messages);
            Assert.Equal(0, settings.UnsavedCount);
            Assert.Null(settings.UnsavedText);
            Assert.All(settings.Categories, c => Assert.Equal(0, c.UnsavedCount));
            Assert.All(settings.Cards.Values, c => Assert.False(c.IsCustom, c.Id));
            Assert.All(settings.Cards.Values, c => Assert.False(c.CanRestore, c.Id));
            Assert.Null(settings.Error);

            await settings.SaveCommand.ExecuteAsync(null);
        }

        Assert.Equal(0, writes);
        Assert.Equal(fresh, await File.ReadAllBytesAsync(store.FilePath, Ct));

        // A configured file stays byte-identical too: open and save, no edit.
        await store.UpdateAsync(s =>
        {
            s.Theme = ThemePreference.Dark;
            s.InactiveDays = 45;
            s.UserMessages.FromAddress = "helpdesk@contoso.test";
            s.UserMessages.AllowedLinkDomains = ["contoso.test", "fabrikam.test"];
            s.UserMessages.Smtp.Host = "smtp.contoso.test";
            s.UserMessages.Salutations.GenderAttribute = "extensionAttribute5";
            s.Computers.PlacementRules =
            [
                new ComputerPlacementSetting { Type = Core.Computers.ComputerType.Server, Containers = ["OU=Serwery,{domain}"] },
                new ComputerPlacementSetting { Type = Core.Computers.ComputerType.Workstation, Containers = ["OU=Stacje,{domain}"] },
            ];
            s.Computers.ReleaseOverrides = [new ComputerReleaseOverrideSetting { Build = 19045, Edition = Core.Computers.EditionClass.EnterpriseEducation, EndOfSupport = new DateOnly(2027, 10, 12) }];
            s.Pki.CertificateExpiryWarningDays = 45;
            s.GroupPolicy.BackupCommentTemplate = "Kopia z {0}";
            s.CardAssignment.Attribute = "uLLegPracCSN";
        }, Ct);
        var configured = await File.ReadAllBytesAsync(store.FilePath, Ct);
        writes = 0;
        using (var settings = new SettingsViewModel(services, h.Theme, scenario.Services))
        {
            Assert.Equal(0, settings.UnsavedCount);
            Assert.True(settings.Cards["general.theme"].IsCustom);
            Assert.True(settings.Cards["lists.inactiveDays"].IsCustom);

            // A configuration value is expected to differ: no pill, but it can be restored on its card.
            Assert.False(settings.Cards["messages.fromAddress"].IsCustom);
            Assert.True(settings.Cards["messages.fromAddress"].CanRestore);
            await settings.SaveCommand.ExecuteAsync(null);
        }

        Assert.Equal(0, writes);
        Assert.Equal(configured, await File.ReadAllBytesAsync(store.FilePath, Ct));
    }

    [Fact]
    public async Task UnsavedCount_ReturnsToZero_WhenAnEditIsUndone()
    {
        var h = await B2Harness.CreateAsync();
        using var settings = h.Factory.CreateSettings();
        var lists = settings.Categories.Single(c => c.Id == "lists");
        Assert.Equal(0, settings.UnsavedCount);
        Assert.False(settings.HasUnsavedChanges);
        Assert.Equal("Lists and export", lists.AutomationName);

        settings.InactiveDays = 100;
        Assert.Equal(1, settings.UnsavedCount);
        Assert.Equal("Unsaved changes: 1", settings.UnsavedText);
        Assert.Equal(1, lists.UnsavedCount);
        Assert.Equal("Lists and export, unsaved changes: 1", lists.AutomationName);
        var card = settings.Cards["lists.inactiveDays"];
        Assert.True(card.HasUnsavedChange);
        Assert.True(card.IsCustom);
        Assert.True(card.CanRestore);
        Assert.Equal("Default: 90", card.DefaultText);
        Assert.Equal("Restore the default (90)", card.RestoreToolTip);
        Assert.Equal("Restore the default: Inactive after (days)", card.RestoreName);

        settings.Theme = settings.Themes.Single(t => t.Value == ThemePreference.Dark);
        settings.Computers.RemoteTimeoutSeconds = 45;
        Assert.Equal(3, settings.UnsavedCount);
        Assert.Equal(1, settings.Categories.Single(c => c.Id == "computers").UnsavedCount);

        settings.InactiveDays = 90;
        settings.Theme = settings.Themes.Single(t => t.Value == ThemePreference.System);
        settings.Computers.RemoteTimeoutSeconds = 30;
        Assert.Equal(0, settings.UnsavedCount);
        Assert.Null(settings.UnsavedText);
        Assert.Equal(0, lists.UnsavedCount);
        Assert.False(card.HasUnsavedChange);
        Assert.False(card.IsCustom);

        // The card's restore puts the default back; a value that is not valid marks its category.
        settings.InactiveDays = 30;
        settings.RestoreDefaultCommand.Execute("lists.inactiveDays");
        Assert.Equal(90, settings.InactiveDays);
        Assert.Equal(0, settings.UnsavedCount);
        settings.PageSize = 1;
        Assert.Equal("lists", settings.ErrorCategoryId);
        Assert.True(lists.HasError);
        Assert.Equal("Lists and export, unsaved changes: 1, has a value that is not valid", lists.AutomationName);
        Assert.False(settings.SaveCommand.CanExecute(null));

        // "Show" of the error note selects the category of the value (D11).
        settings.SelectedCategoryId = "computers";
        settings.ShowErrorCommand.Execute(null);
        Assert.Equal("lists", settings.SelectedCategoryId);
        settings.PageSize = 500;
        Assert.Null(settings.ErrorCategoryId);
        Assert.False(lists.HasError);
    }

    [Fact]
    public async Task ResetCategory_TouchesPreferencesOnly()
    {
        var h = await B2Harness.CreateAsync();
        await h.Settings.UpdateAsync(s =>
        {
            s.Computers.RestartDelayMinutes = 30;
            s.Computers.RestartMessage = "Komputer uruchomi się ponownie o 18:00.";
            s.Computers.Parameters = s.Computers.Parameters with { EndingSoonDays = 60 };
            s.Computers.RemoteTimeoutSeconds = 60;
            s.Computers.PlacementRules = [new ComputerPlacementSetting { Type = Core.Computers.ComputerType.Server, Containers = ["OU=Serwery,{domain}"] }];
            s.InactiveDays = 120;
            s.PageSize = 1000;
        }, Ct);
        using var settings = h.Factory.CreateSettings();
        var computers = settings.Computers;

        settings.ResetCategoryCommand.Execute("computers");

        Assert.Same(computers, settings.Computers);
        Assert.Equal(10, computers.RestartDelayMinutes);
        Assert.Equal(string.Empty, computers.RestartMessage);
        Assert.Equal(90, computers.EndingSoonDays);
        Assert.Equal(60, computers.RemoteTimeoutSeconds);
        Assert.Equal("OU=Serwery,{domain}", computers.ServerContainers);
        Assert.Equal(120, settings.InactiveDays);
        Assert.Equal(3, settings.UnsavedCount);
        Assert.Equal(30, h.Settings.Current.Computers.RestartDelayMinutes);

        settings.ResetCategoryCommand.Execute("lists");
        Assert.Equal(90, settings.InactiveDays);
        Assert.Equal(500, settings.PageSize);
        Assert.Equal(5, settings.UnsavedCount);

        await settings.SaveCommand.ExecuteAsync(null);
        Assert.Equal(10, h.Settings.Current.Computers.RestartDelayMinutes);
        Assert.Equal(60, h.Settings.Current.Computers.RemoteTimeoutSeconds);
        Assert.Equal(90, h.Settings.Current.InactiveDays);
    }

    [Fact]
    public async Task ResetAll_KeepsConfiguration_UnlessTicked()
    {
        var scenario = await MessageScenario.CreateAsync();
        var h = scenario.Harness;
        await h.Settings.UpdateAsync(s =>
        {
            s.Theme = ThemePreference.Dark;
            s.InactiveDays = 120;
            s.UserMessages.MessagesPerMinute = 12;
            s.CardAssignment.Attribute = "uLLegPracCSN";
            s.Computers.RemoteTimeoutSeconds = 60;
            s.Computers.PlacementRules = [new ComputerPlacementSetting { Type = Core.Computers.ComputerType.Server, Containers = ["OU=Serwery,{domain}"] }];
        }, Ct);
        using (var settings = scenario.Factory.CreateSettings())
        {
            Assert.False(settings.IncludeConfigurationInReset);

            // Declined: nothing changes.
            h.Dialogs.ConfirmAnswers.Enqueue(false);
            await settings.ResetAllCommand.ExecuteAsync(null);
            Assert.Equal(
                "confirm:Your preferences return to their defaults when you click Save. The configuration, saved items and trusted certificates are kept.",
                h.Dialogs.Shown[^1]);
            Assert.Equal([true], h.Dialogs.ConfirmDestructive);
            Assert.Equal(0, settings.UnsavedCount);

            h.Dialogs.ConfirmAnswers.Enqueue(true);
            await settings.ResetAllCommand.ExecuteAsync(null);
            Assert.Equal(ThemePreference.System, settings.Theme.Value);
            Assert.Equal(90, settings.InactiveDays);
            Assert.Equal(30, settings.Messages!.MessagesPerMinute);
            Assert.Equal("smtp.contoso.test", settings.Messages.SmtpHost);
            Assert.Equal(60, settings.Computers.RemoteTimeoutSeconds);
            Assert.Equal(3, settings.UnsavedCount);

            // Nothing is written before Save.
            Assert.Equal(ThemePreference.Dark, h.Settings.Current.Theme);
            await settings.SaveCommand.ExecuteAsync(null);
        }

        Assert.Equal(ThemePreference.System, h.Settings.Current.Theme);
        Assert.Equal("uLLegPracCSN", h.Settings.Current.CardAssignment.Attribute);
        Assert.Equal("smtp.contoso.test", h.Settings.Current.UserMessages.Smtp.Host);
        Assert.Equal("helpdesk@contoso.test", h.Settings.Current.UserMessages.Cc);

        using (var settings = scenario.Factory.CreateSettings())
        {
            settings.IncludeConfigurationInReset = true;
            h.Dialogs.ConfirmAnswers.Enqueue(true);
            await settings.ResetAllCommand.ExecuteAsync(null);
            Assert.Equal(
                "confirm:Your preferences and the configuration – among others sender and SMTP server, card attribute and formats, WinRM, placement rules – return to their defaults when you click Save. Saved items and trusted certificates are kept.",
                h.Dialogs.Shown[^1]);
            Assert.Equal(string.Empty, settings.Messages!.SmtpHost);
            Assert.Equal(string.Empty, settings.Messages.Cc);
            Assert.Equal(30, settings.Computers.RemoteTimeoutSeconds);
            Assert.Equal(string.Empty, settings.Computers.ServerContainers);
            await settings.SaveCommand.ExecuteAsync(null);
        }

        Assert.Equal(new CardAssignmentSettings().Attribute, h.Settings.Current.CardAssignment.Attribute);
        Assert.Null(h.Settings.Current.UserMessages.Smtp.Host);
        Assert.Empty(h.Settings.Current.Computers.PlacementRules);

        // Each Restore all asked a destructive question: Enter and Esc decline in the real dialog (D9).
        Assert.Equal([true, true, true], h.Dialogs.ConfirmDestructive);
    }

    [Fact]
    public async Task Reset_NeverTouchesLibrariesStateTrustOrWatchdogAddress()
    {
        var scenario = await MessageScenario.CreateAsync();
        var h = scenario.Harness;
        var pin = new string('C', 64);
        await h.Settings.UpdateAsync(s =>
        {
            s.ConnectionProfiles.Add(new ConnectionProfile { Name = "Łódź – kadry", Domain = "contoso.test" });
            s.LastProfileName = "Łódź – kadry";
            s.SavedViews.Add(new Presentation.Views.SavedView { Name = "Księgowość", BaseDn = "OU=Księgowość,{domain}" });
            s.PinnedContainers.Add(new PinnedContainer("OU=Kraków,DC=contoso,DC=test", "Kraków"));
            s.AddRecentContainer("OU=Gdańsk,DC=contoso,DC=test");
            s.ColumnLayouts["container"] = [new ColumnLayoutEntry("name", 220)];
            s.Watchdog.ServiceUrl = "https://watchdog.contoso.test:8443/";
            s.Watchdog.PinnedCertificateSha256 = new string('B', 64);
            s.UserMessages.Smtp.Certificate = Core.Messaging.SmtpCertificateCheck.PinnedSha256;
            s.UserMessages.Smtp.PinnedSha256 = pin;
            s.CardAssignment.Confirmed = new CardFormatSettings { OutputEncoding = Core.Cards.CardOutputEncoding.Decimal };
            s.GroupPolicy.LastBackupFolder = @"D:\Kopie";
            s.Theme = ThemePreference.Dark;

            // The salutation settings are configuration, their lists are the operator's own (2.2: "C (lists L)").
            s.UserMessages.Salutations.GenderAttribute = "extensionAttribute5";
            s.UserMessages.Salutations.GivenNames = [new GivenNameGender("Kuba", Gender.Masculine), new GivenNameGender("Żaneta", Gender.Feminine)];
            s.UserMessages.Salutations.Titles = [.. SalutationData.DefaultTitles.Select((r, i) => i == 0 ? r with { PolishFeminine = "Szanowna Pani Rektor" } : r)];

            // An insecure mode the operator confirmed: the confirmation lives with that mode only.
            s.UserMessages.Smtp.Tls = SmtpTlsMode.None;
            s.UserMessages.Smtp.InsecureTlsConfirmed = true;
        }, Ct);
        var before = SettingsDraft.Clone(h.Settings.Current);
        Assert.Equal(2, before.UserMessages.Salutations.GivenNames.Count);
        Assert.NotNull(before.UserMessages.Salutations.Titles);
        using (var settings = scenario.Factory.CreateSettings())
        {
            settings.IncludeConfigurationInReset = true;
            h.Dialogs.ConfirmAnswers.Enqueue(true);
            await settings.ResetAllCommand.ExecuteAsync(null);
            foreach (var category in settings.Categories)
            {
                settings.ResetCategoryCommand.Execute(category.Id);
            }

            // No restore of its own on a card of saved items, remembered state, trust or the Watchdog address.
            foreach (var id in (string[])["connections.saved", "lists.recent", "lists.columns", "watchdog.address", "watchdog.pin", "messages.smtpPin", "data.views"])
            {
                Assert.False(settings.RestoreDefaultCommand.CanExecute(id), id);
            }

            await settings.SaveCommand.ExecuteAsync(null);
        }

        var after = h.Settings.Current;
        Assert.Equal(ThemePreference.System, after.Theme);

        // The confirmation of an insecure mode goes with the mode, as when another mode is chosen by hand: a reset of the
        // configuration puts STARTTLS back, so nothing insecure stays confirmed.
        Assert.Equal(SmtpTlsMode.StartTlsRequired, after.UserMessages.Smtp.Tls);
        Assert.False(after.UserMessages.Smtp.InsecureTlsConfirmed);
        foreach (var descriptor in SettingsCatalog.Descriptors.Where(d => !d.IsResettable && d.Id != "messages.smtpInsecureConfirmed"))
        {
            Assert.True(descriptor.HasSameValue(before, after), descriptor.Id);
        }

        Assert.Equal("Łódź – kadry", after.LastProfileName);
        Assert.Equal(@"D:\Kopie", after.GroupPolicy.LastBackupFolder);
        Assert.Equal(pin, after.UserMessages.Smtp.PinnedSha256);
        Assert.NotNull(after.CardAssignment.Confirmed);

        // The salutation configuration is back to its default, the given names and the edited title table are kept.
        Assert.Null(after.UserMessages.Salutations.GenderAttribute);
        Assert.Equal(["Kuba", "Żaneta"], after.UserMessages.Salutations.GivenNames.Select(n => n.Name));
        Assert.Equal("Szanowna Pani Rektor", after.UserMessages.Salutations.Titles![0].PolishFeminine);
        Assert.Equal(SettingKind.Library, SettingsCatalog.Descriptor("messages.salutationLists").Kind);
    }

    [Fact]
    public async Task Reset_WithAValueThatIsNotValid_ChangesNothingElse()
    {
        var scenario = await MessageScenario.CreateAsync();
        var h = scenario.Harness;
        await h.Settings.UpdateAsync(s =>
        {
            s.Computers.RemotePort = 5986;
            s.InactiveDays = 120;
            s.Pki.CertificateExpiryWarningDays = 45;
        }, Ct);
        using var settings = scenario.Factory.CreateSettings();

        // A port that cannot be read: the draft cannot carry it, so a reload would put an empty box (and no port) in its place.
        settings.Computers.RemotePortText = "59x6";
        var error = settings.Error;
        Assert.NotNull(error);
        Assert.Equal("computers", settings.ErrorCategoryId);

        // While a section holds such a value, every reset waits: nothing reloads, the text and its error stay.
        Assert.False(settings.ResetCategoryCommand.CanExecute("lists"));
        Assert.False(settings.RestoreDefaultCommand.CanExecute("lists.inactiveDays"));
        Assert.False(settings.ResetAllCommand.CanExecute(null));
        settings.ResetCategoryCommand.Execute("lists");
        settings.RestoreDefaultCommand.Execute("lists.inactiveDays");
        h.Dialogs.ConfirmAnswers.Enqueue(true);
        await settings.ResetAllCommand.ExecuteAsync(null);
        Assert.Empty(h.Dialogs.Shown);
        Assert.Equal("59x6", settings.Computers.RemotePortText);
        Assert.Equal(error, settings.Error);
        Assert.Equal(120, settings.InactiveDays);
        Assert.Equal(45, settings.Pki.CertificateExpiryWarningDays);
        Assert.Equal(5986, h.Settings.Current.Computers.RemotePort);

        // The same in E-mail messages and in the certificates.
        settings.Computers.RemotePortText = "5986";
        Assert.Null(settings.Error);
        settings.Pki.CertificateExpiryWarningDays = 0;
        Assert.NotNull(settings.Error);
        Assert.False(settings.ResetCategoryCommand.CanExecute("lists"));
        settings.ResetCategoryCommand.Execute("lists");
        Assert.Equal(0, settings.Pki.CertificateExpiryWarningDays);
        Assert.Equal(120, settings.InactiveDays);
        settings.Pki.CertificateExpiryWarningDays = 45;
        settings.Messages!.MessagesPerMinute = 0;
        Assert.NotNull(settings.Error);
        Assert.False(settings.ResetCategoryCommand.CanExecute("lists"));
        settings.Messages.MessagesPerMinute = 30;
        Assert.Null(settings.Error);

        // A number of the window's own that is not valid travels through the draft as it is: its card's restore mends it.
        settings.PageSize = 1;
        Assert.NotNull(settings.Error);
        Assert.True(settings.RestoreDefaultCommand.CanExecute("lists.pageSize"));
        settings.RestoreDefaultCommand.Execute("lists.pageSize");
        Assert.Equal(500, settings.PageSize);
        Assert.Null(settings.Error);

        // Corrected: the resets work again and keep the port.
        settings.Computers.RemotePortText = "5987";
        Assert.True(settings.ResetCategoryCommand.CanExecute("lists"));
        settings.ResetCategoryCommand.Execute("lists");
        Assert.Equal(90, settings.InactiveDays);
        Assert.Equal("5987", settings.Computers.RemotePortText);
        await settings.SaveCommand.ExecuteAsync(null);
        Assert.Equal(5987, h.Settings.Current.Computers.RemotePort);
        Assert.Equal(90, h.Settings.Current.InactiveDays);
    }

    [Fact]
    public async Task TimeZoneCard_NamesTheDefaultAsTheListDoes()
    {
        var scenario = await MessageScenario.CreateAsync();
        using var settings = scenario.Factory.CreateSettings();
        var card = settings.Cards["messages.timeZone"];
        var warsaw = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw").DisplayName;

        // The combo lists display names (D17): the tool tips name the zone the same way, never the IANA id.
        Assert.Equal($"Default: {warsaw}", card.DefaultText);
        Assert.Equal($"Restore the default ({warsaw})", card.RestoreToolTip);
        Assert.Equal(warsaw, settings.Messages!.TimeZone.Text);
    }

    [Fact]
    public async Task Reset_DuringSmtpTest_KeepsPasswordInputAndStatusFront()
    {
        var scenario = await MessageScenario.CreateAsync();
        var h = scenario.Harness;
        using var settings = scenario.Factory.CreateSettings();
        settings.SelectedCategoryId = SettingsViewModel.MessagesCategory;
        var messages = settings.Messages!;
        var password = new FakePasswordInput("Hasło-Testowe-1");
        messages.SmtpPasswordInput = password;
        using var release = new ManualResetEventSlim();
        using var arrived = new SemaphoreSlim(0);
        scenario.Transport.BeforeTestConnection = () =>
        {
            arrived.Release();
            release.Wait(TimeSpan.FromSeconds(60));
        };
        Task testing;
        try
        {
            testing = messages.TestConnectionCommand.ExecuteAsync(null);
            Assert.True(await arrived.WaitAsync(Limit, Ct));
            Assert.Equal(PageStatusKind.Working, settings.Status.Current.Kind);

            settings.IncludeConfigurationInReset = true;
            h.Dialogs.ConfirmAnswers.Enqueue(true);
            await settings.ResetAllCommand.ExecuteAsync(null);

            // The section reloaded in place: the same instance, its password box, its status in front, the test still running.
            Assert.Same(messages, settings.Messages);
            Assert.Same(password, messages.SmtpPasswordInput);
            Assert.Same(messages.Status, settings.Status.Front);
            Assert.True(messages.IsTesting);
            Assert.Equal(PageStatusKind.Working, settings.Status.Current.Kind);
            Assert.Equal(string.Empty, messages.SmtpHost);
        }
        finally
        {
            release.Set();
        }

        await testing.WaitAsync(Limit, Ct);
        Assert.Equal(PageStatusKind.Done, settings.Status.Current.Kind);
        Assert.False(messages.IsTesting);
    }

    [Fact]
    public async Task Cancel_WithUnsavedChanges_Asks_AndEscDeclines()
    {
        var h = await B2Harness.CreateAsync();

        // Nothing changed: Cancel closes at once.
        using (var untouched = h.Factory.CreateSettings())
        {
            var closed = new List<bool?>();
            untouched.CloseRequested += (_, result) => closed.Add(result);
            await untouched.CancelCommand.ExecuteAsync(null);
            Assert.Equal([false], closed);
            Assert.Empty(h.Dialogs.Shown);
        }

        using var settings = h.Factory.CreateSettings();
        var requests = new List<bool?>();
        settings.CloseRequested += (_, result) => requests.Add(result);
        settings.InactiveDays = 100;
        settings.ShowAdvancedFeatures = true;

        // Esc (or Enter) in the question declines: the window stays with its changes.
        h.Dialogs.ConfirmAnswers.Enqueue(false);
        await settings.CancelCommand.ExecuteAsync(null);
        Assert.Equal("confirm:Discard unsaved changes (2)?", Assert.Single(h.Dialogs.Shown));
        Assert.Equal([true], h.Dialogs.ConfirmDestructive);
        Assert.Empty(requests);
        Assert.Equal(2, settings.UnsavedCount);

        // The title bar asks the same.
        h.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await settings.CanCloseAsync());

        // Yes discards.
        h.Dialogs.ConfirmAnswers.Enqueue(true);
        await settings.CancelCommand.ExecuteAsync(null);
        Assert.Equal([false], requests);
        Assert.Equal(90, h.Settings.Current.InactiveDays);
        Assert.False(h.Settings.Current.ShowAdvancedFeatures);

        // Every question was destructive: Enter and Esc decline in the real dialog (D10).
        Assert.Equal([true, true, true], h.Dialogs.ConfirmDestructive);
    }

    [Fact]
    public async Task ShowError_SelectsTheCategory_AndOpensTheCardOfTheValue()
    {
        var scenario = await MessageScenario.CreateAsync();
        using var settings = scenario.Factory.CreateSettings();
        var messages = settings.Messages!;
        Assert.Null(settings.ErrorCardId);

        // D11: Show selects the category and opens the card of the first value that is not valid - the page scrolls it into
        // view and focuses its field (the window opens HighlightedCardId as it opens a search result).
        var opened = new List<string?>();
        settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SettingsViewModel.HighlightedCardId))
            {
                opened.Add(settings.HighlightedCardId);
            }
        };

        settings.RequestTimeoutSeconds = 5;
        Assert.Equal("connections", settings.ErrorCategoryId);
        Assert.Equal("connections.requestTimeout", settings.ErrorCardId);
        settings.SearchText = "smtp";
        settings.ShowErrorCommand.Execute(null);
        Assert.Equal("connections", settings.SelectedCategoryId);
        Assert.False(settings.IsSearching);
        Assert.Equal("connections.requestTimeout", settings.HighlightedCardId);

        // Show again opens the same card again (as a result opened twice).
        settings.ShowErrorCommand.Execute(null);
        Assert.Equal(["connections.requestTimeout", null, "connections.requestTimeout"], opened);
        settings.RequestTimeoutSeconds = 60;
        Assert.Null(settings.ErrorCardId);

        // Every value that can be wrong names its own card: the window's, a section's, a salutation.
        var cases = new (Action Break, Action Mend, string Card)[]
        {
            (() => settings.PageSize = 1, () => settings.PageSize = 500, "lists.pageSize"),
            (() => settings.JournalRetentionDays = 0, () => settings.JournalRetentionDays = 90, "correspondence.journal"),
            (() => messages.SmtpPort = 0, () => messages.SmtpPort = 587, "messages.smtpPort"),
            (() => messages.FromAddress = "nie adres", () => messages.FromAddress = string.Empty, "messages.fromAddress"),
            (() => messages.Salutations.TitleAttribute = "zły atrybut!", () => messages.Salutations.TitleAttribute = string.Empty, "messages.salutations"),
            (() => settings.Computers.RemotePortText = "59x6", () => settings.Computers.RemotePortText = string.Empty, "computers.remotePort"),
            (() => settings.Computers.ServerContainers = "nie DN", () => settings.Computers.ServerContainers = string.Empty, "computers.placementRules"),
            (() => settings.Pki.CaCertificateExpiryWarningDays = -1, () => settings.Pki.CaCertificateExpiryWarningDays = 90, "pki.caCertificateExpiry"),
        };
        foreach (var (breakIt, mend, card) in cases)
        {
            breakIt();
            Assert.Equal(card, settings.ErrorCardId);
            Assert.Equal(SettingsCatalog.Card(card).CategoryId, settings.ErrorCategoryId);
            settings.SelectedCategoryId = SettingsViewModel.GeneralCategory;
            settings.ShowErrorCommand.Execute(null);
            Assert.Equal(SettingsCatalog.Card(card).CategoryId, settings.SelectedCategoryId);
            Assert.Equal(card, settings.HighlightedCardId);
            mend();
            Assert.Null(settings.Error);
            Assert.Null(settings.ErrorCardId);
        }
    }

    [Fact]
    public async Task PickingACategory_DuringASearch_EndsTheSearch()
    {
        var h = await B2Harness.CreateAsync();
        using var settings = h.Factory.CreateSettings();

        // A category picked in the list (or by Ctrl+Tab) while the box has text: its page, not the results.
        settings.SearchText = "csv";
        Assert.Equal(SettingsViewModel.SearchPage, settings.ShownPageId);
        settings.SelectedCategoryId = "computers";
        Assert.False(settings.IsSearching);
        Assert.Equal("computers", settings.ShownPageId);
        settings.SearchText = "csv";
        settings.NextCategoryCommand.Execute(null);
        Assert.Equal(string.Empty, settings.SearchText);
        Assert.Equal("groupPolicy", settings.ShownPageId);
    }

    [Fact]
    public async Task SelectedCategory_ById_PutsMessagesStatusInFront()
    {
        var scenario = await MessageScenario.CreateAsync();
        using var settings = scenario.Factory.CreateSettings();
        Assert.Equal(SettingsViewModel.GeneralCategory, settings.SelectedCategoryId);
        Assert.Null(settings.Status.Front);
        Assert.Equal(SettingsCatalog.Categories.Select(c => c.Id), settings.Categories.Select(c => c.Id));
        Assert.Equal([false, false, false, false, true, false, false, false, false, false, true], settings.Categories.Select(c => c.StartsGroup));

        settings.SelectedCategoryId = SettingsViewModel.MessagesCategory;
        Assert.Same(settings.Messages!.Status, settings.Status.Front);
        settings.SelectedCategoryId = "lists";
        Assert.Null(settings.Status.Front);

        // Ctrl+Tab and Ctrl+Shift+Tab go round the categories.
        settings.SelectedCategoryId = "changes";
        settings.NextCategoryCommand.Execute(null);
        Assert.Equal(SettingsViewModel.MessagesCategory, settings.SelectedCategoryId);
        Assert.Same(settings.Messages.Status, settings.Status.Front);
        settings.SelectedCategoryId = "data";
        settings.NextCategoryCommand.Execute(null);
        Assert.Equal("general", settings.SelectedCategoryId);
        settings.PreviousCategoryCommand.Execute(null);
        Assert.Equal("data", settings.SelectedCategoryId);

        // Without a messages host the category is hidden and skipped.
        var harness = await B2Harness.CreateAsync();
        using var plain = harness.Factory.CreateSettings();
        Assert.Null(plain.Messages);
        Assert.DoesNotContain(plain.Categories, c => c.Id == SettingsViewModel.MessagesCategory);
        plain.SelectedCategoryId = "changes";
        plain.NextCategoryCommand.Execute(null);
        Assert.Equal("correspondence", plain.SelectedCategoryId);
        plain.PreviousCategoryCommand.Execute(null);
        Assert.Equal("changes", plain.SelectedCategoryId);
        plain.SelectedCategoryId = SettingsViewModel.MessagesCategory;
        Assert.Null(plain.Status.Front);

        // The search shows its page while the box has text; opening a result selects the card's category.
        settings.SearchText = "SMTP";
        Assert.True(settings.IsSearching);
        Assert.Equal(SettingsViewModel.SearchPage, settings.ShownPageId);
        Assert.StartsWith("Results for “SMTP”: ", settings.ResultsText, StringComparison.Ordinal);
        var result = settings.Results.First(r => r.Card?.Id == "messages.smtpHost");
        settings.OpenResultCommand.Execute(result);
        Assert.Equal(SettingsViewModel.MessagesCategory, settings.SelectedCategoryId);
        Assert.Equal("messages.smtpHost", settings.HighlightedCardId);
        Assert.False(settings.IsSearching);
        Assert.Equal(SettingsViewModel.MessagesCategory, settings.ShownPageId);
        settings.SearchText = "qqqzzz";
        Assert.Empty(settings.Results);
        Assert.Equal("No setting matches “qqqzzz”.", settings.NoResultsText);
        settings.ClearSearchCommand.Execute(null);
        Assert.Equal(string.Empty, settings.SearchText);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(22)]
    public async Task PolishCounts_ReadRight_For1_2_5_22(int count)
    {
        var h = await B2Harness.CreateAsync(Polish);
        using var settings = h.Factory.CreateSettings();

        // Changes in Lists and export: page size, inactive days, expiring days, the switches - and the theme beyond them.
        var edits = new List<Action>
        {
            () => settings.PageSize = 700,
            () => settings.InactiveDays = 100,
            () => settings.ExpiringDays = 20,
            () => settings.LiveUpdates = false,
            () => settings.ShowFilterChips = false,
            () => settings.ShowDetailsPane = false,
            () => settings.ShowAdvancedFeatures = true,
            () => settings.CsvSeparator = settings.CsvSeparators.Single(c => c.Value == CsvSeparatorChoice.Tab),
            () => settings.CsvEncoding = settings.CsvEncodings.Single(c => c.Value == CsvEncodingChoice.Utf8),
            () => settings.MailSeparator = settings.MailSeparators.Single(c => c.Value == MailSeparatorChoice.Comma),
            () => settings.Theme = settings.Themes.Single(t => t.Value == ThemePreference.Dark),
            () => settings.IconStyle = settings.IconStyles.Single(t => t.Value == IconStylePreference.Monochrome),
            () => settings.WindowBackground = settings.WindowBackgrounds.Single(t => t.Value == WindowBackgroundPreference.Solid),
            () => settings.Motion = settings.MotionChoices.Single(t => t.Value == MotionPreference.Off),
            () => settings.Startup = settings.StartupChoices.Single(t => t.Value == StartupChoice.ConnectWithLastProfile),
            () => settings.NotificationDuration = settings.NotificationDurations.Single(t => t.Value == NotificationDurationChoice.Longer),
            () => settings.RequestTimeoutSeconds = 90,
            () => settings.ConnectTimeoutSeconds = 20,
            () => settings.ConfirmationThreshold = 40,
            () => settings.BatchMaxParallelism = 8,
            () => settings.CorrespondenceConfirmationThreshold = 50,
            () => settings.JournalRetentionDays = 30,
        };
        Assert.True(edits.Count >= 22);
        foreach (var edit in edits.Take(count))
        {
            edit();
        }

        Assert.Equal(count, settings.UnsavedCount);
        Assert.Equal($"Niezapisane zmiany: {count}", settings.UnsavedText);
        var lists = settings.Categories.Single(c => c.Id == "lists");
        Assert.Equal($"Listy i eksport, niezapisane zmiany: {Math.Min(count, 10)}", lists.AutomationName);

        h.Dialogs.ConfirmAnswers.Enqueue(false);
        await settings.CancelCommand.ExecuteAsync(null);
        Assert.Equal($"confirm:Odrzucić niezapisane zmiany ({count})?", h.Dialogs.Shown[^1]);
    }
}
