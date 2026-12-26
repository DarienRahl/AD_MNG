using AdMng.Core.Pki.Inventory;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing.Pki;

namespace AdMng.Presentation.Tests.Pki.Certificates;

/// <summary>
/// <i>W folderze</i> (docs/dev/p-certificate-services.md 3.6): the root folder from the setting or chosen for the page, the live scan
/// with owners and states, <c>.bak</c> copies on request, the file or person folder a request names, the row commands, and what the
/// page says without a folder or without a key-file store.
/// </summary>
public sealed class CertificatesFolderPageTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Lucja => KeyFileSamples.Lucja.SamAccountName;

    private static string Disabled => KeyFileSamples.Disabled.SamAccountName;

    /// <summary>The sample folders: Łucja's own, a disabled account's, a folder without an account, another person's file, a lone .pfx.</summary>
    private static (string Sig, string LonePfx) AddSample(CertificatesHarness h)
    {
        var sig = h.AddKeyFile(KeyFileSamples.Lucja, Lucja);
        h.AddKeyFile(KeyFileSamples.Disabled, Disabled, serial: 0x6C02);
        h.AddKeyFile(KeyFileSamples.Jan, "konto.usuniete", serial: 0x6C03);
        h.AddKeyFile(KeyFileSamples.Jan, Lucja, "inna.sig", serial: 0x6C04, withPfx: false);
        var lone = Path.Combine(KeyFileSamples.Root, "zz.sam.pfx", "sam.pfx");
        h.Files.AddFile(lone, [1]);
        return (sig, lone);
    }

    private static async Task<(CertificatesHarness Harness, CertificatesFolderPageViewModel Page, List<PkiPageRequest> Navigated)> CreateAsync(bool setting = true)
    {
        var h = await CertificatesHarness.CreateAsync();
        if (setting)
        {
            await h.B2.Settings.UpdateAsync(s => s.Pki.KeyFileRoot = KeyFileSamples.Root, Ct);
        }

        var navigated = new List<PkiPageRequest>();
        return (h, new CertificatesFolderPageViewModel(h.WindowServices(), navigated.Add), navigated);
    }

    [Fact]
    public async Task ItScansTheFolderOfTheSettings_WithOwnersAndStates_ProblemsFirst()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        AddSample(h);

        await page.ActivateAsync(null);

        Assert.True(page.HasLoaded);
        Assert.Null(page.Error);
        Assert.Equal(KeyFileSamples.Root, page.Root);
        Assert.True(page.IsRootFromSettings);
        Assert.Equal("Folder: " + KeyFileSamples.Root + " (folder z ustawień)", page.RootText);
        Assert.Contains(page.Rows, r => r.Person == "konto.usuniete" && r.Owner == KeyFolderOwnerState.NoAccount && r.IsProblem);
        Assert.Contains(page.Rows, r => r.Person == Disabled && r.Owner == KeyFolderOwnerState.AccountDisabled && r.IsProblem);
        Assert.Contains(page.Rows, r => r.Person == Lucja && r.Owner == KeyFolderOwnerState.OtherPerson && r.FileName == "inna.sig");
        var own = page.Rows.Single(r => r.Person == Lucja && r.Owner == KeyFolderOwnerState.Matches);
        Assert.Equal(CertificateState.Valid, own.State);
        Assert.False(own.IsProblem);
        Assert.Equal("Bieżący", own.KindText);
        Assert.NotEmpty(own.PersonName);
        Assert.Contains(page.Rows, r => r.IsPfxWithoutSig && r.State == CertificateState.Unknown && r.KindText == "Nieznany – brak .sig");
        Assert.Contains("Pliki: " + page.AllRows.Count, page.Status.Current.Message, StringComparison.Ordinal);

        // The states that are not "valid" come first.
        Assert.Equal(CertificateState.Unknown, page.Rows[0].State);

        // Nothing the folder holds is in a row's ToString.
        Assert.Equal("FolderKeyFileRowViewModel(Current, Valid, Matches)", own.ToString());
    }

    [Fact]
    public async Task WithoutAFolder_ThePageSaysSo_WithTheChoiceAsItsAction()
    {
        var (h, page, _) = await CreateAsync(setting: false);
        using var __ = h;
        using var ___ = page;
        AddSample(h);

        await page.ActivateAsync(null);

        Assert.Null(page.Root);
        Assert.Empty(page.RootText);
        Assert.Empty(page.AllRows);
        Assert.Empty(h.Files.ListedFolders);
        Assert.StartsWith("Nie wybrano folderu plików kluczy", page.Status.Current.Message, StringComparison.Ordinal);
        Assert.NotNull(page.Status.Current.Action);
        Assert.False(page.UseSettingsFolderCommand.CanExecute(null));

        // A cancelled picker leaves the page as it was; a chosen folder is the page's, the setting is not changed.
        await page.ChooseFolderCommand.ExecuteAsync(null);
        Assert.Null(page.Root);

        h.CertificateDialogs.Folders.Enqueue(KeyFileSamples.Root);
        await page.ChooseFolderCommand.ExecuteAsync(null);

        Assert.Equal(KeyFileSamples.Root, page.Root);
        Assert.False(page.IsRootFromSettings);
        Assert.NotEmpty(page.AllRows);
        Assert.Null(h.B2.Settings.Current.Pki.KeyFileRoot);
        Assert.Equal("Folder: " + KeyFileSamples.Root, page.RootText);
    }

    [Fact]
    public async Task ShowBackups_ReadsTheFolderAgain_WithTheRenamedFiles()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        AddSample(h);
        var backup = Path.Combine(KeyFileSamples.Root, Lucja, "stary.bak_20260312_101500.sig");
        h.AddKeyFile(KeyFileSamples.Lucja, Lucja, "stary.bak_20260312_101500.sig", serial: 0x6C05, withPfx: false);
        await page.ActivateAsync(null);
        var without = page.AllRows.Count;
        Assert.DoesNotContain(page.AllRows, r => r.Row.Kind == KeyFileRowKind.Backup);
        Assert.Contains(page.AllRows, r => r.Person == Lucja && r.BackupsText.StartsWith("1 (najstarsza z ", StringComparison.Ordinal));

        page.ShowBackups = true;
        await B2Harness.WaitUntilAsync(() => !page.IsLoading && page.AllRows.Count > without);

        var row = Assert.Single(page.AllRows, r => r.Row.Kind == KeyFileRowKind.Backup);
        Assert.Equal(Path.GetFileName(backup), row.FileName);
        Assert.Equal("Kopia .bak", row.KindText);
    }

    [Fact]
    public async Task ARequestsPath_SelectsItsRow_OrBecomesThePagesFolder()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        var (sig, lone) = AddSample(h);
        await page.ActivateAsync(null);

        await page.ActivateAsync(new PkiPageRequest(PkiPageKind.InFolder) { Path = sig });
        Assert.Equal(sig, page.SelectedRow?.Row.SigPath);

        await page.ActivateAsync(new PkiPageRequest(PkiPageKind.InFolder) { Path = lone });
        Assert.Equal(lone, page.SelectedRow?.Row.PfxPath);

        // A person folder selects its first row, also when the filters hide it.
        page.FilterText = "nie ma takiego";
        await page.ActivateAsync(new PkiPageRequest(PkiPageKind.InFolder) { Path = Path.Combine(KeyFileSamples.Root, Disabled) });
        Assert.Equal(Disabled, page.SelectedRow?.Person);
        Assert.False(page.IsFiltered);

        // A folder outside the root is the page's folder from now on.
        var other = Path.Combine(Path.GetTempPath(), "admng-inne-klucze");
        h.Files.AddFile(Path.Combine(other, "ktos", "ktos.sig"), [1, 2, 3]);
        await page.ActivateAsync(new PkiPageRequest(PkiPageKind.InFolder) { Path = other });
        await B2Harness.WaitUntilAsync(() => !page.IsLoading);

        Assert.Equal(other, page.Root);
        Assert.False(page.IsRootFromSettings);
        var unreadable = Assert.Single(page.AllRows);
        Assert.Equal("Nieczytelny plik .sig", unreadable.SigText);
        Assert.True(page.UseSettingsFolderCommand.CanExecute(null));

        await page.UseSettingsFolderCommand.ExecuteAsync(null);
        Assert.Equal(KeyFileSamples.Root, page.Root);
        Assert.True(page.IsRootFromSettings);
        Assert.False(page.UseSettingsFolderCommand.CanExecute(null));
    }

    [Fact]
    public async Task ARequestBeforeTheFirstRead_SelectsItsRowWhenTheScanEnds()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        var (sig, _) = AddSample(h);

        await page.ActivateAsync(new PkiPageRequest(PkiPageKind.InFolder) { Path = sig });

        Assert.Equal(sig, page.SelectedRow?.Row.SigPath);
    }

    [Fact]
    public async Task TheRowCommands_ShowTheFile_TheAccount_TheSigPageAndAReissue()
    {
        var (h, page, navigated) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        var (sig, lone) = AddSample(h);
        await page.ActivateAsync(null);
        Assert.False(page.OpenFolderCommand.CanExecute(null));
        Assert.False(page.CreateSigCommand.CanExecute(null));

        page.SelectedRow = page.Rows.Single(r => r.Row.SigPath == sig);
        Assert.False(page.CreateSigCommand.CanExecute(null));
        page.OpenFolderCommand.Execute(null);
        Assert.Equal(sig, Assert.Single(h.CertificateDialogs.ShownInFolder));

        await page.OpenAccountCommand.ExecuteAsync(null);
        Assert.Equal(h.Sample.Lucja, Assert.Single(h.B2.Dialogs.PropertiesShown));

        page.ReissueCommand.Execute(null);
        Assert.Equal([h.Sample.Lucja], navigated.Single(r => r.Kind == PkiPageKind.Issue).People);

        await page.ShowHistoryCommand.ExecuteAsync(null);
        Assert.Contains(navigated, r => r.Kind == PkiPageKind.CaDatabase && r.RequesterName is { } requester && requester.EndsWith(Lucja, StringComparison.OrdinalIgnoreCase));

        page.SelectedRow = page.Rows.Single(r => r.IsPfxWithoutSig);
        Assert.True(page.CreateSigCommand.CanExecute(null));
        page.CreateSigCommand.Execute(null);
        Assert.Equal(lone, navigated.Single(r => r.Kind == PkiPageKind.SigFromPfx).Path);

        // A folder without an account has no account actions.
        page.SelectedRow = page.Rows.First(r => r.Person == "konto.usuniete");
        Assert.False(page.OpenAccountCommand.CanExecute(null));
        Assert.False(page.ReissueCommand.CanExecute(null));
    }

    [Fact]
    public async Task AFolderThatCannotBeShown_IsSaidOnTheLine()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        var (sig, _) = AddSample(h);
        await page.ActivateAsync(null);
        h.CertificateDialogs.CanShowInFolder = false;
        page.SelectedRow = page.Rows.Single(r => r.Row.SigPath == sig);

        page.OpenFolderCommand.Execute(null);

        Assert.Equal(PageStatusKind.Error, page.Status.Current.Kind);
        Assert.Equal("Nie udało się pokazać folderu.", page.Status.Current.Message);
    }

    [Fact]
    public async Task AChangeOfTheKeyFileRootSetting_ScansTheNewFolder()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        AddSample(h);
        await page.ActivateAsync(null);
        var other = Path.Combine(Path.GetTempPath(), "admng-inne-klucze");
        h.Files.AddFile(Path.Combine(other, "ktos", "ktos.sig"), [1, 2, 3]);

        await h.B2.Settings.UpdateAsync(s => s.Pki.KeyFileRoot = other, Ct);
        await B2Harness.WaitUntilAsync(() => !page.IsLoading && page.AllRows.Count == 1);

        Assert.Equal(other, page.Root);
        Assert.Equal("ktos", page.AllRows[0].Person);
    }

    [Fact]
    public async Task ADisconnect_ClearsTheRows()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        AddSample(h);
        await page.ActivateAsync(null);

        await h.B2.Sessions.DisconnectAsync();
        await B2Harness.WaitUntilAsync(() => !page.HasSession && page.AllRows.Count == 0);

        Assert.Empty(page.Rows);
        Assert.False(page.HasLoaded);
    }

    [Fact]
    public async Task WithoutAKeyFileStore_ThePageSaysItCannotReadTheFiles()
    {
        using var h = await CertificatesHarness.CreateAsync(withFiles: false);
        await h.B2.Settings.UpdateAsync(s => s.Pki.KeyFileRoot = KeyFileSamples.Root, Ct);
        using var page = new CertificatesFolderPageViewModel(h.WindowServices());

        await page.ActivateAsync(null);

        Assert.False(page.CanScan);
        Assert.False(page.ChooseFolderCommand.CanExecute(null));
        Assert.Equal("W tym oknie nie można odczytać plików kluczy.", page.Status.Current.Message);
        Assert.Empty(page.AllRows);
    }
}
