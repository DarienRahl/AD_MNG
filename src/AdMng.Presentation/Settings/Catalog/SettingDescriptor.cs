using System.Globalization;
using System.Text.Json;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.Settings.Catalog;

/// <summary>
/// A card or expander row that holds a value of <see cref="AppSettings"/> (design note docs/dev/v5-settings.md D7): its
/// paths in the settings file, its kind (D6, D9), its export group (D15), how to read and write it, and the comparison - the
/// JSON of the value with the store's options, so lists compare by content. The default is the value of a fresh, normalized
/// <see cref="AppSettings"/>: one source of truth with the property initializers.
/// </summary>
public abstract class SettingDescriptor : SettingCard
{
    private string? _defaultJson;

    private protected SettingDescriptor(
        string id, string categoryId, IReadOnlyList<string> paths, SettingKind kind, ExportGroup exportGroup, bool hasKeywords, string? sectionKey)
        : base(id, categoryId, hasKeywords, sectionKey)
    {
        Paths = paths;
        Kind = kind;
        ExportGroup = exportGroup;
    }

    /// <summary>The JSON paths of the value (<c>connection.requestTimeoutSeconds</c>); more than one for a value made of parts.</summary>
    public IReadOnlyList<string> Paths { get; }

    public SettingKind Kind { get; }

    public ExportGroup ExportGroup { get; }

    /// <summary>Shown but changed elsewhere (a count, a summary, the Watchdog address): no editor and no restore on the card.</summary>
    public bool IsReadOnly { get; internal init; }

    /// <summary>A configuration value that no reset may touch: the Watchdog address, changed only through its own check (D9, D15).</summary>
    public bool NeverReset { get; internal init; }

    /// <summary>A preference or a configuration value that a reset may put back to its default (D9).</summary>
    public bool IsResettable => Kind is SettingKind.Preference or SettingKind.Configuration && !NeverReset;

    /// <summary>The card has its own <em>Restore the default</em> button (shown while the value differs from the default).</summary>
    public bool CanRestoreOnCard => IsResettable && !IsReadOnly;

    /// <summary>The value as the settings file holds it (JSON with the store's options; <c>null</c> for no value).</summary>
    public abstract string ValueJson(AppSettings settings);

    /// <summary>Both settings hold the same value.</summary>
    public bool HasSameValue(AppSettings first, AppSettings second) =>
        string.Equals(ValueJson(first), ValueJson(second), StringComparison.Ordinal);

    /// <summary>The value is the default.</summary>
    public bool IsDefault(AppSettings settings) => IsDefaultJson(ValueJson(settings));

    /// <summary>The value whose JSON (<see cref="ValueJson"/>) is <paramref name="valueJson"/> is the default.</summary>
    public bool IsDefaultJson(string valueJson) => string.Equals(valueJson, DefaultJson, StringComparison.Ordinal);

    /// <summary>Writes a copy of the value of <paramref name="from"/> into <paramref name="to"/> (never a shared list).</summary>
    public abstract void CopyValue(AppSettings from, AppSettings to);

    /// <summary>Puts the default back into <paramref name="settings"/>.</summary>
    public void Reset(AppSettings settings) => CopyValue(SettingsCatalog.Defaults, settings);

    /// <summary>
    /// The value as a reader sees it in a tool tip (<em>90</em>, <em>On</em>, <em>Dark</em>), or null for a value with no short
    /// text (a list, a set of rules).
    /// </summary>
    public abstract string? DisplayValue(ILocalizer localizer, AppSettings settings);

    private string DefaultJson => _defaultJson ??= ValueJson(SettingsCatalog.Defaults);
}

/// <summary>A <see cref="SettingDescriptor"/> of a value of type <typeparamref name="T"/>.</summary>
/// <typeparam name="T">The value: a number, a choice, a text, a list or a record of the parts of one value.</typeparam>
public sealed class SettingDescriptor<T> : SettingDescriptor
{
    private readonly Func<AppSettings, T> _get;
    private readonly Action<AppSettings, T> _set;
    private readonly Func<ILocalizer, T, string?>? _display;

    internal SettingDescriptor(
        string id,
        string categoryId,
        IReadOnlyList<string> paths,
        SettingKind kind,
        ExportGroup exportGroup,
        Func<AppSettings, T> get,
        Action<AppSettings, T> set,
        bool hasKeywords,
        string? sectionKey,
        Func<ILocalizer, T, string?>? display)
        : base(id, categoryId, paths, kind, exportGroup, hasKeywords, sectionKey)
    {
        _get = get;
        _set = set;
        _display = display;
    }

    /// <summary>The value of <paramref name="settings"/> (the object itself: do not change it).</summary>
    public T Get(AppSettings settings) => _get(settings ?? throw new ArgumentNullException(nameof(settings)));

    /// <summary>Sets the value (the caller hands over an object nobody else holds).</summary>
    public void Set(AppSettings settings, T value) => _set(settings ?? throw new ArgumentNullException(nameof(settings)), value);

    public override string ValueJson(AppSettings settings) => JsonSerializer.Serialize(Get(settings), JsonSettingsStore.SerializerOptions);

    public override void CopyValue(AppSettings from, AppSettings to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);

        // Through JSON: the target never shares a list or an object with the source (the store hands out snapshots that are
        // never changed afterwards).
        var copy = JsonSerializer.Deserialize<T>(ValueJson(from), JsonSettingsStore.SerializerOptions);
        Set(to, copy!);
    }

    public override string? DisplayValue(ILocalizer localizer, AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        var value = Get(settings);
        if (_display is not null)
        {
            return _display(localizer, value);
        }

        return value switch
        {
            int number => number.ToString(localizer.Culture ?? CultureInfo.CurrentCulture),
            bool flag => localizer[flag ? L.Settings.On : L.Settings.Off],
            string { Length: > 0 } text => text,
            _ => null,
        };
    }
}
