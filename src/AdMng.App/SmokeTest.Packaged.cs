using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using AdMng.App.Correspondence;
using AdMng.App.PowerShell;
using AdMng.App.Services;
using AdMng.PowerShell;
using AdMng.Presentation.Services;

namespace AdMng.App;

/// <summary>
/// The smoke test in the Microsoft Store package (docs/dev/microsoft-store.md D8, M2, M3): the install test starts the
/// installed package through <c>IApplicationActivationManager::ActivateApplication</c> with <c>--smoke-test
/// --expect-packaged --smoke-report &lt;file&gt; --smoke-appdata probe &lt;folder&gt;</c>. Such a process has no standard handles, so
/// the report goes to the file too (<see cref="SmokeReport"/>), and a run without package identity fails. With package identity the
/// run adds the probes of M3: P1 the identity, P2 the install folder, P5 DPAPI, P8 the working directory and the PowerShell window's
/// location - and, with <c>--smoke-appdata probe</c>, P3 the AppData matrix and P4 the temp file (<c>SmokeTest.AppData.cs</c>) and P6 a
/// child process (<see cref="SmokeChild"/>). The facts go to the report; the install test reads them and looks from outside.
/// </summary>
internal static partial class SmokeTest
{
    /// <summary>How long P6 waits for its child, which ends before any window is made (about a second).</summary>
    private static readonly TimeSpan ChildTimeout = TimeSpan.FromSeconds(60);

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

    /// <summary>
    /// The edition the About box and the problem report name (D12) must match the process: the zip edition without package identity
    /// (every smoke run of the Windows job), the package's with <c>--expect-packaged</c> (the install test's packaged runs, which P2 holds
    /// to the package's folder). A process that inherited another package's identity is not checked. Internal for
    /// <c>AppDistributionTests</c>.
    /// </summary>
    internal static void CheckEdition(StartupOptions options, IAppDistribution edition, List<string> failures)
    {
        var family = PackageIdentity.CurrentFamilyName();
        Console.Error.WriteLine($"smoke test: edition {edition}");
        if (family is null ? edition.IsPackaged : options.ExpectPackaged && (!edition.IsPackaged || edition.PackageFamilyName != family))
        {
            failures.Add($"The About box and the problem report name the edition {edition}, but the process has "
                + (family is null ? "no package identity" : $"the identity of its package {family}") + " (D12).");
        }
    }

    /// <summary>
    /// <c>--smoke-test --smoke-appdata seed &lt;folder&gt;</c>, unpackaged: writes the seed of the AppData matrix (P3) through the program's
    /// classes, prints every file as an <c>appdata</c> line and ends - no host, no window.
    /// </summary>
    private static async void RunSeed(App app, string folder, Timer failSafe)
    {
        var failures = new List<string>();
        try
        {
            if (PackageIdentity.CurrentFullName() is { } package)
            {
                failures.Add($"--smoke-appdata seed runs unpackaged (as the zip edition), not in the package {package}.");
            }
            else
            {
                foreach (var file in await SeedAppDataAsync(folder, new DpapiKeyProtector(), CancellationToken.None).ConfigureAwait(true))
                {
                    Console.Error.WriteLine(file.Line);
                }

                Console.Error.WriteLine($"smoke test: P3 seeded {folder} (unpackaged, as the zip edition writes it; no window)");
            }
        }
        catch (Exception ex)
        {
            failures.Add($"Seed of the AppData matrix: {ex}");
        }

        Report(failures);
        await failSafe.DisposeAsync().ConfigureAwait(true);
        app.Shutdown(failures.Count == 0 ? Passed : Failed);
    }

    /// <summary>
    /// The probes of a run with package identity (nothing without one): P1 the family name and origin, P2 the program runs from the
    /// package's folder (and whether a file can be made there), P5 a DPAPI round trip, P8 the process's current directory and where the
    /// PowerShell window starts (D28), and with <c>--smoke-appdata probe</c> P3, P4 and P6.
    /// </summary>
    private static async Task ProbePackageAsync(StartupOptions options, List<string> failures)
    {
        if (PackageIdentity.CurrentFullName() is not { } fullName || PackageIdentity.CurrentFamilyName() is not { } family)
        {
            return;
        }

        // P1: the identity, for the install test to compare with Get-AppxPackage and the computed family name.
        Console.Error.WriteLine($"smoke test: P1 family {family}, origin {PackageIdentity.OriginOf(fullName)}");

        // P2: the program runs from the package's (read-only) folder.
        var packagePath = PackageIdentity.CurrentPath() ?? string.Empty;
        if (!SamePath(AppContext.BaseDirectory, packagePath))
        {
            failures.Add($"P2: the program folder {AppContext.BaseDirectory} is not the package's folder {packagePath}.");
        }

        Console.Error.WriteLine($"smoke test: P2 package folder {packagePath}; a new file there: {TryWriteInto(AppContext.BaseDirectory)}");

        // P5: DPAPI (CurrentUser) works in the package; the seed's journal key is opened by P3 (b).
        var protector = new DpapiKeyProtector();
        var secret = RandomNumberGenerator.GetBytes(32);
        if (!protector.Unprotect(protector.Protect(secret)).AsSpan().SequenceEqual(secret))
        {
            failures.Add("P5: a DPAPI round trip gave other bytes.");
        }

        Console.Error.WriteLine("smoke test: P5 DPAPI round trip done");

        // P8: the working directory Windows gave (ActivateApplication passes the caller's) and the PowerShell window's location (D28).
        await ProbeWorkingDirectoryAsync(failures).ConfigureAwait(true);

        if (options.SmokeAppData is { Mode: SmokeAppDataMode.Probe } request)
        {
            var names = ProbeNames.Of(request.Folder);
            foreach (var file in await ProbeAppDataAsync(names, family, protector, failures, CancellationToken.None).ConfigureAwait(true))
            {
                Console.Error.WriteLine(file.Line);
            }

            await ProbeChildAsync(names, packagePath, failures).ConfigureAwait(true);
        }
    }

    /// <summary>P8: the process's current directory (informational) and the location of a PowerShell window's session, which must be the
    /// user's Documents folder when the profile has one (D28).</summary>
    private static async Task ProbeWorkingDirectoryAsync(List<string> failures)
    {
        var documents = PowerShellSessionFactory.InitialLocation();
        await using var session = await PowerShellSession.CreateAsync(
            new PowerShellSessionOptions { Culture = CultureInfo.InvariantCulture, InitialLocation = documents }, CancellationToken.None).ConfigureAwait(true);
        var location = await RunPowerShellAsync(session, "(Get-Location).ProviderPath").ConfigureAwait(true);
        Console.Error.WriteLine($"smoke test: P8 current directory {Environment.CurrentDirectory}; the PowerShell window starts in {location}");
        if (documents is not null && System.IO.Directory.Exists(documents) && !SamePath(location, documents))
        {
            failures.Add($"P8: the PowerShell window starts in {location}, not in Documents ({documents}) (D28).");
        }
    }

    /// <summary>
    /// P6: the parent writes a file of the child's name under <c>%LOCALAPPDATA%</c> and <c>%APPDATA%</c> (where its new files may land in
    /// its private view), starts the program again from the package's folder with <c>--smoke-child</c> and reads what the child saw; the
    /// child must end with <see cref="SmokeChild.ExitCode"/>. Whether the child shares the package's view is a fact for the report.
    /// </summary>
    private static async Task ProbeChildAsync(ProbeNames names, string packagePath, List<string> failures)
    {
        var parentFiles = new[] { names.ParentFile(Environment.SpecialFolder.LocalApplicationData), names.ParentFile(Environment.SpecialFolder.ApplicationData) };
        foreach (var file in parentFiles)
        {
            // Other bytes in each: the install test tells the two files of one name apart by their content.
            await File.WriteAllTextAsync(file, "Sternik AD probe (P6, the parent): " + Path.GetDirectoryName(file)).ConfigureAwait(true);
        }

        foreach (var file in Describe("P6", parentFiles))
        {
            Console.Error.WriteLine(file.Line);
        }

        var start = new ProcessStartInfo(Path.Combine(packagePath, "AdMng.exe")) { UseShellExecute = false };
        start.ArgumentList.Add("--smoke-child");
        start.ArgumentList.Add(names.ChildFile);
        using var child = Process.Start(start) ?? throw new InvalidOperationException("P6: the child process did not start.");
        using var timeout = new CancellationTokenSource(ChildTimeout);
        try
        {
            await child.WaitForExitAsync(timeout.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            child.Kill(entireProcessTree: true);
            failures.Add($"P6: the child did not end within {ChildTimeout.TotalSeconds:0} s.");
            return;
        }

        if (child.ExitCode != SmokeChild.ExitCode)
        {
            failures.Add($"P6: the child ended with {child.ExitCode}, not {SmokeChild.ExitCode}.");
        }

        var report = File.Exists(names.ChildFile) ? string.Join("; ", await File.ReadAllLinesAsync(names.ChildFile).ConfigureAwait(true)) : null;
        Console.Error.WriteLine($"smoke test: P6 the child {child.Id} ended with {child.ExitCode}; "
            + (report is null ? $"this process does not see its file {names.ChildFile}" : $"its file {names.ChildFile}: {report}"));
    }

    /// <summary>P2: whether a new file can be made in <paramref name="folder"/> - the installed package's folder is read-only, so the
    /// expected answer is "refused"; a file that could be made is deleted at once.</summary>
    private static string TryWriteInto(string folder)
    {
        var file = Path.Combine(folder, ProbePrefix + "write-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            File.WriteAllText(file, "Sternik AD probe (P2)");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return $"refused ({ex.GetType().Name})";
        }

        File.Delete(file);
        return "made (and deleted again)";
    }

    private static bool SamePath(string left, string right) =>
        string.Equals(Path.TrimEndingDirectorySeparator(left), Path.TrimEndingDirectorySeparator(right), StringComparison.OrdinalIgnoreCase);
}
