using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using AdMng.Core.Ldap;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Settings.Catalog;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Settings;

/// <summary>
/// The draft of the settings window (design note docs/dev/v5-settings.md D6, D9, D10): the draft is the base settings plus
/// the window's own fields plus every section's <c>Apply</c>, recomputed after each edit; the unsaved changes are the
/// catalog's descriptors where it differs from what the window opened with. A reset changes only the draft: it becomes the
/// new base and every field and section reloads in place.
/// </summary>
public sealed partial class SettingsViewModel
{
    /// <summary>What the window's own properties raise that is no field of a setting (no recount for them).</summary>
    private static readonly HashSet<string> NotDraftProperties = new(StringComparer.Ordinal)
    {
        nameof(UnsavedCount), nameof(UnsavedText), nameof(HasUnsavedChanges), nameof(Error), nameof(ErrorCategoryId), nameof(ErrorCardId),
        nameof(SelectedCategoryId), nameof(ShownPageId), nameof(SearchText), nameof(IsSearching), nameof(Results), nameof(ResultsText),
        nameof(NoResultsText), nameof(HighlightedCardId), nameof(IncludeConfigurationInReset), nameof(WindowTitle), nameof(SessionEndedMessage),
        nameof(IsSessionEnded), nameof(HasPinnedCertificate), nameof(PinnedCertificateText), nameof(ColumnLayoutsCount), nameof(RecentContainersCount),
        nameof(ConnectsAtStart), nameof(SavedConnectionsCount), nameof(WatchdogServiceUrl),
        nameof(ExportMailSender), nameof(ExportConnections), nameof(ExportBlockedText), nameof(SettingsFolder),
    };

    /// <summary>The settings the fields were loaded from: the stored settings at open, then the result of a reset.</summary>
    private AppSettings _base;

    /// <summary>What the window opened with, as its fields hand it back (after Save: what was saved).</summary>
    private AppSettings _original;

    /// <summary>The value of each descriptor in <see cref="_original"/> (its JSON): a recount serializes the draft only.</summary>
    private Dictionary<SettingDescriptor, string> _originalJson = [];

    private bool _ready;
    private bool _loading;
    private bool _recounting;

    /// <summary>
    /// The categories of the list, in their order (E-mail messages only with a messages host, D3); the item of a category
    /// carries its unsaved count and its error mark.
    /// </summary>
    public IReadOnlyList<SettingsCategoryItem> Categories { get; }

    /// <summary>The state of each card that holds a value (by id): the <em>Custom</em> mark, the unsaved change, the restore.</summary>
    public IReadOnlyDictionary<string, SettingsCardItem> Cards { get; }

    /// <summary>Values that differ from what was saved (the footer, D6).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnsavedText), nameof(HasUnsavedChanges))]
    public partial int UnsavedCount { get; private set; }

    public bool HasUnsavedChanges => UnsavedCount > 0;

    /// <summary><em>Unsaved changes: 2</em>, or null at 0 (the footer hides it).</summary>
    public string? UnsavedText => UnsavedCount > 0 ? Localizer.Format(L.Settings.Unsaved.Count, UnsavedCount) : null;

    /// <summary>
    /// The box of <em>Restore all defaults</em>: also the configuration - sender and SMTP server, card attribute and formats,
    /// WinRM, placement rules (D9). Unticked by default.
    /// </summary>
    [ObservableProperty]
    public partial bool IncludeConfigurationInReset { get; set; }

    /// <summary>
    /// The card's <em>Restore the default</em> (D9): the default of one preference or configuration value goes into the draft.
    /// Never on saved items, remembered state, trust or the Watchdog address.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRestoreDefault))]
    private void RestoreDefault(string? id)
    {
        if (CanRestoreDefault(id))
        {
            Reset([SettingsCatalog.Descriptor(id!)]);
        }
    }

    private bool CanRestoreDefault(string? id) =>
        CanReset() && id is not null && Cards.TryGetValue(id, out var card) && card.Descriptor.CanRestoreOnCard;

    /// <summary><em>Restore defaults in this category</em>: the category's preferences only (D9).</summary>
    [RelayCommand(CanExecute = nameof(CanResetCategory))]
    private void ResetCategory(string? categoryId)
    {
        if (CanResetCategory(categoryId))
        {
            Reset(Cards.Values.Select(c => c.Descriptor).Where(d => d.CategoryId == categoryId && d.Kind == SettingKind.Preference));
        }
    }

    private bool CanResetCategory(string? categoryId) => CanReset() && Categories.Any(c => c.Id == categoryId);

    /// <summary>
    /// A reset reloads every section from the draft, which carries only what a section's fields can hand to it: a port that
    /// cannot be read becomes no port, a domain that is not one is left out, a number out of range is clamped. So while a
    /// section holds such a value (its error is in the note, whose <em>Show</em> leads to it), every reset waits - it would
    /// change that value too, in a category the reset is not about. The window's own numbers and texts travel through the
    /// draft as they are typed, so a value of theirs that is not valid stops nothing (its card's restore mends it).
    /// </summary>
    private bool CanReset() => Messages?.Error is null && Computers.Error is null && Pki.Error is null;

    /// <summary>
    /// <em>Restore all defaults…</em>: asks first (Enter and Esc decline), then puts the preferences - and, with the box
    /// ticked, the configuration - back into the draft. Saved items, remembered state, trust and the Watchdog address are kept;
    /// Save writes it, Cancel drops it.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanReset))]
    private async Task ResetAllAsync()
    {
        if (!CanReset())
        {
            return;
        }

        var withConfiguration = IncludeConfigurationInReset;
        var question = Localizer[withConfiguration ? L.Settings.Reset.AllWithConfiguration : L.Settings.Reset.AllPreferences];
        if (!await Services.Dialogs.ConfirmAsync(Localizer[L.Settings.Reset.AllTitle], question, destructive: true).ConfigureAwait(true))
        {
            return;
        }

        Reset(Cards.Values.Select(c => c.Descriptor)
            .Where(d => d.Kind == SettingKind.Preference || (withConfiguration && d.Kind == SettingKind.Configuration)));
    }

    /// <summary>The window's own question (D10): unsaved changes are discarded only when the operator says so.</summary>
    protected override async Task<bool> CanCloseCoreAsync() =>
        UnsavedCount == 0
        || await Services.Dialogs.ConfirmAsync(WindowTitle, Localizer.Format(L.Settings.Unsaved.Discard, UnsavedCount), destructive: true).ConfigureAwait(true);

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is { } name && !NotDraftProperties.Contains(name))
        {
            Recount();
        }
    }

    /// <summary>The draft with the given values put back to their defaults becomes the base; the fields and sections reload.</summary>
    private void Reset(IEnumerable<SettingDescriptor> descriptors)
    {
        var draft = Collect();
        SettingsDraft.Reset(draft, descriptors);
        Load(draft);
    }

    /// <summary>Reloads every field and section from <paramref name="draft"/> in place (sections are never replaced, D10).</summary>
    private void Load(AppSettings draft)
    {
        _base = draft;
        _loading = true;
        try
        {
            LoadOwnFields(draft);
            Messages?.Load(draft);
            Computers.Load(draft);
            Pki.Load(draft);
            CardSettings.Load(draft);
        }
        finally
        {
            _loading = false;
        }

        Recount();
    }

    [MemberNotNull(
        nameof(Language), nameof(Startup), nameof(NotificationDuration), nameof(Theme), nameof(IconStyle), nameof(WindowBackground), nameof(Motion),
        nameof(StartLocation), nameof(CsvSeparator), nameof(CsvEncoding), nameof(MailSeparator), nameof(DownloadsPattern), nameof(BackupCommentTemplate))]
    private void LoadOwnFields(AppSettings s)
    {
        Language = Languages.FirstOrDefault(l => l.Value == s.Language) ?? Languages[0];
        Startup = Choose(StartupChoices, s.Startup);
        NotificationDuration = Choose(NotificationDurations, s.NotificationDuration);
        Theme = Choose(Themes, s.Theme);
        IconStyle = Choose(IconStyles, s.IconStyle);
        WindowBackground = Choose(WindowBackgrounds, s.WindowBackground);
        Motion = Choose(MotionChoices, s.Motion);

        SavedConnectionsCount = s.ConnectionProfiles.Count;
        StartLocation = SelectStartLocation(new StartLocationValue(s.StartLocation, s.StartPinnedDn));
        RequestTimeoutSeconds = s.Connection.RequestTimeoutSeconds;
        ConnectTimeoutSeconds = s.Connection.ConnectTimeoutSeconds;

        PageSize = s.PageSize;
        InactiveDays = s.InactiveDays;
        ExpiringDays = s.ExpiringDays;
        LiveUpdates = s.LiveUpdates;
        ShowFilterChips = s.ShowFilterChips;
        ShowDetailsPane = s.ShowDetailsPane;
        ShowAdvancedFeatures = s.ShowAdvancedFeatures;
        IsColumnLayoutsCleared = false;
        IsRecentContainersCleared = false;
        OnPropertyChanged(nameof(ColumnLayoutsCount));
        OnPropertyChanged(nameof(RecentContainersCount));
        ClearColumnLayoutsCommand.NotifyCanExecuteChanged();
        ClearRecentContainersCommand.NotifyCanExecuteChanged();
        CsvSeparator = Choose(CsvSeparators, s.CsvSeparator);
        CsvEncoding = Choose(CsvEncodings, s.CsvEncoding);
        MailSeparator = Choose(MailSeparators, s.MailSeparator);

        ConfirmationThreshold = s.ConfirmationThreshold;
        BatchMaxParallelism = s.BatchMaxParallelism;

        CorrespondenceConfirmationThreshold = s.Correspondence.ConfirmationThreshold;
        JournalRetentionDays = s.Correspondence.JournalRetentionDays;
        DownloadsPattern = s.Correspondence.DownloadsPattern;

        GroupPolicyShowInTree = s.GroupPolicy.ShowInTree;
        BackupBeforeDelete = s.GroupPolicy.BackupBeforeDelete;
        BackupCommentTemplate = s.GroupPolicy.BackupCommentTemplate ?? string.Empty;

        WatchdogServiceUrl = s.Watchdog.ServiceUrl;
        PinnedCertificate = s.Watchdog.PinnedCertificateSha256;
        IsPinRemoved = false;
    }

    /// <summary>The draft: the base, the window's own fields and every section's values.</summary>
    private AppSettings Collect()
    {
        var d = SettingsDraft.Clone(_base);
        d.Language = Language.Value;
        d.Startup = Startup.Value;
        d.NotificationDuration = NotificationDuration.Value;
        d.Theme = Theme.Value;
        d.IconStyle = IconStyle.Value;
        d.WindowBackground = WindowBackground.Value;
        d.Motion = Motion.Value;

        d.StartLocation = StartLocation.Value.Location;
        d.StartPinnedDn = StartLocation.Value.Dn;
        d.Connection.RequestTimeoutSeconds = RequestTimeoutSeconds;
        d.Connection.ConnectTimeoutSeconds = ConnectTimeoutSeconds;

        d.PageSize = PageSize;
        d.InactiveDays = InactiveDays;
        d.ExpiringDays = ExpiringDays;
        d.LiveUpdates = LiveUpdates;
        d.ShowFilterChips = ShowFilterChips;
        d.ShowDetailsPane = ShowDetailsPane;
        d.ShowAdvancedFeatures = ShowAdvancedFeatures;
        if (IsColumnLayoutsCleared)
        {
            d.ColumnLayouts = new(StringComparer.Ordinal);
        }

        if (IsRecentContainersCleared)
        {
            d.RecentContainers = [];
        }

        d.CsvSeparator = CsvSeparator.Value;
        d.CsvEncoding = CsvEncoding.Value;
        d.MailSeparator = MailSeparator.Value;

        d.ConfirmationThreshold = ConfirmationThreshold;
        d.BatchMaxParallelism = BatchMaxParallelism;

        d.Correspondence.ConfirmationThreshold = CorrespondenceConfirmationThreshold;
        d.Correspondence.JournalRetentionDays = JournalRetentionDays;
        d.Correspondence.DownloadsPattern = string.IsNullOrWhiteSpace(DownloadsPattern) ? CorrespondenceSettings.DefaultDownloadsPattern : DownloadsPattern.Trim();

        d.GroupPolicy.ShowInTree = GroupPolicyShowInTree;
        d.GroupPolicy.BackupBeforeDelete = BackupBeforeDelete;
        d.GroupPolicy.BackupCommentTemplate = string.IsNullOrWhiteSpace(BackupCommentTemplate) ? null : BackupCommentTemplate;

        if (IsPinRemoved)
        {
            d.Watchdog.PinnedCertificateSha256 = null;
        }

        Messages?.Apply(d);
        Computers.Apply(d);
        Pki.Apply(d);
        CardSettings.Apply(d);
        return d;
    }

    /// <summary>Counts the unsaved changes (window and categories), updates the cards' marks and the error marks.</summary>
    private void Recount()
    {
        if (!_ready || _loading || _recounting)
        {
            return;
        }

        _recounting = true;
        try
        {
            // One serialization per value of the draft; the original's and the defaults' are kept (rule 6: every keystroke
            // comes here).
            var draft = Collect();
            var draftJson = SettingsCatalog.Descriptors.ToDictionary(d => d, d => d.ValueJson(draft));
            var differences = SettingsCatalog.Descriptors.Where(d => !string.Equals(draftJson[d], _originalJson[d], StringComparison.Ordinal)).ToList();
            UnsavedCount = differences.Count;
            var errors = InvalidValues().ToList();
            foreach (var category in Categories)
            {
                category.UnsavedCount = differences.Count(d => d.CategoryId == category.Id);
                category.HasError = errors.Any(e => e.Category == category.Id);
            }

            foreach (var card in Cards.Values)
            {
                card.Update(draft, draftJson[card.Descriptor], _originalJson[card.Descriptor]);
                card.Description = CardDescription(card.Id);
            }

            ErrorCategoryId = errors.Count > 0 ? errors[0].Category : null;
            ErrorCardId = errors.Count > 0 ? errors[0].CardId : null;
            OnPropertyChanged(nameof(Error));
            SaveCommand.NotifyCanExecuteChanged();
            RestoreDefaultCommand.NotifyCanExecuteChanged();
            ResetCategoryCommand.NotifyCanExecuteChanged();
            ResetAllCommand.NotifyCanExecuteChanged();

            // Import… waits like the resets (CanReset); a WPF button asks again only when told.
            ImportCommand.NotifyCanExecuteChanged();
        }
        finally
        {
            _recounting = false;
        }
    }

    /// <summary>A section changed: its error is the window's, and the draft is counted again.</summary>
    private void OnSectionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Error))
        {
            OnPropertyChanged(nameof(Error));
            SaveCommand.NotifyCanExecuteChanged();
        }

        Recount();
    }

    /// <summary>What the window compares the draft with: what it opened with, or what was saved.</summary>
    private void SetOriginal(AppSettings original)
    {
        _original = original;
        _originalJson = SettingsCatalog.Descriptors.ToDictionary(d => d, d => d.ValueJson(original));
    }

    /// <summary>The window shows the category: E-mail messages only with a messages host.</summary>
    private bool IsShown(SettingCategory category) => category.Id != MessagesCategory || Messages is not null;

    private static Option<T> Choose<T>(IReadOnlyList<Option<T>> options, T value)
        where T : struct, Enum =>
        options.FirstOrDefault(o => EqualityComparer<T>.Default.Equals(o.Value, value)) ?? options[0];

    /// <summary>The domain, the last container of that domain, then the pinned containers (rule 1: DNs and names only).</summary>
    private IEnumerable<Option<StartLocationValue>> StartLocationOptions(AppSettings settings)
    {
        yield return new(new StartLocationValue(StartLocationChoice.Domain, null), Localizer[DisplayNames.StartLocationKey(StartLocationChoice.Domain)]);
        yield return new(new StartLocationValue(StartLocationChoice.LastContainer, null), Localizer[DisplayNames.StartLocationKey(StartLocationChoice.LastContainer)]);
        foreach (var pinned in settings.PinnedContainers)
        {
            yield return PinnedOption(pinned.DistinguishedName, pinned.Name);
        }
    }

    private Option<StartLocationValue> PinnedOption(string dn, string name) =>
        new(new StartLocationValue(StartLocationChoice.Pinned, dn), Localizer.Format(L.Settings.StartLocationPinnedItem, name));

    /// <summary>
    /// The entry of a stored start location. A pinned container is matched as a DN (rule 3) and keeps its stored spelling; one
    /// that is no longer pinned gets an entry of its own, so opening and saving never changes it.
    /// </summary>
    private Option<StartLocationValue> SelectStartLocation(StartLocationValue value)
    {
        if (value.Location != StartLocationChoice.Pinned || value.Dn is null)
        {
            return StartLocations.First(o => o.Value.Location == value.Location);
        }

        var index = StartLocations.ToList().FindIndex(o => o.Value.Dn is { } dn && DistinguishedName.AreEqual(dn, value.Dn));
        if (index >= 0 && string.Equals(StartLocations[index].Value.Dn, value.Dn, StringComparison.Ordinal))
        {
            return StartLocations[index];
        }

        var entry = new Option<StartLocationValue>(value, index >= 0 ? StartLocations[index].Text : Localizer.Format(L.Settings.StartLocationPinnedItem, value.Dn));
        if (index >= 0)
        {
            StartLocations[index] = entry;
        }
        else
        {
            StartLocations.Add(entry);
        }

        return entry;
    }
}
