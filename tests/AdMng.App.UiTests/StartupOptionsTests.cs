using System.IO;
using AdMng.App.Services;

namespace AdMng.App.UiTests;

/// <summary>
/// The command line of AdMng.exe (<see cref="StartupOptions"/>) and the parts of the smoke test it drives that need no
/// window: the report file of <c>--smoke-report</c> and the package identity that <c>--expect-packaged</c> asks for - the
/// packaged smoke run of the Microsoft Store package's install test (docs/dev/microsoft-store.md D8, M2).
/// </summary>
public sealed class StartupOptionsTests
{
    [Fact]
    public void Parse_ReadsTheCommandLine()
    {
        SkipUnlessWindows();
        Assert.Equal(new StartupOptions(), StartupOptions.Parse([]));
        Assert.Equal(new StartupOptions(SmokeTest: true, Language: "pl"), StartupOptions.Parse(["--smoke-test", "--lang", "PL"]));
        Assert.Equal(new StartupOptions(Language: null), StartupOptions.Parse(["--lang", "de"]));
        Assert.Equal(new StartupOptions(SettingsDirectory: @"C:\temp\x"), StartupOptions.Parse(["/settings-dir", @"C:\temp\x", "--unknown"]));
    }

    [Fact]
    public void Parse_ReadsTheOptionsOfThePackagedSmokeRun()
    {
        SkipUnlessWindows();
        Assert.Equal(
            new StartupOptions(SmokeTest: true, SmokeReport: @"D:\a\msix\msix-smoke.txt", ExpectPackaged: true),
            StartupOptions.Parse(["--smoke-test", "--expect-packaged", "--smoke-report", @"D:\a\msix\msix-smoke.txt"]));
        Assert.Equal(new StartupOptions(SmokeReport: @"C:\report with spaces.txt"), StartupOptions.Parse(["/SMOKE-REPORT", @"C:\report with spaces.txt"]));
        Assert.Equal(new StartupOptions(ExpectPackaged: true), StartupOptions.Parse(["/expect-packaged", "two words"]));
    }

    [Fact]
    public void Parse_IgnoresASmokeReportWithoutAFile()
    {
        SkipUnlessWindows();
        Assert.Equal(new StartupOptions(SmokeTest: true), StartupOptions.Parse(["--smoke-test", "--smoke-report"]));
        Assert.Null(StartupOptions.Parse(["--smoke-report", " "]).SmokeReport);
    }

    [Fact]
    public void Defaults_WriteNoReportAndExpectNoPackage()
    {
        SkipUnlessWindows();
        var options = new StartupOptions();
        Assert.Null(options.SmokeReport);
        Assert.False(options.ExpectPackaged);
    }

    [Fact]
    public void SmokeReport_WritesWhatTheConsoleGetsToTheFileToo()
    {
        SkipUnlessWindows();
        var file = Path.Combine(Path.GetTempPath(), "AdMng-smoke-report-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(file, "an older report, longer than the new one");
        var output = new StringWriter();
        var errors = new StringWriter();
        try
        {
            using (var report = SmokeReport.Open(file))
            {
                var tee = report.Tee(output);
                var errorTee = report.Tee(errors);
                tee.WriteLine("SMOKE TEST PASSED");
                errorTee.Write("smoke test: ");
                errorTee.WriteLine("the en pass took 12.3 s");
                tee.Write('x');

                // In the file at once: a run that hangs is ended by Environment.Exit, which flushes nothing.
                Assert.Equal(Expected, ReadShared(file));
            }

            Assert.Equal("SMOKE TEST PASSED" + Environment.NewLine + "x", output.ToString());
            Assert.Equal("smoke test: the en pass took 12.3 s" + Environment.NewLine, errors.ToString());
            Assert.Equal(Expected, File.ReadAllText(file));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void SmokeReport_RefusesAFolderThatDoesNotExist()
    {
        SkipUnlessWindows();
        var file = Path.Combine(Path.GetTempPath(), "AdMng-smoke-" + Guid.NewGuid().ToString("N"), "report.txt");
        Assert.Throws<DirectoryNotFoundException>(() => SmokeReport.Open(file));
    }

    [Fact]
    public void PackageIdentity_IsNoneInAnUnpackagedProcess()
    {
        SkipUnlessWindows();
        Assert.Null(PackageIdentity.CurrentFullName());
    }

    [Fact]
    public void CheckPackage_FailsAnUnpackagedRunOnlyWithExpectPackaged()
    {
        SkipUnlessWindows();
        var failures = new List<string>();

        // This test process has no package identity, as the zip edition runs.
        SmokeTest.CheckPackage(new StartupOptions(SmokeTest: true), failures);
        Assert.Empty(failures);

        SmokeTest.CheckPackage(new StartupOptions(SmokeTest: true, ExpectPackaged: true), failures);
        Assert.Contains("--expect-packaged", Assert.Single(failures), StringComparison.Ordinal);
    }

    private static readonly string Expected =
        "SMOKE TEST PASSED" + Environment.NewLine + "smoke test: the en pass took 12.3 s" + Environment.NewLine + "x";

    private static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static void SkipUnlessWindows() => Assert.SkipUnless(OperatingSystem.IsWindows(), "The App runs on Windows.");
}
