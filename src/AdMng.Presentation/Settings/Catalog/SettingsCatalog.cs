using AdMng.Core.Cards;
using AdMng.Core.SavedQueries;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Views;

namespace AdMng.Presentation.Settings.Catalog;

/// <summary>The two parts of <em>Open after connecting</em> (N7): the choice and, for a pinned container, its DN.</summary>
/// <param name="Location">The domain, the last container of that domain or a pinned container.</param>
/// <param name="Dn">The pinned container (a DN, like the recent containers), or null.</param>
public sealed record StartLocationValue(StartLocationChoice Location, string? Dn);

/// <summary>
/// The reader's side of the card settings (design note docs/dev/v5-settings.md D14): what the reader sends, how the number is
/// stored, the typed entry and the timing. Changed only where a reader is; the settings window shows it and a reset of the
/// configuration puts it back.
/// </summary>
/// <param name="Format">The input and output format.</param>
/// <param name="TypedEncoding">How a typed number is read.</param>
/// <param name="TypedByteOrder">The byte order of a typed number.</param>
/// <param name="ScanGap">The pause (ms) that separates a scan from typing.</param>
public sealed record CardReaderFormat(CardFormatSettings Format, CardInputEncoding TypedEncoding, CardByteOrder TypedByteOrder, int ScanGap);

/// <summary>
/// The configuration of the salutations (design note docs/dev/v5-settings.md 2.2, "C"): the attributes, the values of the
/// gender attribute, the neutral texts and what an unknown gender renders as. The operator's lists are
/// <see cref="SalutationListsValue"/>.
/// </summary>
/// <param name="TitleAttribute">The title attribute (empty: none).</param>
/// <param name="TitleFromDisplayName">A title is recognized in the display name.</param>
/// <param name="GenderAttribute">The gender attribute, or null.</param>
/// <param name="MasculineValues">The values of the gender attribute that mean masculine.</param>
/// <param name="FeminineValues">The values that mean feminine.</param>
/// <param name="NeutralPolish">The Polish neutral text, or null for the built-in one.</param>
/// <param name="NeutralEnglish">The English neutral text, or null for the built-in one.</param>
/// <param name="UnknownGender">What an unknown gender renders as.</param>
public sealed record SalutationRulesValue(
    string? TitleAttribute,
    bool TitleFromDisplayName,
    string? GenderAttribute,
    List<string> MasculineValues,
    List<string> FeminineValues,
    string? NeutralPolish,
    string? NeutralEnglish,
    Core.Messaging.Salutations.UnknownGenderMode UnknownGender)
{
    internal static SalutationRulesValue Of(SalutationSettings? s)
    {
        s ??= new();
        return new(s.TitleAttribute, s.TitleFromDisplayName, s.GenderAttribute, s.MasculineValues, s.FeminineValues, s.NeutralPolish, s.NeutralEnglish,
            s.UnknownGender);
    }

    internal void WriteTo(SalutationSettings s)
    {
        s.TitleAttribute = TitleAttribute;
        s.TitleFromDisplayName = TitleFromDisplayName;
        s.GenderAttribute = GenderAttribute;
        s.MasculineValues = MasculineValues ?? [];
        s.FeminineValues = FeminineValues ?? [];
        s.NeutralPolish = NeutralPolish;
        s.NeutralEnglish = NeutralEnglish;
        s.UnknownGender = UnknownGender;
    }
}

/// <summary>
/// The operator's own lists of the salutations (2.2, "lists L"): the given names with a gender and the edited title table
/// (null: the built-in one). Saved items: edited in the Salutations expander, never reset and never exported (D9, D15).
/// </summary>
/// <param name="GivenNames">The given names the operator assigned a gender to.</param>
/// <param name="Titles">The title table, or null for the built-in one.</param>
public sealed record SalutationListsValue(List<Core.Messaging.Salutations.GivenNameGender> GivenNames, List<Core.Messaging.Salutations.TitleRule>? Titles);

/// <summary>
/// The saved views with the folders of <em>Saved queries</em> and the pinned containers: one library of the View menu (its own
/// import and export).
/// </summary>
/// <param name="Views">The saved views.</param>
/// <param name="Pinned">The pinned containers.</param>
/// <param name="Folders">The folders of <em>Saved queries</em>.</param>
public sealed record ViewLibraryValue(List<SavedView> Views, List<PinnedContainer> Pinned, List<SavedQueryFolder> Folders);

/// <summary>
/// The catalog of every setting the program remembers (design note docs/dev/v5-settings.md D3, D7): the eleven categories in
/// their three groups, one <see cref="SettingDescriptor"/> per card or expander row (id, category, texts, kind, export
/// group, read and write), the action cards, and the internal state that no card shows. It drives the search (D8), the
/// marks (D6), the resets (D9), the dirty-only Save (D10) and the export (D15). Settings, never directory data (rule 1):
/// every value here is a choice, a name, a DN or an LDAP filter.
/// <para>A card of a part the program does not offer (<see cref="CertificateFeatures"/>, today the <c>.sig</c> flag) is left
/// out: <see cref="Cards"/> and <see cref="Descriptors"/> are what <see cref="CertificateFeatures.Default"/> offers,
/// <see cref="CardsOf"/> and <see cref="DescriptorsOf"/> what given features offer; <see cref="Card"/> finds every card, so
/// that markup that names one and hides it does not fail. A value left out stays in the settings file
/// (<see cref="InternalState"/>).</para>
/// </summary>
public static class SettingsCatalog
{
    public const string GeneralCategory = "general";
    public const string ConnectionsCategory = "connections";
    public const string ListsCategory = "lists";
    public const string ChangesCategory = "changes";
    public const string MessagesCategory = "messages";
    public const string CorrespondenceCategory = "correspondence";
    public const string CardsCategory = "cards";
    public const string ComputersCategory = "computers";
    public const string GroupPolicyCategory = "groupPolicy";
    public const string WatchdogCategory = "watchdog";
    public const string DataCategory = "data";

    /// <summary>The parts of <see cref="SalutationRulesValue"/> in the settings file (under <c>userMessages.salutations</c>).</summary>
    private static readonly string[] SalutationParts =
        ["titleAttribute", "titleFromDisplayName", "genderAttribute", "masculineValues", "feminineValues", "neutralPolish", "neutralEnglish", "unknownGender"];

    private static readonly Lazy<AppSettings> FreshDefaults = new(() =>
    {
        var defaults = new AppSettings();
        defaults.Normalize();
        return defaults;
    });

    private static readonly IReadOnlyList<SettingCard> Everything;

    static SettingsCatalog()
    {
        Categories =
        [
            new(GeneralCategory, 1, "Settings", 1),
            new(ConnectionsCategory, 1, "Connection", 2),
            new(ListsCategory, 1, "Directory", 3),
            new(ChangesCategory, 1, "BulkEdit", 4),
            new(MessagesCategory, 2, "Messages", 5),
            new(CorrespondenceCategory, 2, "Correspondence", 6),
            new(CardsCategory, 2, "Card", 7),
            new(ComputersCategory, 2, "Computers", 8),
            new(GroupPolicyCategory, 2, "GroupPolicy", 9),
            new(WatchdogCategory, 2, "Watchdog", 10),
            new(DataCategory, 3, "Pinned", 11),
        ];
        var cards = new List<SettingCard>();
        AddGeneral(cards);
        AddConnections(cards);
        AddLists(cards);
        AddChanges(cards);
        AddMessages(cards);
        AddCorrespondence(cards);
        AddCards(cards);
        AddComputers(cards);
        AddGroupPolicy(cards);
        AddWatchdog(cards);
        AddData(cards);
        Everything = cards;
        Cards = CardsOf(CertificateFeatures.Default);
        Descriptors = [.. Cards.OfType<SettingDescriptor>()];
        InternalState = CreateInternalState();
    }

    /// <summary>The categories in their order (D3).</summary>
    public static IReadOnlyList<SettingCategory> Categories { get; }

    /// <summary>Every card the program offers, in the order of the pages.</summary>
    public static IReadOnlyList<SettingCard> Cards { get; }

    /// <summary>The cards that hold a value.</summary>
    public static IReadOnlyList<SettingDescriptor> Descriptors { get; }

    /// <summary>What the settings file holds that no card shows (remembered state, libraries edited in context, trust).</summary>
    public static IReadOnlyList<InternalSetting> InternalState { get; }

    /// <summary>A fresh settings object, normalized: the defaults (never change it).</summary>
    internal static AppSettings Defaults => FreshDefaults.Value;

    public static SettingCategory? Category(string? id) => Categories.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.Ordinal));

    /// <summary>The cards <paramref name="features"/> offer, in the order of the pages (null: the default features).</summary>
    public static IReadOnlyList<SettingCard> CardsOf(CertificateFeatures? features)
    {
        var offered = features ?? CertificateFeatures.Default;
        return [.. Everything.Where(c => offered.SigFiles || !c.NeedsSigFiles)];
    }

    /// <summary>The cards of <see cref="CardsOf"/> that hold a value.</summary>
    public static IReadOnlyList<SettingDescriptor> DescriptorsOf(CertificateFeatures? features) =>
        [.. CardsOf(features).OfType<SettingDescriptor>()];

    /// <summary>The card <paramref name="id"/>, also one the program does not offer.</summary>
    public static SettingCard Card(string id) =>
        Everything.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.Ordinal)) ?? throw new KeyNotFoundException($"No settings card '{id}'.");

    public static SettingDescriptor Descriptor(string id) =>
        Card(id) as SettingDescriptor ?? throw new KeyNotFoundException($"The settings card '{id}' holds no value.");

    /// <summary>The descriptor of <paramref name="id"/> as its value type.</summary>
    public static SettingDescriptor<T> Descriptor<T>(string id) =>
        Card(id) as SettingDescriptor<T> ?? throw new KeyNotFoundException($"The settings card '{id}' holds no {typeof(T).Name}.");

    // ---- 1. General ----------------------------------------------------------------------------------------------

    private static void AddGeneral(List<SettingCard> cards)
    {
        const string c = GeneralCategory;
        cards.Add(Pref(c, "general.language", "language", s => s.Language, (s, v) => s.Language = v, keywords: true,
            display: (l, v) => l[v switch { "pl" => L.Settings.LanguagePolish, "en" => L.Settings.LanguageEnglish, _ => L.Settings.LanguageSystem }]));
        cards.Add(Pref(c, "general.start", "startup", s => s.Startup, (s, v) => s.Startup = v, keywords: true,
            display: (l, v) => l[DisplayNames.StartupKey(v)]));
        cards.Add(Pref(c, "general.notifications", "notificationDuration", s => s.NotificationDuration, (s, v) => s.NotificationDuration = v, keywords: true,
            display: (l, v) => l[DisplayNames.NotificationDurationKey(v)]));
        const string appearance = L.ToolsUi.SettingsAppearance;
        cards.Add(Pref(c, "general.theme", "theme", s => s.Theme, (s, v) => s.Theme = v, keywords: true, section: appearance,
            display: (l, v) => l[DisplayNames.ThemeKey(v)]));
        cards.Add(Pref(c, "general.iconStyle", "iconStyle", s => s.IconStyle, (s, v) => s.IconStyle = v, keywords: true, section: appearance,
            display: (l, v) => l[DisplayNames.IconStyleKey(v)]));
        cards.Add(Pref(c, "general.windowBackground", "windowBackground", s => s.WindowBackground, (s, v) => s.WindowBackground = v, keywords: true,
            section: appearance, display: (l, v) => l[DisplayNames.WindowBackgroundKey(v)]));
        cards.Add(Pref(c, "general.motion", "motion", s => s.Motion, (s, v) => s.Motion = v, keywords: true, section: appearance,
            display: (l, v) => l[DisplayNames.MotionKey(v)]));
    }

    // ---- 2. Connections ------------------------------------------------------------------------------------------

    private static void AddConnections(List<SettingCard> cards)
    {
        const string c = ConnectionsCategory;
        cards.Add(Value(c, "connections.saved", ["connectionProfiles"], SettingKind.Library, s => s.ConnectionProfiles, (s, v) => s.ConnectionProfiles = v,
            group: ExportGroup.Connections, keywords: true, readOnly: true));
        cards.Add(Value(c, "connections.startLocation", ["startLocation", "startPinnedDn"], SettingKind.Preference,
            s => new StartLocationValue(s.StartLocation, s.StartPinnedDn),
            (s, v) =>
            {
                s.StartLocation = v.Location;
                s.StartPinnedDn = v.Dn;
            },
            keywords: true, display: (l, v) => l[DisplayNames.StartLocationKey(v.Location)]));
        cards.Add(Pref(c, "connections.requestTimeout", "connection.requestTimeoutSeconds", s => s.Connection.RequestTimeoutSeconds,
            (s, v) => s.Connection.RequestTimeoutSeconds = v, keywords: true));
        cards.Add(Pref(c, "connections.connectTimeout", "connection.connectTimeoutSeconds", s => s.Connection.ConnectTimeoutSeconds,
            (s, v) => s.Connection.ConnectTimeoutSeconds = v, keywords: true));
    }

    // ---- 3. Lists and export -------------------------------------------------------------------------------------

    private static void AddLists(List<SettingCard> cards)
    {
        const string c = ListsCategory;
        cards.Add(Pref(c, "lists.pageSize", "pageSize", s => s.PageSize, (s, v) => s.PageSize = v, keywords: true));
        cards.Add(Pref(c, "lists.inactiveDays", "inactiveDays", s => s.InactiveDays, (s, v) => s.InactiveDays = v, keywords: true));
        cards.Add(Pref(c, "lists.expiringDays", "expiringDays", s => s.ExpiringDays, (s, v) => s.ExpiringDays = v, keywords: true));
        cards.Add(Pref(c, "lists.liveUpdates", "liveUpdates", s => s.LiveUpdates, (s, v) => s.LiveUpdates = v, keywords: true));
        cards.Add(Pref(c, "lists.filterChips", "showFilterChips", s => s.ShowFilterChips, (s, v) => s.ShowFilterChips = v, keywords: true));
        cards.Add(Pref(c, "lists.detailsPane", "showDetailsPane", s => s.ShowDetailsPane, (s, v) => s.ShowDetailsPane = v, keywords: true));
        cards.Add(Pref(c, "lists.advancedFeatures", "showAdvancedFeatures", s => s.ShowAdvancedFeatures, (s, v) => s.ShowAdvancedFeatures = v, keywords: true));
        cards.Add(Value(c, "lists.columns", ["columnLayouts"], SettingKind.State, s => s.ColumnLayouts,
            (s, v) => s.ColumnLayouts = new(v ?? [], StringComparer.Ordinal), keywords: true));
        cards.Add(Value(c, "lists.recent", ["recentContainers"], SettingKind.State, s => s.RecentContainers, (s, v) => s.RecentContainers = v ?? [], keywords: true));
        const string export = L.Settings.ExportSection;
        cards.Add(Pref(c, "export.csvSeparator", "csvSeparator", s => s.CsvSeparator, (s, v) => s.CsvSeparator = v, keywords: true, section: export,
            display: (l, v) => v == CsvSeparatorChoice.Automatic ? l[L.Settings.CsvSeparatorAutomaticShort] : l[DisplayNames.CsvSeparatorKey(v)]));
        cards.Add(Pref(c, "export.csvEncoding", "csvEncoding", s => s.CsvEncoding, (s, v) => s.CsvEncoding = v, keywords: true, section: export,
            display: (l, v) => l[DisplayNames.CsvEncodingKey(v)]));
        cards.Add(Pref(c, "export.mailSeparator", "mailSeparator", s => s.MailSeparator, (s, v) => s.MailSeparator = v, keywords: true, section: export,
            display: (l, v) => l[DisplayNames.MailSeparatorKey(v)]));
    }

    // ---- 4. Changes ----------------------------------------------------------------------------------------------

    private static void AddChanges(List<SettingCard> cards)
    {
        const string c = ChangesCategory;
        cards.Add(Pref(c, "changes.confirmationThreshold", "confirmationThreshold", s => s.ConfirmationThreshold, (s, v) => s.ConfirmationThreshold = v, keywords: true));
        cards.Add(Pref(c, "changes.parallelism", "batchMaxParallelism", s => s.BatchMaxParallelism, (s, v) => s.BatchMaxParallelism = v, keywords: true));
    }

    // ---- 5. E-mail messages --------------------------------------------------------------------------------------

    private static void AddMessages(List<SettingCard> cards)
    {
        const string c = MessagesCategory;
        const string sender = L.UserMessages.SenderSection;
        const ExportGroup mail = ExportGroup.MailSender;
        cards.Add(Config(c, "messages.fromAddress", "userMessages.fromAddress", s => s.UserMessages.FromAddress, (s, v) => s.UserMessages.FromAddress = v, mail, section: sender, keywords: true));
        cards.Add(Config(c, "messages.fromName", "userMessages.fromName", s => s.UserMessages.FromName, (s, v) => s.UserMessages.FromName = v, mail, section: sender));
        cards.Add(Config(c, "messages.replyTo", "userMessages.replyTo", s => s.UserMessages.ReplyTo, (s, v) => s.UserMessages.ReplyTo = v, mail, section: sender, keywords: true));
        cards.Add(Config(c, "messages.cc", "userMessages.cc", s => s.UserMessages.Cc, (s, v) => s.UserMessages.Cc = v, mail, section: sender, keywords: true));
        cards.Add(Config(c, "messages.testAddress", "userMessages.testAddress", s => s.UserMessages.TestAddress, (s, v) => s.UserMessages.TestAddress = v, mail, section: sender));

        const string limits = L.UserMessages.LimitsSection;
        cards.Add(Pref(c, "messages.defaultLanguage", "userMessages.defaultLanguage", s => s.UserMessages.DefaultLanguage, (s, v) => s.UserMessages.DefaultLanguage = v,
            section: limits, keywords: true, display: (l, v) => l[v == "en" ? L.UserMessages.LanguageEnglish : L.UserMessages.LanguagePolish]));
        cards.Add(Pref(c, "messages.messagesPerMinute", "userMessages.messagesPerMinute", s => s.UserMessages.MessagesPerMinute,
            (s, v) => s.UserMessages.MessagesPerMinute = v, section: limits, keywords: true));
        cards.Add(Pref(c, "messages.recipientsPerDay", "userMessages.recipientsPerDay", s => s.UserMessages.RecipientsPerDay,
            (s, v) => s.UserMessages.RecipientsPerDay = v, section: limits, keywords: true));
        cards.Add(Pref(c, "messages.confirmationThreshold", "userMessages.confirmationThreshold", s => s.UserMessages.ConfirmationThreshold,
            (s, v) => s.UserMessages.ConfirmationThreshold = v, section: limits, keywords: true));
        cards.Add(Config(c, "messages.allowedLinkDomains", "userMessages.allowedLinkDomains", s => s.UserMessages.AllowedLinkDomains,
            (s, v) => s.UserMessages.AllowedLinkDomains = v ?? [], section: limits, keywords: true));

        const string transport = L.UserMessages.TransportSection;
        cards.Add(Config(c, "messages.transport", "userMessages.transport", s => s.UserMessages.Transport, (s, v) => s.UserMessages.Transport = v,
            section: transport, keywords: true, display: (l, v) => l[UserMessages.UserMessageText.TransportKey(v)]));
        cards.Add(Config(c, "messages.outlookAccount", "userMessages.outlookAccount", s => s.UserMessages.OutlookAccount,
            (s, v) => s.UserMessages.OutlookAccount = v, mail, section: transport, keywords: true));
        cards.Add(Config(c, "messages.outlookOnBehalf", "userMessages.outlookOnBehalfOfSender", s => s.UserMessages.OutlookOnBehalfOfSender,
            (s, v) => s.UserMessages.OutlookOnBehalfOfSender = v, section: transport, keywords: true));

        const string smtp = L.UserMessages.SmtpSection;
        cards.Add(Config(c, "messages.smtpHost", "userMessages.smtp.host", s => s.UserMessages.Smtp.Host, (s, v) => s.UserMessages.Smtp.Host = v, mail, section: smtp, keywords: true));
        cards.Add(Config(c, "messages.smtpPort", "userMessages.smtp.port", s => s.UserMessages.Smtp.Port, (s, v) => s.UserMessages.Smtp.Port = v, mail, section: smtp, keywords: true));
        cards.Add(Config(c, "messages.smtpTls", "userMessages.smtp.tls", s => s.UserMessages.Smtp.Tls, (s, v) => s.UserMessages.Smtp.Tls = v, mail, section: smtp,
            keywords: true, display: (l, v) => l[UserMessages.UserMessageText.TlsKey(v)]));
        cards.Add(Value(c, "messages.smtpInsecureConfirmed", ["userMessages.smtp.insecureTlsConfirmed"], SettingKind.Trust,
            s => s.UserMessages.Smtp.InsecureTlsConfirmed, (s, v) => s.UserMessages.Smtp.InsecureTlsConfirmed = v, section: smtp, keywords: true));
        cards.Add(Config(c, "messages.smtpCertificate", "userMessages.smtp.certificate", s => s.UserMessages.Smtp.Certificate,
            (s, v) => s.UserMessages.Smtp.Certificate = v, mail, section: smtp, keywords: true, display: (l, v) => l[UserMessages.UserMessageText.CertificateKey(v)]));
        cards.Add(Value(c, "messages.smtpPin", ["userMessages.smtp.pinnedSha256"], SettingKind.Trust, s => s.UserMessages.Smtp.PinnedSha256,
            (s, v) => s.UserMessages.Smtp.PinnedSha256 = v, section: smtp, keywords: true));
        cards.Add(Config(c, "messages.smtpAuthentication", "userMessages.smtp.authentication", s => s.UserMessages.Smtp.Authentication,
            (s, v) => s.UserMessages.Smtp.Authentication = v, mail, section: smtp, keywords: true, display: (l, v) => l[UserMessages.UserMessageText.AuthKey(v)]));
        cards.Add(Config(c, "messages.smtpUserName", "userMessages.smtp.userName", s => s.UserMessages.Smtp.UserName, (s, v) => s.UserMessages.Smtp.UserName = v,
            mail, section: smtp, keywords: true));
        cards.Add(Config(c, "messages.smtpLocalDomain", "userMessages.smtp.localDomain", s => s.UserMessages.Smtp.LocalDomain,
            (s, v) => s.UserMessages.Smtp.LocalDomain = v, mail, section: smtp, keywords: true));

        // The salutations are configuration, their lists the operator's own (2.2: "C (lists L)"): a reset of the configuration
        // never wipes the typed given names or an edited title table.
        cards.Add(Value(c, "messages.salutations",
            [.. SalutationParts.Select(p => "userMessages.salutations." + p)], SettingKind.Configuration,
            s => SalutationRulesValue.Of(s.UserMessages.Salutations), (s, v) => v.WriteTo(s.UserMessages.Salutations ??= new()), keywords: true));
        cards.Add(Value(c, "messages.salutationLists", ["userMessages.salutations.givenNames", "userMessages.salutations.titles"], SettingKind.Library,
            s => new SalutationListsValue(s.UserMessages.Salutations?.GivenNames ?? [], s.UserMessages.Salutations?.Titles),
            (s, v) =>
            {
                var salutations = s.UserMessages.Salutations ??= new();
                salutations.GivenNames = v.GivenNames ?? [];
                salutations.Titles = v.Titles;
            },
            keywords: true));

        const string preview = L.Settings.PreviewAndDatesSection;
        cards.Add(Pref(c, "messages.renderedPreview", "userMessages.renderedPreview", s => s.UserMessages.RenderedPreview,
            (s, v) => s.UserMessages.RenderedPreview = v, section: preview, keywords: true));
        cards.Add(Config(c, "messages.timeZone", "userMessages.timeZone", s => s.UserMessages.TimeZone, (s, v) => s.UserMessages.TimeZone = v,
            section: preview, keywords: true, display: (_, v) => UserMessages.TimeZoneChoices.DisplayName(v)));
    }

    // ---- 6. Correspondence (Outlook) -----------------------------------------------------------------------------

    private static void AddCorrespondence(List<SettingCard> cards)
    {
        const string c = CorrespondenceCategory;
        cards.Add(Pref(c, "correspondence.threshold", "correspondence.confirmationThreshold", s => s.Correspondence.ConfirmationThreshold,
            (s, v) => s.Correspondence.ConfirmationThreshold = v, keywords: true));
        cards.Add(Pref(c, "correspondence.journal", "correspondence.journalRetentionDays", s => s.Correspondence.JournalRetentionDays,
            (s, v) => s.Correspondence.JournalRetentionDays = v, keywords: true));
        cards.Add(Pref(c, "correspondence.downloads", "correspondence.downloadsPattern", s => s.Correspondence.DownloadsPattern,
            (s, v) => s.Correspondence.DownloadsPattern = v, keywords: true));

        // A link (D12): the message options, templates, fields and mailboxes stay in the Correspondence window.
        cards.Add(new SettingCard("correspondence.window", c, hasKeywords: true, sectionKey: null));
    }

    // ---- 7. Cards ------------------------------------------------------------------------------------------------

    private static void AddCards(List<SettingCard> cards)
    {
        const string c = CardsCategory;
        cards.Add(Config(c, "cards.attribute", "cardAssignment.attribute", s => s.CardAssignment.Attribute, SetCardAttribute, keywords: true));
        cards.Add(Config(c, "cards.lookupAttributes", "cardAssignment.lookupAttributes", s => s.CardAssignment.LookupAttributes,
            (s, v) => s.CardAssignment.LookupAttributes = v ?? [], keywords: true));
        cards.Add(Value(c, "cards.format", ["cardAssignment.format", "cardAssignment.typedEncoding", "cardAssignment.typedByteOrder", "cardAssignment.scanGap"],
            SettingKind.Configuration,
            s => new CardReaderFormat(s.CardAssignment.Format, s.CardAssignment.TypedEncoding, s.CardAssignment.TypedByteOrder, s.CardAssignment.ScanGap),
            (s, v) =>
            {
                s.CardAssignment.Format = v.Format ?? new();
                s.CardAssignment.TypedEncoding = v.TypedEncoding;
                s.CardAssignment.TypedByteOrder = v.TypedByteOrder;
                s.CardAssignment.ScanGap = v.ScanGap;
            },
            keywords: true, readOnly: true));
        cards.Add(Pref(c, "cards.showPhotos", "cardAssignment.showPhotos", s => s.CardAssignment.ShowPhotos, (s, v) => s.CardAssignment.ShowPhotos = v, keywords: true));
        cards.Add(Pref(c, "cards.sounds", "cardAssignment.sounds", s => s.CardAssignment.Sounds, (s, v) => s.CardAssignment.Sounds = v, keywords: true));
    }

    // ---- 8. Computers --------------------------------------------------------------------------------------------

    private static void AddComputers(List<SettingCard> cards)
    {
        const string c = ComputersCategory;
        const string remote = L.Computers.SettingsRemoteHeader;
        cards.Add(Config(c, "computers.remoteTimeout", "computers.remoteTimeoutSeconds", s => s.Computers.RemoteTimeoutSeconds,
            (s, v) => s.Computers.RemoteTimeoutSeconds = v, section: remote, keywords: true));
        cards.Add(Config(c, "computers.remoteHttps", "computers.remoteUseHttps", s => s.Computers.RemoteUseHttps, (s, v) => s.Computers.RemoteUseHttps = v,
            section: remote, keywords: true));
        cards.Add(Config(c, "computers.remotePort", "computers.remotePort", s => s.Computers.RemotePort, (s, v) => s.Computers.RemotePort = v,
            section: remote, keywords: true, display: (l, v) => v?.ToString(l.Culture)));
        cards.Add(Config(c, "computers.refreshUserPolicy", "computers.refreshUserPolicy", s => s.Computers.RefreshUserPolicy,
            (s, v) => s.Computers.RefreshUserPolicy = v, section: remote, keywords: true));
        const string restart = L.Computers.SettingsRestartHeader;
        cards.Add(Pref(c, "computers.restartDelay", "computers.restartDelayMinutes", s => s.Computers.RestartDelayMinutes,
            (s, v) => s.Computers.RestartDelayMinutes = v, section: restart, keywords: true));
        cards.Add(Pref(c, "computers.restartMessage", "computers.restartMessage", s => s.Computers.RestartMessage, (s, v) => s.Computers.RestartMessage = v,
            section: restart, keywords: true));
        cards.Add(Pref(c, "computers.endingSoonDays", "computers.parameters.endingSoonDays", s => s.Computers.Parameters.EndingSoonDays,
            (s, v) => s.Computers.Parameters = s.Computers.Parameters with { EndingSoonDays = v }, keywords: true));
        cards.Add(Config(c, "computers.releaseOverrides", "computers.releaseOverrides", s => s.Computers.ReleaseOverrides,
            (s, v) => s.Computers.ReleaseOverrides = v ?? [], section: L.Computers.SettingsOverridesHeader, keywords: true));
        cards.Add(Config(c, "computers.placementRules", "computers.placementRules", s => s.Computers.PlacementRules,
            (s, v) => s.Computers.PlacementRules = v ?? [], section: L.Computers.SettingsPlacementHeader, keywords: true));

        // A link (D12): the reports and the scope of the computer review are run parameters, set with their results.
        cards.Add(new SettingCard("computers.review", c, hasKeywords: true, sectionKey: null));
    }

    // ---- 9. Group Policy and certificates ------------------------------------------------------------------------

    private static void AddGroupPolicy(List<SettingCard> cards)
    {
        const string c = GroupPolicyCategory;
        cards.Add(Pref(c, "groupPolicy.showInTree", "groupPolicy.showInTree", s => s.GroupPolicy.ShowInTree, (s, v) => s.GroupPolicy.ShowInTree = v, keywords: true));
        cards.Add(Pref(c, "groupPolicy.backupBeforeDelete", "groupPolicy.backupBeforeDelete", s => s.GroupPolicy.BackupBeforeDelete,
            (s, v) => s.GroupPolicy.BackupBeforeDelete = v, keywords: true));
        cards.Add(Pref(c, "groupPolicy.comment", "groupPolicy.backupCommentTemplate", s => s.GroupPolicy.BackupCommentTemplate,
            (s, v) => s.GroupPolicy.BackupCommentTemplate = v, keywords: true));
        const string certificates = L.Pki.SettingsSection;
        cards.Add(Pref(c, "pki.showInTree", "pki.showInTree", s => s.Pki.ShowInTree, (s, v) => s.Pki.ShowInTree = v, section: certificates, keywords: true));
        cards.Add(Pref(c, "pki.certificateExpiry", "pki.certificateExpiryWarningDays", s => s.Pki.CertificateExpiryWarningDays,
            (s, v) => s.Pki.CertificateExpiryWarningDays = v, section: certificates, keywords: true));
        cards.Add(Pref(c, "pki.caCertificateExpiry", "pki.caCertificateExpiryWarningDays", s => s.Pki.CaCertificateExpiryWarningDays,
            (s, v) => s.Pki.CaCertificateExpiryWarningDays = v, section: certificates, keywords: true));

        // P2a (docs/dev/p-certificate-services.md 3.4, 3.12): the folder and the agent certificate are this computer's and this
        // operator's (remembered state: never reset, never exported); the template is the organisation's configuration.
        cards.Add(Value(c, "pki.keyFileRoot", ["pki.keyFileRoot"], SettingKind.State, s => s.Pki.KeyFileRoot, (s, v) => s.Pki.KeyFileRoot = v,
            section: certificates, keywords: true));
        cards.Add(Config(c, "pki.signingTemplate", "pki.signingTemplate", s => s.Pki.SigningTemplate, (s, v) => s.Pki.SigningTemplate = v,
            section: certificates, keywords: true));
        cards.Add(Value(c, "pki.enrollmentAgent", ["pki.enrollmentAgentThumbprint"], SettingKind.State, s => s.Pki.EnrollmentAgentThumbprint,
            (s, v) => s.Pki.EnrollmentAgentThumbprint = v, section: certificates, keywords: true));
        cards.Add(Pref(c, "pki.keyFilePasswordLength", "pki.keyFilePassphraseLength", s => s.Pki.KeyFilePassphraseLength,
            (s, v) => s.Pki.KeyFilePassphraseLength = v, section: certificates, keywords: true));
        // Offered only with the .sig files (CertificateFeatures); the value stays in the file either way.
        cards.Add(Pref(c, "pki.sigForcePasswordChange", "pki.sigForceChangeAtFirstUse", s => s.Pki.SigForceChangeAtFirstUse,
            (s, v) => s.Pki.SigForceChangeAtFirstUse = v, section: certificates, keywords: true, needsSigFiles: true));
    }

    // ---- 10. Watchdog --------------------------------------------------------------------------------------------

    private static void AddWatchdog(List<SettingCard> cards)
    {
        const string c = WatchdogCategory;

        // Changed only in the Watchdog tab (SetAddressAsync clears the pin of another host): read-only, never reset or exported.
        cards.Add(Value(c, "watchdog.address", ["watchdog.serviceUrl"], SettingKind.Configuration, s => s.Watchdog.ServiceUrl, (s, v) => s.Watchdog.ServiceUrl = v,
            group: ExportGroup.None, keywords: true, readOnly: true, neverReset: true));
        cards.Add(Value(c, "watchdog.pin", ["watchdog.pinnedCertificateSha256"], SettingKind.Trust, s => s.Watchdog.PinnedCertificateSha256,
            (s, v) => s.Watchdog.PinnedCertificateSha256 = v, keywords: true));
    }

    // ---- 11. Saved data ------------------------------------------------------------------------------------------

    private static void AddData(List<SettingCard> cards)
    {
        const string c = DataCategory;
        cards.Add(Library(
            c,
            "data.views",
            ["savedViews", "pinnedContainers", "queryFolders"],
            s => new ViewLibraryValue(s.SavedViews, s.PinnedContainers, s.QueryFolders),
            (s, v) =>
            {
                s.SavedViews = v.Views ?? [];
                s.PinnedContainers = v.Pinned ?? [];
                s.QueryFolders = v.Folders ?? [];
            }));
        cards.Add(Library(c, "data.filters", ["savedFilters"], s => s.SavedFilters, (s, v) => s.SavedFilters = v ?? []));
        cards.Add(Library(c, "data.checkSets", ["accountReview.checkSets"], s => s.AccountReview.CheckSets, (s, v) => s.AccountReview.CheckSets = v ?? []));
        cards.Add(Library(c, "data.privileges", ["accountReview.privileges"], s => s.AccountReview.Privileges, (s, v) => s.AccountReview.Privileges = v ?? new()));
        cards.Add(Library(c, "data.namingProfiles", ["bulkCreate.profiles"], s => s.BulkCreate.Profiles, (s, v) => s.BulkCreate.Profiles = v ?? []));
        cards.Add(Library(c, "data.eventQueries", ["eventLogs.savedQueries"], s => s.EventLogs.SavedQueries, (s, v) => s.EventLogs.SavedQueries = v ?? []));
        cards.Add(Library(c, "data.watchdogFilters", ["watchdog.filterPresets"], s => s.Watchdog.FilterPresets, (s, v) => s.Watchdog.FilterPresets = v ?? []));
        cards.Add(Library(c, "data.messageTemplates", ["userMessages.templates"], s => s.UserMessages.Templates, (s, v) => s.UserMessages.Templates = v ?? []));
        cards.Add(Library(c, "data.correspondenceTemplates", ["correspondence.templates"], s => s.Correspondence.Templates,
            (s, v) => s.Correspondence.Templates = v ?? []));

        // Act on a file or on the draft (D15, D9, D13): no value of their own.
        cards.Add(new SettingCard("data.export", c, hasKeywords: true, sectionKey: null));
        cards.Add(new SettingCard("data.import", c, hasKeywords: true, sectionKey: null));
        cards.Add(new SettingCard("data.reset", c, hasKeywords: true, sectionKey: null));
        cards.Add(new SettingCard("data.folder", c, hasKeywords: true, sectionKey: null));
    }

    /// <summary>
    /// The card attribute (D14): another attribute marks the reader's format not confirmed - the next card walk starts with a
    /// check scan (card note D6) - whether the picker, a restore, a reset or an import changed it. The same attribute in another
    /// case is the same attribute.
    /// </summary>
    private static void SetCardAttribute(AppSettings settings, string attribute)
    {
        var cards = settings.CardAssignment ??= new();
        if (!string.Equals(cards.Attribute, attribute, StringComparison.OrdinalIgnoreCase))
        {
            cards.Confirmed = null;
        }

        cards.Attribute = attribute;
    }

    private static List<InternalSetting> CreateInternalState()
    {
        List<InternalSetting> state =
        [
        new("version", SettingKind.State, "the format of the file"),
        new("lastProfileName", SettingKind.State, "Connect window (preselected profile)"),
        new("watchdog.lastSubTab", SettingKind.State, "Watchdog tab"),
        new("accountReview.parameters", SettingKind.State, "account review (run parameters)"),
        new("accountReview.disabledChecks", SettingKind.State, "account review"),
        new("accountReview.scope", SettingKind.State, "account review"),
        new("computers.parameters", SettingKind.State, "computer review (run parameters; the ending-soon days are a card)"),
        new("computers.disabledReports", SettingKind.State, "computer review"),
        new("computers.scope", SettingKind.State, "computer review"),
        new("inactiveAccounts.quarantineContainer", SettingKind.State, "Inactive accounts wizard"),
        new("inactiveAccounts.noteText", SettingKind.State, "Inactive accounts wizard"),
        new("inactiveAccounts.inactiveDays", SettingKind.State, "Inactive accounts wizard"),
        new("inactiveAccounts.recentlyCreatedDays", SettingKind.State, "Inactive accounts wizard"),
        new("inactiveAccounts.deleteAfterDays", SettingKind.State, "delete after quarantine"),
        new("comparison", SettingKind.State, "comparison windows (view toggles, compared attributes)"),
        new("groupPolicy.lastBackupFolder", SettingKind.State, "GPO backup windows"),
        new("correspondence.subject", SettingKind.State, "Correspondence window"),
        new("correspondence.salutation", SettingKind.State, "Correspondence window"),
        new("correspondence.onBehalfOf", SettingKind.State, "Correspondence window"),
        new("correspondence.copyTo", SettingKind.State, "Correspondence window"),
        new("correspondence.blindCopyTo", SettingKind.State, "Correspondence window"),
        new("correspondence.accountAddress", SettingKind.State, "Correspondence window"),
        new("correspondence.signatureName", SettingKind.State, "Correspondence window"),
        new("correspondence.delaySeconds", SettingKind.State, "Correspondence window"),
        new("correspondence.sendMode", SettingKind.State, "Correspondence window"),
        new("correspondence.bccChunkSize", SettingKind.State, "Correspondence window"),
        new("correspondence.readReceipt", SettingKind.State, "Correspondence window"),
        new("correspondence.skipAlreadySent", SettingKind.State, "Correspondence window"),
        new("correspondence.groupByAddress", SettingKind.State, "Correspondence window"),
        new("correspondence.votingEnabled", SettingKind.State, "Correspondence window"),
        new("correspondence.votingOptions", SettingKind.State, "Correspondence window"),
        new("correspondence.deferTime", SettingKind.State, "Correspondence window"),
        new("correspondence.previewWidth", SettingKind.State, "Correspondence window"),
        new("correspondence.lastDraft", SettingKind.State, "Correspondence window"),
        new("correspondence.builtInOverrides", SettingKind.Library, "Correspondence window (templates)"),
        new("correspondence.directoryFields", SettingKind.Library, "Correspondence window (fields)"),
        new("correspondence.mailboxes", SettingKind.Library, "Correspondence window (mailbox owners)"),
        new("bulkCreate.lastProfileIds", SettingKind.State, "Create multiple accounts"),
        new("cardAssignment.includePeopleWithCard", SettingKind.State, "Assign cards (a parameter of the walk)"),
        new("cardAssignment.confirmed", SettingKind.Trust, "Assign cards (the check scan)"),
        new("extraction.recipes", SettingKind.Library, "Extract values window (recipes)"),
        ];

        // A value whose card the program does not offer is kept in the file, not shown, reset or exported.
        state.AddRange(Everything.OfType<SettingDescriptor>()
            .Where(d => d.NeedsSigFiles && !CertificateFeatures.Default.SigFiles)
            .SelectMany(d => d.Paths.Select(p => new InternalSetting(p, SettingKind.State, "Certificates (.sig files, not offered yet)"))));
        return state;
    }

    // ---- Builders ------------------------------------------------------------------------------------------------

    private static SettingDescriptor<T> Pref<T>(
        string category, string id, string path, Func<AppSettings, T> get, Action<AppSettings, T> set,
        bool keywords = false, string? section = null, Func<ILocalizer, T, string?>? display = null, bool needsSigFiles = false) =>
        Value(category, id, [path], SettingKind.Preference, get, set, keywords: keywords, section: section, display: display, needsSigFiles: needsSigFiles);

    private static SettingDescriptor<T> Config<T>(
        string category, string id, string path, Func<AppSettings, T> get, Action<AppSettings, T> set,
        ExportGroup group = ExportGroup.Preferences, bool keywords = false, string? section = null, Func<ILocalizer, T, string?>? display = null) =>
        Value(category, id, [path], SettingKind.Configuration, get, set, group, keywords, section, display);

    private static SettingDescriptor<T> Library<T>(string category, string id, string[] paths, Func<AppSettings, T> get, Action<AppSettings, T> set) =>
        Value(category, id, paths, SettingKind.Library, get, set, keywords: true, readOnly: true);

    private static SettingDescriptor<T> Value<T>(
        string category,
        string id,
        string[] paths,
        SettingKind kind,
        Func<AppSettings, T> get,
        Action<AppSettings, T> set,
        ExportGroup? group = null,
        bool keywords = false,
        string? section = null,
        Func<ILocalizer, T, string?>? display = null,
        bool readOnly = false,
        bool neverReset = false,
        bool needsSigFiles = false) =>
        new(id, category, paths, kind, group ?? (kind is SettingKind.Preference or SettingKind.Configuration ? ExportGroup.Preferences : ExportGroup.None),
            get, set, keywords, section, display)
        {
            IsReadOnly = readOnly,
            NeverReset = neverReset,
            NeedsSigFiles = needsSigFiles,
        };
}
