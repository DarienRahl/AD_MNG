using AdMng.Presentation.Settings;

namespace AdMng.Presentation.Services;

/// <summary>One entry of a file dialog filter, e.g. <c>new("CSV (*.csv)", "*.csv")</c>.</summary>
public sealed record FileFilter(string Description, string Pattern);

/// <summary>Open/save file dialogs. Returns the chosen path or null when cancelled.</summary>
public interface IFileDialogService
{
    Task<string?> OpenFileAsync(string title, IReadOnlyList<FileFilter> filters);

    Task<string?> SaveFileAsync(string title, string defaultFileName, IReadOnlyList<FileFilter> filters);
}

/// <summary>
/// What the clipboard holds for "Wklej sformatowaną treść" (U1c, design note u1c-u1d section 2): the raw bytes of the
/// <c>HTML Format</c> (CF_HTML, UTF-8 with byte offsets), or – when the raw read failed – the string the platform gave for it
/// (parsed in text mode), a PNG (a bitmap converted to PNG by the platform) and the Unicode text. Read on the UI thread;
/// everything else runs off it. <see cref="ToString"/> never shows the content.
/// </summary>
public sealed record ClipboardContent(byte[]? CfHtml, string? CfHtmlText, byte[]? Png, string? Text)
{
    public bool IsEmpty => CfHtml is not { Length: > 0 } && string.IsNullOrEmpty(CfHtmlText) && Png is not { Length: > 0 } && string.IsNullOrEmpty(Text);

    public override string ToString() =>
        $"ClipboardContent(html {CfHtml?.Length ?? CfHtmlText?.Length ?? 0}, png {Png?.Length ?? 0}, text {Text?.Length ?? 0})";
}

/// <summary>System clipboard.</summary>
public interface IClipboardService
{
    /// <summary>
    /// The formatted content of the clipboard (U1c), or null when it cannot be read or holds nothing usable. The default
    /// (scopeless windows, test doubles) has nothing.
    /// </summary>
    ClipboardContent? ReadFormatted() => null;

    /// <summary>
    /// The clipboard for a pasted table (docs/dev/phase3-bulk-create.md 2.6): the Unicode text first, the raw HTML format
    /// only when <c>TableTextReader.NeedsHtml</c> says the text is not enough, never a bitmap. The default reads
    /// <see cref="ReadFormatted"/>, so every test double that offers formatted content offers a table too.
    /// </summary>
    ClipboardContent? ReadTable() => ReadFormatted();

    /// <summary>
    /// Puts text on the clipboard. Returns false when the clipboard could not be written (another process held it; the
    /// operator was warned) - callers then do not confirm the copy.
    /// </summary>
    bool SetText(string text);

    /// <summary>
    /// Puts a secret (a password) on the clipboard: excluded from clipboard history, cloud clipboard and clipboard
    /// monitors, and cleared after a short time if the clipboard still holds it. Returns false when the clipboard could
    /// not be written (the operator is warned) - the secret was then not handed out.
    /// </summary>
    bool SetSecret(string secret);
}

/// <summary>Severity of a toast notification.</summary>
public enum NotificationSeverity
{
    Info,
    Success,
    Warning,
    Error,
}

/// <summary>Non-modal toast notifications (bottom right of the main window). May be called from any thread.</summary>
public interface INotificationService
{
    void Show(NotificationSeverity severity, string message);
}

/// <summary>Applies the light/dark Fluent theme.</summary>
public interface IThemeService
{
    void Apply(ThemePreference preference);
}

/// <summary>Well-known folders of the application.</summary>
public interface IAppPaths
{
    /// <summary>Folder for settings.json (e.g. %APPDATA%\AdMng). Created on demand by the settings store.</summary>
    string SettingsDirectory { get; }
}

/// <summary>
/// Where an MSIX package came from as Windows records it (<c>GetStagedPackageOrigin</c>, the names of its <c>PackageOrigin</c>):
/// <see cref="Store"/> for the Microsoft Store, <see cref="DeveloperSigned"/> for a test-signed package installed by hand (the
/// install test of docs/dev/microsoft-store.md D8). <see cref="Unknown"/> also when the process has no package.
/// </summary>
public enum AppPackageOrigin
{
    Unknown,
    Unsigned,
    Inbox,
    Store,
    DeveloperUnsigned,
    DeveloperSigned,
    LineOfBusiness,
}

/// <summary>
/// The edition the program runs as (docs/dev/microsoft-store.md D12): the Microsoft Store edition (and a sideloaded test package) runs
/// from the folder of its MSIX package, with that package's identity; the zip edition does not – it has no package identity, or the
/// identity of a packaged program that started it. Read once, when first asked; application-wide. Only the About box and the problem
/// report show it – nothing else branches on it.
/// </summary>
public interface IAppDistribution
{
    /// <summary>The program runs from its MSIX package: the process has package identity and the program lies in that package's folder.</summary>
    bool IsPackaged { get; }

    /// <summary>The package family name (<c>&lt;name&gt;_&lt;publisher id&gt;</c>; public – every installed package's manifest
    /// carries it), or null without a package.</summary>
    string? PackageFamilyName { get; }

    /// <summary>Where the package came from; <see cref="AppPackageOrigin.Unknown"/> without a package or when Windows does not say.</summary>
    AppPackageOrigin PackageOrigin { get; }

    /// <summary>
    /// The family name of the package identity a zip edition inherited from a program of another MSIX package that started it – Windows may
    /// then keep the program's new files under AppData in that package's private folder –, or null (no package identity, or the program's
    /// own package).
    /// </summary>
    string? InheritedPackageFamilyName { get; }
}

/// <summary>
/// Opens a folder of this computer in the file manager (<em>Settings folder</em> of the settings window, design note
/// docs/dev/v5-settings.md D13). Never reads or writes anything in it.
/// </summary>
public interface IFolderLauncher
{
    /// <summary>Opens <paramref name="folder"/>; false when it could not be opened (it does not exist, the shell refused).</summary>
    bool Open(string folder);
}

/// <summary>
/// Gives the connect view model access to the password typed in the view (WPF PasswordBox) only at the
/// moment of connecting. The view model never stores the password in a property or field.
/// </summary>
public interface IPasswordInput
{
    /// <summary>Returns the current password. Callers must not keep the value longer than the bind call.</summary>
    string GetPassword();

    /// <summary>Clears the password box (after a successful connect).</summary>
    void Clear();
}
