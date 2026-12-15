using AdMng.Core.Pki.KeyFiles;
using AdMng.Testing.Pki;

namespace AdMng.Core.Tests.Pki.KeyFiles;

/// <summary>
/// The ownership rule of docs/dev/p-certificate-services.md 3.3: the certificate in the folder's <c>.sig</c> (SID, else UPN,
/// else e-mail), else the old scripts' <c>_owner.txt</c>, an empty folder, and a folder without proof; and the live read of a
/// person folder through <see cref="IKeyFileStore"/>.
/// </summary>
public sealed class KeyFileOwnerTests : IDisposable
{
    private static readonly KeyFilePerson Lucja = KeyFileSamples.Lucja;
    private static readonly KeyFileLayout LucjaLayout = KeyFileNames.Layout(Lucja);
    private readonly KeyFilePassword _password = KeyFilePassword.FromTyped(PkiSamples.SamplePassword);

    public void Dispose() => _password.Clear();

    [Fact]
    public void Check_AMissingOrEmptyFolder_IsFine()
    {
        Assert.Equal(KeyFileOwnerVerdict.EmptyFolder, KeyFileOwner.Check(KeyFolderState.Missing, LucjaLayout, Lucja).Verdict);
        Assert.Equal(KeyFileOwnerVerdict.EmptyFolder, KeyFileOwner.Check(new KeyFolderState(true, []), LucjaLayout, Lucja).Verdict);
        Assert.Equal(KeyFileOwnerVerdict.EmptyFolder, KeyFileOwner.Check(Folder(("lzolc-nowak.sig.admng-tmp", null)), LucjaLayout, Lucja).Verdict);
        Assert.Equal(KeyFileOwnerVerdict.NoProof, KeyFileOwner.Check(Folder(("lzolc-nowak.sig.admng-tmp", null), ("x.txt", null)), LucjaLayout, Lucja).Verdict);
    }

    [Fact]
    public void Check_AFolderWithOnlyTheOperatingSystemsFiles_IsEmpty()
    {
        // desktop.ini and Thumbs.db (hidden and system on Windows), .DS_Store and AppleDouble files (macOS on a share): the store
        // lists them, but they are no content of a person folder – the operator need not tick such a folder.
        var metadata = Folder(("desktop.ini", null), ("THUMBS.DB", null), (".DS_Store", null), ("._lzolc-nowak.sig", null));

        Assert.Equal(KeyFileOwnerVerdict.EmptyFolder, KeyFileOwner.Check(metadata, LucjaLayout, Lucja).Verdict);
        Assert.Equal(KeyFileOwnerVerdict.EmptyFolder, KeyFileOwner.Check(Folder((".DS_Store", null), ("lzolc-nowak.pfx.admng-tmp", null)), LucjaLayout, Lucja).Verdict);
        Assert.Equal(KeyFileOwnerVerdict.NoProof, KeyFileOwner.Check(Folder((".DS_Store", null), ("lzolc-nowak.pfx", null)), LucjaLayout, Lucja).Verdict);
        Assert.Equal(KeyFileOwnerVerdict.Matches, KeyFileOwner.Check(Folder(("desktop.ini", null), ("lzolc-nowak.sig", Sig(Lucja))), LucjaLayout, Lucja).Verdict);
    }

    [Theory]
    [InlineData("desktop.ini", true)]
    [InlineData("Desktop.INI", true)]
    [InlineData("Thumbs.db", true)]
    [InlineData(".DS_Store", true)]
    [InlineData("._lzolc-nowak.sig", true)]
    [InlineData("lzolc-nowak.sig", false)]
    [InlineData("_owner.txt", false)]
    [InlineData(".sig", false)]
    [InlineData("desktop.ini.sig", false)]
    public void IsSystemMetadata_NamesTheOperatingSystemsFiles(string name, bool expected) =>
        Assert.Equal(expected, KeyFileNames.IsSystemMetadata(name));

    [Fact]
    public void Check_TheSidOfTheCertificate_Decides()
    {
        var own = Folder(("lzolc-nowak.sig", Sig(Lucja)));
        var reused = Lucja with { ObjectSid = "S-1-5-21-3623811015-3361044348-30300820-9999" };

        var matches = KeyFileOwner.Check(own, LucjaLayout, Lucja);
        var mismatch = KeyFileOwner.Check(own, LucjaLayout, reused);

        Assert.Equal(new KeyFileOwnerResult(KeyFileOwnerVerdict.Matches, KeyFileOwnerEvidence.CertificateSid) { EvidenceFileName = "lzolc-nowak.sig" }, matches);
        Assert.Equal(KeyFileOwnerVerdict.Mismatch, mismatch.Verdict);
        Assert.Equal(KeyFileOwnerEvidence.CertificateSid, mismatch.Evidence);
    }

    [Fact]
    public void Check_TheSanSidUrl_CountsWithoutTheExtension()
    {
        var file = Sig(Lucja, SampleCertificateIdentity.Sid);
        var withoutExtension = file with { Certificate = file.Certificate! with { SidExtension = null } };

        var result = KeyFileOwner.Check(Folder(("lzolc-nowak.sig", withoutExtension)), LucjaLayout, Lucja);

        Assert.Equal(KeyFileOwnerEvidence.CertificateSid, result.Evidence);
        Assert.Equal(KeyFileOwnerVerdict.Matches, result.Verdict);
    }

    [Fact]
    public void Check_WithoutASid_TheUpnDecides()
    {
        var folder = Folder(("lzolc-nowak.sig", Sig(Lucja, SampleCertificateIdentity.Upn | SampleCertificateIdentity.SanMail)));

        var matches = KeyFileOwner.Check(folder, LucjaLayout, Lucja);
        var other = KeyFileOwner.Check(folder, LucjaLayout, Lucja with { UserPrincipalName = "LUCJA.ZOLC@contoso.test" });
        var mismatch = KeyFileOwner.Check(folder, LucjaLayout, Lucja with { UserPrincipalName = "lucja.zolc@fabrikam.test" });

        Assert.Equal((KeyFileOwnerVerdict.Matches, KeyFileOwnerEvidence.CertificateUpn), (matches.Verdict, matches.Evidence));
        Assert.Equal(KeyFileOwnerVerdict.Matches, other.Verdict);
        Assert.Equal((KeyFileOwnerVerdict.Mismatch, KeyFileOwnerEvidence.CertificateUpn), (mismatch.Verdict, mismatch.Evidence));
    }

    [Fact]
    public void Check_WithoutASidAndAUpn_TheMailDecides()
    {
        var san = Folder(("lzolc-nowak.sig", Sig(Lucja, SampleCertificateIdentity.SanMail)));
        var subject = Folder(("lzolc-nowak.sig", Sig(Lucja, SampleCertificateIdentity.SubjectMail)));
        var otherMail = Lucja with { Mail = "l.nowak@contoso.test" };

        Assert.Equal((KeyFileOwnerVerdict.Matches, KeyFileOwnerEvidence.CertificateMail), Pair(KeyFileOwner.Check(san, LucjaLayout, Lucja)));
        Assert.Equal((KeyFileOwnerVerdict.Matches, KeyFileOwnerEvidence.CertificateMail), Pair(KeyFileOwner.Check(subject, LucjaLayout, Lucja)));
        Assert.Equal((KeyFileOwnerVerdict.Mismatch, KeyFileOwnerEvidence.CertificateMail), Pair(KeyFileOwner.Check(subject, LucjaLayout, otherMail)));
    }

    [Fact]
    public void Check_AnIdentityTheAccountLacks_FallsToTheNextOne()
    {
        var folder = Folder(("lzolc-nowak.sig", Sig(Lucja)));

        var noSid = KeyFileOwner.Check(folder, LucjaLayout, Lucja with { ObjectSid = null });
        var nothing = KeyFileOwner.Check(folder, LucjaLayout, Lucja with { ObjectSid = null, UserPrincipalName = null, Mail = null });

        Assert.Equal((KeyFileOwnerVerdict.Matches, KeyFileOwnerEvidence.CertificateUpn), Pair(noSid));
        Assert.Equal((KeyFileOwnerVerdict.NoProof, KeyFileOwnerEvidence.None), Pair(nothing));
    }

    [Fact]
    public void Check_TheOwnSigWins_OverAnotherOne()
    {
        var folder = Folder(("lzolc-nowak.sig", Sig(Lucja)), ("jde.la.cruz.sig", Sig(KeyFileSamples.Jan)));

        var result = KeyFileOwner.Check(folder, LucjaLayout, Lucja);

        Assert.Equal(KeyFileOwnerVerdict.Matches, result.Verdict);
        Assert.Equal("lzolc-nowak.sig", result.EvidenceFileName);
    }

    [Fact]
    public void Check_WithoutTheOwnSig_AnyOtherSigOfAnotherPerson_IsAMismatch()
    {
        var folder = Folder(("a-lucja.sig", Sig(Lucja)), ("b-jan.sig", Sig(KeyFileSamples.Jan)));

        var result = KeyFileOwner.Check(folder, LucjaLayout, Lucja);

        Assert.Equal((KeyFileOwnerVerdict.Mismatch, KeyFileOwnerEvidence.CertificateSid), Pair(result));
        Assert.Equal("b-jan.sig", result.EvidenceFileName);
        Assert.Equal(KeyFileOwnerVerdict.Matches, KeyFileOwner.Check(Folder(("a-lucja.sig", Sig(Lucja))), LucjaLayout, Lucja).Verdict);
    }

    [Fact]
    public void Check_BackupAndUnreadableSigs_AreNoProof()
    {
        var folder = Folder(
            ("lzolc-nowak.bak_20260101_120000.sig", Sig(KeyFileSamples.Jan)),
            ("lzolc-nowak.sig", new SigFile(SigReadStatus.Unreadable)),
            ("lzolc-nowak.pfx", null));

        Assert.Equal((KeyFileOwnerVerdict.NoProof, KeyFileOwnerEvidence.None), Pair(KeyFileOwner.Check(folder, LucjaLayout, Lucja)));
    }

    [Fact]
    public void Check_TheScriptsAlternativeSig_IsProof()
    {
        var own = Folder(("lzolc-nowak.sig", new SigFile(SigReadStatus.Unreadable)), ("lzolc-nowak_20260101_120000.sig", Sig(Lucja)));
        var other = Folder(("lzolc-nowak_20260101_120000.sig", Sig(KeyFileSamples.Jan)));

        Assert.Equal(KeyFileOwnerVerdict.Matches, KeyFileOwner.Check(own, LucjaLayout, Lucja).Verdict);
        Assert.Equal(KeyFileOwnerVerdict.Mismatch, KeyFileOwner.Check(other, LucjaLayout, Lucja).Verdict);
    }

    [Fact]
    public void Check_AHandMadeSigWithAnUnknownHeader_IsProof()
    {
        var file = Sig(Lucja) with { Status = SigReadStatus.UnknownHeader, Flag = null, DeclaredLength = null };

        Assert.Equal(KeyFileOwnerVerdict.Matches, KeyFileOwner.Check(Folder(("lzolc-nowak.sig", file)), LucjaLayout, Lucja).Verdict);
    }

    [Fact]
    public void Check_ALonePfx_IsNoProof()
    {
        var result = KeyFileOwner.Check(Folder(("lzolc-nowak.pfx", null)), LucjaLayout, Lucja);

        Assert.Equal(new KeyFileOwnerResult(KeyFileOwnerVerdict.NoProof, KeyFileOwnerEvidence.None), result);
    }

    [Theory]
    [InlineData("SamAccountName=lucja.zolc\nUserPrincipalName=\nMail=", KeyFileOwnerVerdict.Matches)]
    [InlineData("SamAccountName=inny.login\nUserPrincipalName=LUCJA.ZOLC@contoso.test", KeyFileOwnerVerdict.Matches)]
    [InlineData("Mail= lucja.zolc-nowak@contoso.test ", KeyFileOwnerVerdict.Matches)]
    [InlineData("SamAccountName=lucja.zolc2\nUserPrincipalName=lucja.zolc2@contoso.test\nMail=x@contoso.test", KeyFileOwnerVerdict.Mismatch)]
    [InlineData("# tylko komentarz\nDisplayName=Łucja Żółć-Nowak", KeyFileOwnerVerdict.NoProof)]
    public void Check_WithoutASig_TheOldMarkerDecides(string marker, KeyFileOwnerVerdict expected)
    {
        var folder = Folder(("lzolc-nowak.pfx", null), (KeyFileOwner.LegacyMarkerFileName, null)) with { LegacyMarkerText = marker };

        var result = KeyFileOwner.Check(folder, LucjaLayout, Lucja);

        Assert.Equal(expected, result.Verdict);
        Assert.Equal(expected == KeyFileOwnerVerdict.NoProof ? KeyFileOwnerEvidence.None : KeyFileOwnerEvidence.LegacyMarker, result.Evidence);
    }

    [Fact]
    public void Check_AReadableSig_GoesBeforeTheMarker()
    {
        var folder = Folder(("lzolc-nowak.sig", Sig(Lucja)), (KeyFileOwner.LegacyMarkerFileName, null)) with
        {
            LegacyMarkerText = "SamAccountName=ktos.inny",
        };

        Assert.Equal((KeyFileOwnerVerdict.Matches, KeyFileOwnerEvidence.CertificateSid), Pair(KeyFileOwner.Check(folder, LucjaLayout, Lucja)));
    }

    [Fact]
    public void ParseLegacyMarker_ReadsTheScriptsFormat()
    {
        const string text = "\uFEFF# Plik właściciela folderu\r\n# nie edytuj\r\n#\r\nSamAccountName=lucja.zolc\r\nUserPrincipalName=lucja.zolc@contoso.test\r\n"
            + "mail = lucja.zolc-nowak@contoso.test\r\nDisplayName=Łucja Żółć-Nowak\r\nFirstGeneratedAt=2025-01-02 10:11:12\r\nSamAccountName=drugi\r\nbez znaku równości\r\n";

        var marker = KeyFileOwner.ParseLegacyMarker(text);

        Assert.Equal(new LegacyOwnerMarker("lucja.zolc", "lucja.zolc@contoso.test", "lucja.zolc-nowak@contoso.test"), marker);
        Assert.Null(KeyFileOwner.ParseLegacyMarker("# nic\nDisplayName=x\nMail=\n"));
        Assert.Null(KeyFileOwner.ParseLegacyMarker(string.Empty));
        Assert.Equal(new LegacyOwnerMarker(null, null, "a@contoso.test"), KeyFileOwner.ParseLegacyMarker("MAIL=a@contoso.test"));
    }

    [Fact]
    public async Task ReadFolderAsync_ReadsTheFolderLive()
    {
        var store = new FakeKeyFileStore();
        var folder = Path.Combine(KeyFileSamples.Root, "lucja.zolc");
        var sig = SigBytes(Lucja, SampleCertificateIdentity.All);
        store.AddFile(Path.Combine(folder, "lzolc-nowak.sig"), sig);
        store.AddFile(Path.Combine(folder, "lzolc-nowak.pfx"), [1, 2, 3]);
        store.AddFile(Path.Combine(folder, "lzolc-nowak.bak_20260101_120000.sig"), sig);
        store.AddFile(Path.Combine(folder, "lzolc-nowak_20260101_120000.sig"), sig);
        store.AddFile(Path.Combine(folder, KeyFileNames.TemporaryFileName("lzolc-nowak.sig")), sig);
        store.AddFile(Path.Combine(folder, "_OWNER.txt"), "\uFEFFSamAccountName=lucja.zolc\n"u8.ToArray());
        store.AddFile(Path.Combine(folder, "stary", "x.sig"), sig);

        var state = await KeyFileOwner.ReadFolderAsync(store, folder, TestContext.Current.CancellationToken);

        Assert.True(state.Exists);
        Assert.Equal(
            ["lzolc-nowak.bak_20260101_120000.sig", "lzolc-nowak.pfx", "lzolc-nowak.sig", "lzolc-nowak.sig.admng-tmp", "lzolc-nowak_20260101_120000.sig", "_OWNER.txt"],
            state.FileNames);
        Assert.Equal(["lzolc-nowak.sig", "lzolc-nowak_20260101_120000.sig"], state.SigFiles.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(SigReadStatus.Valid, state.SigFiles["LZOLC-NOWAK.SIG"].Status);
        Assert.Equal("SamAccountName=lucja.zolc", state.LegacyMarkerText?.Trim('\uFEFF', '\n'));
        Assert.Equal(KeyFileOwnerVerdict.Matches, KeyFileOwner.Check(state, LucjaLayout, Lucja).Verdict);
    }

    [Fact]
    public async Task ReadFolderAsync_AnAppleDoubleSig_IsNoSig_AndTheOperatingSystemsFilesLeaveTheFolderEmpty()
    {
        var store = new FakeKeyFileStore();
        var folder = Path.Combine(KeyFileSamples.Root, "lucja.zolc");
        store.AddFile(Path.Combine(folder, "._lzolc-nowak.sig"), [0x00, 0x05, 0x16, 0x07]);
        store.AddFile(Path.Combine(folder, ".DS_Store"), [0x00, 0x00, 0x00, 0x01]);
        store.AddFile(Path.Combine(folder, "Thumbs.db"), [0xD0, 0xCF]);

        var state = await KeyFileOwner.ReadFolderAsync(store, folder, TestContext.Current.CancellationToken);

        Assert.Equal(3, state.FileNames.Count);
        Assert.Empty(state.SigFiles);
        Assert.Equal(KeyFileOwnerVerdict.EmptyFolder, KeyFileOwner.Check(state, LucjaLayout, Lucja).Verdict);
    }

    [Fact]
    public async Task ReadFolderAsync_AMissingFolder_IsMissing()
    {
        var state = await KeyFileOwner.ReadFolderAsync(new FakeKeyFileStore(), Path.Combine(KeyFileSamples.Root, "brak"), TestContext.Current.CancellationToken);

        Assert.Same(KeyFolderState.Missing, state);
    }

    [Fact]
    public async Task ReadFolderAsync_ALockedOrLargeFile_IsUnreadable()
    {
        var store = new FakeKeyFileStore();
        var folder = Path.Combine(KeyFileSamples.Root, "lucja.zolc");
        store.AddFile(Path.Combine(folder, "lzolc-nowak.sig"), [1]);
        store.AddFile(Path.Combine(folder, "duzy.sig"), new byte[SigContainer.MaxFileSize + 1]);
        store.AddFile(Path.Combine(folder, KeyFileOwner.LegacyMarkerFileName), "SamAccountName=x"u8.ToArray());
        store.LockedFiles.Add(Path.Combine(folder, "lzolc-nowak.sig"));
        store.LockedFiles.Add(Path.Combine(folder, KeyFileOwner.LegacyMarkerFileName));

        var state = await KeyFileOwner.ReadFolderAsync(store, folder, TestContext.Current.CancellationToken);

        Assert.All(state.SigFiles.Values, s => Assert.Equal(SigReadStatus.Unreadable, s.Status));
        Assert.Equal(2, state.SigFiles.Count);
        Assert.Null(state.LegacyMarkerText);
        Assert.Equal(KeyFileOwnerVerdict.NoProof, KeyFileOwner.Check(state, LucjaLayout, Lucja).Verdict);
    }

    [Fact]
    public async Task ReadFolderAsync_IsCancellable()
    {
        var store = new FakeKeyFileStore();
        store.AddFolder(Path.Combine(KeyFileSamples.Root, "lucja.zolc"));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => KeyFileOwner.ReadFolderAsync(store, Path.Combine(KeyFileSamples.Root, "lucja.zolc"), new CancellationToken(canceled: true)));
    }

    private static (KeyFileOwnerVerdict, KeyFileOwnerEvidence) Pair(KeyFileOwnerResult result) => (result.Verdict, result.Evidence);

    private SigFile Sig(KeyFilePerson person, SampleCertificateIdentity identity = SampleCertificateIdentity.All) =>
        SigContainer.Read(SigBytes(person, identity));

    private byte[] SigBytes(KeyFilePerson person, SampleCertificateIdentity identity)
    {
        var (der, key) = KeyFileSamples.IssueSigningCertificate(person, identity: identity);
        using (key)
        {
            return SigContainer.Write(der, key.Pkcs8, _password, forcePasswordChange: false);
        }
    }

    private static KeyFolderState Folder(params (string Name, SigFile? Sig)[] files) =>
        new(true, [.. files.Select(f => f.Name)])
        {
            SigFiles = files.Where(f => f.Sig is not null).ToDictionary(f => f.Name, f => f.Sig!, StringComparer.OrdinalIgnoreCase),
        };
}
