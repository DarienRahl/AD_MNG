using AdMng.Core.Pki.KeyFiles;
using AdMng.Testing.Pki;

namespace AdMng.Pki.Tests;

/// <summary>
/// <see cref="LocalKeyFileStore"/> against a temporary folder (docs/dev/p-certificate-services.md 3.3, 3.6): the calls of
/// <see cref="IKeyFileStore"/>, their <see cref="KeyFileErrorKind"/>s, value-free messages, hidden and system files listed like
/// any other, links never followed, and – on Windows – a file another program holds open.
/// </summary>
public sealed class LocalKeyFileStoreTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("admng-keyfiles-test-");
    private readonly LocalKeyFileStore _store = new();
    private readonly CancellationToken _cancellation = TestContext.Current.CancellationToken;

    public void Dispose() => _root.Delete(recursive: true);

    private string Root => _root.FullName;

    [Fact]
    public async Task CreateFolder_AndFolderExists()
    {
        var folder = Path.Combine(Root, "lucja.zolc", "głęboki");

        Assert.False(await _store.FolderExistsAsync(folder, _cancellation));
        await _store.CreateFolderAsync(folder, _cancellation);
        await _store.CreateFolderAsync(folder, _cancellation);

        Assert.True(await _store.FolderExistsAsync(folder, _cancellation));
    }

    [Fact]
    public async Task WriteNew_ThenRead()
    {
        var path = Path.Combine(Root, "lzolc-nowak.sig");

        await _store.WriteNewAsync(path, [1, 2, 3], _cancellation);

        Assert.Equal([1, 2, 3], await _store.ReadAsync(path, 3, _cancellation));
        Assert.Equal(KeyFileErrorKind.TooLarge, (await Assert.ThrowsAsync<KeyFileException>(() => _store.ReadAsync(path, 2, _cancellation))).Kind);
    }

    [Fact]
    public async Task WriteNew_NeverReplacesAFile()
    {
        var path = Path.Combine(Root, "lzolc-nowak.pfx");
        await File.WriteAllBytesAsync(path, [7], _cancellation);

        var exception = await Assert.ThrowsAsync<KeyFileException>(() => _store.WriteNewAsync(path, [1], _cancellation));

        Assert.Equal(KeyFileErrorKind.AlreadyExists, exception.Kind);
        Assert.Equal([7], await File.ReadAllBytesAsync(path, _cancellation));
        AssertValueFree(exception);
    }

    [Fact]
    public async Task WriteNew_IntoAMissingFolder_IsNotFound()
    {
        var exception = await Assert.ThrowsAsync<KeyFileException>(() => _store.WriteNewAsync(Path.Combine(Root, "brak", "x.sig"), [1], _cancellation));

        Assert.Equal(KeyFileErrorKind.NotFound, exception.Kind);
        AssertValueFree(exception);
    }

    [Fact]
    public async Task Read_AMissingFile_IsNotFound()
    {
        var exception = await Assert.ThrowsAsync<KeyFileException>(() => _store.ReadAsync(Path.Combine(Root, "brak.sig"), 100, _cancellation));

        Assert.Equal(KeyFileErrorKind.NotFound, exception.Kind);
        AssertValueFree(exception);
    }

    [Fact]
    public async Task Move_RenamesAndNeverReplaces()
    {
        var source = Path.Combine(Root, "a.sig");
        var destination = Path.Combine(Root, "a.bak_20261013_140509.sig");
        await File.WriteAllBytesAsync(source, [1], _cancellation);

        await _store.MoveAsync(source, destination, _cancellation);
        await File.WriteAllBytesAsync(source, [2], _cancellation);
        var exists = await Assert.ThrowsAsync<KeyFileException>(() => _store.MoveAsync(source, destination, _cancellation));
        var missing = await Assert.ThrowsAsync<KeyFileException>(() => _store.MoveAsync(Path.Combine(Root, "brak.sig"), Path.Combine(Root, "b.sig"), _cancellation));

        Assert.Equal([1], await File.ReadAllBytesAsync(destination, _cancellation));
        Assert.Equal([2], await File.ReadAllBytesAsync(source, _cancellation));
        Assert.Equal(KeyFileErrorKind.AlreadyExists, exists.Kind);
        Assert.Equal(KeyFileErrorKind.NotFound, missing.Kind);
        AssertValueFree(missing);
    }

    [Fact]
    public async Task Delete_OfAMissingFileOrFolder_IsNoError()
    {
        var path = Path.Combine(Root, "x.sig.admng-tmp");
        await File.WriteAllBytesAsync(path, [1], _cancellation);

        await _store.DeleteAsync(path, _cancellation);
        await _store.DeleteAsync(path, _cancellation);
        await _store.DeleteAsync(Path.Combine(Root, "brak", "x.sig"), _cancellation);

        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task List_GivesFilesAndFolders()
    {
        Directory.CreateDirectory(Path.Combine(Root, "lucja.zolc"));
        await File.WriteAllBytesAsync(Path.Combine(Root, "lzolc-nowak.sig"), new byte[5], _cancellation);

        var entries = (await _store.ListAsync(Root, _cancellation)).OrderBy(e => e.Name, StringComparer.Ordinal).ToList();
        var missing = await Assert.ThrowsAsync<KeyFileException>(() => _store.ListAsync(Path.Combine(Root, "brak"), _cancellation));

        Assert.Equal([("lucja.zolc", true, 0L), ("lzolc-nowak.sig", false, 5L)], entries.Select(e => (e.Name, e.IsFolder, e.Length)));
        Assert.Equal(Path.Combine(Root, "lzolc-nowak.sig"), entries[1].Path);
        Assert.Equal(KeyFileErrorKind.NotFound, missing.Kind);
    }

    [Fact]
    public async Task HiddenAndSystemFiles_AreListedAndEnumerated()
    {
        var dotFile = Path.Combine(Root, ".ukryty.sig");
        var system = Path.Combine(Root, "systemowy.sig");
        var subfolder = Path.Combine(Root, "lucja.zolc");
        Directory.CreateDirectory(subfolder);
        await File.WriteAllBytesAsync(dotFile, [1], _cancellation);
        await File.WriteAllBytesAsync(system, [1], _cancellation);
        await File.WriteAllBytesAsync(Path.Combine(Root, "zwykły.sig"), [1], _cancellation);
        await File.WriteAllBytesAsync(Path.Combine(subfolder, ".lzolc-nowak.sig"), [1], _cancellation);
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(system, FileAttributes.Hidden | FileAttributes.System);
        }

        // What the default enumeration options skip: a dot file on Unix, a file with the Hidden or System attribute on Windows.
        Assert.True(new FileInfo(OperatingSystem.IsWindows() ? system : dotFile).Attributes.HasFlag(FileAttributes.Hidden));

        var listed = (await _store.ListAsync(Root, _cancellation)).Where(e => !e.IsFolder).Select(e => e.Name);
        var enumerated = (await ToListAsync(_store.EnumerateFilesAsync(Root, recursive: true, _cancellation))).Select(e => e.Name);

        Assert.Equal([".ukryty.sig", "systemowy.sig", "zwykły.sig"], listed.Order(StringComparer.Ordinal));
        Assert.Equal([".lzolc-nowak.sig", ".ukryty.sig", "systemowy.sig", "zwykły.sig"], enumerated.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task AHiddenSigOfAnotherPerson_StillDecidesTheFoldersOwner()
    {
        var folder = Path.Combine(Root, "lucja.zolc");
        Directory.CreateDirectory(folder);
        var hidden = Path.Combine(folder, OperatingSystem.IsWindows() ? "jde.la.cruz.sig" : ".jde.la.cruz.sig");
        var (certificate, key) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Jan);
        using (key)
        using (var password = KeyFilePassword.Generate(KeyFilePassword.DefaultLength))
        {
            await File.WriteAllBytesAsync(hidden, SigContainer.Write(certificate, key.Pkcs8, password, forcePasswordChange: false), _cancellation);
        }

        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(hidden, FileAttributes.Hidden | FileAttributes.System);
        }

        var state = await KeyFileOwner.ReadFolderAsync(_store, folder, _cancellation);
        var verdict = KeyFileOwner.Check(state, KeyFileNames.Layout(KeyFileSamples.Lucja), KeyFileSamples.Lucja);

        Assert.Equal(KeyFileOwnerVerdict.Mismatch, verdict.Verdict);
        Assert.Equal(KeyFileOwnerEvidence.CertificateSid, verdict.Evidence);
    }

    [Fact]
    public async Task AFolderWithOnlyTheOperatingSystemsFiles_IsEmpty_AndTheScanListsNothing()
    {
        // The store lists hidden and system files (a hidden .sig must prove the owner), and so the files Windows and macOS leave
        // in a folder: desktop.ini and Thumbs.db (hidden and system on Windows), .DS_Store and an AppleDouble ._ file (dot files).
        var folder = Path.Combine(Root, "lucja.zolc");
        Directory.CreateDirectory(folder);
        string[] names = ["desktop.ini", "Thumbs.db", ".DS_Store", "._lzolc-nowak.sig"];
        foreach (var name in names)
        {
            var path = Path.Combine(folder, name);
            await File.WriteAllBytesAsync(path, [0x00, 0x05, 0x16, 0x07], _cancellation);
            if (OperatingSystem.IsWindows())
            {
                File.SetAttributes(path, FileAttributes.Hidden | FileAttributes.System);
            }
        }

        var state = await KeyFileOwner.ReadFolderAsync(_store, folder, _cancellation);
        var verdict = KeyFileOwner.Check(state, KeyFileNames.Layout(KeyFileSamples.Lucja), KeyFileSamples.Lucja);
        var rows = new List<Core.Pki.Inventory.FolderKeyFileRow>();
        await foreach (var batch in Core.Pki.Inventory.KeyFolderScanner.ScanAsync(_store, Root, new(PkiSamples.Now, 30), _cancellation))
        {
            rows.AddRange(batch);
        }

        Assert.Equal(names.Order(StringComparer.OrdinalIgnoreCase), state.FileNames.Order(StringComparer.OrdinalIgnoreCase));
        Assert.Empty(state.SigFiles);
        Assert.Equal(KeyFileOwnerVerdict.EmptyFolder, verdict.Verdict);
        Assert.Empty(rows);
    }

    [Fact]
    public async Task TheWriter_RenamesAHiddenSystemSig_ToItsBak()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows hides a file of any name; Unix hides dot files, and no base name starts with a dot.");
        var (certificate, key) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Lucja);
        using var _ = key;
        using var password = KeyFilePassword.Generate(12);
        var folder = Path.Combine(Root, "lucja.zolc");
        var sig = Path.Combine(folder, "lzolc-nowak.sig");
        var request = new KeyFileWriteRequest(folder, KeyFileNames.Layout(KeyFileSamples.Lucja), certificate)
        {
            BackupTime = new(2026, 10, 13, 14, 5, 9, TimeSpan.Zero),
            ExpectedOwner = KeyFileSamples.Lucja,
        };
        var writer = new KeyFileWriter(_store);
        Assert.True((await writer.WriteAsync(request, key, password, _cancellation)).Succeeded);
        var earlier = await File.ReadAllBytesAsync(sig, _cancellation);
        File.SetAttributes(sig, FileAttributes.Hidden | FileAttributes.System);

        var outcome = await writer.WriteAsync(request, key, password, _cancellation);

        Assert.True(outcome.Succeeded);
        Assert.Equal(
            [Path.Combine(folder, "lzolc-nowak.bak_20261013_140509.pfx"), Path.Combine(folder, "lzolc-nowak.bak_20261013_140509.sig")],
            outcome.BackupFiles);
        Assert.Equal(earlier, await File.ReadAllBytesAsync(Path.Combine(folder, "lzolc-nowak.bak_20261013_140509.sig"), _cancellation));
        Assert.NotEqual(earlier, await File.ReadAllBytesAsync(sig, _cancellation));
    }

    [Fact]
    public async Task ALinkBackToTheRoot_IsMarked_AndNeitherTheEnumerationNorTheScanFollowsIt()
    {
        var folder = Path.Combine(Root, "lucja.zolc");
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, "lzolc-nowak.sig"), [1, 2, 3], _cancellation);
        var link = Path.Combine(folder, "pętla");
        try
        {
            Directory.CreateSymbolicLink(link, Root);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("This account may not create symbolic links (Windows without the privilege or developer mode).");
        }

        var children = await _store.ListAsync(folder, _cancellation);
        var all = await ToListAsync(_store.EnumerateFilesAsync(Root, recursive: true, _cancellation));
        var rows = new List<Core.Pki.Inventory.FolderKeyFileRow>();
        await foreach (var batch in Core.Pki.Inventory.KeyFolderScanner.ScanAsync(_store, Root, new(PkiSamples.Now, 30), _cancellation))
        {
            rows.AddRange(batch);
        }

        var linked = Assert.Single(children, e => e.IsFolder);
        Assert.True(linked.IsLink);
        Assert.False(Assert.Single(await _store.ListAsync(Root, _cancellation)).IsLink);
        Assert.False(Assert.Single(children, e => !e.IsFolder).IsLink);
        Assert.Equal([Path.Combine(folder, "lzolc-nowak.sig")], all.Select(e => e.Path));
        Assert.Equal([("lucja.zolc", Core.Pki.Inventory.KeyFileRowKind.Current)], rows.Select(r => (r.FolderName, r.Kind)));
    }

    [Fact]
    public async Task EnumerateFiles_StreamsTheTree()
    {
        Directory.CreateDirectory(Path.Combine(Root, "lucja.zolc", "stare"));
        await File.WriteAllBytesAsync(Path.Combine(Root, "a.txt"), [1], _cancellation);
        await File.WriteAllBytesAsync(Path.Combine(Root, "lucja.zolc", "lzolc-nowak.sig"), [1], _cancellation);
        await File.WriteAllBytesAsync(Path.Combine(Root, "lucja.zolc", "stare", "lzolc-nowak.bak_20260101_120000.sig"), [1], _cancellation);

        var all = await ToListAsync(_store.EnumerateFilesAsync(Root, recursive: true, _cancellation));
        var top = await ToListAsync(_store.EnumerateFilesAsync(Root, recursive: false, _cancellation));

        Assert.Equal(["a.txt", "lzolc-nowak.bak_20260101_120000.sig", "lzolc-nowak.sig"], all.Select(e => e.Name).Order(StringComparer.Ordinal));
        Assert.Equal(["a.txt"], top.Select(e => e.Name));
        Assert.All(all, e => Assert.False(e.IsFolder));
    }

    [Fact]
    public async Task EnumerateFiles_OfAMissingRoot_IsNotFound()
    {
        var exception = await Assert.ThrowsAsync<KeyFileException>(() => ToListAsync(_store.EnumerateFilesAsync(Path.Combine(Root, "brak"), true, _cancellation)));

        Assert.Equal(KeyFileErrorKind.NotFound, exception.Kind);
    }

    [Fact]
    public async Task EnumerateFiles_StopsWhenTheReaderStops()
    {
        for (var i = 0; i < 600; i++)
        {
            await File.WriteAllBytesAsync(Path.Combine(Root, $"f{i}.sig"), [1], _cancellation);
        }

        var count = 0;
        await foreach (var _ in _store.EnumerateFilesAsync(Root, recursive: false, _cancellation))
        {
            if (++count == 3)
            {
                break;
            }
        }

        using var cancelled = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in _store.EnumerateFilesAsync(Root, recursive: false, cancelled.Token))
            {
                await cancelled.CancelAsync();
            }
        });
        Assert.Equal(3, count);
    }

    [Fact]
    public async Task EveryCall_IsCancellable()
    {
        var cancelled = new CancellationToken(canceled: true);
        var path = Path.Combine(Root, "x.sig");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _store.FolderExistsAsync(Root, cancelled));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _store.ListAsync(Root, cancelled));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _store.ReadAsync(path, 10, cancelled));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _store.CreateFolderAsync(path, cancelled));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _store.WriteNewAsync(path, [1], cancelled));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _store.MoveAsync(path, path + "2", cancelled));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _store.DeleteAsync(path, cancelled));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task TheWriter_WritesThroughTheRealStore()
    {
        var (certificate, key) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Lucja);
        using var _ = key;
        using var password = KeyFilePassword.Generate(12);
        var folder = Path.Combine(Root, "lucja.zolc");
        await File.WriteAllBytesAsync(Path.Combine(Root, "inny.txt"), [1], _cancellation);
        var request = new KeyFileWriteRequest(folder, KeyFileNames.Layout(KeyFileSamples.Lucja), certificate)
        {
            BackupTime = new(2026, 10, 13, 14, 5, 9, TimeSpan.Zero),
            ExpectedOwner = KeyFileSamples.Lucja,
        };
        var writer = new KeyFileWriter(_store);

        var first = await writer.WriteAsync(request, key, password, _cancellation);
        var second = await writer.WriteAsync(request, key, password, _cancellation);

        Assert.True(first.Succeeded);
        Assert.True(second.Succeeded);
        Assert.Equal(
            ["lzolc-nowak.bak_20261013_140509.pfx", "lzolc-nowak.bak_20261013_140509.sig", "lzolc-nowak.pfx", "lzolc-nowak.sig"],
            Directory.GetFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        using var decrypted = SigContainer.Decrypt(await File.ReadAllBytesAsync(Path.Combine(folder, "lzolc-nowak.sig"), _cancellation), password);
        Assert.NotNull(decrypted);
    }

    [Fact]
    public async Task TheFolderScan_ReadsTheRealStore_AndWritesNothing()
    {
        var (certificate, key) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Lucja);
        using var _ = key;
        using var password = KeyFilePassword.Generate(12);
        var folder = Path.Combine(Root, "Dział", "lucja.zolc");
        var request = new KeyFileWriteRequest(folder, KeyFileNames.Layout(KeyFileSamples.Lucja), certificate)
        {
            BackupTime = new(2026, 10, 13, 14, 5, 9, TimeSpan.Zero),
        };
        var writer = new KeyFileWriter(_store);
        Assert.True((await writer.WriteAsync(request, key, password, _cancellation)).Succeeded);
        Assert.True((await writer.WriteAsync(request, key, password, _cancellation)).Succeeded);
        Directory.CreateDirectory(Path.Combine(Root, KeyFileNames.LegacyLogsFolder));
        await File.WriteAllBytesAsync(Path.Combine(Root, KeyFileNames.LegacyLogsFolder, "zgubiony.sig"), [1], _cancellation);
        Directory.CreateDirectory(Path.Combine(Root, "jan.delacruz"));
        await File.WriteAllBytesAsync(Path.Combine(Root, "jan.delacruz", "jde.la.cruz.pfx"), [1, 2, 3], _cancellation);
        var before = Directory.GetFileSystemEntries(Root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList();

        var rows = new List<Core.Pki.Inventory.FolderKeyFileRow>();
        await foreach (var batch in Core.Pki.Inventory.KeyFolderScanner.ScanAsync(_store, Root, new(PkiSamples.Now, 30) { IncludeBackups = true }, _cancellation))
        {
            rows.AddRange(batch);
        }

        Assert.Equal(
            [
                ("lucja.zolc", Core.Pki.Inventory.KeyFileRowKind.Backup),
                ("lucja.zolc", Core.Pki.Inventory.KeyFileRowKind.Current),
                ("jan.delacruz", Core.Pki.Inventory.KeyFileRowKind.PfxWithoutSig),
            ],
            rows.Select(r => (r.FolderName, r.Kind)));
        var current = rows[1];
        Assert.Equal(Path.Combine(folder, "lzolc-nowak.sig"), current.SigPath);
        Assert.Equal(Path.Combine(folder, "lzolc-nowak.pfx"), current.PfxPath);
        Assert.Equal(certificate, current.Sig!.CertificateDer);
        Assert.Equal(Core.Pki.Inventory.CertificateState.Valid, current.State);
        Assert.Equal(1, current.BackupCount);
        Assert.Equal(before, Directory.GetFileSystemEntries(Root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task AFileOpenInAnotherProgram_IsLocked()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to open or rename a file another program holds open without sharing.");
        var path = Path.Combine(Root, "lzolc-nowak.pfx");
        await File.WriteAllBytesAsync(path, [1], _cancellation);

        await using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var read = await Assert.ThrowsAsync<KeyFileException>(() => _store.ReadAsync(path, 10, _cancellation));
            var move = await Assert.ThrowsAsync<KeyFileException>(() => _store.MoveAsync(path, path + ".bak", _cancellation));
            var delete = await Assert.ThrowsAsync<KeyFileException>(() => _store.DeleteAsync(path, _cancellation));

            Assert.Equal(KeyFileErrorKind.Locked, read.Kind);
            Assert.Equal(KeyFileErrorKind.Locked, move.Kind);
            Assert.Equal(KeyFileErrorKind.Locked, delete.Kind);
            AssertValueFree(read);
        }
    }

    private void AssertValueFree(KeyFileException exception)
    {
        // No inner exception: its message would name the path wherever the error is logged.
        Assert.Null(exception.InnerException);
        Assert.DoesNotContain(Root, exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(".sig", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(".pfx", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<List<KeyFileEntry>> ToListAsync(IAsyncEnumerable<KeyFileEntry> entries)
    {
        var list = new List<KeyFileEntry>();
        await foreach (var entry in entries)
        {
            list.Add(entry);
        }

        return list;
    }
}
