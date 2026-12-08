using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;

namespace AdMng.Presentation.Shell;

/// <summary>
/// The text of the About box (<see cref="L.Ui.AboutText"/>): the name and version, the edition the program runs as – the zip
/// archive or the Microsoft Store package (docs/dev/microsoft-store.md D12) – and the description. Built here so that a test checks
/// it in both editions; the main window only shows it.
/// </summary>
public static class AboutText
{
    /// <param name="localizer">The UI language.</param>
    /// <param name="version">The version as <see cref="AppVersion.Display"/> gives it.</param>
    /// <param name="distribution">The edition of this process.</param>
    public static string Build(ILocalizer localizer, string version, IAppDistribution distribution)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        ArgumentNullException.ThrowIfNull(distribution);
        var edition = localizer[distribution.IsPackaged ? L.Ui.EditionPackaged : L.Ui.EditionArchive];
        return localizer.Format(L.Ui.AboutText, localizer[L.App.ShortTitle], version, edition);
    }
}
