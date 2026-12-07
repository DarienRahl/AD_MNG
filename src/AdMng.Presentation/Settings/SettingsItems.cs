using AdMng.Presentation.Localization;
using AdMng.Presentation.Settings.Catalog;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Settings;

/// <summary>
/// An item of the category list of the settings window (design note docs/dev/v5-settings.md D2, D11): the area icon, the
/// name, and the two marks that are never colour alone - a dot while the category has unsaved changes and the error glyph
/// while it holds a value that is not valid; the automation name says both.
/// </summary>
public sealed partial class SettingsCategoryItem : ObservableObject
{
    private readonly ILocalizer _localizer;

    internal SettingsCategoryItem(SettingCategory category, ILocalizer localizer, bool startsGroup)
    {
        Category = category;
        _localizer = localizer;
        StartsGroup = startsGroup;
        Title = localizer[category.TitleKey];
        Description = localizer[category.DescriptionKey];
    }

    public SettingCategory Category { get; }

    /// <summary>The id the window selects by (<c>SelectedValuePath="Id"</c>).</summary>
    public string Id => Category.Id;

    public string Title { get; }

    public string Description { get; }

    /// <summary>The area icon: <c>Icon.{IconName}</c>.</summary>
    public string IconName => Category.IconName;

    /// <summary>The resource key of the area icon (<c>Icon.Directory</c>), as the window's icon view takes it.</summary>
    public string IconKey => "Icon." + Category.IconName;

    /// <summary>The first category of its group after another group: a line above it (D3).</summary>
    public bool StartsGroup { get; }

    /// <summary>Values of the category that differ from what was saved.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnsavedChanges), nameof(AutomationName))]
    public partial int UnsavedCount { get; internal set; }

    public bool HasUnsavedChanges => UnsavedCount > 0;

    /// <summary>The category holds a value that is not valid (Save is disabled until it is corrected).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AutomationName))]
    public partial bool HasError { get; internal set; }

    /// <summary><em>Lists and export, unsaved changes: 2, has a value that is not valid</em>.</summary>
    public string AutomationName
    {
        get
        {
            var name = UnsavedCount > 0 ? _localizer.Format(L.Settings.Unsaved.CategoryName, Title, UnsavedCount) : Title;
            return HasError ? _localizer.Format(L.Settings.Unsaved.CategoryInvalid, name) : name;
        }
    }

    public override string ToString() => Id;
}

/// <summary>
/// The state of one card of the settings window (D6, D9): <em>Custom</em> on a preference that differs from its default,
/// an unsaved change, and the card's <em>Restore the default</em> with its name and tool tip.
/// </summary>
public sealed partial class SettingsCardItem : ObservableObject
{
    private readonly ILocalizer _localizer;
    private string? _valueJson;

    internal SettingsCardItem(SettingDescriptor descriptor, ILocalizer localizer, IRelayCommand<string?> restore)
    {
        Descriptor = descriptor;
        _localizer = localizer;
        Title = localizer[descriptor.TitleKey];
        Description = localizer[descriptor.DescriptionKey];
        RestoreCommand = restore;
        var value = descriptor.DisplayValue(localizer, SettingsCatalog.Defaults);
        DefaultText = value is null ? null : localizer.Format(L.Settings.Marks.DefaultValue, value);
        RestoreToolTip = value is null ? localizer[L.Settings.Marks.Restore] : localizer.Format(L.Settings.Marks.RestoreValue, value);
    }

    public SettingDescriptor Descriptor { get; }

    public string Id => Descriptor.Id;

    /// <summary>The card's title in the interface language (<em>Inactive after (days)</em>).</summary>
    public string Title { get; }

    /// <summary>
    /// The one sentence under the title as the window shows it: the counts of saved items filled in from the draft (rule 1:
    /// counted, never stored), so a <em>Clear</em> that waits for Save already counts what Save will leave.
    /// </summary>
    [ObservableProperty]
    public partial string Description { get; internal set; }

    /// <summary>
    /// The value of the draft as a short text (<em>90</em>, <em>On</em>, the card attribute, the Watchdog address) for a card that
    /// only shows it; null for no value and for a value with no short text (a list, a set of rules).
    /// </summary>
    [ObservableProperty]
    public partial string? ValueText { get; private set; }

    /// <summary>A preference that differs from its default: the <em>Custom</em> pill (never on configuration, D6).</summary>
    [ObservableProperty]
    public partial bool IsCustom { get; private set; }

    /// <summary>
    /// A configuration value that is empty in the draft (no sender, no SMTP server, no placement rules): <em>Not set</em> in
    /// secondary text instead of a pill (D6). Never on a preference, which always has its default.
    /// </summary>
    [ObservableProperty]
    public partial bool IsNotSet { get; private set; }

    /// <summary>Changed in this window and not saved yet.</summary>
    [ObservableProperty]
    public partial bool HasUnsavedChange { get; private set; }

    /// <summary>The card's restore button is shown: a preference or a configuration value that differs from its default.</summary>
    [ObservableProperty]
    public partial bool CanRestore { get; private set; }

    /// <summary><em>Default: 90</em> - the tool tip of the pill; null when the default has no short text.</summary>
    public string? DefaultText { get; }

    /// <summary><em>Restore the default (90)</em> - the tool tip of the restore button.</summary>
    public string RestoreToolTip { get; }

    /// <summary><em>Restore the default: Inactive after (days)</em> - the restore button's name for a screen reader.</summary>
    public string RestoreName => _localizer.Format(L.Settings.Marks.RestoreName, Title);

    /// <summary>The window's restore command with this card's id.</summary>
    public IRelayCommand<string?> RestoreCommand { get; }

    /// <summary>
    /// The marks from the value in the draft and in what was saved (their JSON, <see cref="SettingDescriptor.ValueJson"/>); the
    /// short text of the value is read again from <paramref name="draft"/> only when its value changed.
    /// </summary>
    internal void Update(AppSettings draft, string draftJson, string originalJson)
    {
        if (!string.Equals(draftJson, _valueJson, StringComparison.Ordinal))
        {
            _valueJson = draftJson;
            ValueText = Descriptor.DisplayValue(_localizer, draft);
        }

        var differsFromDefault = !Descriptor.IsDefaultJson(draftJson);
        IsCustom = Descriptor.Kind == SettingKind.Preference && differsFromDefault;
        IsNotSet = Descriptor.Kind == SettingKind.Configuration && IsEmpty(draftJson);
        HasUnsavedChange = !string.Equals(draftJson, originalJson, StringComparison.Ordinal);
        CanRestore = Descriptor.CanRestoreOnCard && differsFromDefault;
    }

    public override string ToString() => Id;

    /// <summary>The JSON of a value that holds nothing: null, an empty or blank text, an empty list.</summary>
    private static bool IsEmpty(string valueJson) =>
        valueJson is "null" or "[]" or "{}"
        || (valueJson.StartsWith('"') && string.IsNullOrWhiteSpace(System.Text.Json.JsonSerializer.Deserialize<string>(valueJson)));
}
