using System.Text.Json;
using AdMng.Presentation.Settings.Catalog;

namespace AdMng.Presentation.Settings;

/// <summary>
/// The draft of the settings window (design note docs/dev/v5-settings.md D10): a clone of the settings through the store's
/// serializer, the descriptors in which two settings differ, and the dirty-only write - Save sets only what changed on the
/// latest settings, so a value another window wrote while the window was open is kept.
/// </summary>
public static class SettingsDraft
{
    /// <summary>A deep copy (through the store's serializer: what a copy-on-write update of the store does).</summary>
    public static AppSettings Clone(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return JsonSerializer.Deserialize<AppSettings>(JsonSettingsStore.Serialize(settings), JsonSettingsStore.SerializerOptions) ?? new AppSettings();
    }

    /// <summary>
    /// The descriptors whose value differs between <paramref name="original"/> and <paramref name="draft"/>, in catalog order;
    /// <paramref name="descriptors"/> are those the window offers (null: <see cref="SettingsCatalog.Descriptors"/>).
    /// </summary>
    public static IReadOnlyList<SettingDescriptor> Differences(AppSettings original, AppSettings draft, IReadOnlyList<SettingDescriptor>? descriptors = null)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(draft);
        return [.. (descriptors ?? SettingsCatalog.Descriptors).Where(d => !d.HasSameValue(original, draft))];
    }

    /// <summary>Copies the values of <paramref name="descriptors"/> from <paramref name="draft"/> into <paramref name="target"/>.</summary>
    public static void CopyValues(AppSettings target, AppSettings draft, IEnumerable<SettingDescriptor> descriptors)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(descriptors);
        foreach (var descriptor in descriptors)
        {
            descriptor.CopyValue(draft, target);
        }
    }

    /// <summary>Puts the defaults of the resettable <paramref name="descriptors"/> into <paramref name="draft"/> (the others are left alone).</summary>
    /// <returns>How many values the reset touched.</returns>
    public static int Reset(AppSettings draft, IEnumerable<SettingDescriptor> descriptors)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(descriptors);
        var touched = 0;
        foreach (var descriptor in descriptors.Where(d => d.IsResettable))
        {
            descriptor.Reset(draft);
            touched++;
        }

        return touched;
    }
}
