using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Inventory;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Testing.Pki;

namespace AdMng.Presentation.Tests.Pki.Certificates;

/// <summary>
/// The inventory of a connection (docs/dev/p-certificate-services.md 3.6, 3.12): <i>W katalogu</i> and <i>W folderze</i> stream and
/// keep the rows of a complete read (the folder's rows with their owners), the CRL index is built once per snapshot, <i>Kontrole</i>
/// read the CA's valid and pending rows and resolve their requesters through <see cref="CaRequesterResolver"/>; everything is
/// dropped on <c>Invalidate</c> and a session change.
/// </summary>
public sealed class CertificateInventoryServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task InTheDirectory_StreamsTheRows_AndKeepsThoseOfACompleteRead()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var sample = h.Pki.Builder.AddCertificateInventorySample(h.Pki.Company, h.Pki.Sample);
        var changes = 0;
        h.Inventory.Changed += (_, _) => changes++;

        var batches = new List<IReadOnlyList<DirectoryCertificateRow>>();
        await foreach (var batch in h.Inventory.ReadDirectoryAsync(sample.Ou, Ct))
        {
            batches.Add(batch);
        }

        var rows = batches.SelectMany(b => b).ToList();
        Assert.NotEmpty(rows);
        Assert.Equal(rows, h.Inventory.DirectoryRows);
        Assert.Contains(rows, r => r.State == CertificateState.Revoked);
        Assert.Contains(rows, r => r.State == CertificateState.Expiring);
        Assert.Contains(rows, r => r.AccountDisabled && r.State == CertificateState.Valid);
        Assert.Equal(1, changes);

        h.Inventory.Invalidate();
        Assert.Null(h.Inventory.DirectoryRows);
        Assert.Equal(2, changes);

        // A read that stopped half-way keeps nothing.
        await foreach (var batch in h.Inventory.ReadDirectoryAsync(sample.Ou, Ct))
        {
            break;
        }

        Assert.Null(h.Inventory.DirectoryRows);
    }

    [Fact]
    public async Task InTheFolder_EveryRowArrivesWithItsOwner_AndASessionChangeDropsThem()
    {
        using var h = await CertificatesHarness.CreateAsync();
        AddSig(h, KeyFileSamples.Lucja, KeyFileSamples.Lucja.SamAccountName);
        AddSig(h, KeyFileSamples.Jan, "konto.usuniete");
        AddSig(h, KeyFileSamples.Disabled, KeyFileSamples.Disabled.SamAccountName);
        AddSig(h, KeyFileSamples.Jan, KeyFileSamples.Lucja.SamAccountName, "inna.sig");

        var rows = new List<FolderKeyFileRow>();
        await foreach (var batch in h.Inventory.ScanFolderAsync(KeyFileSamples.Root, includeBackups: false, Ct))
        {
            rows.AddRange(batch);
        }

        Assert.Equal(rows, h.Inventory.FolderRows);
        Assert.Contains(rows, r => r.FolderName == "konto.usuniete" && r.Owner == KeyFolderOwnerState.NoAccount);
        Assert.Contains(rows, r => r.FolderName == KeyFileSamples.Disabled.SamAccountName && r.Owner == KeyFolderOwnerState.AccountDisabled);
        Assert.Contains(rows, r => r.FolderName == KeyFileSamples.Lucja.SamAccountName && r.Owner == KeyFolderOwnerState.Matches);
        Assert.Contains(rows, r => r.FolderName == KeyFileSamples.Lucja.SamAccountName && r.Owner == KeyFolderOwnerState.OtherPerson);
        Assert.All(rows, r => Assert.Equal(CertificateState.Valid, r.State));

        await h.B2.Sessions.DisconnectAsync();
        Assert.Null(h.Inventory.FolderRows);
    }

    [Fact]
    public async Task TheCrlIndex_IsBuiltOncePerSnapshot_AndAgainOnRefresh()
    {
        using var h = await CertificatesHarness.CreateAsync();

        var first = await h.Inventory.GetRevocationIndexAsync(false, Ct);
        var second = await h.Inventory.GetRevocationIndexAsync(false, Ct);
        var refreshed = await h.Inventory.GetRevocationIndexAsync(true, Ct);

        Assert.Same(first, second);
        Assert.NotSame(first, refreshed);
        Assert.True(first.CrlCount > 0);
    }

    [Fact]
    public async Task TheChecks_ReadTheCaRows_AndResolveTheirRequestersToAccounts()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var ca = h.IssuingCa;
        var (gone, goneKey) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Jan, 0x6B01);
        var (disabled, disabledKey) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Disabled, 0x6B02);
        goneKey.Dispose();
        disabledKey.Dispose();
        ca.AddIssued(gone, @"CONTOSO\nieistniejacy.login", IssuanceSamples.Template.Oid, PkiSamples.Now.AddDays(-30));
        ca.AddIssued(disabled, @"CONTOSO\g.brzeczyszczykiewicz", IssuanceSamples.Template.Oid, PkiSamples.Now.AddDays(-20));
        ca.AddPending([0x30, 0x03, 0x02, 0x01, 0x01], @"CONTOSO\lucja.zolc", IssuanceSamples.Template.Oid, PkiSamples.Now.AddDays(-2));

        var checks = await h.Inventory.RunChecksAsync(Ct);

        Assert.Contains(checks, c => c.Kind == PkiCheckKind.RequesterWithoutAccount && c.Ca == KeyFileSamples.IssuingCa);
        Assert.Contains(checks, c => c.Kind == PkiCheckKind.ValidOnDisabledAccount && string.Equals(c.AccountDn, h.Sample.Disabled, StringComparison.OrdinalIgnoreCase));
        Assert.Contains(checks, c => c.Kind == PkiCheckKind.PendingRequests);
        Assert.Contains(checks, c => c.Kind == PkiCheckKind.SigningTemplateSubjectInRequest);
        Assert.Contains(h.Ca.Calls, c => c.Operation == "View" && c.Argument == nameof(CaView.Issued));
        Assert.Contains(h.Ca.Calls, c => c.Operation == "View" && c.Argument == nameof(CaView.Pending));
    }

    [Fact]
    public async Task WithoutTheCa_TheChecksLeaveTheCaRowsOut_AndAskItNothing()
    {
        using var h = await CertificatesHarness.CreateAsync();
        h.Ca.Availability = new CaClientAvailability(CaClientState.NotSupported);

        var checks = await h.Inventory.RunChecksAsync(Ct);

        Assert.DoesNotContain(checks, c => c.Kind is PkiCheckKind.PendingRequests or PkiCheckKind.RequesterWithoutAccount or PkiCheckKind.ExpiringInCaDatabase);
        Assert.Contains(checks, c => c.Kind == PkiCheckKind.SigningTemplateSubjectInRequest);
        Assert.Empty(h.Ca.Calls);
    }

    [Fact]
    public async Task WithoutAKeyFileStore_TheFolderCannotBeScanned()
    {
        using var h = await CertificatesHarness.CreateAsync(withFiles: false);

        Assert.False(h.Inventory.CanScanFolders);
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var _ in h.Inventory.ScanFolderAsync(KeyFileSamples.Root, false, Ct))
            {
            }
        });
        Assert.Equal("CertificateInventoryService(directory -1, folder -1)", h.Inventory.ToString());
    }

    /// <summary>A <c>.sig</c> of <paramref name="certificateOf"/> in the folder <paramref name="folder"/> of the root.</summary>
    private static void AddSig(CertificatesHarness h, KeyFilePerson certificateOf, string folder, string? fileName = null)
    {
        var (certificate, key) = KeyFileSamples.IssueSigningCertificate(certificateOf, 0x6C00 + folder.Length);
        using (key)
        using (var password = KeyFilePassword.Generate(KeyFilePassword.DefaultLength))
        {
            var name = fileName ?? KeyFileNames.Layout(certificateOf).SigFileName;
            h.Files.AddFile(Path.Combine(KeyFileSamples.Root, folder, name), SigContainer.Write(certificate, key.Pkcs8, password, forcePasswordChange: false));
        }
    }
}
