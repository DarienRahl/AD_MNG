using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Testing.Pki;

namespace AdMng.Testing;

/// <summary>
/// The CRLs and certificates of <see cref="FakeDirectoryBuilder.AddCertificateInventorySample(SampleCompany, PublicKeySample)"/>
/// (docs/dev/p-certificate-services.md 3.6, 3.9; P2a + P4a item B): the partitions of the issuing CA in <c>CN=CDP</c>, the
/// serial numbers by the revocation answer the index must give at <see cref="PkiSamples.Now"/>, and the encoders the tests
/// share (a CRL with an IssuingDistributionPoint, entry reasons and a chosen signing key; a PKCS #7 bundle as Outlook
/// publishes it). Synthetic data only.
/// </summary>
public static class CertificateInventorySamples
{
    /// <summary>The NetBIOS name of the sample domain (its <c>crossRef</c>).</summary>
    public const string NetBiosDomain = "CONTOSO";

    /// <summary>A certificate of the issuing CA's main CRL that no CRL lists (<i>nieodwołany</i>).</summary>
    public const long NotRevoked = 0x5010;

    /// <summary>Listed by the base CRL 42 of <see cref="PkiSamples.IssuingCrlDer"/> (no reason: <i>nieokreślony</i>).</summary>
    public const long RevokedInBase = 0x5001;

    /// <summary>Listed by the delta CRL 43 of <see cref="PkiSamples.IssuingDeltaCrlDer"/>.</summary>
    public const long RevokedInDelta = 0x5003;

    /// <summary>Partition 1: revoked in its delta CRL (<i>naruszenie klucza</i>).</summary>
    public const long PartitionRevokedInDelta = 0x5101;

    /// <summary>Partition 1: revoked in its base CRL (<i>zastąpiony</i>).</summary>
    public const long PartitionRevokedInBase = 0x5102;

    /// <summary>Partition 1: on hold in its base CRL, taken back (removeFromCRL) in its delta: <i>nieodwołany</i>.</summary>
    public const long PartitionHoldReleased = 0x5103;

    /// <summary>Partition 1: listed nowhere.</summary>
    public const long PartitionNotRevoked = 0x5104;

    /// <summary>Partition 1 named only by its HTTP URL (the IssuingDistributionPoint maps it).</summary>
    public const long PartitionByHttpOnly = 0x5105;

    /// <summary>Partition 2, whose base CRL is past its <c>nextUpdate</c>: not listed – <i>nie wiadomo</i> (stale).</summary>
    public const long StaleNotListed = 0x5201;

    /// <summary>Partition 2: listed in the stale CRL (<i>naruszenie klucza</i>) – a revocation stays final.</summary>
    public const long StaleListed = 0x5202;

    /// <summary>Partition 3, whose CRL's signature does not verify.</summary>
    public const long BadSignature = 0x5301;

    /// <summary>Partition 4, whose base CRL names a delta CRL that is not in AD.</summary>
    public const long MissingDelta = 0x5401;

    /// <summary>Partition 5, which has no CRL in AD.</summary>
    public const long NoCrl = 0x5501;

    /// <summary>The partitions with a <c>cRLDistributionPoint</c> object (5 has none).</summary>
    public static IReadOnlyList<int> Partitions { get; } = [1, 2, 3, 4];

    /// <summary>The cn of partition <paramref name="partition"/>'s <c>cRLDistributionPoint</c> object under <c>CN=SRV-CA02,CN=CDP</c>.</summary>
    public static string PartitionCn(int partition) => PkiSamples.Sanitized(PkiSamples.IssuingCaName) + "-P" + partition;

    /// <summary>The LDAP location of a partition's CRL (as AD CS writes it into the CDP and the IssuingDistributionPoint).</summary>
    public static string PartitionLdapUrl(int partition) =>
        $"ldap:///CN={PartitionCn(partition)},CN={PkiSamples.IssuingCaComputer},CN=CDP,{PkiSamples.PublicKeyServicesDn}?certificateRevocationList?base?objectClass=cRLDistributionPoint"
            .Replace(" ", "%20", StringComparison.Ordinal);

    /// <summary>The HTTP location of a partition's CRL.</summary>
    public static string PartitionHttpUrl(int partition) =>
        ("http://pki.contoso.test/CertEnroll/" + PartitionCn(partition) + ".crl").Replace(" ", "%20", StringComparison.Ordinal);

    /// <summary>The HTTP location of a partition's delta CRL (the Freshest CRL of its base).</summary>
    public static string PartitionDeltaHttpUrl(int partition) =>
        ("http://pki.contoso.test/CertEnroll/" + PartitionCn(partition) + "+.crl").Replace(" ", "%20", StringComparison.Ordinal);

    /// <summary>The CDP URLs of a certificate in partition <paramref name="partition"/>.</summary>
    public static IReadOnlyList<string> PartitionCdp(int partition) => [PartitionLdapUrl(partition), PartitionHttpUrl(partition)];

    /// <summary>
    /// An end-entity certificate of <see cref="PkiSamples.IssuingCa"/> (secure e-mail, document signing; the e-mail in the SAN)
    /// with the CDP of <paramref name="cdp"/> (default: the issuing CA's main CRL).
    /// </summary>
    public static byte[] Certificate(long serial, string commonName, DateTimeOffset notBefore, DateTimeOffset notAfter, IReadOnlyList<string>? cdp = null, string? templateOid = null) =>
        PkiSamples.IssueDer(new PkiCertificateOptions
        {
            CommonName = commonName,
            SerialNumber = serial,
            NotBefore = notBefore,
            NotAfter = notAfter,
            Ekus = [PkiSamples.SecureEmail, "1.3.6.1.4.1.311.10.3.12"],
            Email = "certyfikaty@contoso.test",
            TemplateOid = templateOid,
            Issuer = PkiSamples.IssuingCa,
            CrlDistributionPoints = cdp,
        });

    /// <summary>A certificate valid at <see cref="PkiSamples.Now"/> (2026-01-01 – 2027-01-01) of partition <paramref name="partition"/> (0: the main CRL).</summary>
    public static byte[] InPartition(long serial, int partition) => Certificate(
        serial, "Certyfikat " + serial.ToString("X", System.Globalization.CultureInfo.InvariantCulture),
        new DateTimeOffset(2026, 1, 1, 8, 0, 0, TimeSpan.Zero), new DateTimeOffset(2027, 1, 1, 8, 0, 0, TimeSpan.Zero),
        partition == 0 ? null : PartitionCdp(partition));

    /// <summary>
    /// A CRL (RFC 5280 5.1) signed with the RSA key of <paramref name="signer"/> (default: <paramref name="issuer"/>) in the name and
    /// key identifier of <paramref name="issuer"/>: entries with an optional reason code, the CRL number, a Delta CRL Indicator
    /// for a delta, an IssuingDistributionPoint with <paramref name="idpUrls"/> and the Freshest CRL of a base.
    /// </summary>
    public static byte[] EncodeCrl(
        X509Certificate2 issuer,
        long number,
        DateTimeOffset thisUpdate,
        DateTimeOffset? nextUpdate,
        IReadOnlyList<(long Serial, DateTimeOffset At, CaRevocationReason? Reason)> revoked,
        long? deltaBase = null,
        IReadOnlyList<string>? idpUrls = null,
        IReadOnlyList<string>? freshestCrl = null,
        X509Certificate2? signer = null)
    {
        ArgumentNullException.ThrowIfNull(issuer);
        ArgumentNullException.ThrowIfNull(revoked);
        using var key = (signer ?? issuer).GetRSAPrivateKey() ?? throw new ArgumentException("The signer needs an RSA private key.", nameof(signer));
        var ski = issuer.Extensions.OfType<X509SubjectKeyIdentifierExtension>().Single().SubjectKeyIdentifierBytes.ToArray();

        var tbs = new AsnWriter(AsnEncodingRules.DER);
        tbs.PushSequence();
        tbs.WriteInteger(1);
        WriteSha256WithRsa(tbs);
        tbs.WriteEncodedValue(issuer.SubjectName.RawData);
        tbs.WriteUtcTime(thisUpdate);
        if (nextUpdate is { } next)
        {
            tbs.WriteUtcTime(next);
        }

        if (revoked.Count > 0)
        {
            tbs.PushSequence();
            foreach (var (serial, at, reason) in revoked)
            {
                tbs.PushSequence();
                tbs.WriteIntegerUnsigned(PkiSamples.Serial(serial));
                tbs.WriteUtcTime(at);
                if (reason is { } code)
                {
                    tbs.PushSequence();
                    WriteExtension(tbs, "2.5.29.21", critical: false, w => w.WriteEnumeratedValue(code));
                    tbs.PopSequence();
                }

                tbs.PopSequence();
            }

            tbs.PopSequence();
        }

        var extensions = new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true);
        tbs.PushSequence(extensions);
        tbs.PushSequence();
        WriteExtension(tbs, "2.5.29.35", critical: false, w =>
        {
            w.PushSequence();
            w.WriteOctetString(ski, new Asn1Tag(TagClass.ContextSpecific, 0));
            w.PopSequence();
        });
        WriteExtension(tbs, "2.5.29.20", critical: false, w => w.WriteInteger(number));
        if (deltaBase is { } baseNumber)
        {
            WriteExtension(tbs, "2.5.29.27", critical: true, w => w.WriteInteger(baseNumber));
        }

        if (idpUrls is { Count: > 0 })
        {
            WriteExtension(tbs, "2.5.29.28", critical: true, w =>
            {
                var tag0 = new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true);
                w.PushSequence();
                w.PushSequence(tag0);
                w.PushSequence(tag0);
                foreach (var url in idpUrls)
                {
                    w.WriteCharacterString(UniversalTagNumber.IA5String, url, new Asn1Tag(TagClass.ContextSpecific, 6));
                }

                w.PopSequence(tag0);
                w.PopSequence(tag0);
                w.PopSequence();
            });
        }

        if (freshestCrl is { Count: > 0 })
        {
            var value = CertificateRevocationListBuilder.BuildCrlDistributionPointExtension(freshestCrl, critical: false).RawData;
            WriteExtension(tbs, PkiSamples.FreshestCrlOid, critical: false, w => w.WriteEncodedValue(value));
        }

        tbs.PopSequence();
        tbs.PopSequence(extensions);
        tbs.PopSequence();
        var tbsBytes = tbs.Encode();

        var crl = new AsnWriter(AsnEncodingRules.DER);
        crl.PushSequence();
        crl.WriteEncodedValue(tbsBytes);
        WriteSha256WithRsa(crl);
        crl.WriteBitString(key.SignData(tbsBytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        crl.PopSequence();
        return crl.Encode();
    }

    /// <summary>
    /// A PKCS #7 <c>SignedData</c> without signers holding <paramref name="certificates"/> – the <c>userSMIMECertificate</c> value
    /// Outlook publishes (the person's certificate and its chain).
    /// </summary>
    public static byte[] SmimeBundle(params byte[][] certificates)
    {
        ArgumentNullException.ThrowIfNull(certificates);
        var writer = new AsnWriter(AsnEncodingRules.DER);
        writer.PushSequence();
        writer.WriteObjectIdentifier("1.2.840.113549.1.7.2");
        var explicit0 = new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true);
        writer.PushSequence(explicit0);
        writer.PushSequence();
        writer.WriteInteger(1);
        writer.PushSetOf();
        writer.PopSetOf();
        writer.PushSequence();
        writer.WriteObjectIdentifier("1.2.840.113549.1.7.1");
        writer.PopSequence();
        writer.PushSetOf(explicit0);
        foreach (var certificate in certificates)
        {
            writer.WriteEncodedValue(certificate);
        }

        writer.PopSetOf(explicit0);
        writer.PushSetOf();
        writer.PopSetOf();
        writer.PopSequence();
        writer.PopSequence(explicit0);
        writer.PopSequence();
        return writer.Encode();
    }

    /// <summary>The CRLs of partition <paramref name="partition"/> (base, delta or null) at <see cref="PkiSamples.Now"/>.</summary>
    public static (byte[] Base, byte[]? Delta) PartitionCrls(int partition)
    {
        var issuing = PkiSamples.IssuingCa;
        var idp = PartitionCdp(partition);
        var thisUpdate = new DateTimeOffset(2026, 10, 10, 0, 0, 0, TimeSpan.Zero);
        var nextUpdate = new DateTimeOffset(2026, 10, 17, 12, 0, 0, TimeSpan.Zero);
        switch (partition)
        {
            case 1:
                return (
                    EncodeCrl(issuing, 50, thisUpdate, nextUpdate,
                        [(PartitionRevokedInBase, new(2026, 9, 1, 10, 0, 0, TimeSpan.Zero), CaRevocationReason.Superseded),
                            (PartitionHoldReleased, new(2026, 10, 1, 10, 0, 0, TimeSpan.Zero), CaRevocationReason.CertificateHold)],
                        idpUrls: idp, freshestCrl: [PartitionDeltaHttpUrl(1)]),
                    EncodeCrl(issuing, 51, new(2026, 10, 12, 0, 0, 0, TimeSpan.Zero), new(2026, 10, 14, 0, 0, 0, TimeSpan.Zero),
                        [(PartitionRevokedInDelta, new(2026, 10, 12, 6, 0, 0, TimeSpan.Zero), CaRevocationReason.KeyCompromise),
                            (PartitionHoldReleased, new(2026, 10, 12, 7, 0, 0, TimeSpan.Zero), CaRevocationReason.RemoveFromCrl)],
                        deltaBase: 50, idpUrls: idp));
            case 2:
                return (EncodeCrl(issuing, 60, new(2026, 9, 1, 0, 0, 0, TimeSpan.Zero), new(2026, 10, 1, 0, 0, 0, TimeSpan.Zero),
                    [(StaleListed, new(2026, 8, 20, 10, 0, 0, TimeSpan.Zero), CaRevocationReason.KeyCompromise)], idpUrls: idp), null);
            case 3:
                // Signed with the root CA's key in the issuing CA's name: the signature does not verify.
                return (EncodeCrl(issuing, 70, thisUpdate, nextUpdate, [], idpUrls: idp, signer: PkiSamples.RootCa), null);
            case 4:
                return (EncodeCrl(issuing, 80, thisUpdate, nextUpdate, [], idpUrls: idp, freshestCrl: [PartitionDeltaHttpUrl(4)]), null);
            default:
                throw new ArgumentOutOfRangeException(nameof(partition));
        }
    }

    private static void WriteSha256WithRsa(AsnWriter writer)
    {
        writer.PushSequence();
        writer.WriteObjectIdentifier("1.2.840.113549.1.1.11");
        writer.WriteNull();
        writer.PopSequence();
    }

    private static void WriteExtension(AsnWriter writer, string oid, bool critical, Action<AsnWriter> value)
    {
        var inner = new AsnWriter(AsnEncodingRules.DER);
        value(inner);
        writer.PushSequence();
        writer.WriteObjectIdentifier(oid);
        if (critical)
        {
            writer.WriteBoolean(true);
        }

        writer.WriteOctetString(inner.Encode());
        writer.PopSequence();
    }
}

/// <summary>
/// <i>W katalogu</i> and the CRL index (P2a + P4a item B, docs/dev/p-certificate-services.md 3.13): the partitioned CRLs of the
/// issuing CA in <c>CN=CDP</c> and accounts with published certificates in every state of 3.6.
/// </summary>
public sealed partial class FakeDirectoryBuilder
{
    /// <summary>
    /// Seeds the PKI of <see cref="AddPublicKeySample"/> first, then <see cref="AddCertificateInventorySample(SampleCompany, PublicKeySample)"/>.
    /// </summary>
    public CertificateInventorySample AddCertificateInventorySample(SampleCompany company) =>
        AddCertificateInventorySample(company, AddPublicKeySample(company));

    /// <summary>
    /// The inventory sample on top of <see cref="AddPublicKeySample"/> (call that first and pass its result): at
    /// <see cref="PkiSamples.Now"/>
    /// <list type="bullet">
    /// <item>the domain's <c>crossRef</c> with <c>nETBIOSName</c> <see cref="CertificateInventorySamples.NetBiosDomain"/> (added to
    /// an existing one);</item>
    /// <item>four partitions of the issuing CA in <c>CN=SRV-CA02,CN=CDP</c>, each CRL with an IssuingDistributionPoint – 1: a base
    /// and a delta CRL (revoked in either, a hold taken back), 2: a base CRL past its <c>nextUpdate</c>, 3: a base CRL whose
    /// signature does not verify, 4: a base CRL that names a delta CRL that is not there (partition 5 has none) – beside the
    /// base 42 and delta 43 of <see cref="AddPublicKeySample"/>;</item>
    /// <item>in <c>OU=Inwentarz certyfikatów</c>: Agnieszka Łęcka (valid, and an expired older value), Ryszard Ćwikliński
    /// (expiring in 10 days), Dorota Źródłowska (not yet valid), Ewelina Ślusarczyk (revoked in partition 1's delta), Tadeusz
    /// Żmijewski (an unreadable value and a certificate of the stale partition), Halina Wróbel (a <c>userSMIMECertificate</c>
    /// bundle with her certificate and the issuing CA), Krystyna Bąk (disabled, with a valid certificate).</item>
    /// </list>
    /// </summary>
    public CertificateInventorySample AddCertificateInventorySample(SampleCompany company, PublicKeySample pki)
    {
        ArgumentNullException.ThrowIfNull(company);
        ArgumentNullException.ThrowIfNull(pki);
        var crossRef = EnsureDomainCrossRef();

        // The partitions of the issuing CA (owned by its computer, as AD CS creates them).
        var issuingCdpHost = Dn("CN", PkiSamples.IssuingCaComputer, pki.CdpContainer);
        var partitions = new Dictionary<int, string>();
        foreach (var partition in CertificateInventorySamples.Partitions)
        {
            var (baseCrl, delta) = CertificateInventorySamples.PartitionCrls(partition);
            partitions[partition] = Seed(Dn("CN", CertificateInventorySamples.PartitionCn(partition), issuingCdpHost), new Dictionary<string, object?>
            {
                [Attr.ObjectClass] = new[] { "top", "cRLDistributionPoint" },
                ["certificateRevocationList"] = baseCrl,
                ["deltaRevocationList"] = delta,
            }, null);
        }

        // The accounts.
        var now = PkiSamples.Now;
        var ou = AddOu("Inwentarz certyfikatów", company.CompanyOu);
        string Person(string given, string surname, bool disabled = false)
        {
            var dn = AddUser(given, surname, ou, new Dictionary<string, object?>
            {
                [Attr.UserAccountControl] = (int)(disabled
                    ? UserAccountControl.NormalAccount | UserAccountControl.AccountDisable
                    : UserAccountControl.NormalAccount),
            });
            Session.SetValues(dn, Attr.Mail, Session.GetValues(dn, Attr.SamAccountName).Single() + "@" + DomainDnsName);
            return dn;
        }

        var valid = Person("Agnieszka", "Łęcka");
        Session.SetValues(valid, PkiUserCertificate,
            CertificateInventorySamples.Certificate(CertificateInventorySamples.NotRevoked, "Agnieszka Łęcka", now.AddDays(-30), now.AddDays(335)),
            CertificateInventorySamples.Certificate(0x5011, "Agnieszka Łęcka", now.AddDays(-400), now.AddDays(-35)));
        var expiring = Person("Ryszard", "Ćwikliński");
        Session.SetValues(expiring, PkiUserCertificate,
            CertificateInventorySamples.Certificate(0x5012, "Ryszard Ćwikliński", now.AddDays(-355), now.AddDays(10)));
        var notYetValid = Person("Dorota", "Źródłowska");
        Session.SetValues(notYetValid, PkiUserCertificate,
            CertificateInventorySamples.Certificate(0x5013, "Dorota Źródłowska", now.AddDays(5), now.AddDays(370)));
        var revoked = Person("Ewelina", "Ślusarczyk");
        Session.SetValues(revoked, PkiUserCertificate,
            CertificateInventorySamples.InPartition(CertificateInventorySamples.PartitionRevokedInDelta, 1));
        var unknown = Person("Tadeusz", "Żmijewski");
        Session.SetValues(unknown, PkiUserCertificate,
            new byte[] { 0x30, 0x03, 0x02, 0x01, 0x07 },
            CertificateInventorySamples.InPartition(CertificateInventorySamples.StaleNotListed, 2));
        var smime = Person("Halina", "Wróbel");
        Session.SetValues(smime, PkiAttributes.UserSmimeCertificate, CertificateInventorySamples.SmimeBundle(
            CertificateInventorySamples.Certificate(0x5014, "Halina Wróbel", now.AddDays(-10), now.AddDays(355)), PkiSamples.IssuingCaDer));
        var disabledAccount = Person("Krystyna", "Bąk", disabled: true);
        Session.SetValues(disabledAccount, PkiUserCertificate,
            CertificateInventorySamples.Certificate(0x5015, "Krystyna Bąk", now.AddDays(-60), now.AddDays(300)));

        return new CertificateInventorySample(pki, crossRef, partitions, ou, valid, expiring, notYetValid, revoked, unknown, smime, disabledAccount);
    }

    /// <summary>The domain's <c>crossRef</c> (<c>CN=CONTOSO,CN=Partitions</c>) with its <c>nETBIOSName</c>, created when missing.</summary>
    private string EnsureDomainCrossRef()
    {
        if (PdcNtdsSettingsDn is null)
        {
            AddWatchdogInfrastructure();
        }

        var dn = Dn("CN", DomainDnsName.Split('.')[0].ToUpperInvariant(), PartitionsDn);
        if (!Session.Exists(dn))
        {
            return Seed(dn, new Dictionary<string, object?>
            {
                [Attr.ObjectClass] = new[] { "top", "crossRef" },
                ["systemFlags"] = 3,
                ["dnsRoot"] = DomainDnsName,
                [CaRequesterResolver.NamingContextAttribute] = DomainDn,
                [CaRequesterResolver.NetBiosNameAttribute] = CertificateInventorySamples.NetBiosDomain,
            }, null);
        }

        if (Session.GetValues(dn, CaRequesterResolver.NetBiosNameAttribute).Count == 0)
        {
            Session.SetValues(dn, CaRequesterResolver.NetBiosNameAttribute, CertificateInventorySamples.NetBiosDomain);
        }

        return dn;
    }
}

/// <summary>
/// The objects of <see cref="FakeDirectoryBuilder.AddCertificateInventorySample(SampleCompany, PublicKeySample)"/> (DNs).
/// </summary>
/// <param name="Pki">The PKI it was added to.</param>
/// <param name="CrossRef">The domain's <c>crossRef</c>.</param>
/// <param name="Partitions">The <c>cRLDistributionPoint</c> objects of the partitions by number.</param>
/// <param name="Ou">OU=Inwentarz certyfikatów.</param>
/// <param name="Valid">Agnieszka Łęcka: a valid certificate and an expired older one.</param>
/// <param name="Expiring">Ryszard Ćwikliński: expiring in 10 days.</param>
/// <param name="NotYetValid">Dorota Źródłowska: valid from in 5 days.</param>
/// <param name="Revoked">Ewelina Ślusarczyk: revoked (partition 1's delta, key compromise).</param>
/// <param name="Unknown">Tadeusz Żmijewski: an unreadable value and a certificate whose CRL is stale.</param>
/// <param name="Smime">Halina Wróbel: a <c>userSMIMECertificate</c> bundle.</param>
/// <param name="Disabled">Krystyna Bąk: a disabled account with a valid certificate.</param>
public sealed record CertificateInventorySample(
    PublicKeySample Pki,
    string CrossRef,
    IReadOnlyDictionary<int, string> Partitions,
    string Ou,
    string Valid,
    string Expiring,
    string NotYetValid,
    string Revoked,
    string Unknown,
    string Smime,
    string Disabled);
