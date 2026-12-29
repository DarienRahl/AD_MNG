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

    /// <summary>
    /// <c>--smoke-appdata seed|probe &lt;folder&gt;</c> drives the AppData matrix of probe P3 and <c>--smoke-child &lt;file&gt;</c> is the
    /// child of probe P6 (docs/dev/microsoft-store.md D14, D16, M3).
    /// </summary>
    [Fact]
    public void Parse_ReadsTheOptionsOfTheProbes()
    {
        SkipUnlessWindows();
        var folder = @"C:\Users\runner\AppData\Roaming\AdMng-smoke-0123";
        Assert.Equal(
            new StartupOptions(SmokeTest: true, SmokeAppData: new SmokeAppDataRequest(SmokeAppDataMode.Seed, folder)),
            StartupOptions.Parse(["--smoke-test", "--smoke-appdata", "seed", folder]));
        Assert.Equal(
            new StartupOptions(SmokeTest: true, ExpectPackaged: true, SmokeAppData: new SmokeAppDataRequest(SmokeAppDataMode.Probe, folder)),
            StartupOptions.Parse(["--smoke-test", "--expect-packaged", "/SMOKE-APPDATA", "Probe", folder]));
        Assert.Equal(new StartupOptions(SmokeChild: @"C:\Temp\AdMng-smoke-child-0123.txt"), StartupOptions.Parse(["--smoke-child", @"C:\Temp\AdMng-smoke-child-0123.txt"]));
    }

    [Fact]
    public void Parse_IgnoresAProbeOptionWithoutItsValues()
    {
        SkipUnlessWindows();
        Assert.Null(StartupOptions.Parse(["--smoke-appdata", "seed"]).SmokeAppData);
        Assert.Null(StartupOptions.Parse(["--smoke-appdata", "wipe", @"C:\x\AdMng-smoke-1"]).SmokeAppData);
        Assert.Null(StartupOptions.Parse(["--smoke-appdata", "seed", " "]).SmokeAppData);
        Assert.Null(StartupOptions.Parse(["--smoke-child"]).SmokeChild);
        Assert.Null(StartupOptions.Parse(["--smoke-child", ""]).SmokeChild);
    }

    /// <summary>The probes write only folders and files whose names start with <c>AdMng-smoke-</c>, given as a full path – never the
    /// operator's settings (<c>%APPDATA%\AdMng</c>) or a relative path.</summary>
    [Theory]
    [InlineData(@"C:\Users\runner\AppData\Roaming\AdMng-smoke-0123", true)]
    [InlineData(@"C:\Users\runner\AppData\Roaming\adMNG-SMOKE-x", true)]
    [InlineData(@"C:\Users\runner\AppData\Roaming\AdMng", false)]
    [InlineData(@"C:\Users\runner\AppData\Roaming\AdMng-smoke-", false)]
    [InlineData(@"C:\Users\runner\AppData\Roaming\AdMng-smoke-0123\..\AdMng", false)]
    [InlineData(@"AdMng-smoke-0123", false)]
    [InlineData(@"C:\Users\runner\AppData\Roaming\Other-smoke-0123", false)]
    public void ProbePaths_AreOnlyFullPathsNamedAdMngSmoke(string path, bool allowed)
    {
        SkipUnlessWindows();
        Assert.Equal(allowed, SmokeTest.IsProbePath(path));
    }

    [Fact]
    public void TheFreshFolderAndTheTempFiles_AreNamedAfterTheSeededFolder()
    {
        SkipUnlessWindows();
        var names = SmokeTest.ProbeNames.Of(@"C:\Users\runner\AppData\Roaming\AdMng-smoke-0123");

        Assert.Equal(@"C:\Users\runner\AppData\Roaming\AdMng-smoke-fresh-0123", names.FreshFolder);
        Assert.Equal(Path.Combine(Path.GetTempPath(), "AdMng-smoke-visible-0123.txt"), names.TempFile);
        Assert.Equal(Path.Combine(Path.GetTempPath(), "AdMng-smoke-visible-0123"), names.TempFolder);
        Assert.Equal(Path.Combine(Path.GetTempPath(), "AdMng-smoke-child-0123.txt"), names.ChildFile);

        // Its own name, not the seeded folder's: the install test tells the files of two probe folders apart by the path from
        // their AdMng-smoke-… folder on.
        Assert.Equal("AdMng-smoke-local-0123", names.PackageFolderName);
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
