namespace AdMng.App;

/// <summary>Command line options of AdMng.exe.</summary>
/// <param name="SmokeTest"><c>--smoke-test</c>: build the real host, render the windows off-screen and exit (CI).</param>
/// <param name="Language"><c>--lang pl|en</c>: UI language for this run (overrides the settings, not persisted).</param>
/// <param name="SettingsDirectory">
/// Folder for settings.json instead of %APPDATA%\AdMng (<c>--settings-dir</c>; used by the smoke test and UI tests so
/// they never touch the operator's profile).
/// </param>
/// <param name="SmokeReport">
/// <c>--smoke-report &lt;file&gt;</c>, with <c>--smoke-test</c> only: the smoke test writes everything it prints to this
/// file as well - the channel of a run started without standard handles, as the Microsoft Store package's install test
/// starts it (docs/dev/microsoft-store.md D8).
/// </param>
/// <param name="ExpectPackaged">
/// <c>--expect-packaged</c>, with <c>--smoke-test</c> only: a process without MSIX package identity fails the smoke test,
/// so a packaged run that silently lost its identity cannot pass (D8).
/// </param>
/// <param name="SmokeAppData">
/// <c>--smoke-appdata seed|probe &lt;folder&gt;</c>, with <c>--smoke-test</c> only: the AppData matrix of probe P3
/// (docs/dev/microsoft-store.md D14). <c>seed</c> writes a settings file, a journal and an image into the folder and ends without a
/// window; <c>probe</c> - in the package - works on what the seed wrote, besides the smoke test. The folder's name starts with
/// <c>AdMng-smoke-</c>.
/// </param>
/// <param name="SmokeChild">
/// <c>--smoke-child &lt;file&gt;</c>: the child process of probe P6 (D16) - writes its package family name and what it sees into the
/// file (named <c>AdMng-smoke-…</c>) and ends with exit code 7 before any host or window is made.
/// </param>
public sealed record StartupOptions(
    bool SmokeTest = false,
    string? Language = null,
    string? SettingsDirectory = null,
    string? SmokeReport = null,
    bool ExpectPackaged = false,
    SmokeAppDataRequest? SmokeAppData = null,
    string? SmokeChild = null)
{
    /// <summary>Parses the command line. Unknown arguments are ignored (the shell may pass extra ones).</summary>
    public static StartupOptions Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var options = new StartupOptions();
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (IsOption(arg, "smoke-test"))
            {
                options = options with { SmokeTest = true };
            }
            else if (IsOption(arg, "lang") && i + 1 < args.Count)
            {
                var language = args[++i].Trim().ToLowerInvariant();
                options = options with { Language = language is "pl" or "en" ? language : null };
            }
            else if (IsOption(arg, "settings-dir") && i + 1 < args.Count)
            {
                options = options with { SettingsDirectory = args[++i] };
            }
            else if (IsOption(arg, "smoke-report") && i + 1 < args.Count)
            {
                var file = args[++i];
                options = options with { SmokeReport = string.IsNullOrWhiteSpace(file) ? null : file };
            }
            else if (IsOption(arg, "expect-packaged"))
            {
                options = options with { ExpectPackaged = true };
            }
            else if (IsOption(arg, "smoke-appdata") && i + 2 < args.Count)
            {
                var mode = args[++i].Trim().ToLowerInvariant() switch
                {
                    "seed" => SmokeAppDataMode.Seed,
                    "probe" => SmokeAppDataMode.Probe,
                    _ => (SmokeAppDataMode?)null,
                };
                var folder = args[++i];
                options = options with
                {
                    SmokeAppData = mode is { } known && !string.IsNullOrWhiteSpace(folder) ? new SmokeAppDataRequest(known, folder) : null,
                };
            }
            else if (IsOption(arg, "smoke-child") && i + 1 < args.Count)
            {
                var file = args[++i];
                options = options with { SmokeChild = string.IsNullOrWhiteSpace(file) ? null : file };
            }
        }

        return options;
    }

    private static bool IsOption(string arg, string name) =>
        string.Equals(arg, "--" + name, StringComparison.OrdinalIgnoreCase)
        || string.Equals(arg, "/" + name, StringComparison.OrdinalIgnoreCase);
}

/// <summary>What <c>--smoke-appdata</c> does (docs/dev/microsoft-store.md D14, probe P3).</summary>
public enum SmokeAppDataMode
{
    /// <summary>The unpackaged program writes the state a computer has after using the zip edition.</summary>
    Seed,

    /// <summary>The packaged program works on what the seed wrote and reports where every write landed.</summary>
    Probe,
}

/// <summary><c>--smoke-appdata &lt;mode&gt; &lt;folder&gt;</c>.</summary>
public sealed record SmokeAppDataRequest(SmokeAppDataMode Mode, string Folder);
