using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings.Catalog;
using AdMng.Presentation.Watchdog;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Settings;

/// <summary>
/// The settings window (design note docs/dev/v5-settings.md): eleven categories of cards, a search, a mark on what differs
/// from the default, restoring defaults that never wipes the configuration, and a draft - every change waits for Save,
/// Cancel drops it, and closing with unsaved changes asks. Save writes only the values that changed (D10), applies the
/// language and the theme, and closes; a removed Watchdog pin counts from the next connection to the service.
/// </summary>
/// <remarks>
/// <para>The settings are shared by every connection window. "Advanced Features" is only stored: the shell of every window
/// reacts to the settings change and reloads its tree and container tabs.</para>
/// <para>The window has one status line (<see cref="Status"/>; track V, stage V2b, design note docs/dev/v-interface-renewal.md
/// "V2b-2 as built"). The window itself has nothing to say - Save closes it - so the line shows what the category in front
/// says: <em>E-mail messages</em> has the connection test, the test message and the read of the Outlook accounts as its
/// operations (<see cref="SelectedCategoryId"/>). Why Save is not possible (<see cref="Error"/>) is computed from the
/// fields for as long as they are shown: a note, not a status.</para>
/// <para>The sections (<see cref="Messages"/>, <see cref="Computers"/>, <see cref="Pki"/>, <see cref="CardSettings"/>) are created once from the draft and
/// reloaded in place by a reset (their <c>Load</c>), so their status, the SMTP password box and a running test keep their
/// holders.</para>
/// </remarks>
public sealed partial class SettingsViewModel : WindowViewModelBase, IHasPageStatus, IHasPageStatusParts
{
    /// <summary>The id of <em>General</em>, where the window opens.</summary>
    public const string GeneralCategory = SettingsCatalog.GeneralCategory;

    /// <summary>The id of <em>E-mail messages</em> (<see cref="SelectedCategoryId"/>): its status is in front while it is shown.</summary>
    public const string MessagesCategory = SettingsCatalog.MessagesCategory;

    /// <summary>The page of the search results (<see cref="ShownPageId"/> while the search box has text).</summary>
    public const string SearchPage = "search";

    public const int MinPageSize = 50;
    public const int MaxPageSize = 5000;
    public const int MinParallelism = 1;
    public const int MaxParallelism = 16;
    public const int MinThreshold = 1;
    public const int MaxThreshold = 100_000;
    public const int MinInactiveDays = 1;
    public const int MaxInactiveDays = 3650;

    private readonly IThemeService _theme;
    private readonly CertificateFeatures _features;
    private readonly IReadOnlyList<SettingCard> _cardList;
    private readonly IReadOnlyList<SettingDescriptor> _descriptors;

    /// <param name="services">The services of the connection window that opens the settings.</param>
    /// <param name="theme">Applies the theme after Save.</param>
    /// <param name="userMessages">The messages to users, or null: the category <em>E-mail messages</em> is hidden.</param>
    /// <param name="categoryId">The category the window opens on (the palette's <c>settings.&lt;id&gt;</c>, D8); null or one the window does not show: <em>General</em>.</param>
    /// <param name="paths">The folder of the settings (<em>Settings folder</em>, D13), or null.</param>
    /// <param name="folders">Opens that folder, or null (no <em>Open folder</em>).</param>
    /// <param name="certificates">What the program offers of the certificates stage (its cards; null: the default).</param>
    public SettingsViewModel(
        DialogServices services,
        IThemeService theme,
        UserMessages.UserMessageServices? userMessages = null,
        string? categoryId = null,
        IAppPaths? paths = null,
        IFolderLauncher? folders = null,
        CertificateFeatures? certificates = null)
        : base(services)
    {
        _theme = theme ?? throw new ArgumentNullException(nameof(theme));
        _features = certificates ?? CertificateFeatures.Default;
        _cardList = SettingsCatalog.CardsOf(_features);
        _descriptors = SettingsCatalog.DescriptorsOf(_features);
        _paths = paths;
        _folders = folders;
        Status = new PageStatusHolder(Localizer, services.Dispatcher, services.Lists.StatusLog);

        // The draft starts as a copy of the stored settings: the sections read it, never the store (D10).
        _base = SettingsDraft.Clone(services.Settings.Current);
        _original = _base;
        if (userMessages is not null)
        {
            Messages = new UserMessages.UserMessageSettingsViewModel(services, userMessages, _base);
            Messages.PropertyChanged += OnSectionChanged;
        }

        // Computers (K1): the "Komputery" category.
        Computers = new AdMng.Presentation.Computers.ComputerSettingsViewModel(services, _base);
        Computers.PropertyChanged += OnSectionChanged;

        // Certificates (P1): the "Certyfikaty" section of "Group Policy and certificates".
        Pki = new AdMng.Presentation.Pki.PkiSettingsViewModel(services, _base, _features);
        Pki.PropertyChanged += OnSectionChanged;

        // Cards (D14): the card attribute and Also look in on the window's schema, the summary of the reader's format.
        CardSettings = new CardSettingsSummaryViewModel(services, _base);
        CardSettings.PropertyChanged += OnSectionChanged;

        Languages =
        [
            new(string.Empty, Localizer[L.Settings.LanguageSystem]),
            new("pl", Localizer[L.Settings.LanguagePolish]),
            new("en", Localizer[L.Settings.LanguageEnglish]),
        ];
        Themes = Options<ThemePreference>(DisplayNames.ThemeKey);
        IconStyles = Options<IconStylePreference>(DisplayNames.IconStyleKey);
        WindowBackgrounds = Options<WindowBackgroundPreference>(DisplayNames.WindowBackgroundKey);
        MotionChoices = Options<MotionPreference>(DisplayNames.MotionKey);
        StartupChoices = Options<StartupChoice>(DisplayNames.StartupKey);
        NotificationDurations = Options<NotificationDurationChoice>(DisplayNames.NotificationDurationKey);
        var listSeparator = services.Regional.Culture.TextInfo.ListSeparator;
        CsvSeparators = [.. Enum.GetValues<CsvSeparatorChoice>().Select(c => new Option<CsvSeparatorChoice>(c, Localizer.Format(DisplayNames.CsvSeparatorKey(c), listSeparator)))];
        CsvEncodings = Options<CsvEncodingChoice>(DisplayNames.CsvEncodingKey);
        MailSeparators = Options<MailSeparatorChoice>(DisplayNames.MailSeparatorKey);
        StartLocations = [.. StartLocationOptions(_base)];

        var visible = SettingsCatalog.Categories.Where(IsShown).ToList();
        Categories = [.. visible.Select((c, i) => new SettingsCategoryItem(c, Localizer, i > 0 && visible[i - 1].Group != c.Group))];
        Cards = _descriptors.Where(d => IsShown(SettingsCatalog.Category(d.CategoryId)!))
            .ToDictionary(d => d.Id, d => new SettingsCardItem(d, Localizer, RestoreDefaultCommand), StringComparer.Ordinal);
        SelectedCategoryId = Categories.Any(c => c.Id == categoryId) ? categoryId! : GeneralCategory;

        LoadOwnFields(_base);

        // What the window shows of the stored settings, as its fields hand it back: unedited values are never a change, even
        // where a section writes a value in its own form (the order of rules, a normalized list).
        SetOriginal(Collect());
        _ready = true;
        Recount();
    }

    public override string WindowTitle => Localizer[L.Settings.TitleShared];

    /// <summary>
    /// The status of the window - what its one status line shows: what the category in front says (the tests of "E-mail
    /// messages"); the window has no operation of its own.
    /// </summary>
    public PageStatusHolder Status { get; }

    /// <summary>The holder of "E-mail messages", shown or not: a test message that is on its way is asked about when the window is closed.</summary>
    public IEnumerable<PageStatusHolder> StatusParts => Messages is null ? [] : [Messages.Status];

    /// <summary>The window closed: a test that still runs ends without a message.</summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Status.Front = null;
            Messages?.EndOperations();
        }

        base.Dispose(disposing);
    }

    /// <summary>Application-wide; never acts in the directory session, so it does not end with it.</summary>
    protected override bool UsesSession => false;

    // ---- 1. General --------------------------------------------------------------------------------------------------

    public IReadOnlyList<Option<string>> Languages { get; }

    [ObservableProperty]
    public partial Option<string> Language { get; set; }

    /// <summary><em>When the program starts</em> (N1): the Connect window, or connect at once with the last connection.</summary>
    public IReadOnlyList<Option<StartupChoice>> StartupChoices { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConnectsAtStart))]
    public partial Option<StartupChoice> Startup { get; set; }

    /// <summary><em>Connect at once</em> is chosen: the note about Shift and the first window is shown (D16).</summary>
    public bool ConnectsAtStart => Startup?.Value == StartupChoice.ConnectWithLastProfile;

    /// <summary><em>Notifications</em> (N2): how long the notices in the corner of a window stay.</summary>
    public IReadOnlyList<Option<NotificationDurationChoice>> NotificationDurations { get; }

    [ObservableProperty]
    public partial Option<NotificationDurationChoice> NotificationDuration { get; set; }

    public IReadOnlyList<Option<ThemePreference>> Themes { get; }

    [ObservableProperty]
    public partial Option<ThemePreference> Theme { get; set; }

    /// <summary>Icons of things: colour (default) or monochrome. Windows High Contrast always shows the monochrome ones.</summary>
    public IReadOnlyList<Option<IconStylePreference>> IconStyles { get; }

    [ObservableProperty]
    public partial Option<IconStylePreference> IconStyle { get; set; }

    /// <summary>
    /// Window background: the theme's (Mica on Windows 11, the default) or solid. The stored choice is applied when the
    /// application starts, so a change shows after a restart.
    /// </summary>
    public IReadOnlyList<Option<WindowBackgroundPreference>> WindowBackgrounds { get; }

    [ObservableProperty]
    public partial Option<WindowBackgroundPreference> WindowBackground { get; set; }

    /// <summary>
    /// Motion of the interface: follow Windows (default), on or off. Applied as soon as the settings are saved;
    /// progress indicators are never switched off.
    /// </summary>
    public IReadOnlyList<Option<MotionPreference>> MotionChoices { get; }

    [ObservableProperty]
    public partial Option<MotionPreference> Motion { get; set; }

    // ---- 2. Connections ----------------------------------------------------------------------------------------------

    /// <summary>The saved connections (counted only: they are added, changed and deleted in the Connect window).</summary>
    [ObservableProperty]
    public partial int SavedConnectionsCount { get; private set; }

    /// <summary>
    /// <em>Open after connecting</em> (N7): the domain, the last container of that domain, then one entry per pinned
    /// container (and the stored one, when it is no longer pinned).
    /// </summary>
    public System.Collections.ObjectModel.ObservableCollection<Option<StartLocationValue>> StartLocations { get; }

    [ObservableProperty]
    public partial Option<StartLocationValue> StartLocation { get; set; }

    /// <summary><em>Time limit of one request</em> (N3), seconds.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial int RequestTimeoutSeconds { get; set; }

    /// <summary><em>Time limit of connecting</em> (N4), seconds.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial int ConnectTimeoutSeconds { get; set; }

    // ---- 3. Lists and export -----------------------------------------------------------------------------------------

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial int PageSize { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial int InactiveDays { get; set; }

    /// <summary><em>Expiring within (days)</em> (N5).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial int ExpiringDays { get; set; }

    [ObservableProperty]
    public partial bool LiveUpdates { get; set; }

    /// <summary><em>Quick filter row</em> (N6).</summary>
    [ObservableProperty]
    public partial bool ShowFilterChips { get; set; }

    [ObservableProperty]
    public partial bool ShowDetailsPane { get; set; }

    [ObservableProperty]
    public partial bool ShowAdvancedFeatures { get; set; }

    /// <summary><em>Restore default columns</em> was chosen (N13): Save forgets every list's own columns.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ColumnLayoutsCount))]
    [NotifyCanExecuteChangedFor(nameof(ClearColumnLayoutsCommand))]
    public partial bool IsColumnLayoutsCleared { get; private set; }

    /// <summary>The lists with columns of their own (0 once <see cref="IsColumnLayoutsCleared"/>).</summary>
    public int ColumnLayoutsCount => IsColumnLayoutsCleared ? 0 : _base.ColumnLayouts.Count;

    /// <summary><em>Clear</em> of the recent locations was chosen (N13): Save forgets them.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RecentContainersCount))]
    [NotifyCanExecuteChangedFor(nameof(ClearRecentContainersCommand))]
    public partial bool IsRecentContainersCleared { get; private set; }

    /// <summary>The containers opened recently (0 once <see cref="IsRecentContainersCleared"/>).</summary>
    public int RecentContainersCount => IsRecentContainersCleared ? 0 : _base.RecentContainers.Count;

    /// <summary><em>CSV separator</em> (N8).</summary>
    public IReadOnlyList<Option<CsvSeparatorChoice>> CsvSeparators { get; }

    [ObservableProperty]
    public partial Option<CsvSeparatorChoice> CsvSeparator { get; set; }

    /// <summary><em>CSV encoding</em> (N9).</summary>
    public IReadOnlyList<Option<CsvEncodingChoice>> CsvEncodings { get; }

    [ObservableProperty]
    public partial Option<CsvEncodingChoice> CsvEncoding { get; set; }

    /// <summary><em>E-mail address separator</em> (N10).</summary>
    public IReadOnlyList<Option<MailSeparatorChoice>> MailSeparators { get; }

    [ObservableProperty]
    public partial Option<MailSeparatorChoice> MailSeparator { get; set; }

    // ---- 4. Changes --------------------------------------------------------------------------------------------------

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial int BatchMaxParallelism { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial int ConfirmationThreshold { get; set; }

    // ---- 5. E-mail messages, 8. Computers: the sections --------------------------------------------------------------

    /// <summary>"E-mail messages" (README U1), or null when the host registered no messages to users (the category is hidden).</summary>
    public UserMessages.UserMessageSettingsViewModel? Messages { get; }

    /// <summary>"Computers" (K1): WinRM, restart defaults, placement rules, catalogue overrides.</summary>
    public AdMng.Presentation.Computers.ComputerSettingsViewModel Computers { get; }

    // ---- 7. Cards ----------------------------------------------------------------------------------------------------

    /// <summary>"Cards" (D14): the card attribute and Also look in (the pickers of the card lookup), the summary, the switches.</summary>
    public CardSettingsSummaryViewModel CardSettings { get; }

    // ---- 6. Correspondence (Outlook) ---------------------------------------------------------------------------------

    /// <summary><em>Ask for confirmation above (messages)</em> of Correspondence (N11).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial int CorrespondenceConfirmationThreshold { get; set; }

    /// <summary><em>Keep the "already sent" journal (days)</em> (N11).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial int JournalRetentionDays { get; set; }

    /// <summary><em>File from Downloads</em> (N11): the pattern of "Load CSV from Downloads".</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string DownloadsPattern { get; set; }

    // ---- 9. Group Policy and certificates ----------------------------------------------------------------------------

    /// <summary><em>Group Policy in the tree</em> (N12; also the View menu's toggle).</summary>
    [ObservableProperty]
    public partial bool GroupPolicyShowInTree { get; set; }

    /// <summary><em>Back up before deleting</em> (N12; also the delete dialog's box).</summary>
    [ObservableProperty]
    public partial bool BackupBeforeDelete { get; set; }

    /// <summary><em>Backup comment</em> (N11): proposed for each new backup, {0} the date; empty: none.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string BackupCommentTemplate { get; set; }

    /// <summary>The "Certyfikaty" section (P1): the tree toggle and the expiry thresholds of the PKI health rows.</summary>
    public AdMng.Presentation.Pki.PkiSettingsViewModel Pki { get; }

    // ---- 10. Watchdog ------------------------------------------------------------------------------------------------

    /// <summary>The address of the Watchdog service (read-only here: changed in the Watchdog tab), or null.</summary>
    [ObservableProperty]
    public partial string? WatchdogServiceUrl { get; private set; }

    /// <summary>The pinned SHA-256 of the Watchdog service certificate (until Save removes it), or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPinnedCertificate), nameof(PinnedCertificateText))]
    [NotifyCanExecuteChangedFor(nameof(RemovePinCommand))]
    public partial string? PinnedCertificate { get; private set; }

    public bool HasPinnedCertificate => PinnedCertificate is not null;

    /// <summary>"3F2A 9C1E …" (two lines of eight groups), or "Żaden certyfikat nie jest przypięty."</summary>
    public string PinnedCertificateText => PinnedCertificate is { } pin
        ? WatchdogCertificateTrustViewModel.FormatFingerprint(pin)
        : Localizer[L.WatchdogLinux.CertificateNotPinned];

    /// <summary>"Usuń przypięcie" was chosen: Save removes the stored pin.</summary>
    [ObservableProperty]
    public partial bool IsPinRemoved { get; private set; }

    // ---- Save, Cancel ------------------------------------------------------------------------------------------------

    /// <summary>Localized reason why Save is not possible - the first value of any category that is not valid - or null.</summary>
    public string? Error => InvalidValues().Select(e => e.Message).FirstOrDefault();

    /// <summary>The category of <see cref="Error"/> (the error note's <em>Show</em> selects it), or null.</summary>
    [ObservableProperty]
    public partial string? ErrorCategoryId { get; private set; }

    /// <summary>The card of <see cref="Error"/> (the error note's <em>Show</em> opens it and focuses its field, D11), or null.</summary>
    [ObservableProperty]
    public partial string? ErrorCardId { get; private set; }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (Error is not null)
        {
            return;
        }

        // Only what changed, on the latest settings: a value another window wrote meanwhile is kept (D10). Nothing changed:
        // nothing is written.
        var draft = Collect();
        var changed = SettingsDraft.Differences(_original, draft, _descriptors);
        if (changed.Count > 0)
        {
            await Services.Settings.UpdateAsync(s => SettingsDraft.CopyValues(s, draft, changed)).ConfigureAwait(true);
        }

        SetOriginal(draft);
        _base = SettingsDraft.Clone(draft);
        Recount();

        Localizer.SetCulture(ResxLocalizer.ResolveCulture(draft.Language));
        _theme.Apply(draft.Theme);

        // Saved. The window closes like any close of the operator's: a test message that is still on its way is asked about.
        await CloseByOperatorAsync(true).ConfigureAwait(true);
    }

    private bool CanSave() => Error is null;

    [RelayCommand]
    private Task CancelAsync() => CloseByOperatorAsync(false);

    /// <summary>"Usuń przypięcie": the pin is removed on Save; the next connection asks for a confirmation again.</summary>
    [RelayCommand(CanExecute = nameof(HasPinnedCertificate))]
    private void RemovePin()
    {
        PinnedCertificate = null;
        IsPinRemoved = true;
    }

    /// <summary><em>Restore default columns</em> (N13): every list's own columns are forgotten on Save.</summary>
    [RelayCommand(CanExecute = nameof(CanClearColumnLayouts))]
    private void ClearColumnLayouts() => IsColumnLayoutsCleared = true;

    private bool CanClearColumnLayouts() => ColumnLayoutsCount > 0;

    /// <summary><em>Clear</em> of the recent locations (N13): forgotten on Save.</summary>
    [RelayCommand(CanExecute = nameof(CanClearRecentContainers))]
    private void ClearRecentContainers() => IsRecentContainersCleared = true;

    private bool CanClearRecentContainers() => RecentContainersCount > 0;

    /// <summary>
    /// The values that are not valid, in the order of the list (D11: each category marks its own): the card that shows the value
    /// (its catalog id - <em>Show</em> opens it), its category and the localized message.
    /// </summary>
    private IEnumerable<(string Category, string CardId, string Message)> InvalidValues()
    {
        var errors = new (string CardId, string? Message)[]
        {
            ("connections.requestTimeout", Range(Title("connections.requestTimeout"), RequestTimeoutSeconds,
                ConnectionTimeSettings.MinRequestTimeoutSeconds, ConnectionTimeSettings.MaxRequestTimeoutSeconds)),
            ("connections.connectTimeout", Range(Title("connections.connectTimeout"), ConnectTimeoutSeconds,
                ConnectionTimeSettings.MinConnectTimeoutSeconds, ConnectionTimeSettings.MaxConnectTimeoutSeconds)),
            ("lists.pageSize", Range(L.Settings.PageSize, PageSize, MinPageSize, MaxPageSize)),
            ("lists.inactiveDays", Range(L.Settings.InactiveDays, InactiveDays, MinInactiveDays, MaxInactiveDays)),
            ("lists.expiringDays", Range(Title("lists.expiringDays"), ExpiringDays, AppSettings.MinExpiringDays, AppSettings.MaxExpiringDays)),
            ("changes.confirmationThreshold", Range(L.Settings.ConfirmationThreshold, ConfirmationThreshold, MinThreshold, MaxThreshold)),
            ("changes.parallelism", Range(L.Settings.BatchParallelism, BatchMaxParallelism, MinParallelism, MaxParallelism)),
            Section(Messages?.Invalid),
            ("correspondence.threshold", Range(Title("correspondence.threshold"), CorrespondenceConfirmationThreshold, MinThreshold, MaxThreshold)),
            ("correspondence.journal", Range(Title("correspondence.journal"), JournalRetentionDays, 1, CorrespondenceSettings.MaxJournalRetentionDays)),
            ("correspondence.downloads", DownloadsPattern.Trim().Length > 0 && !CorrespondenceSettings.IsValidDownloadsPattern(DownloadsPattern)
                ? Localizer.Format(L.Settings.DownloadsPatternInvalid, Localizer[Title("correspondence.downloads")])
                : null),
            Section(Computers.Invalid),
            ("groupPolicy.comment", (BackupCommentTemplate ?? string.Empty).Length > GroupPolicySettings.MaxCommentLength
                ? Localizer.Format(L.Settings.TooLong, Localizer[Title("groupPolicy.comment")], GroupPolicySettings.MaxCommentLength)
                : null),
            Section(Pki.Invalid),
        };
        return errors.Where(e => e.Message is not null).Select(e => (SettingsCatalog.Card(e.CardId).CategoryId, e.CardId, e.Message!));

        static (string CardId, string? Message) Section((string CardId, string Message)? invalid) =>
            invalid is { } value ? (value.CardId, value.Message) : (string.Empty, null);
    }

    private static string Title(string cardId) => SettingsCatalog.Card(cardId).TitleKey;

    private string? Range(string labelKey, int value, int min, int max) =>
        value < min || value > max ? Localizer.Format(L.Settings.OutOfRange, Localizer[labelKey], min, max) : null;

    private Option<T>[] Options<T>(Func<T, string> key)
        where T : struct, Enum =>
        [.. Enum.GetValues<T>().Select(v => new Option<T>(v, Localizer[key(v)]))];
}
