namespace AdMng.Presentation.Localization;

/// <summary>
/// A resource text read when it is shown: <see cref="ToString"/> gives the text of <see cref="Key"/> in the current language, so a
/// format argument kept in a descriptor (<c>Settings: {0}</c> of the palette) follows a change of language.
/// </summary>
public sealed class LocalizedText(ILocalizer localizer, string key)
{
    private readonly ILocalizer _localizer = localizer ?? throw new ArgumentNullException(nameof(localizer));

    /// <summary>The resource key.</summary>
    public string Key { get; } = key ?? throw new ArgumentNullException(nameof(key));

    public override string ToString() => _localizer[Key];
}
