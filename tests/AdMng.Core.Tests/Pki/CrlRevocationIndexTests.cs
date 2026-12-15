using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Core.Tests.Pki;

/// <summary>
/// <see cref="CrlRevocationIndex"/> (docs/dev/p-certificate-services.md 3.6) over the CRLs the P1 reader takes from
/// <c>CN=CDP</c> of <see cref="FakeDirectoryBuilder.AddCertificateInventorySample(SampleCompany, PublicKeySample)"/>: base and
/// delta, the partitions (IssuingDistributionPoint), a stale CRL, a bad signature, a missing delta, no CRL and an unknown issuer.
/// </summary>
public sealed class CrlRevocationIndexTests
{
    /// <summary>The serial of the hand-built hold cases.</summary>
    private const long HeldSerial = 0x5701;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<CrlRevocationIndex> BuildAsync(DateTimeOffset? at = null)
    {
        var builder = new FakeDirectoryBuilder(timeProvider: new ManualTimeProvider(PkiSamples.Now));
        var company = builder.AddSampleCompany();
        builder.AddCertificateInventorySample(company);
        var snapshot = await PkiOverviewReader.ReadAsync(builder.Session, new PkiReadOptions { Time = new ManualTimeProvider(PkiSamples.Now) }, null, Ct);
        return CrlRevocationIndex.Build(snapshot, at ?? PkiSamples.Now);
    }

    [Fact]
    public async Task TheIndex_VerifiesEverySignature_AndRejectsTheForgedCrl()
    {
        var index = await BuildAsync();

        // The root's base, the issuing CA's base 42 and delta 43, partition 1 (base, delta), 2, 4 – partition 3 is forged.
        Assert.Equal(7, index.CrlCount);
        Assert.Equal(1, index.RejectedCount);
        Assert.Equal(PkiSamples.Now, index.BuiltAt);
        Assert.Equal("CrlRevocationIndex(7 CRLs)", index.ToString());
    }

    [Fact]
    public async Task TheMainCrl_AndItsDelta_AnswerThroughTheLdapCdp()
    {
        var index = await BuildAsync();

        var inBase = index.Check(CertificateInventorySamples.InPartition(CertificateInventorySamples.RevokedInBase, 0));
        var inDelta = index.Check(CertificateInventorySamples.InPartition(CertificateInventorySamples.RevokedInDelta, 0));
        var notRevoked = index.Check(CertificateInventorySamples.InPartition(CertificateInventorySamples.NotRevoked, 0));

        Assert.Equal(RevocationState.Revoked, inBase.State);
        Assert.Equal(CaRevocationReason.Unspecified, inBase.Reason);
        Assert.Equal(new DateTimeOffset(2026, 8, 1, 10, 0, 0, TimeSpan.Zero), inBase.RevokedAt);
        Assert.Equal(new DateTimeOffset(2026, 10, 10, 0, 0, 0, TimeSpan.Zero), inBase.CrlThisUpdate);
        Assert.Equal(RevocationState.Revoked, inDelta.State);
        Assert.Equal(new DateTimeOffset(2026, 10, 12, 0, 0, 0, TimeSpan.Zero), inDelta.CrlThisUpdate);
        Assert.Equal(RevocationState.NotRevoked, notRevoked.State);
        Assert.Equal(new DateTimeOffset(2026, 10, 12, 0, 0, 0, TimeSpan.Zero), notRevoked.CrlThisUpdate);
    }

    [Fact]
    public async Task APartition_IsToldApart_ByItsIssuingDistributionPoint()
    {
        var index = await BuildAsync();

        var inDelta = index.Check(CertificateInventorySamples.InPartition(CertificateInventorySamples.PartitionRevokedInDelta, 1));
        var inBase = index.Check(CertificateInventorySamples.InPartition(CertificateInventorySamples.PartitionRevokedInBase, 1));
        var released = index.Check(CertificateInventorySamples.InPartition(CertificateInventorySamples.PartitionHoldReleased, 1));
        var notListed = index.Check(CertificateInventorySamples.InPartition(CertificateInventorySamples.PartitionNotRevoked, 1));
        var httpOnly = index.Check(CertificateInventorySamples.Certificate(CertificateInventorySamples.PartitionByHttpOnly, "Tylko HTTP",
            PkiSamples.Now.AddDays(-10), PkiSamples.Now.AddDays(100), [CertificateInventorySamples.PartitionHttpUrl(1)]));

        Assert.Equal((RevocationState.Revoked, CaRevocationReason.KeyCompromise), (inDelta.State, inDelta.Reason));
        Assert.Equal((RevocationState.Revoked, CaRevocationReason.Superseded), (inBase.State, inBase.Reason));
        Assert.Equal(RevocationState.NotRevoked, released.State);
        Assert.Equal(RevocationState.NotRevoked, notListed.State);
        Assert.Equal(RevocationState.NotRevoked, httpOnly.State);

        // The serial of the main CRL's revoked certificate is not revoked in partition 1 – the partitions are separate lists.
        Assert.Equal(RevocationState.NotRevoked, index.Check(CertificateInventorySamples.InPartition(CertificateInventorySamples.RevokedInBase, 1)).State);
    }

    [Fact]
    public async Task AStaleCrl_IsUnknown_UnlessItListsTheCertificate()
    {
        var index = await BuildAsync();

        var stale = index.Check(CertificateInventorySamples.InPartition(CertificateInventorySamples.StaleNotListed, 2));
        var listed = index.Check(CertificateInventorySamples.InPartition(CertificateInventorySamples.StaleListed, 2));

        Assert.Equal((RevocationState.Unknown, RevocationUnknownReason.Stale), (stale.State, stale.UnknownReason));
        Assert.Equal((RevocationState.Revoked, CaRevocationReason.KeyCompromise), (listed.State, listed.Reason));
    }

    [Fact]
    public async Task ABadSignature_AMissingDelta_NoCrl_AndAnUnknownIssuer_AreUnknown()
    {
        var index = await BuildAsync();

        var forged = index.Check(CertificateInventorySamples.InPartition(CertificateInventorySamples.BadSignature, 3));
        var missingDelta = index.Check(CertificateInventorySamples.InPartition(CertificateInventorySamples.MissingDelta, 4));
        var noCrl = index.Check(CertificateInventorySamples.Certificate(CertificateInventorySamples.NoCrl, "Bez listy",
            PkiSamples.Now.AddDays(-10), PkiSamples.Now.AddDays(100), CertificateInventorySamples.PartitionCdp(5)));
        var foreign = index.Check(PkiSamples.IssueDer(new PkiCertificateOptions
        {
            CommonName = "Obcy urząd",
            SerialNumber = 0x5601,
            NotBefore = PkiSamples.Now.AddDays(-10),
            NotAfter = PkiSamples.Now.AddDays(100),
        }));

        Assert.Equal(RevocationUnknownReason.BadSignature, forged.UnknownReason);
        Assert.Equal(RevocationUnknownReason.MissingDelta, missingDelta.UnknownReason);
        Assert.Same(RevocationStatus.UnknownNoCrl, noCrl);
        Assert.Equal(RevocationUnknownReason.UnknownIssuer, foreign.UnknownReason);
        Assert.All([forged, missingDelta, noCrl, foreign], s => Assert.Equal(RevocationState.Unknown, s.State));
    }

    [Fact]
    public async Task AnExpiredDelta_MakesTheAnswerStale_ButNotARevocationInTheBase()
    {
        // 2026-10-15: the issuing CA's delta 43 (next update 2026-10-14) is past, its base 42 (2026-10-17 12:00) is not.
        var index = await BuildAsync(new DateTimeOffset(2026, 10, 15, 0, 0, 0, TimeSpan.Zero));

        var notRevoked = index.Check(CertificateInventorySamples.InPartition(CertificateInventorySamples.NotRevoked, 0));
        var revoked = index.Check(CertificateInventorySamples.InPartition(CertificateInventorySamples.RevokedInBase, 0));

        Assert.Equal(RevocationUnknownReason.Stale, notRevoked.UnknownReason);
        Assert.Equal(new DateTimeOffset(2026, 10, 12, 0, 0, 0, TimeSpan.Zero), notRevoked.CrlThisUpdate);
        Assert.Equal(RevocationState.Revoked, revoked.State);
    }

    [Fact]
    public void AnIndexOfOnlyForgedCrls_SaysBadSignature_AndAnEmptyOneNoCrl()
    {
        var crl = CertificateInventorySamples.PartitionCrls(3).Base;
        var snapshot = PkiSnapshot.Empty(PkiSamples.ConfigurationDn, PkiSamples.Now) with
        {
            EnterpriseCas =
            [
                new PkiEnrollmentService("CN=Kontoso Wystawiający CA,CN=Enrollment Services," + PkiSamples.PublicKeyServicesDn, Guid.NewGuid(),
                    PkiSamples.IssuingCaName, PkiSamples.IssuingCaName, PkiSamples.IssuingCaHost, null, null,
                    [new PkiCertificate(PkiSamples.IssuingCaDer, CertificateSummary.Of(PkiSamples.IssuingCaDer))], [], [], false),
            ],
            CrlLists = [new PkiCrlList("CN=P3,CN=SRV-CA02,CN=CDP," + PkiSamples.PublicKeyServicesDn, Guid.NewGuid(), "P3", "SRV-CA02",
                new PkiCrl(crl, CrlSummary.Of(crl)), null, null)],
        };
        var certificate = CertificateInventorySamples.InPartition(CertificateInventorySamples.BadSignature, 3);

        var index = CrlRevocationIndex.Build(snapshot, PkiSamples.Now);

        Assert.Equal(0, index.CrlCount);
        Assert.Equal(RevocationUnknownReason.BadSignature, index.Check(certificate).UnknownReason);
        Assert.Same(RevocationStatus.UnknownNoCrl, CrlRevocationIndex.Build(PkiSnapshot.Empty(PkiSamples.ConfigurationDn, PkiSamples.Now), PkiSamples.Now).Check(certificate));
        Assert.Same(RevocationStatus.UnknownNoCrl, index.Check([0x30, 0x00]));
    }

    [Fact]
    public void TheIssuerOfAnUnpartitionedCa_AnswersFromItsCompleteCrl_ForAnHttpOnlyCertificate()
    {
        // A CA without IDP-scoped CRLs: its complete base CRL covers every certificate it issued (RFC 5280 5.2.5).
        var crl = PkiSamples.IssuingCrlDer();
        var snapshot = PkiSnapshot.Empty(PkiSamples.ConfigurationDn, PkiSamples.Now) with
        {
            AiaObjects = [new PkiCaObject("CN=Kontoso Wystawiający CA,CN=AIA," + PkiSamples.PublicKeyServicesDn, Guid.NewGuid(), "AIA", PkiCaStore.Aia,
                [new PkiCertificate(PkiSamples.IssuingCaDer, CertificateSummary.Of(PkiSamples.IssuingCaDer))], [])],
            CrlLists = [new PkiCrlList("CN=Inna lokalizacja,CN=SRV-CA02,CN=CDP," + PkiSamples.PublicKeyServicesDn, Guid.NewGuid(), "Inna", "SRV-CA02",
                new PkiCrl(crl, CrlSummary.Of(crl)), null, null)],
        };
        var revoked = CertificateInventorySamples.Certificate(CertificateInventorySamples.RevokedInBase, "Tylko HTTP", PkiSamples.Now.AddDays(-1), PkiSamples.Now.AddDays(10),
            [PkiSamples.IssuingCrlHttpUrl]);

        var index = CrlRevocationIndex.Build(snapshot, PkiSamples.Now);
        var answer = index.Check(revoked);

        Assert.Equal(1, index.CrlCount);
        Assert.Equal(RevocationState.Revoked, answer.State);

        // Its base names a delta (Freshest CRL) that this snapshot lacks: a certificate it does not list is unknown.
        Assert.Equal(RevocationUnknownReason.MissingDelta,
            index.Check(CertificateInventorySamples.Certificate(0x5099, "Tylko HTTP", PkiSamples.Now.AddDays(-1), PkiSamples.Now.AddDays(10), [PkiSamples.IssuingCrlHttpUrl])).UnknownReason);
    }

    [Fact]
    public void AHold_FromAStaleCrl_OrBesideAMissingOrStaleDelta_IsUnknown()
    {
        // A hold is not final: the delta that takes it back (removeFromCRL) may be the one that is missing or stale.
        var freshBase = new DateTimeOffset(2026, 10, 10, 0, 0, 0, TimeSpan.Zero);
        var hold = (HeldSerial, new DateTimeOffset(2026, 10, 1, 10, 0, 0, TimeSpan.Zero), (CaRevocationReason?)CaRevocationReason.CertificateHold);

        // (a) The base lists the hold and names a Freshest CRL that is not in AD.
        var missingDelta = CheckHeld(HoldCrl(90, freshBase, freshBase.AddDays(7), [hold], freshestCrl: [PkiSamples.IssuingCrlHttpUrl.Replace(".crl", "+.crl", StringComparison.Ordinal)]));

        // (b) The base past its nextUpdate lists the hold.
        var staleBase = CheckHeld(HoldCrl(90, new(2026, 9, 1, 0, 0, 0, TimeSpan.Zero), new(2026, 10, 1, 0, 0, 0, TimeSpan.Zero), [hold]));

        // (c) A delta past its nextUpdate lists the hold (and the same when only the base lists it).
        var staleDeltaHold = CheckHeld(HoldCrl(90, freshBase, freshBase.AddDays(7), []),
            HoldCrl(91, new(2026, 10, 11, 0, 0, 0, TimeSpan.Zero), new(2026, 10, 12, 0, 0, 0, TimeSpan.Zero), [hold], deltaBase: 90));
        var staleDeltaBesideABaseHold = CheckHeld(HoldCrl(90, freshBase, freshBase.AddDays(7), [hold]),
            HoldCrl(91, new(2026, 10, 11, 0, 0, 0, TimeSpan.Zero), new(2026, 10, 12, 0, 0, 0, TimeSpan.Zero), [], deltaBase: 90));

        // A delta whose signature does not verify beside a base that lists the hold.
        var forgedDelta = CheckHeld(HoldCrl(90, freshBase, freshBase.AddDays(7), [hold]),
            HoldCrl(91, new(2026, 10, 12, 0, 0, 0, TimeSpan.Zero), new(2026, 10, 14, 0, 0, 0, TimeSpan.Zero), [], deltaBase: 90, signer: PkiSamples.RootCa));

        Assert.Equal((RevocationState.Unknown, RevocationUnknownReason.MissingDelta), (missingDelta.State, missingDelta.UnknownReason));
        Assert.Equal((RevocationState.Unknown, RevocationUnknownReason.Stale), (staleBase.State, staleBase.UnknownReason));
        Assert.Equal((RevocationState.Unknown, RevocationUnknownReason.Stale), (staleDeltaHold.State, staleDeltaHold.UnknownReason));
        Assert.Equal(new DateTimeOffset(2026, 10, 11, 0, 0, 0, TimeSpan.Zero), staleDeltaHold.CrlThisUpdate);
        Assert.Equal((RevocationState.Unknown, RevocationUnknownReason.Stale), (staleDeltaBesideABaseHold.State, staleDeltaBesideABaseHold.UnknownReason));
        Assert.Equal((RevocationState.Unknown, RevocationUnknownReason.BadSignature), (forgedDelta.State, forgedDelta.UnknownReason));
        Assert.All([missingDelta, staleBase, staleDeltaHold, staleDeltaBesideABaseHold, forgedDelta], s => Assert.Null(s.Reason));
    }

    [Fact]
    public void AHold_FromCurrentLists_IsRevoked_AndAFinalReasonInTheDeltaWins()
    {
        var freshBase = new DateTimeOffset(2026, 10, 10, 0, 0, 0, TimeSpan.Zero);
        var freshDelta = new DateTimeOffset(2026, 10, 12, 0, 0, 0, TimeSpan.Zero);
        var heldAt = new DateTimeOffset(2026, 10, 1, 10, 0, 0, TimeSpan.Zero);
        var hold = (HeldSerial, heldAt, (CaRevocationReason?)CaRevocationReason.CertificateHold);

        var inBase = CheckHeld(HoldCrl(90, freshBase, freshBase.AddDays(7), [hold]));
        var inDelta = CheckHeld(HoldCrl(90, freshBase, freshBase.AddDays(7), []),
            HoldCrl(91, freshDelta, freshDelta.AddDays(2), [(HeldSerial, freshDelta.AddHours(6), CaRevocationReason.CertificateHold)], deltaBase: 90));
        var keptByTheDelta = CheckHeld(HoldCrl(90, freshBase, freshBase.AddDays(7), [hold]),
            HoldCrl(91, freshDelta, freshDelta.AddDays(2), [], deltaBase: 90));
        var thenCompromised = CheckHeld(HoldCrl(90, new(2026, 9, 1, 0, 0, 0, TimeSpan.Zero), new(2026, 10, 1, 0, 0, 0, TimeSpan.Zero), [hold]),
            HoldCrl(91, new(2026, 9, 5, 0, 0, 0, TimeSpan.Zero), new(2026, 9, 6, 0, 0, 0, TimeSpan.Zero),
                [(HeldSerial, new(2026, 9, 5, 6, 0, 0, TimeSpan.Zero), CaRevocationReason.KeyCompromise)], deltaBase: 90));

        Assert.Equal((RevocationState.Revoked, CaRevocationReason.CertificateHold), (inBase.State, inBase.Reason));
        Assert.Equal((heldAt, freshBase), (inBase.RevokedAt, inBase.CrlThisUpdate));
        Assert.Equal((RevocationState.Revoked, CaRevocationReason.CertificateHold), (inDelta.State, inDelta.Reason));
        Assert.Equal((freshDelta.AddHours(6), freshDelta), (inDelta.RevokedAt, inDelta.CrlThisUpdate));
        Assert.Equal((RevocationState.Revoked, CaRevocationReason.CertificateHold, freshBase), (keptByTheDelta.State, keptByTheDelta.Reason, keptByTheDelta.CrlThisUpdate));

        // A reason other than a hold is final, also from lists past their nextUpdate.
        Assert.Equal((RevocationState.Revoked, CaRevocationReason.KeyCompromise), (thenCompromised.State, thenCompromised.Reason));
    }

    /// <summary>A CRL of the issuing CA without an IssuingDistributionPoint (a complete list) for the hold cases.</summary>
    private static byte[] HoldCrl(
        long number,
        DateTimeOffset thisUpdate,
        DateTimeOffset nextUpdate,
        IReadOnlyList<(long Serial, DateTimeOffset At, CaRevocationReason? Reason)> revoked,
        long? deltaBase = null,
        IReadOnlyList<string>? freshestCrl = null,
        System.Security.Cryptography.X509Certificates.X509Certificate2? signer = null) =>
        CertificateInventorySamples.EncodeCrl(PkiSamples.IssuingCa, number, thisUpdate, nextUpdate, revoked, deltaBase, freshestCrl: freshestCrl, signer: signer);

    /// <summary>The answer at <see cref="PkiSamples.Now"/> for <see cref="HeldSerial"/> (an HTTP-only CDP) from one object's base and delta.</summary>
    private static RevocationStatus CheckHeld(byte[] baseCrl, byte[]? delta = null)
    {
        var snapshot = PkiSnapshot.Empty(PkiSamples.ConfigurationDn, PkiSamples.Now) with
        {
            AiaObjects = [new PkiCaObject("CN=Kontoso Wystawiający CA,CN=AIA," + PkiSamples.PublicKeyServicesDn, Guid.NewGuid(), "AIA", PkiCaStore.Aia,
                [new PkiCertificate(PkiSamples.IssuingCaDer, CertificateSummary.Of(PkiSamples.IssuingCaDer))], [])],
            CrlLists = [new PkiCrlList("CN=Wstrzymania,CN=SRV-CA02,CN=CDP," + PkiSamples.PublicKeyServicesDn, Guid.NewGuid(), "Wstrzymania", "SRV-CA02",
                new PkiCrl(baseCrl, CrlSummary.Of(baseCrl)), delta is null ? null : new PkiCrl(delta, CrlSummary.Of(delta)), null)],
        };
        var certificate = CertificateInventorySamples.Certificate(HeldSerial, "Wstrzymany Łukasz", PkiSamples.Now.AddDays(-30), PkiSamples.Now.AddDays(300),
            [PkiSamples.IssuingCrlHttpUrl]);
        return CrlRevocationIndex.Build(snapshot, PkiSamples.Now).Check(certificate);
    }

    [Theory]
    [InlineData("ldap:///CN=Kontoso%20Wystawiaj!0105cy%20CA,CN=SRV-CA02,CN=CDP,CN=Public%20Key%20Services,CN=Services,CN=Configuration,DC=contoso,DC=test?certificateRevocationList?base?objectClass=cRLDistributionPoint",
        "CN=Kontoso Wystawiaj!0105cy CA,CN=SRV-CA02,CN=CDP,CN=Public Key Services,CN=Services,CN=Configuration,DC=contoso,DC=test")]
    [InlineData("LDAP://dc01.contoso.test/CN=CDP,DC=contoso,DC=test", "CN=CDP,DC=contoso,DC=test")]
    [InlineData("http://pki.contoso.test/CertEnroll/a.crl", null)]
    [InlineData("ldap:///", null)]
    [InlineData("ldap://bez-ukośnika", null)]
    public void LdapLocations_AreTheDnsOfTheCdpUrls(string url, string? expected) =>
        Assert.Equal(expected, CrlRevocationIndex.LdapLocation(url));

    [Theory]
    [InlineData("006300", "6300")]
    [InlineData("00", "0")]
    [InlineData("0a01", "A01")]
    public void Serials_CompareWithoutTheirSignByte(string hex, string expected) => Assert.Equal(expected, CrlRevocationIndex.Serial(hex));
}
