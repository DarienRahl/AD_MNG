using System.IO;
using AdMng.App.Services;

namespace AdMng.App;

/// <summary>
/// The smoke test in the Microsoft Store package (docs/dev/microsoft-store.md D8, M2): the install test starts the
/// installed package through <c>IApplicationActivationManager::ActivateApplication</c> with <c>--smoke-test
/// --expect-packaged --smoke-report &lt;file&gt;</c>. Such a process has no standard handles, so the report goes to the
/// file too (<see cref="SmokeReport"/>), and a run without package identity fails.
/// </summary>
internal static partial class SmokeTest
{
    // Rooted for the life of the process: the console writers write to it until the process ends.
    private static SmokeReport? _report;

    /// <summary>Sends the console output into the report file of <c>--smoke-report</c> as well; false when the file
    /// cannot be written (the run then fails at once, with the reason on the standard error).</summary>
    private static bool OpenReport(StartupOptions options)
    {
        if (options.SmokeReport is not { } path)
        {
            return true;
        }

        try
        {
            _report = SmokeReport.Open(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Console.Error.WriteLine($"SMOKE TEST FAILED: the report file {path} cannot be written: {ex.Message}");
            return false;
        }

        Console.SetOut(_report.Tee(Console.Out));
        Console.SetError(_report.Tee(Console.Error));
        return true;
    }

    /// <summary>Prints the package identity of the run (or that there is none) and, with <c>--expect-packaged</c>,
    /// fails a run without one. Internal for <c>StartupOptionsTests</c>.</summary>
    internal static void CheckPackage(StartupOptions options, List<string> failures)
    {
        var package = PackageIdentity.CurrentFullName();
        Console.Error.WriteLine(package is null
            ? "smoke test: no package identity (unpackaged, as the zip edition runs)"
            : $"smoke test: package {package}, program folder {AppContext.BaseDirectory}");
        if (options.ExpectPackaged && package is null)
        {
            failures.Add("--expect-packaged: the process has no package identity - it was not started from its MSIX package");
        }
    }
}
