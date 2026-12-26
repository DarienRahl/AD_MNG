using System.Globalization;
using AdMng.Core.Batch;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Inventory;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Presentation.Tests.Pki.Certificates;

/// <summary>
/// <i>Kontrole</i> (docs/dev/p-certificate-services.md 3.6): the rows of the rules over what the other pages read and the CA databases,
/// <i>Sprawdź wszystko</i> and what was left out, the filters, the page each row navigates to and the actions it offers.
/// </summary>
public sealed class CertificatesChecksPageTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(CertificatesHarness Harness, CertificatesChecksPageViewModel Page, List<PkiPageRequest> Navigated, CertificateInventorySample Sample)>
        CreateAsync()
    {
        var h = await CertificatesHarness.CreateAsync();
        var sample = h.Pki.Builder.AddCertificateInventorySample(h.Pki.Company, h.Pki.Sample);
        await h.B2.Settings.UpdateAsync(s => s.Pki.KeyFileRoot = KeyFileSamples.Root, Ct);
        h.AddKeyFile(KeyFileSamples.Jan, "konto.usuniete", serial: 0x6D01);
        h.Files.AddFile(Path.Combine(KeyFileSamples.Root, "zz.sam.pfx", "sam.pfx"), [1]);
        var (gone, goneKey) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Jan, 0x6D02);
        var (disabled, disabledKey) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Disabled, 0x6D03);
        goneKey.Dispose();
        disabledKey.Dispose();
        h.IssuingCa.AddIssued(gone, @"CONTOSO\nieistniejacy.login", IssuanceSamples.Template.Oid, PkiSamples.Now.AddDays(-30));
        h.IssuingCa.AddIssued(disabled, @"CONTOSO\g.brzeczyszczykiewicz", IssuanceSamples.Template.Oid, PkiSamples.Now.AddDays(-20));
        h.IssuingCa.AddPending([0x30, 0x03, 0x02, 0x01, 0x01], @"CONTOSO\lucja.zolc", IssuanceSamples.Template.Oid, PkiSamples.Now.AddDays(-2));
        var navigated = new List<PkiPageRequest>();
        return (h, new CertificatesChecksPageViewModel(h.WindowServices(), navigated.Add), navigated, sample);
    }

    [Fact]
    public async Task WhenFirstShown_ItChecksWhatWasRead_AndSaysWhatWasLeftOut()
    {
        var (h, page, _, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;

        await page.ActivateAsync(null);

        Assert.True(page.HasLoaded);
        Assert.Null(page.Error);
        Assert.Contains(page.Rows, r => r.Kind == PkiCheckKind.RequesterWithoutAccount);
        Assert.Contains(page.Rows, r => r.Kind == PkiCheckKind.PendingRequests);
        Assert.DoesNotContain(page.Rows, r => r.Kind is PkiCheckKind.PfxWithoutSig or PkiCheckKind.ExpiringInDirectory or PkiCheckKind.FolderOfAnotherPerson);
        Assert.Equal("Nie sprawdzono: W katalogu, W folderze. „Sprawdź wszystko” najpierw je odczyta.", page.MissingText);
        Assert.True(page.HasMissing);
        Assert.Equal(page.AllRows.Count, page.ErrorCount + page.WarningCount + page.InfoCount);
        Assert.StartsWith("Błędy: ", page.CountsText, StringComparison.Ordinal);
        Assert.Contains(page.CountsText, page.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal("Sprawdź", page.RefreshLabel);

        // Problems first.
        Assert.Equal(page.Rows.OrderByDescending(r => (int)r.Severity).Select(r => r.Severity), page.Rows.Select(r => r.Severity));
    }

    [Fact]
    public async Task CheckAll_ReadsTheDirectoryAndTheFolder_ThenChecks()
    {
        var (h, page, _, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);

        await page.CheckAllCommand.ExecuteAsync(null);

        Assert.NotNull(h.Inventory.DirectoryRows);
        Assert.NotNull(h.Inventory.FolderRows);
        Assert.Null(h.Inventory.DirectoryBaseDn);
        Assert.Empty(page.MissingText);
        Assert.False(page.HasMissing);
        Assert.Contains(page.Rows, r => r.Kind == PkiCheckKind.PfxWithoutSig);
        Assert.Contains(page.Rows, r => r.Kind == PkiCheckKind.ExpiringInDirectory);
        Assert.Contains(page.Rows, r => r.Kind == PkiCheckKind.FolderOfAnotherPerson || r.Kind == PkiCheckKind.ValidOnDisabledAccount);
    }

    [Fact]
    public async Task ADirectoryReadOfOneContainer_IsSaidSo_AndCheckAllReadsTheWholeDomain()
    {
        var (h, page, _, sample) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await foreach (var _ in h.Inventory.ReadDirectoryAsync(sample.Ou, Ct))
        {
        }

        await page.ActivateAsync(null);
        Assert.Contains("W katalogu (odczytano tylko kontener " + sample.Ou + ")", page.MissingText, StringComparison.Ordinal);

        await page.CheckAllCommand.ExecuteAsync(null);

        Assert.Null(h.Inventory.DirectoryBaseDn);
        Assert.Empty(page.MissingText);
    }

    [Fact]
    public async Task WhatAnotherPageReadSinceTheCheck_IsCheckedWhenThePageIsShownAgain()
    {
        var (h, page, _, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);
        var before = page.AllRows.Count;

        await page.ActivateAsync(null);
        Assert.Equal(before, page.AllRows.Count);

        await foreach (var _ in h.Inventory.ReadDirectoryAsync(null, Ct))
        {
        }

        await page.ActivateAsync(null);

        Assert.True(page.AllRows.Count > before);
        Assert.Equal("Nie sprawdzono: W folderze. „Sprawdź wszystko” najpierw je odczyta.", page.MissingText);
    }

    [Fact]
    public async Task TheFilters_NarrowTheList()
    {
        var (h, page, _, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);
        await page.CheckAllCommand.ExecuteAsync(null);
        var all = page.AllRows.Count;

        page.SelectedSeverity = page.SeverityOptions.Single(o => o.Value == IssueSeverity.Error);
        Assert.Equal(page.ErrorCount, page.Rows.Count);
        Assert.All(page.Rows, r => Assert.Equal(IssueSeverity.Error, r.Severity));
        Assert.Contains("pokazano " + page.Rows.Count + " z " + all, page.Status.Current.Message, StringComparison.Ordinal);

        page.SelectedSeverity = page.SeverityOptions[0];
        page.FilterText = "SAM.PFX";
        Assert.NotEmpty(page.Rows);
        Assert.All(page.Rows, r => Assert.Contains("sam.pfx", r.Details, StringComparison.OrdinalIgnoreCase));

        page.FilterText = "nie ma takiego";
        Assert.Empty(page.Rows);
        Assert.Null(page.SelectedRow);

        page.FilterText = string.Empty;
        Assert.Equal(all, page.Rows.Count);
    }

    [Fact]
    public async Task ARow_GoesToItsPage_PointedAtWhatItNames()
    {
        var (h, page, navigated, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);
        await page.CheckAllCommand.ExecuteAsync(null);
        Assert.False(page.GoToCommand.CanExecute(null));

        PkiCheckRowViewModel Row(PkiCheckKind kind) => page.Rows.First(r => r.Kind == kind);

        var pending = CertificatesChecksPageViewModel.RequestOf(Row(PkiCheckKind.PendingRequests));
        Assert.Equal(PkiPageKind.CaDatabase, pending.Kind);
        Assert.Equal(CaView.Pending, pending.View);
        Assert.StartsWith("CN=Kontoso Wystawiający CA,CN=Enrollment Services,", pending.CaDn, StringComparison.Ordinal);

        var gone = CertificatesChecksPageViewModel.RequestOf(Row(PkiCheckKind.RequesterWithoutAccount));
        Assert.Equal(CaView.Issued, gone.View);
        Assert.NotNull(gone.RequestId);

        var lone = CertificatesChecksPageViewModel.RequestOf(Row(PkiCheckKind.PfxWithoutSig));
        Assert.Equal(PkiPageKind.SigFromPfx, lone.Kind);
        Assert.EndsWith("sam.pfx", lone.Path, StringComparison.Ordinal);

        var expiring = Row(PkiCheckKind.ExpiringInDirectory);
        var inDirectory = CertificatesChecksPageViewModel.RequestOf(expiring);
        Assert.Equal(PkiPageKind.InDirectory, inDirectory.Kind);
        Assert.Equal(expiring.Row.SerialNumber, inDirectory.SerialNumber);

        var template = CertificatesChecksPageViewModel.RequestOf(Row(PkiCheckKind.SigningTemplateSubjectInRequest));
        Assert.Equal(PkiPageKind.Templates, template.Kind);
        Assert.Equal(KeyFileTemplates.SigningSubjectInRequest, template.TemplateCn);

        page.SelectedRow = Row(PkiCheckKind.PendingRequests);
        Assert.True(page.GoToCommand.CanExecute(null));
        page.GoToCommand.Execute(null);
        page.GoToCommand.Execute(Row(PkiCheckKind.PfxWithoutSig));
        Assert.Equal([PkiPageKind.CaDatabase, PkiPageKind.SigFromPfx], navigated.Select(r => r.Kind));
    }

    [Fact]
    public async Task TheActions_OfARow_RevokeCreateTheSigReissueAndOpen()
    {
        var (h, page, navigated, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);
        await page.CheckAllCommand.ExecuteAsync(null);

        var gone = page.Rows.First(r => r.Kind == PkiCheckKind.RequesterWithoutAccount);
        page.SelectedRow = gone;
        Assert.True(page.RevokeCommand.CanExecute(null));
        Assert.False(page.CreateSigCommand.CanExecute(null));
        Assert.Equal(CaRevocationReason.CessationOfOperation, gone.SuggestedReason);
        page.RevokeCommand.Execute(null);
        var revoke = navigated.Single();
        Assert.Equal(PkiPageKind.CaDatabase, revoke.Kind);
        Assert.Equal(CaRevocationReason.CessationOfOperation, revoke.Revoke);
        Assert.Equal(gone.Row.RequestId, revoke.RequestId);
        navigated.Clear();

        var lone = page.Rows.First(r => r.Kind == PkiCheckKind.PfxWithoutSig);
        Assert.True(lone.CanCreateSig);
        page.CreateSigCommand.Execute(lone);
        Assert.Equal(lone.Row.Path, navigated.Single().Path);
        navigated.Clear();

        page.OpenFolderCommand.Execute(lone);
        Assert.Equal(lone.Row.Path, Assert.Single(h.CertificateDialogs.ShownInFolder));

        var expiring = page.Rows.First(r => r.Kind == PkiCheckKind.ExpiringInDirectory);
        Assert.True(expiring.CanReissue);
        page.ReissueCommand.Execute(expiring);
        Assert.Equal([expiring.Row.AccountDn!], navigated.Single().People);

        await page.OpenAccountCommand.ExecuteAsync(expiring);
        Assert.Equal(expiring.Row.AccountDn, Assert.Single(h.B2.Dialogs.PropertiesShown));
    }

    [Fact]
    public async Task ADisconnect_ClearsTheRows_AndALanguageSwitchBuildsTheTextsAgain()
    {
        var (h, page, _, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);
        var row = page.Rows.First(r => r.Kind == PkiCheckKind.PendingRequests);
        Assert.Equal("Oczekujące żądanie", row.Title);
        Assert.Contains("urząd ", row.Details, StringComparison.Ordinal);
        page.SelectedSeverity = page.SeverityOptions.Single(o => o.Value == row.Severity);
        // As a combo box does: while its list is replaced it writes null back into the choice.
        page.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(page.SeverityOptions))
            {
                page.SelectedSeverity = null!;
            }
        };

        h.B2.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));

        Assert.Equal(row.Severity, page.SelectedSeverity.Value);
        Assert.All(page.Rows, r => Assert.Equal(row.Severity, r.Severity));

        Assert.StartsWith("Not checked: In the directory, In the folder.", page.MissingText, StringComparison.Ordinal);
        Assert.StartsWith("Errors: ", page.CountsText, StringComparison.Ordinal);
        Assert.DoesNotContain("Oczekujące", row.Title, StringComparison.Ordinal);
        Assert.DoesNotContain("urząd ", row.Details, StringComparison.Ordinal);
        Assert.Equal("Check", page.RefreshLabel);

        await h.B2.Sessions.DisconnectAsync();
        await B2Harness.WaitUntilAsync(() => !page.HasSession && page.AllRows.Count == 0);

        Assert.Empty(page.Rows);
        Assert.Empty(page.CountsText);
        Assert.Empty(page.MissingText);
        Assert.False(page.CheckAllCommand.CanExecute(null));
        Assert.Equal(0, page.ErrorCount + page.WarningCount + page.InfoCount);
    }

    [Fact]
    public async Task ToStringOfARow_SaysTheKindAndSeverityOnly()
    {
        var (h, page, _, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);
        var row = page.Rows.First(r => r.Kind == PkiCheckKind.PendingRequests);

        Assert.Equal($"PkiCheckRowViewModel(PendingRequests, {row.Severity}, {row.Row.Count})", row.ToString());
    }
}
