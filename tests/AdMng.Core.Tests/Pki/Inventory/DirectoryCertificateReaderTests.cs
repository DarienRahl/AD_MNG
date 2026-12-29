using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Inventory;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Core.Tests.Pki.Inventory;

/// <summary>
/// <see cref="DirectoryCertificateReader"/> (<i>W katalogu</i>, docs/dev/p-certificate-services.md 3.6) on
/// <see cref="FakeDirectoryBuilder.AddCertificateInventorySample(SampleCompany, PublicKeySample)"/>: one row per certificate in
/// every state, the CRL index's answer, the template's name, PKCS #7 bundles unwrapped, placeholders skipped, batches per page.
/// </summary>
public sealed class DirectoryCertificateReaderTests
{
    private readonly ManualTimeProvider _time = new(PkiSamples.Now);
    private readonly FakeDirectoryBuilder _builder;
    private readonly CertificateInventorySample _sample;

    public DirectoryCertificateReaderTests()
    {
        _builder = new FakeDirectoryBuilder(timeProvider: _time);
        var company = _builder.AddSampleCompany();
        _sample = _builder.AddCertificateInventorySample(company);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<DirectoryInventoryScope> ScopeAsync(string baseDn, int pageSize = 500)
    {
        var snapshot = await PkiOverviewReader.ReadAsync(_builder.Session, new PkiReadOptions { Time = _time }, null, Ct);
        return new DirectoryInventoryScope(baseDn, snapshot, CrlRevocationIndex.Build(snapshot, PkiSamples.Now), PkiSamples.Now, 30) { PageSize = pageSize };
    }

    private async Task<List<IReadOnlyList<DirectoryCertificateRow>>> ReadAsync(DirectoryInventoryScope scope)
    {
        var batches = new List<IReadOnlyList<DirectoryCertificateRow>>();
        await foreach (var batch in DirectoryCertificateReader.ReadAsync(_builder.Session, scope, Ct))
        {
            batches.Add(batch);
        }

        return batches;
    }

    private static string Serial(long value) => Convert.ToHexString(PkiSamples.Serial(value));

    [Fact]
    public async Task EveryState_IsRead_OneRowPerCertificate()
    {
        var rows = (await ReadAsync(await ScopeAsync(_sample.Ou))).SelectMany(b => b).ToList();

        DirectoryCertificateRow Row(string account, long serial) =>
            rows.Single(r => AdMng.Core.Ldap.DistinguishedName.AreEqual(account, r.AccountDn) && r.Certificate?.SerialNumber == Serial(serial));

        Assert.Equal(9, rows.Count);
        var valid = Row(_sample.Valid, CertificateInventorySamples.NotRevoked);
        Assert.Equal(CertificateState.Valid, valid.State);
        Assert.Equal(RevocationState.NotRevoked, valid.Revocation!.State);
        Assert.Equal("Agnieszka Łęcka", valid.AccountName);
        Assert.Equal("agnieszka.lecka", valid.SamAccountName);
        Assert.Equal(335, valid.DaysLeft);
        Assert.Equal(DirectoryCertificateSource.UserCertificate, valid.Source);
        Assert.NotNull(valid.CertificateDer);
        Assert.Equal(CertificateState.Expired, Row(_sample.Valid, 0x5011).State);
        Assert.Equal(CertificateState.Expiring, Row(_sample.Expiring, 0x5012).State);
        Assert.Equal(10, Row(_sample.Expiring, 0x5012).DaysLeft);
        Assert.Equal(CertificateState.NotYetValid, Row(_sample.NotYetValid, 0x5013).State);

        var revoked = Row(_sample.Revoked, CertificateInventorySamples.PartitionRevokedInDelta);
        Assert.Equal(CertificateState.Revoked, revoked.State);
        Assert.Equal(CaRevocationReason.KeyCompromise, revoked.Revocation!.Reason);

        var stale = Row(_sample.Unknown, CertificateInventorySamples.StaleNotListed);
        Assert.Equal(CertificateState.Valid, stale.State);
        Assert.Equal(RevocationUnknownReason.Stale, stale.Revocation!.UnknownReason);
        var unreadable = rows.Single(r => AdMng.Core.Ldap.DistinguishedName.AreEqual(_sample.Unknown, r.AccountDn) && r.Certificate is null);
        Assert.Equal(CertificateState.Unknown, unreadable.State);
        Assert.Null(unreadable.Revocation);
        Assert.Null(unreadable.DaysLeft);
        Assert.Equal([0x30, 0x03, 0x02, 0x01, 0x07], unreadable.CertificateDer);

        // The S/MIME bundle holds the person's certificate and the issuing CA: only the end-entity certificate is a row.
        var smime = Assert.Single(rows, r => AdMng.Core.Ldap.DistinguishedName.AreEqual(_sample.Smime, r.AccountDn));
        Assert.Equal(DirectoryCertificateSource.UserSmimeCertificate, smime.Source);
        Assert.Equal(Serial(0x5014), smime.Certificate!.SerialNumber);
        Assert.Equal(CertificateState.Valid, smime.State);

        var disabled = Row(_sample.Disabled, 0x5015);
        Assert.True(disabled.AccountDisabled);
        Assert.Equal(CertificateState.Valid, disabled.State);
        Assert.All(rows.Where(r => !AdMng.Core.Ldap.DistinguishedName.AreEqual(_sample.Disabled, r.AccountDn)), r => Assert.False(r.AccountDisabled));
    }

    [Fact]
    public async Task TheDomain_IncludesTheP1Values_WithTheTemplatesNames()
    {
        var rows = (await ReadAsync(await ScopeAsync(_builder.DomainDn))).SelectMany(b => b).ToList();

        // Jan Kowalski (template User, v1 name), Grażyna Dąbrowska (expired), the DC's KDC certificate, the contact.
        var jan = Assert.Single(rows, r => AdMng.Core.Ldap.DistinguishedName.AreEqual(_sample.Pki.StrongAccount, r.AccountDn));
        Assert.Equal("Użytkownik", jan.TemplateName);
        Assert.Equal(CertificateState.Expiring, jan.State);
        Assert.Equal(CertificateState.Expired, Assert.Single(rows, r => AdMng.Core.Ldap.DistinguishedName.AreEqual(_sample.Pki.ExpiredCertificateAccount, r.AccountDn)).State);
        Assert.Contains(rows, r => AdMng.Core.Ldap.DistinguishedName.AreEqual(_sample.Pki.Contact, r.AccountDn));
        Assert.Contains(rows, r => AdMng.Core.Ldap.DistinguishedName.AreEqual(_builder.DomainControllerDn, r.AccountDn) && r.TemplateName == "Uwierzytelnianie Kerberos");
        Assert.Equal(13, rows.Count);
    }

    [Fact]
    public async Task Batches_FollowThePages_AndAPlaceholderIsNoRow()
    {
        _builder.Session.SetValues(_sample.Expiring, "userCertificate", new byte[] { 0x00 });
        var scope = await ScopeAsync(_sample.Ou, pageSize: 2);

        var batches = await ReadAsync(scope);

        // Seven accounts in pages of two (Ryszard's only value is now the placeholder: an account without rows).
        Assert.Equal(4, batches.Count);
        Assert.Equal(8, batches.Sum(b => b.Count));
        Assert.DoesNotContain(batches.SelectMany(b => b), r => AdMng.Core.Ldap.DistinguishedName.AreEqual(_sample.Expiring, r.AccountDn));
    }

    [Fact]
    public async Task TheTokenEndsTheSearch()
    {
        var scope = await ScopeAsync(_sample.Ou);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var batch in DirectoryCertificateReader.ReadAsync(_builder.Session, scope, cancelled.Token))
            {
                Assert.NotNull(batch);
            }
        });
    }

    [Fact]
    public void AValue_IsACertificate_ABundle_OrUnreadable()
    {
        var certificate = CertificateInventorySamples.InPartition(0x5020, 0);
        var caOnly = CertificateInventorySamples.SmimeBundle(PkiSamples.IssuingCaDer);

        Assert.Single(DirectoryCertificateReader.Certificates(certificate));
        Assert.Empty(DirectoryCertificateReader.Certificates([]));
        Assert.Empty(DirectoryCertificateReader.Certificates([0x00]));
        Assert.True(Assert.Single(DirectoryCertificateReader.Certificates(caOnly)).Summary!.IsCa);
        Assert.Null(Assert.Single(DirectoryCertificateReader.Certificates([0x04, 0x01, 0x00])).Summary);
        Assert.Null(Assert.Single(DirectoryCertificateReader.Certificates(CertificateInventorySamples.SmimeBundle())).Summary);
    }

    [Fact]
    public async Task ACertificateInBothAttributes_IsOneRow()
    {
        // Outlook's "Publish to GAL" writes the certificate into userCertificate and into the userSMIMECertificate bundle.
        var builder = new FakeDirectoryBuilder(timeProvider: _time);
        var company = builder.AddSampleCompany();
        var now = PkiSamples.Now;
        var signing = CertificateInventorySamples.Certificate(0x7001, "Jan Kowalski", now.AddDays(-30), now.AddDays(335));
        var older = CertificateInventorySamples.Certificate(0x7002, "Jan Kowalski", now.AddDays(-400), now.AddDays(-35));
        builder.Session.SetValues(company.JanKowalski, PkiAttributes.UserCertificate, signing);
        builder.Session.SetValues(company.JanKowalski, PkiAttributes.UserSmimeCertificate,
            CertificateInventorySamples.SmimeBundle(signing, PkiSamples.IssuingCaDer), CertificateInventorySamples.SmimeBundle(older, signing));
        var scope = new DirectoryInventoryScope(company.JanKowalski, PkiSnapshot.Empty(PkiSamples.ConfigurationDn, now), CrlRevocationIndex.Empty(now), now, 30);

        var rows = new List<DirectoryCertificateRow>();
        await foreach (var batch in DirectoryCertificateReader.ReadAsync(builder.Session, scope, Ct))
        {
            rows.AddRange(batch);
        }

        Assert.Equal([Serial(0x7001), Serial(0x7002)], rows.Select(r => r.Certificate!.SerialNumber));
        Assert.Equal((DirectoryCertificateSource.UserCertificate, true), (rows[0].Source, rows[0].AlsoInUserSmimeCertificate));
        Assert.Equal((DirectoryCertificateSource.UserSmimeCertificate, false), (rows[1].Source, rows[1].AlsoInUserSmimeCertificate));
        Assert.Equal(signing, rows[0].CertificateDer);
    }

    [Fact]
    public void RowsAndScopes_PrintNoValue()
    {
        var row = new DirectoryCertificateRow("CN=Agnieszka Łęcka,OU=Inwentarz certyfikatów,DC=contoso,DC=test", DirectoryCertificateSource.UserCertificate, CertificateState.Valid)
        {
            AccountName = "Agnieszka Łęcka",
        };

        Assert.Equal("DirectoryCertificateRow(UserCertificate, Valid)", row.ToString());
        Assert.Equal(["userCertificate", "userSMIMECertificate", "displayName", "cn", "sAMAccountName", "userAccountControl", "objectClass"], DirectoryCertificateReader.Attributes);
    }
}
