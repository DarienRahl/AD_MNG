using System.ComponentModel;
using System.IO;
using AdMng.App.Services;

namespace AdMng.App;

/// <summary>
/// <c>AdMng.exe --smoke-child &lt;file&gt;</c>: the child process of probe P6 (docs/dev/microsoft-store.md D16). The packaged smoke test
/// starts the program again from its package folder and asks whether a child runs in the package's context: the child writes its own
/// package family name (or that it has none) and whether it sees the files the parent wrote just before under the same name in
/// <c>%LOCALAPPDATA%</c> and <c>%APPDATA%</c> - where a packaged process's new files may land in its private view -, and ends with
/// <see cref="ExitCode"/>. It runs before any host or window is made, and writes nothing but the file, whose name must start with
/// <c>AdMng-smoke-</c> (<see cref="SmokeTest.IsProbePath"/>).
/// </summary>
internal static class SmokeChild
{
    /// <summary>The exit code of a child that wrote its file: the parent knows it ran and finished.</summary>
    public const int ExitCode = 7;

    /// <summary>The file is no probe file or could not be written: nothing was written.</summary>
    public const int Refused = 1;

    /// <summary>Writes the child's report into <paramref name="file"/>; returns the exit code of the process.</summary>
    public static int Run(string file)
    {
        if (!SmokeTest.IsProbePath(file))
        {
            return Refused;
        }

        string family;
        try
        {
            family = PackageIdentity.CurrentFamilyName() ?? $"none ({PackageIdentity.AppModelErrorNoPackage})";
        }
        catch (Win32Exception ex)
        {
            family = $"error {ex.NativeErrorCode}";
        }

        var lines = new List<string> { "family " + family };
        foreach (var root in (Environment.SpecialFolder[])[Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData])
        {
            var path = Path.Combine(Environment.GetFolderPath(root), Path.GetFileName(file));
            lines.Add($"sees {path} {(File.Exists(path) ? "yes" : "no")}");
        }

        try
        {
            File.WriteAllLines(file, lines);
            return ExitCode;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Refused;
        }
    }
}
