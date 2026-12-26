using System.Globalization;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Pki;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing.Pki;

namespace AdMng.Presentation.Tests.Pki.Certificates;

/// <summary>
/// <i>Utwórz .sig z pliku .pfx…</i> (docs/dev/p-certificate-services.md 3.3) over the fake key-file store with the real writer and
/// <c>.pfx</c> reader: the certificate and the account of the file, the folder's owner and its tick, the earlier files kept as
/// <c>.bak</c>, the passwords (the <c>.pfx</c>'s own, a new random or typed one, a new <c>.pfx</c>), the errors of reading and the
/// language switch.
/// </summary>
public sealed class CertificatesSigFromPfxPageTests
{
    private const string PfxPassword = "Haslo-Pfx-Testowe-26";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(CertificatesHarness Harness, CertificatesSigFromPfxPageViewModel Page)> CreateAsync()
    {
        var h = await CertificatesHarness.CreateAsync();
        return (h, new CertificatesSigFromPfxPageViewModel(h.WindowServices()));
    }

    /// <summary>A <c>.pfx</c> of <paramref name="person"/>'s signing certificate in their folder; returns its path and the certificate.</summary>
    private static (string Path, byte[] Certificate) AddPfx(CertificatesHarness h, KeyFilePerson person, long serial = 0x6B01)
    {
        var (certificate, key) = KeyFileSamples.IssueSigningCertificate(person, serial);
        using (key)
        using (var password = KeyFilePassword.FromTyped(PfxPassword))
        {
            var path = CertificatesHarness.KeyFile(person, ".pfx");
            h.Files.AddFile(path, KeyFilePkcs12.Build(certificate, [], key, password, Pkcs12Parameters.Aes256, "EOBO - " + person.DisplayName));
            return (path, certificate);
        }
    }

    private static async Task<TestPasswordInput> OpenAsync(CertificatesSigFromPfxPageViewModel page, string path, string password = PfxPassword)
    {
        // A new file clears the password boxes, so the password is typed after the page shows the file.
        await page.ActivateAsync(new PkiPageRequest(PkiPageKind.SigFromPfx) { Path = path });
        var box = new TestPasswordInput(password);
        page.PfxPasswordInput = box;
        await page.ReadCommand.ExecuteAsync(null);
        return box;
    }

    private static string Sig(string pfxPath) => Path.ChangeExtension(pfxPath, KeyFileNames.SigExtension);

    private static bool Opens(CertificatesHarness h, string sigPath, string password)
    {
        using var typed = KeyFilePassword.FromTyped(password);
        using var key = SigContainer.Decrypt(h.Files.Content(sigPath)!, typed);
        return key is not null;
    }

    private static void Choose(CertificatesSigFromPfxPageViewModel page, SigPasswordChoice choice) =>
        page.SelectedPasswordChoice = page.PasswordChoices.Single(o => o.Value == choice);

    [Fact]
    public async Task ALonePfx_ShowsItsCertificate_NeedsTheTick_AndGetsItsSigNextToIt()
    {
        var (h, page) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        var (path, certificate) = AddPfx(h, KeyFileSamples.Lucja);
        Assert.False(page.ReadCommand.CanExecute(null));
        h.CertificateDialogs.PfxFiles.Enqueue(path);
        await page.ActivateAsync(null);
        await page.ChoosePfxCommand.ExecuteAsync(null);
        Assert.Equal(path, page.PfxPath);

        var box = new TestPasswordInput(PfxPassword);
        page.PfxPasswordInput = box;
        await page.ReadCommand.ExecuteAsync(null);

        Assert.True(page.IsRead);
        Assert.True(box.Cleared);
        Assert.Contains("Łucja", page.SubjectText, StringComparison.Ordinal);
        Assert.NotEmpty(page.ValidityText);
        Assert.Empty(page.ValidityWarning);
        Assert.NotEmpty(page.SerialText);
        Assert.Contains("Łucja Żółć-Nowak", page.AccountText, StringComparison.Ordinal);
        Assert.True(page.NeedsOwnerConfirmation);
        Assert.False(page.WriteCommand.CanExecute(null));
        Assert.Equal("W folderze są pliki, ale nic nie wskazuje, czyje. Sprawdź to przed zapisem.", page.OwnerText);

        page.IsOwnerConfirmed = true;
        Assert.True(page.WriteCommand.CanExecute(null));
        page.ForcePasswordChange = true;
        await page.WriteCommand.ExecuteAsync(null);

        var written = SigContainer.Read(h.Files.Content(Sig(path))!);
        Assert.True(written.ForcesPasswordChange);
        Assert.Equal(certificate, written.CertificateDer);
        Assert.True(Opens(h, Sig(path), PfxPassword));
        Assert.Contains(".sig", page.ResultText, StringComparison.Ordinal);
        Assert.False(page.IsRead);
        Assert.Empty(page.HeldPasswords);
        Assert.False(h.Session.HasUnhandedPasswords);
        page.ShowFolderCommand.Execute(null);
        Assert.Equal([Sig(path)], h.CertificateDialogs.ShownInFolder);

        page.NextPfxCommand.Execute(null);
        Assert.Null(page.PfxPath);
        Assert.Empty(page.ResultText);
        Assert.Empty(page.SubjectText);
    }

    [Fact]
    public async Task AnEarlierSig_ProvesTheOwner_AndIsKeptAsBak()
    {
        var (h, page) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        var earlier = h.AddKeyFile(KeyFileSamples.Lucja, KeyFileSamples.Lucja.SamAccountName, withPfx: false);
        var before = h.Files.Content(earlier)!;
        var (path, _) = AddPfx(h, KeyFileSamples.Lucja);

        await OpenAsync(page, path);

        Assert.False(page.NeedsOwnerConfirmation);
        Assert.Equal("Pliki w folderze należą do tej osoby.", page.OwnerText);
        await page.WriteCommand.ExecuteAsync(null);

        Assert.Contains("bak", page.ResultText, StringComparison.OrdinalIgnoreCase);
        var backup = Assert.Single(h.Files.Files, f => f.Contains(".bak_", StringComparison.Ordinal));
        Assert.Equal(before, h.Files.Content(backup));
        Assert.True(Opens(h, Sig(path), PfxPassword));
    }

    [Fact]
    public async Task ANewRandomPassword_AndANewPfx_AreKeptUntilShownOrCopied()
    {
        var (h, page) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        var (path, _) = AddPfx(h, KeyFileSamples.Lucja);
        await OpenAsync(page, path);
        page.IsOwnerConfirmed = true;
        Choose(page, SigPasswordChoice.Generate);
        Assert.False(page.IsTypedChoice);
        Assert.NotEmpty(page.KeepsPfxPasswordHint);
        page.WritePfx = true;
        Assert.Empty(page.KeepsPfxPasswordHint);
        page.SelectedEncryption = page.EncryptionOptions.Single(o => o.Value == KeyFilePfxEncryption.TripleDesSha1);
        Assert.NotEmpty(page.EncryptionWarning);

        await page.WriteCommand.ExecuteAsync(null);

        var row = Assert.Single(page.HeldPasswords);
        Assert.Equal(KeyFilePassword.Mask, row.PasswordText);
        Assert.EndsWith(".sig", row.FileName, StringComparison.Ordinal);
        Assert.True(h.Session.HasUnhandedPasswords);
        Assert.True(h.Session.NeedsCloseConfirmation);
        h.B2.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await h.Session.ConfirmCloseAsync(IssuanceCloseReason.CloseCertificatesWindow));

        row.ShowCommand.Execute(null);
        var password = row.PasswordText;
        Assert.NotEqual(KeyFilePassword.Mask, password);
        Assert.False(h.Session.HasUnhandedPasswords);
        Assert.True(Opens(h, Sig(path), password));
        using (var typed = KeyFilePassword.FromTyped(password))
        using (var pfx = await h.Writer.ReadPfxAsync(path, typed, Ct))
        {
            Assert.Equal(PfxReadStatus.Ok, pfx.Status);
        }

        row.ShowCommand.Execute(null);
        Assert.Equal(KeyFilePassword.Mask, row.PasswordText);
        row.CopyCommand.Execute(null);
        Assert.True(h.B2.Clipboard.IsSecret);
        Assert.Equal(password, h.B2.Clipboard.Text);
        row.OpenFolderCommand.Execute(null);
        Assert.Equal([Sig(path)], h.CertificateDialogs.ShownInFolder);

        // A window opened again keeps the list; clearing takes the password everywhere.
        using var again = new CertificatesSigFromPfxPageViewModel(h.WindowServices());
        await again.ActivateAsync(null);
        Assert.Single(again.HeldPasswords);
        again.ClearPasswordsCommand.Execute(null);
        Assert.Equal("wyczyszczone", row.PasswordText);
        Assert.False(row.CopyCommand.CanExecute(null));
    }

    [Fact]
    public async Task ATypedNewPassword_IsChecked_AndNothingIsWrittenOnAMismatch()
    {
        const string Typed = "Nowe-Haslo-Podpisu-26";
        var (h, page) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        var (path, _) = AddPfx(h, KeyFileSamples.Lucja);
        await OpenAsync(page, path);
        page.IsOwnerConfirmed = true;
        Choose(page, SigPasswordChoice.Typed);
        Assert.True(page.IsTypedChoice);
        var first = new TestPasswordInput(Typed);
        var repeated = new TestPasswordInput(Typed + "x");
        page.NewPasswordInput = first;
        page.RepeatPasswordInput = repeated;

        await page.WriteCommand.ExecuteAsync(null);

        Assert.Equal("Hasła różnią się od siebie.", page.PasswordProblem);
        Assert.Null(h.Files.Content(Sig(path)));

        first.Password = repeated.Password = "krotkie";
        await page.WriteCommand.ExecuteAsync(null);
        Assert.Equal("Hasło jest krótsze niż 12 znaków.", page.PasswordProblem);
        Assert.Null(h.Files.Content(Sig(path)));

        first.Password = repeated.Password = Typed;
        await page.WriteCommand.ExecuteAsync(null);

        Assert.Empty(page.PasswordProblem);
        Assert.True(Opens(h, Sig(path), Typed));
        Assert.True(first.Cleared);
        Assert.True(repeated.Cleared);
        Assert.Empty(page.HeldPasswords);
        Assert.False(h.Session.HasUnhandedPasswords);
    }

    [Fact]
    public async Task AFileThatCannotBeOpened_SaysWhy_InBothLanguages()
    {
        var (h, page) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        var (path, _) = AddPfx(h, KeyFileSamples.Lucja);

        await OpenAsync(page, path, "Nie-To-Haslo-1234");
        Assert.False(page.IsRead);
        Assert.Equal("Hasło jest nieprawidłowe.", page.PfxProblem);
        Assert.False(page.WriteCommand.CanExecute(null));

        page.PfxPasswordInput = new TestPasswordInput("abc");
        await page.ReadCommand.ExecuteAsync(null);
        Assert.StartsWith("Program otwiera tylko pliki .pfx", page.PfxProblem, StringComparison.Ordinal);

        h.B2.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));
        Assert.StartsWith("This program opens only .pfx files", page.PfxProblem, StringComparison.Ordinal);

        var damaged = CertificatesHarness.KeyFile(KeyFileSamples.Jan, ".pfx");
        h.Files.AddFile(damaged, [1, 2, 3]);
        await OpenAsync(page, damaged);
        Assert.False(page.IsRead);
        Assert.Equal("The file is damaged or is not a .pfx file.", page.PfxProblem);
        Assert.Empty(page.HeldPasswords);
    }

    [Fact]
    public async Task AFolderOfAnotherPerson_IsRefused_AlsoWithTheTick()
    {
        var (h, page) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        h.AddKeyFile(KeyFileSamples.Jan, KeyFileSamples.Lucja.SamAccountName, "obcy.sig", withPfx: false);
        var (path, _) = AddPfx(h, KeyFileSamples.Lucja);
        var files = h.Files.Files;

        await OpenAsync(page, path);

        Assert.Equal("Folder należy do innej osoby: nic nie zostanie w nim zapisane.", page.OwnerText);
        page.IsOwnerConfirmed = true;
        Assert.False(page.WriteCommand.CanExecute(null));
        Assert.Equal(files, h.Files.Files);
    }

    [Fact]
    public async Task ADisconnect_ForgetsTheOpenFile()
    {
        var (h, page) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        var (path, _) = AddPfx(h, KeyFileSamples.Lucja);
        await OpenAsync(page, path);
        Assert.True(page.IsRead);

        await h.B2.Sessions.DisconnectAsync();
        await B2Harness.WaitUntilAsync(() => page.PfxPath is null);

        Assert.False(page.IsRead);
        Assert.Empty(page.SubjectText);
        Assert.Empty(page.AccountText);
        Assert.False(page.WriteCommand.CanExecute(null));
    }

    [Fact]
    public async Task WithoutTheAppsServices_ThePageSaysSo()
    {
        using var h = await CertificatesHarness.CreateAsync(withFiles: false);
        using var page = new CertificatesSigFromPfxPageViewModel(h.WindowServices());

        await page.ActivateAsync(new PkiPageRequest(PkiPageKind.SigFromPfx) { Path = CertificatesHarness.KeyFile(KeyFileSamples.Lucja, ".pfx") });

        Assert.Equal("Z tego komputera nie można zapisywać plików kluczy.", page.Status.Current.Message);
        Assert.False(page.ReadCommand.CanExecute(null));
    }
}
