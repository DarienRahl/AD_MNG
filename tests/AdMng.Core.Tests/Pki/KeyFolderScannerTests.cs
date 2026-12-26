using AdMng.Core.Pki;
using AdMng.Core.Pki.Inventory;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Core.Tests.Pki;

/// <summary>
/// <i>W folderze</i> (docs/dev/p-certificate-services.md 3.6): the root folder scanned live and streamed – the <c>.sig</c> files
/// read without a password, a <c>.pfx</c> without a <c>.sig</c>, the scripts' older copies, the <c>.bak</c> copies on request,
/// the <c>_logs</c> folder, linked folders and temporary files skipped, the states through <see cref="CertificateStates.Evaluate"/> – and the
/// owner pass against AD (another person, a disabled account, no account).
/// </summary>
public sealed class KeyFolderScannerTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "admng-skan-folderu");

    private static readonly Lazy<byte[]> LucjaSig = new(() => Sig(KeyFileSamples.Lucja, 0x6A11));
    private static readonly Lazy<byte[]> JanSig = new(() => Sig(KeyFileSamples.Jan, 0x6A12));

    private readonly FakeKeyFileStore _store = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static KeyFolderScanOptions Options => new(PkiSamples.Now, 30);

    [Fact]
    public async Task ScanAsync_ListsTheSigFiles_TheScriptsOlderCopies_AndTheLonePfxFiles()
    {
        Seed();

        var rows = await ScanAsync(Options);

        Assert.Equal(
            [
                ("g.brzeczyszczykiewicz", KeyFileRowKind.Current, CertificateState.Unknown),
                ("jan.delacruz", KeyFileRowKind.OlderCopy, CertificateState.Valid),
                ("jan.delacruz", KeyFileRowKind.PfxWithoutSig, CertificateState.Unknown),
                ("lucja.zolc", KeyFileRowKind.Current, CertificateState.Valid),
            ],
            rows.Select(r => (r.FolderName, r.Kind, r.State)));

        var unreadable = rows[0];
        Assert.Equal(SigReadStatus.Unreadable, unreadable.Sig!.Status);
        Assert.Null(unreadable.Certificate);
        Assert.Null(unreadable.DaysLeft);

        var older = rows[1];
        Assert.Equal(Path.Combine(Root, "jan.delacruz", "jde.la.cruz_20260915_101500.sig"), older.SigPath);
        Assert.Null(older.PfxPath);
        Assert.Equal("6A12", older.Certificate!.SerialNumber);

        var lonePfx = rows[2];
        Assert.Null(lonePfx.SigPath);
        Assert.Null(lonePfx.Sig);
        Assert.Equal(Path.Combine(Root, "jan.delacruz", "jde.la.cruz.pfx"), lonePfx.PfxPath);

        var lucja = rows[3];
        Assert.Equal(Path.Combine(Root, "lucja.zolc"), lucja.FolderPath);
        Assert.Equal(Path.Combine(Root, "lucja.zolc", "lzolc-nowak.sig"), lucja.SigPath);
        Assert.Equal(Path.Combine(Root, "lucja.zolc", "lzolc-nowak.pfx"), lucja.PfxPath);
        Assert.Equal(SigReadStatus.Valid, lucja.Sig!.Status);
        Assert.Equal("6A11", lucja.Certificate!.SerialNumber);
        Assert.Equal(CertificateStates.DaysLeft(lucja.Certificate, PkiSamples.Now), lucja.DaysLeft);
        Assert.Equal(KeyFolderOwnerState.NotChecked, lucja.Owner);
        Assert.Equal(PkiSamples.Now.AddDays(-2), lucja.LastWriteTime);
        Assert.Equal(2, lucja.BackupCount);
        Assert.Equal(Local(new DateTime(2026, 8, 1, 7, 0, 0)), lucja.OldestBackup);
        Assert.All(rows.Where(r => r.FolderName == "jan.delacruz"), r => Assert.Equal(0, r.BackupCount));
        Assert.DoesNotContain(rows, r => r.ToString().Contains("lucja", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ScanAsync_ShowsTheBakCopies_OnlyWhenAsked()
    {
        Seed();

        var rows = await ScanAsync(Options with { IncludeBackups = true });

        var backups = rows.Where(r => r.FolderName == "lucja.zolc" && r.Kind != KeyFileRowKind.Current).ToList();
        Assert.Equal([KeyFileRowKind.Backup, KeyFileRowKind.PfxWithoutSig], backups.Select(r => r.Kind));
        Assert.Equal(Path.Combine(Root, "lucja.zolc", "lzolc-nowak.bak_20260901_080000.sig"), backups[0].SigPath);
        Assert.Equal(Path.Combine(Root, "lucja.zolc", "lzolc-nowak.bak_20260901_080000.pfx"), backups[0].PfxPath);
        Assert.Equal(Path.Combine(Root, "lucja.zolc", "lzolc-nowak.bak_20260801_070000.pfx"), backups[1].PfxPath);
    }

    [Theory]
    [InlineData(2026, 8, 1, CertificateState.NotYetValid)]
    [InlineData(2026, 10, 13, CertificateState.Valid)]
    [InlineData(2027, 1, 20, CertificateState.Expiring)]
    [InlineData(2027, 3, 1, CertificateState.Expired)]
    public async Task ScanAsync_TheStates_FollowTheClockAndTheThreshold(int year, int month, int day, CertificateState state)
    {
        _store.AddFile(Path.Combine(Root, "lucja.zolc", "lzolc-nowak.sig"), LucjaSig.Value);
        var now = new DateTimeOffset(year, month, day, 12, 0, 0, TimeSpan.Zero);

        var row = Assert.Single(await ScanAsync(new KeyFolderScanOptions(now, 30)));

        Assert.Equal(state, row.State);
        Assert.Equal(CertificateStates.DaysLeft(row.Certificate, now), row.DaysLeft);
    }

    [Fact]
    public async Task ScanAsync_WithTheCrlIndex_CarriesItsAnswer_AndAnUnknownAnswerKeepsTheState()
    {
        _store.AddFile(Path.Combine(Root, "lucja.zolc", "lzolc-nowak.sig"), LucjaSig.Value);

        var row = Assert.Single(await ScanAsync(Options with { Revocation = CrlRevocationIndex.Empty(PkiSamples.Now) }));

        Assert.Same(RevocationStatus.UnknownNoCrl, row.Revocation);
        Assert.Equal(CertificateState.Valid, row.State);
        Assert.Null(Assert.Single(await ScanAsync(Options)).Revocation);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(-3600, false)]
    [InlineData(60, false)]
    [InlineData(61, true)]
    [InlineData(86400, true)]
    public async Task ScanAsync_APfxWrittenAfterItsSig_IsNoLongerItsPfx(int secondsAfter, bool replaced)
    {
        var written = PkiSamples.Now.AddDays(-30);
        var sig = Path.Combine(Root, "lucja.zolc", "lzolc-nowak.sig");
        var pfx = Path.Combine(Root, "lucja.zolc", "lzolc-nowak.pfx");
        _store.AddFile(sig, LucjaSig.Value, written);
        _store.AddFile(pfx, [1], written.AddSeconds(secondsAfter));

        var rows = await ScanAsync(Options);

        if (!replaced)
        {
            var row = Assert.Single(rows);
            Assert.Equal((KeyFileRowKind.Current, pfx, (string?)null), (row.Kind, row.PfxPath, row.NewerPfxPath));
            return;
        }

        Assert.Equal([KeyFileRowKind.OlderCopy, KeyFileRowKind.PfxWithoutSig], rows.Select(r => r.Kind));
        Assert.Equal((sig, (string?)null, pfx, "6A11"), (rows[0].SigPath, rows[0].PfxPath, rows[0].NewerPfxPath, rows[0].Certificate!.SerialNumber));
        Assert.Equal((pfx, CertificateState.Unknown), (rows[1].PfxPath, rows[1].State));
        Assert.Null(rows[1].Certificate);
    }

    [Fact]
    public async Task ScanAsync_StreamsInBatches()
    {
        Seed();

        var batches = new List<IReadOnlyList<FolderKeyFileRow>>();
        await foreach (var batch in KeyFolderScanner.ScanAsync(_store, Root, Options with { BatchSize = 1 }, Ct))
        {
            batches.Add(batch);
        }

        Assert.Equal(4, batches.Count);
        Assert.All(batches, b => Assert.Single(b));
    }

    [Fact]
    public async Task ScanAsync_DescendsIntoNestedFolders_UpToTheDepthLimit()
    {
        _store.AddFile(Path.Combine(Root, "Dział księgowości", "lucja.zolc", "lzolc-nowak.sig"), LucjaSig.Value);
        var deep = Root;
        for (var level = 1; level <= KeyFolderScanner.MaxDepth + 1; level++)
        {
            deep = Path.Combine(deep, "poziom" + level);
            _store.AddFile(Path.Combine(deep, "jde.la.cruz.sig"), JanSig.Value);
        }

        var rows = await ScanAsync(Options);

        Assert.Contains(rows, r => r.FolderName == "lucja.zolc" && r.FolderPath == Path.Combine(Root, "Dział księgowości", "lucja.zolc"));
        Assert.Equal(KeyFolderScanner.MaxDepth, rows.Count(r => r.FolderName.StartsWith("poziom", StringComparison.Ordinal)));
        Assert.DoesNotContain(rows, r => r.FolderName == "poziom" + (KeyFolderScanner.MaxDepth + 1));
    }

    [Fact]
    public async Task ScanAsync_NeverDescendsIntoALinkedFolder()
    {
        _store.AddFile(Path.Combine(Root, "lucja.zolc", "lzolc-nowak.sig"), LucjaSig.Value);
        // A junction or symbolic link (here back into the tree, as a loop would be): listed, never walked.
        var link = Path.Combine(Root, "lucja.zolc", "pętla");
        _store.AddFile(Path.Combine(link, "lucja.zolc", "lzolc-nowak.sig"), LucjaSig.Value);
        _store.LinkedFolders.Add(link);

        var rows = await ScanAsync(Options);

        var row = Assert.Single(rows);
        Assert.Equal(Path.Combine(Root, "lucja.zolc", "lzolc-nowak.sig"), row.SigPath);
        Assert.DoesNotContain(link, _store.ListedFolders, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(_store.ListedFolders, f => f.StartsWith(link + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ScanAsync_AFolderThatCannotBeListed_IsOneUnknownRow_AndTheRestIsScanned()
    {
        Seed();
        var denied = Path.Combine(Root, "jan.delacruz");
        _store.UnreadableFolders.Add(denied);

        var rows = await ScanAsync(Options);

        var row = Assert.Single(rows, r => r.FolderName == "jan.delacruz");
        Assert.Equal(CertificateState.Unknown, row.State);
        Assert.Equal(SigReadStatus.Unreadable, row.Sig!.Status);
        Assert.Equal(denied, row.FolderPath);
        Assert.Null(row.SigPath);
        Assert.Contains(rows, r => r.FolderName == "lucja.zolc");
    }

    [Fact]
    public async Task ScanAsync_ALockedSig_IsUnreadable()
    {
        var path = Path.Combine(Root, "lucja.zolc", "lzolc-nowak.sig");
        _store.AddFile(path, LucjaSig.Value);
        _store.LockedFiles.Add(path);

        var row = Assert.Single(await ScanAsync(Options));

        Assert.Equal(SigReadStatus.Unreadable, row.Sig!.Status);
        Assert.Equal(CertificateState.Unknown, row.State);
    }

    [Fact]
    public async Task ScanAsync_AMissingRoot_Throws_ACancelledScanStops_AndNothingIsWritten()
    {
        var missing = await Assert.ThrowsAsync<KeyFileException>(() => ScanAsync(Options));
        Assert.Equal(KeyFileErrorKind.NotFound, missing.Kind);

        Seed();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var batch in KeyFolderScanner.ScanAsync(_store, Root, Options, cancelled.Token))
            {
                Assert.Fail("No batch after a cancellation.");
            }
        });

        await ScanAsync(Options);
        Assert.Empty(_store.Operations);
    }

    [Fact]
    public async Task CheckOwnersAsync_ComparesTheFolderAccount_WithTheCertificate()
    {
        var builder = new FakeDirectoryBuilder();
        var sample = builder.AddKeyFileSample(builder.AddSampleCompany());
        _store.AddFile(Path.Combine(Root, "lucja.zolc", "lzolc-nowak.sig"), LucjaSig.Value);
        _store.AddFile(Path.Combine(Root, "lucja.zolc", "stary.pfx"), [0x30, 0x03, 0x02, 0x01, 0x03]);
        _store.AddFile(Path.Combine(Root, "jan.delacruz", "jde.la.cruz.sig"), LucjaSig.Value);
        _store.AddFile(Path.Combine(Root, "g.brzeczyszczykiewicz", "gbrzeczyszczykiewicz.sig"), Sig(KeyFileSamples.Disabled, 0x6A13));
        _store.AddFile(Path.Combine(Root, "operator.it", "operator.sig"), Sig(KeyFileSamples.Jan, 0x6A14, SampleCertificateIdentity.None));
        _store.AddFile(Path.Combine(Root, "ktos.inny", "ktos.sig"), JanSig.Value);
        _store.AddFile(Path.Combine(Root, "a*)(sAMAccountName=*", "x.sig"), JanSig.Value);
        var rows = await ScanAsync(Options);

        var owners = await KeyFolderScanner.CheckOwnersAsync(builder.Session, builder.DomainDn, rows, Ct);

        Assert.Equal(rows.Count, owners.Count);
        var byFolder = owners.ToLookup(r => r.FolderName, StringComparer.Ordinal);
        Assert.Equal(KeyFolderOwnerState.NoAccount, byFolder["a*)(sAMAccountName=*"].Single().Owner);
        Assert.Equal(KeyFolderOwnerState.AccountDisabled, byFolder["g.brzeczyszczykiewicz"].Single().Owner);
        Assert.Equal(sample.Disabled, byFolder["g.brzeczyszczykiewicz"].Single().AccountDn);
        var jan = byFolder["jan.delacruz"].Single();
        Assert.Equal(KeyFolderOwnerState.OtherPerson, jan.Owner);
        Assert.Equal(sample.Jan, jan.AccountDn);
        Assert.Equal(KeyFolderOwnerState.NoAccount, byFolder["ktos.inny"].Single().Owner);
        Assert.Null(byFolder["ktos.inny"].Single().AccountDn);
        var lucja = byFolder["lucja.zolc"].ToList();
        Assert.Equal([KeyFolderOwnerState.Matches, KeyFolderOwnerState.NotChecked], lucja.Select(r => r.Owner));
        Assert.All(lucja, r => Assert.Equal(sample.Lucja, r.AccountDn));
        Assert.Equal(KeyFolderOwnerState.NotChecked, byFolder["operator.it"].Single().Owner);
        Assert.All(rows, r => Assert.Equal(KeyFolderOwnerState.NotChecked, r.Owner));
    }

    private void Seed()
    {
        var written = PkiSamples.Now.AddDays(-2);
        var lucja = Path.Combine(Root, "lucja.zolc");
        _store.AddFile(Path.Combine(lucja, "lzolc-nowak.sig"), LucjaSig.Value, written);
        _store.AddFile(Path.Combine(lucja, "lzolc-nowak.pfx"), [0x30, 0x03, 0x02, 0x01, 0x03], written);
        _store.AddFile(Path.Combine(lucja, "lzolc-nowak.bak_20260901_080000.sig"), LucjaSig.Value);
        _store.AddFile(Path.Combine(lucja, "lzolc-nowak.bak_20260901_080000.pfx"), [0x30, 0x03, 0x02, 0x01, 0x03]);
        _store.AddFile(Path.Combine(lucja, "lzolc-nowak.bak_20260801_070000.pfx"), [0x30, 0x03, 0x02, 0x01, 0x03]);
        _store.AddFile(Path.Combine(lucja, KeyFileNames.TemporaryFileName("lzolc-nowak.sig")), LucjaSig.Value);
        var jan = Path.Combine(Root, "jan.delacruz");
        _store.AddFile(Path.Combine(jan, "jde.la.cruz.pfx"), [0x30, 0x03, 0x02, 0x01, 0x03]);
        _store.AddFile(Path.Combine(jan, "jde.la.cruz_20260915_101500.sig"), JanSig.Value);
        _store.AddFile(Path.Combine(Root, "g.brzeczyszczykiewicz", "gbrzeczyszczykiewicz.sig"), "to nie jest plik .sig"u8.ToArray());
        _store.AddFile(Path.Combine(Root, KeyFileNames.LegacyLogsFolder, "eobo_audit.log"), "dziennik"u8.ToArray());
        _store.AddFile(Path.Combine(Root, KeyFileNames.LegacyLogsFolder, "zgubiony.sig"), JanSig.Value);
        _store.AddFile(Path.Combine(Root, "czytaj.txt"), "opis"u8.ToArray());
    }

    private async Task<List<FolderKeyFileRow>> ScanAsync(KeyFolderScanOptions options)
    {
        var rows = new List<FolderKeyFileRow>();
        await foreach (var batch in KeyFolderScanner.ScanAsync(_store, Root, options, Ct))
        {
            rows.AddRange(batch);
        }

        return rows;
    }

    private static DateTimeOffset Local(DateTime time) => new(time, TimeZoneInfo.Local.GetUtcOffset(time));

    /// <summary>A <c>.sig</c> of a sample person's signing certificate (a generated password: nothing here decrypts it).</summary>
    private static byte[] Sig(KeyFilePerson person, long serial, SampleCertificateIdentity identity = SampleCertificateIdentity.All)
    {
        var (der, key) = KeyFileSamples.IssueSigningCertificate(person, serial, identity);
        using (key)
        using (var password = KeyFilePassword.Generate(KeyFilePassword.DefaultLength))
        {
            return SigContainer.Write(der, key.Pkcs8, password, forcePasswordChange: false);
        }
    }
}
