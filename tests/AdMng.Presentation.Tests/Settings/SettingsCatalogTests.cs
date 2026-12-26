using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Settings.Catalog;

namespace AdMng.Presentation.Tests.Settings;

/// <summary>
/// The catalog of settings (design note docs/dev/v5-settings.md D7, D20): every persisted leaf of <see cref="AppSettings"/> is
/// a card of a category or an entry of the internal state, with a kind and an export group; every value round-trips its
/// default; every category and card has its texts in English and Polish.
/// </summary>
public sealed class SettingsCatalogTests
{
    private static readonly ResourceManager Resources = new(ResxLocalizer.ResourceBaseName, typeof(ResxLocalizer).Assembly);

    [Fact]
    public void EveryPersistedLeaf_IsCatalogued_WithKindAndGroup()
    {
        var leaves = PersistedLeaves(typeof(AppSettings), string.Empty).ToList();
        Assert.Contains("cardAssignment.attribute", leaves);
        Assert.Contains("userMessages.smtp.host", leaves);
        Assert.Contains("connection.requestTimeoutSeconds", leaves);

        // Every leaf is covered by the most specific entry: a card's value or the internal state.
        var entries = SettingsCatalog.Descriptors.SelectMany(d => d.Paths.Select(p => (Path: p, d.Kind, d.ExportGroup, Id: d.Id)))
            .Concat(SettingsCatalog.InternalState.Select(i => (i.Path, i.Kind, ExportGroup: ExportGroup.None, Id: "internal:" + i.Path)))
            .ToList();
        var uncovered = leaves.Where(leaf => Covering(entries, leaf) is null).ToList();
        Assert.Equal([], uncovered);

        // No entry names a path the settings do not have, and no path is catalogued twice.
        Assert.Equal([], entries.Where(e => !leaves.Any(l => l == e.Path || l.StartsWith(e.Path + ".", StringComparison.Ordinal))).Select(e => e.Path));
        Assert.Equal([], entries.GroupBy(e => e.Path).Where(g => g.Count() > 1).Select(g => g.Key));

        // Kind and export group follow D15: preferences and configuration travel, the rest never does - except the saved
        // connections, which travel only when their box is ticked, and the Watchdog address, set through its own check.
        foreach (var leaf in leaves)
        {
            var entry = Covering(entries, leaf)!.Value;
            var expected = entry.Kind switch
            {
                SettingKind.Preference => [ExportGroup.Preferences],
                SettingKind.Configuration => leaf == "watchdog.serviceUrl" ? [ExportGroup.None] : new[] { ExportGroup.Preferences, ExportGroup.MailSender },
                SettingKind.Library => leaf.StartsWith("connectionProfiles", StringComparison.Ordinal) ? [ExportGroup.Connections] : [ExportGroup.None],
                _ => [ExportGroup.None],
            };
            Assert.True(expected.Contains(entry.ExportGroup), $"{leaf}: {entry.Kind} in {entry.ExportGroup}");
        }

        // The operator's own addresses and the SMTP server are one group (D15), behind the box of the export step.
        foreach (var id in (string[])["messages.fromAddress", "messages.fromName", "messages.replyTo", "messages.cc", "messages.testAddress",
            "messages.smtpHost", "messages.smtpPort", "messages.smtpTls", "messages.smtpCertificate", "messages.smtpAuthentication",
            "messages.smtpUserName", "messages.smtpLocalDomain"])
        {
            Assert.Equal(ExportGroup.MailSender, SettingsCatalog.Descriptor(id).ExportGroup);
        }

        // Trust decisions are confirmed on each computer: never exported, never reset.
        Assert.All(SettingsCatalog.Descriptors.Where(d => d.Kind == SettingKind.Trust), d => Assert.False(d.IsResettable));
        Assert.False(SettingsCatalog.Descriptor("watchdog.address").IsResettable);
        Assert.Equal(SettingKind.Configuration, SettingsCatalog.Descriptor("cards.attribute").Kind);

        // The salutations are configuration, their lists the operator's own (2.2: "C (lists L)"): the given names and the
        // title table are never reset and never exported; they are edited in the Salutations expander.
        var salutations = SettingsCatalog.Descriptor("messages.salutations");
        var lists = SettingsCatalog.Descriptor("messages.salutationLists");
        Assert.Equal(SettingKind.Configuration, salutations.Kind);
        Assert.Equal(SettingKind.Library, lists.Kind);
        Assert.Equal(ExportGroup.None, lists.ExportGroup);
        Assert.False(lists.IsResettable);
        Assert.False(lists.IsReadOnly);
        Assert.Equal(["userMessages.salutations.givenNames", "userMessages.salutations.titles"], lists.Paths);
        Assert.Equal("messages.salutations", Covering(entries, "userMessages.salutations.genderAttribute")!.Value.Id);
        Assert.Equal("messages.salutationLists", Covering(entries, "userMessages.salutations.givenNames")!.Value.Id);
        Assert.Equal("messages.salutationLists", Covering(entries, "userMessages.salutations.titles")!.Value.Id);
    }

    [Fact]
    public void EveryDescriptor_RoundTripsItsDefault()
    {
        var defaults = new AppSettings();
        defaults.Normalize();
        var defaultJson = JsonNode.Parse(JsonSettingsStore.Serialize(defaults))!;
        foreach (var descriptor in SettingsCatalog.Descriptors)
        {
            // Through the file: a settings object that differs everywhere it can, then the default put back, saved and read.
            var changed = Different();
            descriptor.Reset(changed);
            var reread = JsonSerializer.Deserialize<AppSettings>(JsonSettingsStore.Serialize(changed), JsonSettingsStore.SerializerOptions)!;
            reread.Normalize();
            Assert.True(descriptor.IsDefault(reread), descriptor.Id);
            Assert.True(descriptor.HasSameValue(defaults, reread), descriptor.Id);

            // The value is what the file holds at the descriptor's path (a single path: a typo would read another value).
            if (descriptor.Paths.Count == 1)
            {
                var node = Node(defaultJson, descriptor.Paths[0]);
                Assert.True(JsonNode.DeepEquals(node, JsonNode.Parse(descriptor.ValueJson(defaults))), descriptor.Id);
            }
        }

        // A changed value is not the default, and copying it carries it over.
        var custom = Different();
        var inactive = SettingsCatalog.Descriptor("lists.inactiveDays");
        Assert.False(inactive.IsDefault(custom));
        var target = new AppSettings();
        inactive.CopyValue(custom, target);
        Assert.Equal(custom.InactiveDays, target.InactiveDays);
        Assert.Equal(90, defaults.InactiveDays);
    }

    [Fact]
    public void EveryCategoryAndCard_HasTextsInBothLanguages()
    {
        var english = Load(CultureInfo.InvariantCulture);
        var polish = Load(CultureInfo.GetCultureInfo("pl"));

        // With everything a build may offer: the texts of a card the release leaves out are kept for when it is offered.
        var everyCard = SettingsCatalog.CardsOf(new CertificateFeatures { SigFiles = true });
        var keys = SettingsCatalog.Categories.SelectMany(c => new[] { c.TitleKey, c.DescriptionKey })
            .Concat(everyCard.SelectMany(c => new[] { c.TitleKey, c.DescriptionKey }.Concat(c.KeywordsKey is { } k ? [k] : [])))
            .ToList();
        Assert.Equal(11, SettingsCatalog.Categories.Count);
        Assert.Equal([], keys.Where(k => string.IsNullOrWhiteSpace(english.GetValueOrDefault(k))));
        Assert.Equal([], keys.Where(k => string.IsNullOrWhiteSpace(polish.GetValueOrDefault(k))));

        // No text of a card that is not in the catalog (a renamed card leaves no stale key behind).
        var catalogued = keys.ToHashSet(StringComparer.Ordinal);
        Assert.Equal([], english.Keys.Where(k => (k.StartsWith("Settings.Card.", StringComparison.Ordinal) || k.StartsWith("Settings.Category.", StringComparison.Ordinal))
            && !catalogued.Contains(k)));

        // Ids are unique; every card belongs to a category; the categories are the eleven of D3, in their order and groups.
        Assert.Equal(SettingsCatalog.Cards.Count, SettingsCatalog.Cards.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.All(SettingsCatalog.Cards, c => Assert.NotNull(SettingsCatalog.Category(c.CategoryId)));
        Assert.Equal(
            ["general", "connections", "lists", "changes", "messages", "correspondence", "cards", "computers", "groupPolicy", "watchdog", "data"],
            SettingsCatalog.Categories.Select(c => c.Id));
        Assert.Equal([1, 1, 1, 1, 2, 2, 2, 2, 2, 2, 3], SettingsCatalog.Categories.Select(c => c.Group));
        Assert.Equal(
            ["Settings", "Connection", "Directory", "BulkEdit", "Messages", "Correspondence", "Card", "Computers", "GroupPolicy", "Watchdog", "Pinned"],
            SettingsCatalog.Categories.Select(c => c.IconName));
        Assert.All(SettingsCatalog.Categories, c => Assert.Contains(SettingsCatalog.Cards, card => card.CategoryId == c.Id));

        // The names a reader sees (D3, D19): the program is "the program", never the product's name.
        Assert.Equal("Lists and export", english["Settings.Category.lists"]);
        Assert.Equal("Listy i eksport", polish["Settings.Category.lists"]);
        Assert.Equal("Zapisane dane", polish["Settings.Category.data"]);
        // The product's name in any Polish case ("Sternik AD", "Sternika AD"…; ADR-0011) – a text that needs it takes {0}.
        static bool NamesTheProgram(string text) =>
            text.Replace("Sternik Watchdog", string.Empty, StringComparison.Ordinal).Contains("Sternik", StringComparison.Ordinal);
        Assert.Equal([], english.Where(p => catalogued.Contains(p.Key) && NamesTheProgram(p.Value)).Select(p => p.Key));
        Assert.Equal([], polish.Where(p => catalogued.Contains(p.Key) && NamesTheProgram(p.Value)).Select(p => p.Key));
    }

    /// <summary>
    /// The guide line of every page (D4, unit 5): <c>Settings.Doc.{id}</c> names the category's chapter of the settings guide
    /// as the readiness check names its chapters (<c>Readiness.Doc.*</c>) - in English <c>docs/en/SETTINGS.md</c>, in Polish
    /// <c>USTAWIENIA.md</c> - and both guides have that chapter, numbered as the catalog says and named as the category.
    /// </summary>
    [Fact]
    public void EveryCategory_NamesItsChapterOfTheSettingsGuide_AndBothGuidesHaveIt()
    {
        var english = Load(CultureInfo.InvariantCulture);
        var polish = Load(CultureInfo.GetCultureInfo("pl"));
        var root = RepositoryRoot();
        var englishGuide = File.ReadAllLines(Path.Combine(root, "docs", "en", "SETTINGS.md"));
        var polishGuide = File.ReadAllLines(Path.Combine(root, "docs", "USTAWIENIA.md"));

        Assert.Equal(Enumerable.Range(1, 11), SettingsCatalog.Categories.Select(c => c.Chapter));
        foreach (var category in SettingsCatalog.Categories)
        {
            Assert.Equal($"Settings.Doc.{category.Id}", category.GuideKey);
            var englishName = english[category.TitleKey];
            var polishName = polish[category.TitleKey];
            Assert.Equal($"docs/en/SETTINGS.md, chapter {category.Chapter} “{englishName}”", english.GetValueOrDefault(category.GuideKey));
            Assert.Equal($"USTAWIENIA.md, rozdział {category.Chapter} „{polishName}”", polish.GetValueOrDefault(category.GuideKey));
            Assert.Contains($"## {category.Chapter}. {englishName}", englishGuide);
            Assert.Contains($"## {category.Chapter}. {polishName}", polishGuide);
        }

        // The words before it, in the words of D4.
        Assert.Equal("Guide:", english[L.Settings.GuideHeading]);
        Assert.Equal("Przewodnik:", polish[L.Settings.GuideHeading]);
    }

    private static string RepositoryRoot()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "AdMng.slnx")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        return root.FullName;
    }

    /// <summary>A settings object whose every catalogued value differs from the default (as far as a test can tell).</summary>
    internal static AppSettings Different()
    {
        var s = new AppSettings
        {
            Language = "pl",
            Theme = ThemePreference.Dark,
            IconStyle = IconStylePreference.Monochrome,
            WindowBackground = WindowBackgroundPreference.Solid,
            Motion = MotionPreference.Off,
            Startup = StartupChoice.ConnectWithLastProfile,
            NotificationDuration = NotificationDurationChoice.UntilClosed,
            StartLocation = StartLocationChoice.Pinned,
            StartPinnedDn = "OU=Kraków,DC=contoso,DC=test",
            ExpiringDays = 14,
            ShowFilterChips = false,
            CsvSeparator = CsvSeparatorChoice.Tab,
            CsvEncoding = CsvEncodingChoice.Utf8,
            MailSeparator = MailSeparatorChoice.NewLine,
            PageSize = 750,
            InactiveDays = 120,
            LiveUpdates = false,
            ShowDetailsPane = false,
            ShowAdvancedFeatures = true,
            ConfirmationThreshold = 40,
            BatchMaxParallelism = 8,
            ConnectionProfiles = [new ConnectionProfile { Name = "Łódź", Domain = "contoso.test" }],
            PinnedContainers = [new PinnedContainer("OU=Kraków,DC=contoso,DC=test", "Kraków")],
            RecentContainers = ["OU=Gdańsk,DC=contoso,DC=test"],
        };
        s.Connection.RequestTimeoutSeconds = 90;
        s.Connection.ConnectTimeoutSeconds = 20;
        s.ColumnLayouts["container"] = [new ColumnLayoutEntry("name", 200)];
        s.SavedViews.Add(new Presentation.Views.SavedView { Name = "Księgowość", BaseDn = "OU=Księgowość,{domain}" });
        s.UserMessages.FromAddress = "helpdesk@contoso.test";
        s.UserMessages.FromName = "Pomoc techniczna";
        s.UserMessages.ReplyTo = "pomoc@contoso.test";
        s.UserMessages.Cc = "kopia@contoso.test";
        s.UserMessages.TestAddress = "operator@contoso.test";
        s.UserMessages.DefaultLanguage = "en";
        s.UserMessages.MessagesPerMinute = 12;
        s.UserMessages.RecipientsPerDay = 500;
        s.UserMessages.ConfirmationThreshold = 3;
        s.UserMessages.AllowedLinkDomains = ["contoso.test"];
        s.UserMessages.Transport = UserMessageTransportChoice.Outlook;
        s.UserMessages.OutlookAccount = "sekretariat@contoso.test";
        s.UserMessages.OutlookOnBehalfOfSender = true;
        s.UserMessages.RenderedPreview = false;
        s.UserMessages.TimeZone = "Europe/London";
        s.UserMessages.Smtp.Host = "smtp.contoso.test";
        s.UserMessages.Smtp.Port = 465;
        s.UserMessages.Smtp.Tls = Core.Messaging.SmtpTlsMode.None;
        s.UserMessages.Smtp.InsecureTlsConfirmed = true;
        s.UserMessages.Smtp.Certificate = Core.Messaging.SmtpCertificateCheck.PinnedSha256;
        s.UserMessages.Smtp.PinnedSha256 = new string('A', 64);
        s.UserMessages.Smtp.Authentication = Core.Messaging.SmtpAuthentication.Basic;
        s.UserMessages.Smtp.UserName = "helpdesk@contoso.test";
        s.UserMessages.Smtp.LocalDomain = "stacja.contoso.test";
        s.UserMessages.Salutations.GenderAttribute = "extensionAttribute5";
        s.UserMessages.Salutations.GivenNames = [new Core.Messaging.Salutations.GivenNameGender("Kuba", Core.Messaging.Salutations.Gender.Masculine)];
        s.UserMessages.Salutations.Titles = [new Core.Messaging.Salutations.TitleRule { Title = "rektor", Rank = 900, PolishFeminine = "Pani Rektor" }];
        s.Correspondence.ConfirmationThreshold = 50;
        s.Correspondence.JournalRetentionDays = 30;
        s.Correspondence.DownloadsPattern = "*adresy*.csv";
        s.CardAssignment.Attribute = "uLLegPracCSN";
        s.CardAssignment.LookupAttributes = ["employeeNumber"];
        s.CardAssignment.ShowPhotos = false;
        s.CardAssignment.Sounds = false;
        s.CardAssignment.ScanGap = 80;
        s.Computers.RemoteTimeoutSeconds = 60;
        s.Computers.RemoteUseHttps = true;
        s.Computers.RemotePort = 5999;
        s.Computers.RefreshUserPolicy = true;
        s.Computers.RestartDelayMinutes = 30;
        s.Computers.RestartMessage = "Komputer uruchomi się ponownie.";
        s.Computers.Parameters = s.Computers.Parameters with { EndingSoonDays = 60 };
        s.Computers.PlacementRules = [new ComputerPlacementSetting { Type = Core.Computers.ComputerType.Server, Containers = ["OU=Serwery,{domain}"] }];
        s.GroupPolicy.ShowInTree = false;
        s.GroupPolicy.BackupBeforeDelete = false;
        s.GroupPolicy.BackupCommentTemplate = "Kopia z {0}";
        s.Pki.ShowInTree = false;
        s.Pki.CertificateExpiryWarningDays = 45;
        s.Pki.CaCertificateExpiryWarningDays = 365;
        s.Watchdog.ServiceUrl = "https://watchdog.contoso.test:8443/";
        s.Watchdog.PinnedCertificateSha256 = new string('B', 64);
        s.Normalize();
        return s;
    }

    /// <summary>
    /// The paths of the settings file: camel-cased property names; an object of the program is walked into, while a value, a
    /// list or a dictionary is one leaf (lists compare by content, D7).
    /// </summary>
    internal static IEnumerable<string> PersistedLeaves(Type type, string prefix)
    {
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetMethod is null || property.SetMethod is null || property.GetIndexParameters().Length > 0
                || property.GetCustomAttribute<JsonIgnoreAttribute>() is { Condition: JsonIgnoreCondition.Always })
            {
                continue;
            }

            var name = property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? JsonNamingPolicy.CamelCase.ConvertName(property.Name);
            var path = prefix.Length == 0 ? name : prefix + "." + name;
            var valueType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            if (IsObjectOfTheProgram(valueType))
            {
                foreach (var leaf in PersistedLeaves(valueType, path))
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

    private static bool IsObjectOfTheProgram(Type type) =>
        type.IsClass && type != typeof(string) && !typeof(IEnumerable).IsAssignableFrom(type)
        && type.Assembly.GetName().Name is { } assembly && assembly.StartsWith("AdMng.", StringComparison.Ordinal);

    private static (string Path, SettingKind Kind, ExportGroup ExportGroup, string Id)? Covering(
        IEnumerable<(string Path, SettingKind Kind, ExportGroup ExportGroup, string Id)> entries, string leaf) =>
        entries.Where(e => leaf == e.Path || leaf.StartsWith(e.Path + ".", StringComparison.Ordinal))
            .OrderByDescending(e => e.Path.Length)
            .Select(e => ((string, SettingKind, ExportGroup, string)?)e)
            .FirstOrDefault();

    private static JsonNode? Node(JsonNode root, string path)
    {
        JsonNode? node = root;
        foreach (var part in path.Split('.'))
        {
            node = node?[part];
        }

        return node;
    }

    private static Dictionary<string, string> Load(CultureInfo culture) =>
        Resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false)!
            .Cast<DictionaryEntry>()
            .ToDictionary(e => (string)e.Key, e => (string)e.Value!, StringComparer.Ordinal);
}
