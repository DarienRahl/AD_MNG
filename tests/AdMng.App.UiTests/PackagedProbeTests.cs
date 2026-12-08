using System.IO;
using System.Security.Cryptography;
using AdMng.App.Correspondence;
using AdMng.App.Services;

namespace AdMng.App.UiTests;

/// <summary>
/// The probes of the Microsoft Store package (docs/dev/microsoft-store.md D14-D16, M3), run here without package identity, as the zip
/// edition runs: the seed writes a settings file, a journal with its key and an old entry, and a message image through the program's
/// own classes; the AppData probe reads them (a), loads and prunes the journal and appends to it (b), saves the settings (c), adds an
/// image (d) and a folder (e), writes the same set into a fresh folder (f) and a temp file (P4), and reports every file with its hash
/// and final path - without a package, everything lands in the real folders. The child of P6 reports its package family name and
/// what it sees. The install test runs the same code inside the package and looks from outside.
/// </summary>
public sealed class PackagedProbeTests : IDisposable
{
    private readonly SmokeTest.ProbeNames _names = SmokeTest.ProbeNames.Of(Path.Combine(Path.GetTempPath(), "AdMng-smoke-" + Guid.NewGuid().ToString("N")));

    public void Dispose()
    {
        foreach (var folder in new[] { _names.Folder, _names.FreshFolder, _names.TempFolder })
        {
            if (System.IO.Directory.Exists(folder))
            {
                System.IO.Directory.Delete(folder, recursive: true);
            }
        }

        foreach (var file in new[] { _names.TempFile, _names.ChildFile, _names.ParentFile(Environment.SpecialFolder.LocalApplicationData), _names.ParentFile(Environment.SpecialFolder.ApplicationData) })
        {
            File.Delete(file);
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheSeed_WritesSettingsAJournalWithItsKeyAndAnImage_ThroughTheProgramsClasses()
    {
        SkipUnlessWindows();
        var seeded = await SmokeTest.SeedAppDataAsync(_names.Folder, new DpapiKeyProtector(), Ct);

        Assert.Equal(
            ["correspondence\\journal.key", "correspondence\\journal.lock", "correspondence\\journal.txt", "settings.json"],
            seeded.Select(f => Path.GetRelativePath(_names.Folder, f.Path)).Where(p => !p.StartsWith("message-images", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        Assert.Single(seeded, f => f.Path.StartsWith(Path.Combine(_names.Folder, "message-images") + "\\", StringComparison.OrdinalIgnoreCase) && f.Path.EndsWith(".png", StringComparison.Ordinal));
        Assert.All(seeded, f =>
        {
            Assert.Equal("seed", f.Operation);
            Assert.Equal(Hash(f.Path), f.Sha256);
            Assert.EndsWith(Path.GetFileName(f.Path), f.FinalPath, StringComparison.OrdinalIgnoreCase);
        });
        var journal = File.ReadAllLines(Path.Combine(_names.Folder, "correspondence", "journal.txt"));
        Assert.Equal(3, journal.Length);
        Assert.Contains(seeded, f => f.Line.StartsWith("appdata\tseed\t", StringComparison.Ordinal) && f.Line.Split('\t').Length == 5);

        // A second seed into the same folder is refused: the probe works on a folder it seeded itself.
        await Assert.ThrowsAsync<InvalidOperationException>(() => SmokeTest.SeedAppDataAsync(_names.Folder, new DpapiKeyProtector(), Ct));
    }

    [Fact]
    public async Task TheProbe_WithoutAPackage_FindsTheSeed_AndWritesEveryOperationIntoTheRealFolders()
    {
        SkipUnlessWindows();
        var seeded = await SmokeTest.SeedAppDataAsync(_names.Folder, new DpapiKeyProtector(), Ct);
        var failures = new List<string>();

        var probe = await SmokeTest.ProbeAppDataAsync(_names, packageFamily: null, new DpapiKeyProtector(), failures, Ct);

        Assert.Empty(failures);

        // a: every seeded file read with the seed's bytes.
        Assert.Equal(seeded.Select(f => (f.Path, f.Sha256)).Order(), probe.Where(f => f.Operation == "a").Select(f => (f.Path, f.Sha256)).Order());

        // b: the journal pruned (the old entry) and appended to, its key unchanged (P5: the seed's key opened).
        var journal = Path.Combine(_names.Folder, "correspondence", "journal.txt");
        var b = Assert.Single(probe, f => f.Operation == "b" && f.Path == journal);
        Assert.NotEqual(seeded.Single(f => f.Path == journal).Sha256, b.Sha256);
        Assert.Equal(Hash(journal), b.Sha256);
        var lines = File.ReadAllLines(journal);
        Assert.Equal(3, lines.Length);
        Assert.DoesNotContain(lines, l => l.Contains("seed old", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("probe", StringComparison.Ordinal));
        var key = Path.Combine(_names.Folder, "correspondence", "journal.key");
        Assert.Equal(seeded.Single(f => f.Path == key).Sha256, Assert.Single(probe, f => f.Operation == "b" && f.Path == key).Sha256);

        // c: the settings saved over the seeded file; d: a new image beside the seeded one; e: a new folder with a file.
        var settings = Path.Combine(_names.Folder, "settings.json");
        Assert.Equal(Hash(settings), Assert.Single(probe, f => f.Operation == "c").Sha256);
        Assert.Contains("AdMng-smoke-probe", File.ReadAllText(settings), StringComparison.Ordinal);
        Assert.Equal(2, System.IO.Directory.GetFiles(Path.Combine(_names.Folder, "message-images")).Length);
        Assert.True(File.Exists(Assert.Single(probe, f => f.Operation == "d").Path));
        Assert.True(File.Exists(Assert.Single(probe, f => f.Operation == "e").Path));

        // f: the same set in a fresh folder; P4: a temp file and a file in a new temp folder (as Outlook's images and the
        // template extractor get them), which another program must open. No package, so no LocalState (g).
        Assert.Contains(probe, f => f.Operation == "f" && f.Path == Path.Combine(_names.FreshFolder, "settings.json"));
        Assert.Contains(probe, f => f.Operation == "f" && f.Path == Path.Combine(_names.FreshFolder, "correspondence", "journal.txt"));
        Assert.All(probe.Where(f => f.Operation == "f"), f => Assert.Equal(Hash(f.Path), f.Sha256));
        Assert.Equal([_names.TempFile, Path.Combine(_names.TempFolder, "file.txt")], probe.Where(f => f.Operation == "P4").Select(f => f.Path));
        Assert.True(File.Exists(_names.TempFile));
        Assert.True(File.Exists(Path.Combine(_names.TempFolder, "file.txt")));
        Assert.DoesNotContain(probe, f => f.Operation == "g");
    }

    [Fact]
    public void TheChild_WithoutAPackage_ReportsNoFamily_WhatItSees_AndEndsWithSeven()
    {
        SkipUnlessWindows();
        var parentFile = _names.ParentFile(Environment.SpecialFolder.LocalApplicationData);
        File.WriteAllText(parentFile, "parent");

        Assert.Equal(SmokeChild.ExitCode, SmokeChild.Run(_names.ChildFile));

        var report = File.ReadAllLines(_names.ChildFile);
        Assert.Equal($"family none ({PackageIdentity.AppModelErrorNoPackage})", report[0]);
        Assert.Contains($"sees {parentFile} yes", report);
        Assert.Contains($"sees {_names.ParentFile(Environment.SpecialFolder.ApplicationData)} no", report);
    }

    [Fact]
    public void TheChild_WritesOnlyAFileNamedAdMngSmoke()
    {
        SkipUnlessWindows();
        var other = Path.Combine(Path.GetTempPath(), "settings-" + Guid.NewGuid().ToString("N") + ".txt");

        Assert.Equal(1, SmokeChild.Run(other));
        Assert.False(File.Exists(other));
    }

    private static string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));

    private static void SkipUnlessWindows() => Assert.SkipUnless(OperatingSystem.IsWindows(), "The App runs on Windows.");
}
