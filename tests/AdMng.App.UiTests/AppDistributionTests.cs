using System.ComponentModel;
using AdMng.App.Services;
using AdMng.Presentation.Services;

namespace AdMng.App.UiTests;

/// <summary>
/// The edition the About box and the problem report name (docs/dev/microsoft-store.md D12, M3R). The program is the Microsoft Store
/// edition only when it runs from the folder of the package whose identity the process has; a zip <c>AdMng.exe</c> that a packaged
/// program started can inherit that program's identity (as probe P6's child inherits the Store package's) and is still the zip
/// edition. Whatever Windows answers, reading the edition never stops the start: the main window takes it in its constructor.
/// </summary>
public sealed class AppDistributionTests
{
    private const string StoreFamily = "AdMng.CiTest_k1agkkzm36n6t";
    private const string StoreFolder = @"C:\Program Files\WindowsApps\AdMng.CiTest_1.0.0.0_x64__k1agkkzm36n6t";
    private const string PowerShellFamily = "Microsoft.PowerShell_8wekyb3d8bbwe";
    private const string PowerShellFolder = @"C:\Program Files\WindowsApps\Microsoft.PowerShell_7.5.4.0_x64__8wekyb3d8bbwe";

    [Fact]
    public void WithoutPackageIdentity_TheProgramIsTheZipEdition_AndAsksWindowsOnce()
    {
        SkipUnlessWindows();
        var identity = new FakePackageIdentity();

        var edition = new AppDistribution(identity, @"C:\Tools\Sternik AD\");

        Assert.Equal((false, null, AppPackageOrigin.Unknown, null),
            (edition.IsPackaged, edition.PackageFamilyName, edition.PackageOrigin, edition.InheritedPackageFamilyName));
        Assert.Equal(["family"], identity.Calls);
        Assert.Equal("zip", edition.ToString());
    }

    [Theory]
    [InlineData(StoreFolder + @"\")]
    [InlineData(StoreFolder)]
    [InlineData(@"c:\program files\windowsapps\adMng.citest_1.0.0.0_x64__k1agkkzm36n6t\")]
    public void FromItsPackagesFolder_TheProgramIsTheStoreEdition_WithTheFamilyAndTheOrigin(string programFolder)
    {
        SkipUnlessWindows();
        var identity = new FakePackageIdentity(StoreFamily, StoreFolder, AppPackageOrigin.Store);

        var edition = new AppDistribution(identity, programFolder);

        Assert.Equal((true, StoreFamily, AppPackageOrigin.Store, null),
            (edition.IsPackaged, edition.PackageFamilyName, edition.PackageOrigin, edition.InheritedPackageFamilyName));
        Assert.Equal($"MSIX {StoreFamily} (Store)", edition.ToString());
    }

    [Theory]
    [InlineData(@"C:\Tools\Sternik AD\")]
    [InlineData(@"C:\Users\anna.wójcik\Downloads\AdMng-1.0.0-win-x64\")]

    // A folder whose name only begins as the package's is not inside it.
    [InlineData(PowerShellFolder + @"-copy\")]
    public void AZipProgramStartedByAPackagedProgram_IsTheZipEdition_WithTheInheritedIdentity(string programFolder)
    {
        SkipUnlessWindows();
        var identity = new FakePackageIdentity(PowerShellFamily, PowerShellFolder, AppPackageOrigin.Store);

        var edition = new AppDistribution(identity, programFolder);

        Assert.Equal((false, null, AppPackageOrigin.Unknown, PowerShellFamily),
            (edition.IsPackaged, edition.PackageFamilyName, edition.PackageOrigin, edition.InheritedPackageFamilyName));
        Assert.Equal($"zip (package identity inherited from {PowerShellFamily})", edition.ToString());
    }

    [Fact]
    public void AProgramInASubfolderOfItsPackage_IsTheStoreEdition()
    {
        SkipUnlessWindows();
        var edition = new AppDistribution(new FakePackageIdentity(StoreFamily, StoreFolder, AppPackageOrigin.DeveloperSigned), StoreFolder + @"\VFS\ProgramFilesX64\");

        Assert.True(edition.IsPackaged);
        Assert.Equal(AppPackageOrigin.DeveloperSigned, edition.PackageOrigin);
    }

    public static TheoryData<Exception> WhatWindowsMayAnswer =>
    [
        new Win32Exception(87),
        new EntryPointNotFoundException("GetCurrentPackageFamilyName"),
        new DllNotFoundException("kernel32.dll"),
        new ArgumentOutOfRangeException("length"),
        new InvalidOperationException("anything else"),
    ];

    [Theory]
    [MemberData(nameof(WhatWindowsMayAnswer))]
    public void AnyErrorWhileReading_NeverStopsTheStart_AndNamesTheZipEdition(Exception error)
    {
        SkipUnlessWindows();
        foreach (var failing in (string[])["family", "path", "full name", "origin"])
        {
            var edition = new AppDistribution(new FakePackageIdentity(StoreFamily, StoreFolder, AppPackageOrigin.Store) { FailOn = failing, Error = error }, StoreFolder);

            Assert.Equal((false, null, AppPackageOrigin.Unknown, null),
                (edition.IsPackaged, edition.PackageFamilyName, edition.PackageOrigin, edition.InheritedPackageFamilyName));
        }
    }

    [Fact]
    public void ThisTestProcess_RunsWithoutPackageIdentity_AsTheZipEdition()
    {
        SkipUnlessWindows();
        var edition = new AppDistribution();

        Assert.Equal((false, null, AppPackageOrigin.Unknown, null),
            (edition.IsPackaged, edition.PackageFamilyName, edition.PackageOrigin, edition.InheritedPackageFamilyName));
    }

    /// <summary>The smoke test holds the edition to the process's identity: the zip edition without one (every smoke run of the Windows
    /// job), the package's with <c>--expect-packaged</c> (the install test's packaged runs).</summary>
    [Fact]
    public void CheckEdition_FailsAnEditionThatDoesNotMatchTheProcess()
    {
        SkipUnlessWindows();
        var failures = new List<string>();

        // This test process has no package identity, as the zip edition runs.
        SmokeTest.CheckEdition(new StartupOptions(SmokeTest: true), new AppDistribution(new FakePackageIdentity(), @"C:\Tools\Sternik AD\"), failures);
        Assert.Empty(failures);

        SmokeTest.CheckEdition(new StartupOptions(SmokeTest: true), new AppDistribution(new FakePackageIdentity(StoreFamily, StoreFolder), StoreFolder), failures);
        Assert.Contains("no package identity", Assert.Single(failures), StringComparison.Ordinal);
    }

    private static void SkipUnlessWindows() => Assert.SkipUnless(OperatingSystem.IsWindows(), "The App runs on Windows.");

    /// <summary>The package identity of a process as Windows would answer it; <see cref="FailOn"/> throws <see cref="Error"/> there.</summary>
    private sealed class FakePackageIdentity(string? family = null, string? folder = null, AppPackageOrigin origin = AppPackageOrigin.Unknown)
        : IPackageIdentityReader
    {
        public List<string> Calls { get; } = [];

        public string? FailOn { get; init; }

        public Exception Error { get; init; } = new Win32Exception(87);

        public string? FamilyName() => Answer("family", family);

        public string? FullName() => Answer("full name", family is null ? null : family.Replace("_", "_1.0.0.0_x64__", StringComparison.Ordinal));

        public string? PackagePath() => Answer("path", folder);

        public AppPackageOrigin OriginOf(string fullName) => Answer("origin", origin);

        private T Answer<T>(string call, T value)
        {
            Calls.Add(call);
            return FailOn == call ? throw Error : value;
        }
    }
}
