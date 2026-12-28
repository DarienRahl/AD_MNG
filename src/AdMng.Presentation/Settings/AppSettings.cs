using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.SavedQueries;
using AdMng.Presentation.Views;

namespace AdMng.Presentation.Settings;

/// <summary>Light/dark theme choice.</summary>
public enum ThemePreference
{
    System,
    Light,
    Dark,
}

/// <summary>
/// How the icons of things (object kinds, areas) are drawn. The effective style also depends on Windows High Contrast:
/// see <see cref="Icons.IconStyleRules.Effective"/>.
/// </summary>
public enum IconStylePreference
{
    /// <summary>The colour icon set (the default; also for settings files written before the option existed).</summary>
    Colour,

    /// <summary>One-colour glyphs of the icon font, in the text colour.</summary>
    Monochrome,
}

/// <summary>
/// What is drawn behind the content of the windows (track V, stage V1). The Fluent theme reads the choice once per
/// process, so a change takes effect at the next start of the application.
/// </summary>
public enum WindowBackgroundPreference
{
    /// <summary>
    /// What the theme draws: the Mica material on Windows 11 22H2 and newer, a solid colour on older systems and in
    /// High Contrast (the default; also for settings files written before the option existed).
    /// </summary>
    Theme,

    /// <summary>Always the solid background colour of the theme - for remote desktop sessions and slower computers.</summary>
    Solid,
}

/// <summary>
/// Whether the interface moves (track V, stage V1): hover feedback, the entrance of a document and of a panel, toasts
/// sliding in and out. Progress indicators are information and are never switched off. The effective answer is
/// <see cref="Motion.MotionRules.Effective"/>.
/// </summary>
public enum MotionPreference
{
    /// <summary>
    /// On while Windows has "Animation effects" on and the display is hardware accelerated (the default; also for
    /// settings files written before the option existed).
    /// </summary>
    FollowWindows,

    /// <summary>Always on, whatever Windows says.</summary>
    On,

    /// <summary>Always off: every change shows its final state at once.</summary>
    Off,
}

/// <summary>
/// What the program does when it starts (settings renewal N1, docs/dev/v5-settings.md D16). A value this version does not
/// know reads as <see cref="ShowConnectWindow"/>.
/// </summary>
public enum StartupChoice
{
    /// <summary>The Connect window (the default; also for settings files written before the option existed).</summary>
    ShowConnectWindow,

    /// <summary>
    /// The first window connects at once with the last connection - only when it uses the Windows account, and Shift held
    /// at start shows the Connect window. A new window and Disconnect always show the Connect window.
    /// </summary>
    ConnectWithLastProfile,
}

/// <summary>How long the notices in the corner of a window stay (N2; WCAG 2.2.1 Timing Adjustable).</summary>
public enum NotificationDurationChoice
{
    /// <summary>5–12 s by kind (the default).</summary>
    Normal,

    /// <summary>Twice as long.</summary>
    Longer,

    /// <summary>Until the operator closes them (still pushed out by the fifth notice).</summary>
    UntilClosed,
}

/// <summary>What the first tab of a window shows after connecting (N7).</summary>
public enum StartLocationChoice
{
    /// <summary>The root of the domain (the default, as before the option existed).</summary>
    Domain,

    /// <summary>The newest recent container under the naming context of the session.</summary>
    LastContainer,

    /// <summary>One pinned container (<see cref="AppSettings.StartPinnedDn"/>).</summary>
    Pinned,
}

/// <summary>The character between the columns of exported CSV files (N8).</summary>
public enum CsvSeparatorChoice
{
    /// <summary>The list separator of the Windows regional settings (the default).</summary>
    Automatic,

    Semicolon,

    Comma,

    Tab,
}

/// <summary>The encoding of exported CSV files (N9). An ANSI code page is never offered (it silently loses characters).</summary>
public enum CsvEncodingChoice
{
    /// <summary>UTF-8 with a byte order mark: Excel opens it correctly (the default).</summary>
    Utf8Bom,

    /// <summary>UTF-8 without the byte order mark, for tools that choke on it.</summary>
    Utf8,
}

/// <summary>Between the addresses of "Copy as → E-mail address" and of the members' addresses (N10).</summary>
public enum MailSeparatorChoice
{
    /// <summary>"; " - what Outlook wants (the default).</summary>
    Semicolon,

    /// <summary>", " - web mail and Thunderbird.</summary>
    Comma,

    /// <summary>One address per line.</summary>
    NewLine,
}

/// <summary>
/// The time limits of a connection to a domain controller (N3, N4): they apply from the next connection. AD's own limit
/// (MaxQueryDuration, 120 s by default) still caps the server side, hence the upper bound of a request.
/// </summary>
public sealed class ConnectionTimeSettings
{
    public const int MinRequestTimeoutSeconds = 15;
    public const int MaxRequestTimeoutSeconds = 120;
    public const int MinConnectTimeoutSeconds = 3;
    public const int MaxConnectTimeoutSeconds = 60;

    /// <summary>Seconds a domain controller may take to answer one request.</summary>
    public int RequestTimeoutSeconds { get; set; } = 60;

    /// <summary>Seconds before a domain controller that does not answer is reported.</summary>
    public int ConnectTimeoutSeconds { get; set; } = 10;

    /// <summary>Repairs a hand-edited or older settings file.</summary>
    public void Normalize()
    {
        RequestTimeoutSeconds = Math.Clamp(RequestTimeoutSeconds, MinRequestTimeoutSeconds, MaxRequestTimeoutSeconds);
        ConnectTimeoutSeconds = Math.Clamp(ConnectTimeoutSeconds, MinConnectTimeoutSeconds, MaxConnectTimeoutSeconds);
    }
}

/// <summary>
/// User settings persisted as JSON. Contains UI preferences, connection profiles WITHOUT passwords and view
/// definitions (names, DNs, LDAP filters) only - never directory content (CLAUDE.md rule 1) and never passwords
/// (rule 2; a unit test walks this type graph and the serialized JSON to enforce it).
/// </summary>
public sealed class AppSettings
{
    /// <summary>
    /// Maximum number of entries in <see cref="RecentContainers"/>. Shared by every connection window, each of which shows
    /// its 10 newest under its own naming context - so one domain's history is not pushed out by another's.
    /// </summary>
    public const int MaxRecentContainers = 30;

    public const int CurrentVersion = 1;

    /// <summary>The lower bound of <see cref="ExpiringDays"/>: 2 keeps "w ciągu {0} dni" grammatical.</summary>
    public const int MinExpiringDays = 2;

    public const int MaxExpiringDays = 365;

    public int Version { get; set; } = CurrentVersion;

    /// <summary>"" = system language, "pl" or "en".</summary>
    public string Language { get; set; } = string.Empty;

    public ThemePreference Theme { get; set; } = ThemePreference.System;

    /// <summary>
    /// Icons of things: colour pictures or monochrome glyphs (High Contrast always shows the glyphs). A value this
    /// version does not know reads as colour and leaves the rest of the file alone.
    /// </summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(TolerantEnumJsonConverter<IconStylePreference>))]
    public IconStylePreference IconStyle { get; set; } = IconStylePreference.Colour;

    /// <summary>
    /// Window background: the theme's (Mica on Windows 11) or always solid. Read once at start (the theme does not
    /// follow a later change). A value this version does not know reads as the theme's and leaves the rest of the
    /// file alone.
    /// </summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(TolerantEnumJsonConverter<WindowBackgroundPreference>))]
    public WindowBackgroundPreference WindowBackground { get; set; } = WindowBackgroundPreference.Theme;

    /// <summary>
    /// Motion of the interface: follow Windows, always on or always off. Applied at once. A value this version does
    /// not know reads as "follow Windows" and leaves the rest of the file alone.
    /// </summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(TolerantEnumJsonConverter<MotionPreference>))]
    public MotionPreference Motion { get; set; } = MotionPreference.FollowWindows;

    /// <summary>
    /// What the program does when it starts (N1): the Connect window, or the first window connects at once with the last
    /// connection when it uses the Windows account. A value this version does not know reads as the Connect window.
    /// </summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(TolerantEnumJsonConverter<StartupChoice>))]
    public StartupChoice Startup { get; set; } = StartupChoice.ShowConnectWindow;

    /// <summary>How long the notices in the corner of a window stay (N2).</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(TolerantEnumJsonConverter<NotificationDurationChoice>))]
    public NotificationDurationChoice NotificationDuration { get; set; } = NotificationDurationChoice.Normal;

    /// <summary>The time limits of the next connection to a domain controller (N3, N4).</summary>
    public ConnectionTimeSettings Connection { get; set; } = new();

    /// <summary>What the first tab shows after connecting (N7): the domain, the last container of that domain or a pinned one.</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(TolerantEnumJsonConverter<StartLocationChoice>))]
    public StartLocationChoice StartLocation { get; set; } = StartLocationChoice.Domain;

    /// <summary>The pinned container of <see cref="StartLocationChoice.Pinned"/> (a DN, like the recent containers), else null.</summary>
    public string? StartPinnedDn { get; set; }

    public List<ConnectionProfile> ConnectionProfiles { get; set; } = [];

    /// <summary>Profile preselected in the connect window.</summary>
    public string? LastProfileName { get; set; }

    /// <summary>Operator defined views, in the order shown in the navigation tree.</summary>
    public List<SavedView> SavedViews { get; set; } = [];

    /// <summary>
    /// The folders of the tree node <em>Saved queries</em> (names and ids only; the queries in them are saved views, see
    /// <see cref="SavedView.QueryFolderId"/>).
    /// </summary>
    public List<SavedQueryFolder> QueryFolders { get; set; } = [];

    public List<PinnedContainer> PinnedContainers { get; set; } = [];

    /// <summary>Column layout key (see <see cref="Lists.ListLocation.ColumnLayoutKey"/>) -> visible columns in order.</summary>
    public Dictionary<string, List<ColumnLayoutEntry>> ColumnLayouts { get; set; } = new(StringComparer.Ordinal);

    /// <summary>ADUC "View > Advanced Features" (shows showInAdvancedViewOnly objects such as System, LostAndFound).</summary>
    public bool ShowAdvancedFeatures { get; set; }

    public bool ShowDetailsPane { get; set; } = true;

    /// <summary>Subscribe to directory change notifications for the open container and refresh changed rows.</summary>
    public bool LiveUpdates { get; set; } = true;

    /// <summary>LDAP paged results page size (AD MaxPageSize defaults to 1000).</summary>
    public int PageSize { get; set; } = 500;

    public int BatchMaxParallelism { get; set; } = 4;

    /// <summary>Above this number of objects simple actions open the batch preview and need a typed confirmation.</summary>
    public int ConfirmationThreshold { get; set; } = 25;

    /// <summary>"Inactive N days" quick filters and views.</summary>
    public int InactiveDays { get; set; } = 90;

    /// <summary>"Expiring within N days" quick filter and built-in view (N5); the account review keeps its own number.</summary>
    public int ExpiringDays { get; set; } = 30;

    /// <summary>The row of quick filters above object lists, in every window (N6).</summary>
    public bool ShowFilterChips { get; set; } = true;

    /// <summary>The character between the columns of exported CSV files (N8).</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(TolerantEnumJsonConverter<CsvSeparatorChoice>))]
    public CsvSeparatorChoice CsvSeparator { get; set; } = CsvSeparatorChoice.Automatic;

    /// <summary>The encoding of exported CSV files (N9).</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(TolerantEnumJsonConverter<CsvEncodingChoice>))]
    public CsvEncodingChoice CsvEncoding { get; set; } = CsvEncodingChoice.Utf8Bom;

    /// <summary>Between copied e-mail addresses (N10).</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(TolerantEnumJsonConverter<MailSeparatorChoice>))]
    public MailSeparatorChoice MailSeparator { get; set; } = MailSeparatorChoice.Semicolon;

    /// <summary>Most recently opened containers (DNs only), newest first.</summary>
    public List<string> RecentContainers { get; set; } = [];

    /// <summary>The Watchdog tab: service address, last sub-tab and named filters (never watchdog data).</summary>
    public WatchdogClientSettings Watchdog { get; set; } = new();

    /// <summary>The account review: N-day parameters, enabled checks, scope and named check sets (never results).</summary>
    public AccountReviewSettings AccountReview { get; set; } = new();

    /// <summary>Computers (K1): review parameters, placement rules, catalogue overrides, remote options (never computer names or results).</summary>
    public ComputerSettings Computers { get; set; } = new();

    /// <summary>The inactive accounts wizard: the quarantine OU (portable DN), the note and the days (never accounts).</summary>
    public InactiveAccountsSettings InactiveAccounts { get; set; } = new();

    /// <summary>Messages to users (U1): sender, limits, SMTP connection without a password, operator templates (never messages).</summary>
    public UserMessageSettings UserMessages { get; set; } = new();

    /// <summary>
    /// Saved filters of the filter builder (README U4): names, conditions and raw LDAP filters - the same kind of text as
    /// saved views, never directory content.
    /// </summary>
    public List<Filters.SavedFilter> SavedFilters { get; set; } = [];

    /// <summary>The comparison of objects between connections: the match rule per object kind and the switches (never values).</summary>
    public ComparisonSettings Comparison { get; set; } = new();

    /// <summary>Group Policy (K2): tree visibility and backup defaults (a folder path, never GPO data).</summary>
    public GroupPolicySettings GroupPolicy { get; set; } = new();

    /// <summary>
    /// Korespondencja (U5): options, operator templates, the last draft, field definitions and mailbox options (names,
    /// LDAP filters and portable DNs) - never recipients or directory values.
    /// </summary>
    public CorrespondenceSettings Correspondence { get; set; } = new();

    /// <summary>Dzienniki zdarzeń (track E): the saved queries – the builder as typed and the computers, never values read from a log.</summary>
    public EventLogSettings EventLogs { get; set; } = new();

    /// <summary>Usługi kluczy publicznych (P1): tree visibility and the certificate expiry thresholds (never PKI data).</summary>
    public PkiSettings Pki { get; set; } = new();

    /// <summary>Zakładanie wielu kont (F3): the naming profiles – patterns, options, header names and portable DNs, never directory or sheet values.</summary>
    public BulkCreateSettings BulkCreate { get; set; } = new();

    /// <summary>Przypisywanie kart (phase 3, docs/dev/phase3-card-assignment.md D16): the attribute, the formats and a timing - never a scanned card.</summary>
    public CardAssignmentSettings CardAssignment { get; set; } = new();

    /// <summary>Value extraction (phase 4): the saved recipes – names, portable DNs and attribute names, never a value.</summary>
    public ExtractionSettings Extraction { get; set; } = new();

    /// <summary>Puts <paramref name="distinguishedName"/> first in <see cref="RecentContainers"/> (deduplicated, max <see cref="MaxRecentContainers"/>).</summary>
    public void AddRecentContainer(string distinguishedName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(distinguishedName);
        RecentContainers.RemoveAll(d => DistinguishedName.AreEqual(d, distinguishedName));
        RecentContainers.Insert(0, distinguishedName);
        if (RecentContainers.Count > MaxRecentContainers)
        {
            RecentContainers.RemoveRange(MaxRecentContainers, RecentContainers.Count - MaxRecentContainers);
        }
    }

    /// <summary>Repairs values that may come from a hand-edited or older settings file.</summary>
    public void Normalize()
    {
        Language = Language is "pl" or "en" ? Language : string.Empty;
        ConnectionProfiles ??= [];
        SavedViews ??= [];
        PinnedContainers ??= [];
        ColumnLayouts ??= new(StringComparer.Ordinal);
        RecentContainers ??= [];
        Watchdog ??= new();
        Watchdog.Normalize();
        AccountReview ??= new();
        AccountReview.Normalize();
        Computers ??= new();
        Computers.Normalize();
        InactiveAccounts ??= new();
        InactiveAccounts.Normalize();
        UserMessages ??= new();
        UserMessages.Normalize();
        SavedFilters = [.. (SavedFilters ?? []).Select(Filters.FilterLibrary.Normalize).OfType<Filters.SavedFilter>()
            .DistinctBy(f => f.Id, StringComparer.Ordinal).Take(Filters.FilterLibrary.MaxFilters)];
        SavedViews.RemoveAll(v => v is null);
        for (var i = 0; i < SavedViews.Count; i++)
        {
            if (SavedViews[i].SavedFilters is null)
            {
                SavedViews[i] = SavedViews[i] with { SavedFilters = [] };
            }
        }

        Comparison ??= new();
        Comparison.Normalize();
        GroupPolicy ??= new();
        GroupPolicy.Normalize();
        Correspondence ??= new();
        Correspondence.Normalize();
        EventLogs ??= new();
        EventLogs.Normalize();
        Pki ??= new();
        Pki.Normalize();
        BulkCreate ??= new();
        BulkCreate.Normalize();
        CardAssignment ??= new();
        CardAssignment.Normalize();
        Extraction ??= new();
        Extraction.Normalize();
        ConnectionProfiles.RemoveAll(p => p is null || string.IsNullOrWhiteSpace(p.Name));
        SavedViews.RemoveAll(v => v is null || string.IsNullOrWhiteSpace(v.Id));
        PinnedContainers.RemoveAll(p => p is null || string.IsNullOrWhiteSpace(p.DistinguishedName));
        NormalizeQueryFolders();
        RecentContainers.RemoveAll(string.IsNullOrWhiteSpace);
        if (RecentContainers.Count > MaxRecentContainers)
        {
            RecentContainers.RemoveRange(MaxRecentContainers, RecentContainers.Count - MaxRecentContainers);
        }

        PageSize = Math.Clamp(PageSize, 50, 5000);
        BatchMaxParallelism = Math.Clamp(BatchMaxParallelism, 1, 16);
        ConfirmationThreshold = Math.Clamp(ConfirmationThreshold, 1, 100_000);
        InactiveDays = Math.Clamp(InactiveDays, 1, 3650);
        ExpiringDays = Math.Clamp(ExpiringDays, MinExpiringDays, MaxExpiringDays);
        Connection ??= new();
        Connection.Normalize();
        Startup = Enum.IsDefined(Startup) ? Startup : StartupChoice.ShowConnectWindow;
        NotificationDuration = Enum.IsDefined(NotificationDuration) ? NotificationDuration : NotificationDurationChoice.Normal;
        CsvSeparator = Enum.IsDefined(CsvSeparator) ? CsvSeparator : CsvSeparatorChoice.Automatic;
        CsvEncoding = Enum.IsDefined(CsvEncoding) ? CsvEncoding : CsvEncodingChoice.Utf8Bom;
        MailSeparator = Enum.IsDefined(MailSeparator) ? MailSeparator : MailSeparatorChoice.Semicolon;

        // A pinned start location needs its container (a DN that parses); any other location keeps no DN.
        var pinnedDn = StartPinnedDn?.Trim();
        StartLocation = Enum.IsDefined(StartLocation) ? StartLocation : StartLocationChoice.Domain;
        StartPinnedDn = StartLocation == StartLocationChoice.Pinned && DistinguishedName.TryParse(pinnedDn, out var parsed) && !parsed.IsRoot ? pinnedDn : null;
        if (StartLocation == StartLocationChoice.Pinned && StartPinnedDn is null)
        {
            StartLocation = StartLocationChoice.Domain;
        }
    }

    /// <summary>
    /// Keeps the folder tree of saved queries usable (<see cref="SavedQueryFolders.Repair"/>: nothing is deleted) and points
    /// every view at a folder that exists: an empty folder id means <em>Views</em>, an unknown one the root of <em>Saved queries</em>.
    /// </summary>
    private void NormalizeQueryFolders()
    {
        QueryFolders = [.. SavedQueryFolders.Repair(QueryFolders)];
        var known = QueryFolders.Select(f => f.Id).ToHashSet(StringComparer.Ordinal);
        for (var i = 0; i < SavedViews.Count; i++)
        {
            var folder = SavedViews[i].QueryFolderId;
            if (folder is null)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(folder))
            {
                SavedViews[i] = SavedViews[i] with { QueryFolderId = null };
            }
            else if (folder != SavedQueryFolders.RootId && !known.Contains(folder))
            {
                SavedViews[i] = SavedViews[i] with { QueryFolderId = SavedQueryFolders.RootId };
            }
        }
    }
}

/// <summary>A saved connection (never contains a password).</summary>
public sealed record ConnectionProfile
{
    public string Name { get; init; } = string.Empty;

    public string? Domain { get; init; }

    /// <summary>Specific DC or null/empty for automatic location.</summary>
    public string? Server { get; init; }

    public int? Port { get; init; }

    public AuthenticationMode Authentication { get; init; } = AuthenticationMode.CurrentUser;

    public TransportSecurity Security { get; init; } = TransportSecurity.SignAndSeal;

    /// <summary>User name for explicit credentials (DOMAIN\user or UPN). The password is never saved.</summary>
    public string? UserName { get; init; }

    /// <summary>The colour of windows connected with this profile (strip, badge); null = automatic from the domain name.</summary>
    public Connections.ConnectionColor? Color { get; init; }
}

/// <summary>A container pinned to the "Views" section of the navigation tree.</summary>
public sealed record PinnedContainer(string DistinguishedName, string Name);

/// <summary>A visible column and its width (device independent pixels; 0 = automatic).</summary>
public sealed record ColumnLayoutEntry(string Attribute, double Width);
