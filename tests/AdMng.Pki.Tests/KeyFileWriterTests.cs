using AdMng.Core.Pki.KeyFiles;
using AdMng.Testing.Pki;

namespace AdMng.Pki.Tests;

/// <summary>
/// The write of a person's key files (docs/dev/p-certificate-services.md 3.3, <i>Files</i>) against <see cref="FakeKeyFileStore"/>:
/// temporary names, then the <c>.bak_&lt;time&gt;</c> renames, then the moves into place; a failure before the last move keeps
/// the old files and leaves no temporary file; the ownership re-check right before the write; the path checks.
/// </summary>
public sealed class KeyFileWriterTests : IDisposable
{
    private static readonly DateTimeOffset BackupTime = new(2026, 10, 13, 14, 5, 9, TimeSpan.FromHours(2));
    private static readonly string Folder = Path.Combine(KeyFileSamples.Root, "lucja.zolc");
    private static readonly string Pfx = Path.Combine(Folder, "lzolc-nowak.pfx");
    private static readonly string Sig = Path.Combine(Folder, "lzolc-nowak.sig");
    private static readonly string TemporaryPfx = Path.Combine(Folder, "lzolc-nowak.pfx.admng-tmp");
    private static readonly string TemporarySig = Path.Combine(Folder, "lzolc-nowak.sig.admng-tmp");
    private static readonly string BackupPfx = Path.Combine(Folder, "lzolc-nowak.bak_20261013_140509.pfx");
    private static readonly string BackupSig = Path.Combine(Folder, "lzolc-nowak.bak_20261013_140509.sig");

    private readonly FakeKeyFileStore _store = new();
    private readonly KeyFileWriter _writer;
    private readonly byte[] _certificate;
    private readonly HeldPrivateKey _key;
    private readonly KeyFilePassword _password = KeyFilePassword.Generate(12);

    public KeyFileWriterTests()
    {
        _writer = new KeyFileWriter(_store);
        (_certificate, _key) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Lucja, 0x6A02);
    }

    public void Dispose()
    {
        _key.Dispose();
        _password.Clear();
    }

    [Fact]
    public async Task Write_IntoANewFolder_WritesTemporaryFilesAndMovesThem()
    {
        var outcome = await _writer.WriteAsync(Request(), _key, _password, TestContext.Current.CancellationToken);

        Assert.True(outcome.Succeeded);
        Assert.Equal([Pfx, Sig], outcome.WrittenFiles);
        Assert.Empty(outcome.BackupFiles);
        Assert.Null(outcome.Error);
        Assert.Equal(
            ["Folder " + Folder, "Write " + TemporaryPfx, "Write " + TemporarySig, $"Move {TemporaryPfx} -> {Pfx}", $"Move {TemporarySig} -> {Sig}"],
            _store.Operations);
        Assert.Equal([Pfx, Sig], _store.Files);
        await AssertFilesOpenAsync();
    }

    [Fact]
    public async Task Write_OverEarlierFiles_RenamesThemToBak()
    {
        var (oldCertificate, oldKey) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Lucja, 0x6A01);
        byte[] oldSig;
        using (oldKey)
        {
            oldSig = SigContainer.Write(oldCertificate, oldKey.Pkcs8, _password, forcePasswordChange: false);
        }

        _store.AddFile(Pfx, [1, 2, 3]);
        _store.AddFile(Sig, oldSig);

        var outcome = await _writer.WriteAsync(Request(), _key, _password, TestContext.Current.CancellationToken);

        Assert.True(outcome.Succeeded);
        Assert.Equal([BackupPfx, BackupSig], outcome.BackupFiles);
        Assert.Equal(
            [
                "Folder " + Folder, "Write " + TemporaryPfx, "Write " + TemporarySig, $"Move {Pfx} -> {BackupPfx}", $"Move {Sig} -> {BackupSig}",
                $"Move {TemporaryPfx} -> {Pfx}", $"Move {TemporarySig} -> {Sig}",
            ],
            _store.Operations);
        Assert.Equal([1, 2, 3], _store.Content(BackupPfx));
        Assert.Equal(oldSig, _store.Content(BackupSig));
        await AssertFilesOpenAsync();
    }

    [Fact]
    public async Task Write_AFailureAtTheLastMove_KeepsTheOldFiles()
    {
        _store.AddFile(Pfx, [1]);
        _store.AddFile(Sig, OwnSig());
        var oldSig = _store.Content(Sig);
        _store.FailChange = operation => operation.StartsWith("Move " + TemporarySig, StringComparison.Ordinal) ? KeyFileErrorKind.Locked : null;

        var outcome = await _writer.WriteAsync(Request(), _key, _password, TestContext.Current.CancellationToken);

        Assert.False(outcome.Succeeded);
        Assert.Equal(KeyFileErrorKind.Locked, outcome.Error);
        Assert.Empty(outcome.WrittenFiles);
        Assert.Equal([Pfx, Sig], _store.Files);
        Assert.Equal([1], _store.Content(Pfx));
        Assert.Equal(oldSig, _store.Content(Sig));
        Assert.Equal(
            [
                $"Move {Pfx} -> {TemporaryPfx}", $"Move {BackupSig} -> {Sig}", $"Move {BackupPfx} -> {Pfx}",
                "Delete " + TemporaryPfx, "Delete " + TemporarySig,
            ],
            _store.Operations.TakeLast(5));
    }

    [Fact]
    public async Task Write_ALockedOldFile_IsALockedRowAndChangesNothing()
    {
        _store.AddFile(Pfx, [1]);
        _store.AddFile(Sig, OwnSig());
        _store.LockedFiles.Add(Pfx);

        var outcome = await _writer.WriteAsync(Request(), _key, _password, TestContext.Current.CancellationToken);

        Assert.Equal(KeyFileErrorKind.Locked, outcome.Error);
        Assert.Equal([Pfx, Sig], _store.Files);
        Assert.Equal([1], _store.Content(Pfx));
    }

    [Fact]
    public async Task Write_AFailedTemporaryWrite_LeavesNothing()
    {
        _store.FailChange = operation => operation == "Write " + TemporarySig ? KeyFileErrorKind.Io : null;

        var outcome = await _writer.WriteAsync(Request(), _key, _password, TestContext.Current.CancellationToken);

        Assert.Equal(KeyFileErrorKind.Io, outcome.Error);
        Assert.Empty(_store.Files);
        Assert.Equal("Delete " + TemporaryPfx, _store.Operations[^1]);
    }

    [Fact]
    public async Task Write_DeletesAStaleTemporaryFileFirst()
    {
        _store.AddFile(TemporarySig, [9, 9, 9]);

        var outcome = await _writer.WriteAsync(Request(), _key, _password, TestContext.Current.CancellationToken);

        Assert.True(outcome.Succeeded);
        Assert.Contains("Delete " + TemporarySig, _store.Operations);
        Assert.Equal([Pfx, Sig], _store.Files);
    }

    [Fact]
    public async Task Write_TheFolderOfAnotherPerson_IsRefusedBeforeAnyWrite()
    {
        var (janCertificate, janKey) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Jan, 0x6B01);
        using (janKey)
        {
            _store.AddFile(Sig, SigContainer.Write(janCertificate, janKey.Pkcs8, _password, forcePasswordChange: false));
        }

        var outcome = await _writer.WriteAsync(Request(), _key, _password, TestContext.Current.CancellationToken);

        Assert.False(outcome.Succeeded);
        Assert.Null(outcome.Error);
        Assert.Equal(KeyFileOwnerVerdict.Mismatch, outcome.OwnerMismatch?.Verdict);
        Assert.Empty(_store.Operations);
    }

    [Fact]
    public async Task Write_AFolderWithoutProof_NeedsTheOperatorsTick()
    {
        _store.AddFile(Pfx, [1]);

        var refused = await _writer.WriteAsync(Request(), _key, _password, TestContext.Current.CancellationToken);
        var confirmed = await _writer.WriteAsync(Request() with { OwnerConfirmed = true }, _key, _password, TestContext.Current.CancellationToken);

        Assert.Equal(KeyFileOwnerVerdict.NoProof, refused.OwnerMismatch?.Verdict);
        Assert.True(confirmed.Succeeded);
        Assert.Equal([BackupPfx], confirmed.BackupFiles);
    }

    [Fact]
    public async Task Write_WithoutAnExpectedOwner_SkipsTheCheck()
    {
        _store.AddFile(Pfx, [1]);

        var outcome = await _writer.WriteAsync(Request() with { ExpectedOwner = null }, _key, _password, TestContext.Current.CancellationToken);

        Assert.True(outcome.Succeeded);
    }

    [Fact]
    public async Task Write_OnlyTheSig()
    {
        var outcome = await _writer.WriteAsync(Request() with { Pfx = null, SigForcePasswordChange = true }, _key, _password, TestContext.Current.CancellationToken);

        Assert.Equal([Sig], outcome.WrittenFiles);
        Assert.Equal([Sig], _store.Files);
        Assert.Equal(SigContainer.FlagForcePasswordChange, SigContainer.Read(_store.Content(Sig)).Flag);
    }

    [Fact]
    public async Task Write_OnlyTheTripleDesPfx()
    {
        var outcome = await _writer.WriteAsync(Request() with { WriteSig = false, Pfx = KeyFilePfxEncryption.TripleDesSha1 }, _key, _password, TestContext.Current.CancellationToken);

        Assert.Equal([Pfx], outcome.WrittenFiles);
        using var content = await _writer.ReadPfxAsync(Pfx, _password, TestContext.Current.CancellationToken);
        Assert.Equal(KeyFilePfxEncryption.TripleDesSha1, content.Encryption);
    }

    [Fact]
    public async Task Write_NothingToWrite_IsAnArgumentError()
    {
        await Assert.ThrowsAsync<ArgumentException>(
            () => _writer.WriteAsync(Request() with { WriteSig = false, Pfx = null }, _key, _password, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Write_ANameWindowsRefuses_WritesNothing()
    {
        var reserved = Path.Combine(KeyFileSamples.Root, "CON");
        var deep = Path.Combine(KeyFileSamples.Root, new string('k', 240));

        var invalid = await _writer.WriteAsync(Request() with { FolderPath = reserved }, _key, _password, TestContext.Current.CancellationToken);
        var tooLong = await _writer.WriteAsync(Request() with { FolderPath = deep }, _key, _password, TestContext.Current.CancellationToken);

        Assert.Equal(KeyFileErrorKind.InvalidName, invalid.Error);
        Assert.Equal(KeyFileErrorKind.PathTooLong, tooLong.Error);
        Assert.Empty(_store.Operations);
    }

    [Fact]
    public async Task Write_Cancelled_IsCancelledWithoutTemporaryFiles()
    {
        using var cancellation = new CancellationTokenSource();
        _store.FailChange = operation =>
        {
            if (operation == "Write " + TemporaryPfx)
            {
                cancellation.Cancel();
            }

            return null;
        };

        var outcome = await _writer.WriteAsync(Request(), _key, _password, cancellation.Token);
        var before = await _writer.WriteAsync(Request(), _key, _password, new CancellationToken(canceled: true));

        Assert.Equal(KeyFileErrorKind.Cancelled, outcome.Error);
        Assert.Equal(KeyFileErrorKind.Cancelled, before.Error);
        Assert.Empty(_store.Files);
    }

    [Fact]
    public async Task Write_DisposesNeitherTheKeyNorThePassword()
    {
        await _writer.WriteAsync(Request(), _key, _password, TestContext.Current.CancellationToken);

        Assert.False(_key.IsDisposed);
        Assert.False(_password.IsCleared);
    }

    [Fact]
    public async Task ReadPfxAsync_ReadsWithThePassword()
    {
        await _writer.WriteAsync(Request(), _key, _password, TestContext.Current.CancellationToken);
        using var wrong = KeyFilePassword.Generate(12);

        using var ok = await _writer.ReadPfxAsync(Pfx, _password, TestContext.Current.CancellationToken);
        using var refused = await _writer.ReadPfxAsync(Pfx, wrong, TestContext.Current.CancellationToken);

        Assert.Equal(PfxReadStatus.Ok, ok.Status);
        Assert.Equal(_certificate, ok.CertificateDer);
        Assert.Equal(PfxReadStatus.WrongPassword, refused.Status);
        var missing = await Assert.ThrowsAsync<KeyFileException>(() => _writer.ReadPfxAsync(Path.Combine(Folder, "brak.pfx"), _password, TestContext.Current.CancellationToken));
        Assert.Equal(KeyFileErrorKind.NotFound, missing.Kind);
    }

    [Fact]
    public void TheOutcomes_AreValueFree()
    {
        var outcome = new KeyFileWriteOutcome(true) { WrittenFiles = [Pfx, Sig], BackupFiles = [BackupPfx] };

        Assert.DoesNotContain("lzolc", outcome.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("lucja", Request().ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private KeyFileWriteRequest Request() => new(Folder, KeyFileNames.Layout(KeyFileSamples.Lucja), _certificate)
    {
        Chain = KeyFileSamples.SigningChain,
        FriendlyName = "EOBO - Łucja Żółć-Nowak",
        BackupTime = BackupTime,
        ExpectedOwner = KeyFileSamples.Lucja,
    };

    private byte[] OwnSig()
    {
        var (certificate, key) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Lucja, 0x6A01);
        using (key)
        {
            return SigContainer.Write(certificate, key.Pkcs8, _password, forcePasswordChange: false);
        }
    }

    private async Task AssertFilesOpenAsync()
    {
        using var key = SigContainer.Decrypt(_store.Content(Sig), _password);
        Assert.NotNull(key);
        Assert.True(key.Span.SequenceEqual(_key.Pkcs8));
        using var pfx = await _writer.ReadPfxAsync(Pfx, _password, TestContext.Current.CancellationToken);
        Assert.Equal(PfxReadStatus.Ok, pfx.Status);
        Assert.Equal(KeyFilePfxEncryption.Aes256Sha256, pfx.Encryption);
        Assert.Equal([PkiSamples.IssuingCaDer, PkiSamples.RootCaDer], pfx.Chain);
    }
}
