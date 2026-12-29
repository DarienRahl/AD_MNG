using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Testing.Pki;

namespace AdMng.Pki.Tests;

/// <summary>
/// The EOBO CMS (docs/dev/p-certificate-services.md 3.3, <i>The request</i>; MS-WCCE 05726113) read back with
/// <see cref="SignedCms"/> and with <see cref="FakeCertificateAuthority.ParseCms"/>: <c>eContentType</c> <i>id-data</i> over the
/// PKCS#10, one signer by issuer and serial number with SHA-256, the agent certificate included, the signed attributes
/// <i>contentType</i>, <i>messageDigest</i>, <see cref="Pkcs9SigningTime"/> and the BMPString pair <c>RequesterName</c>.
/// </summary>
public sealed class EoboCmsWrapperTests
{
    private const string RequesterName = @"CONTOSO\lucja.zolc";
    private const string ContentTypeOid = "1.2.840.113549.1.9.3";
    private const string MessageDigestOid = "1.2.840.113549.1.9.4";
    private const string SigningTimeOid = "1.2.840.113549.1.9.5";

    private static readonly DateTimeOffset SigningTime = new(2026, 10, 13, 12, 0, 7, TimeSpan.Zero);

    [Fact]
    public void Wrap_IsASignedCmsOfThePkcs10_ByTheAgent()
    {
        var pkcs10 = Pkcs10();

        var der = EoboCmsWrapper.Wrap(pkcs10, KeyFileSamples.AgentCertificate, RequesterName, SigningTime);

        var cms = new SignedCms();
        cms.Decode(der);
        cms.CheckSignature(verifySignatureOnly: true);
        Assert.Equal(EoboCmsWrapper.DataContentTypeOid, cms.ContentInfo.ContentType.Value);
        Assert.Equal(pkcs10, cms.ContentInfo.Content);
        Assert.False(cms.Detached);
        var signer = Assert.Single(cms.SignerInfos.Cast<SignerInfo>());
        Assert.Equal(SubjectIdentifierType.IssuerAndSerialNumber, signer.SignerIdentifier.Type);
        Assert.Equal(EoboCmsWrapper.Sha256Oid, signer.DigestAlgorithm.Value);
        Assert.Equal(KeyFileSamples.AgentCertificate.RawData, Assert.Single(cms.Certificates.Cast<X509Certificate2>()).RawData);
        Assert.Equal(KeyFileSamples.AgentCertificate.RawData, signer.Certificate?.RawData);
    }

    [Fact]
    public void Wrap_SignsTheContentTypeTheDigestTheSigningTimeAndTheRequesterPair()
    {
        var der = EoboCmsWrapper.Wrap(Pkcs10(), KeyFileSamples.AgentCertificate, RequesterName, SigningTime);

        var cms = new SignedCms();
        cms.Decode(der);
        var attributes = Assert.Single(cms.SignerInfos.Cast<SignerInfo>()).SignedAttributes.Cast<CryptographicAttributeObject>().ToList();
        Assert.Equal(
            [ContentTypeOid, MessageDigestOid, SigningTimeOid, EoboRequestBuilder.EnrollmentNameValuePairOid],
            attributes.Select(a => a.Oid.Value!).Order(StringComparer.Ordinal));
        Assert.All(attributes, a => Assert.Single(a.Values));
        var signingTime = new Pkcs9SigningTime();
        signingTime.CopyFrom(attributes.Single(a => a.Oid.Value == SigningTimeOid).Values[0]);
        Assert.Equal(SigningTime, new DateTimeOffset(DateTime.SpecifyKind(signingTime.SigningTime, DateTimeKind.Utc)));

        var pair = attributes.Single(a => a.Oid.Value == EoboRequestBuilder.EnrollmentNameValuePairOid).Values[0];
        var reader = new AsnReader(pair.RawData, AsnEncodingRules.DER).ReadSequence();
        Assert.Equal(new Asn1Tag(UniversalTagNumber.BMPString), reader.PeekTag());
        Assert.Equal(EoboRequestBuilder.RequesterNameAttribute, reader.ReadCharacterString(UniversalTagNumber.BMPString));
        Assert.Equal(new Asn1Tag(UniversalTagNumber.BMPString), reader.PeekTag());
        Assert.Equal(RequesterName, reader.ReadCharacterString(UniversalTagNumber.BMPString));
        Assert.False(reader.HasData);
    }

    [Fact]
    public void Wrap_IsWhatTheFakeCaReads()
    {
        var pkcs10 = Pkcs10();

        var parsed = FakeCertificateAuthority.ParseCms(EoboCmsWrapper.Wrap(pkcs10, KeyFileSamples.AgentCertificate, RequesterName, SigningTime));

        Assert.NotNull(parsed);
        Assert.Equal(EoboCmsWrapper.DataContentTypeOid, parsed.ContentType);
        Assert.Equal(pkcs10, parsed.Pkcs10);
        Assert.Equal(RequesterName, parsed.RequesterName);
        Assert.Equal(KeyFileSamples.AgentCertificate.RawData, parsed.SignerCertificate);
        Assert.Contains(SigningTimeOid, parsed.SignedAttributes);
        Assert.Contains(EoboRequestBuilder.EnrollmentNameValuePairOid, parsed.SignedAttributes);
    }

    [Fact]
    public void NameValuePair_IsTwoBmpStrings()
    {
        Assert.Equal(
            [0x30, 0x0A, 0x1E, 0x02, 0x00, 0x41, 0x1E, 0x04, 0x00, 0x5C, 0x01, 0x42],
            EoboCmsWrapper.NameValuePair("A", "\\ł"));
    }

    [Fact]
    public void Wrap_RefusesAnAgentWithoutItsKey_AndAnEmptyRequest()
    {
        using var withoutKey = X509CertificateLoader.LoadCertificate(KeyFileSamples.AgentCertificate.RawData);

        Assert.Throws<ArgumentException>(() => EoboCmsWrapper.Wrap(Pkcs10(), withoutKey, RequesterName, SigningTime));
        Assert.Throws<ArgumentException>(() => EoboCmsWrapper.Wrap([], KeyFileSamples.AgentCertificate, RequesterName, SigningTime));
        Assert.Throws<ArgumentException>(() => EoboCmsWrapper.Wrap(Pkcs10(), KeyFileSamples.AgentCertificate, " ", SigningTime));
    }

    private static byte[] Pkcs10()
    {
        using var key = RSA.Create(2048);
        return EoboRequestBuilder.BuildPkcs10(key, KeyFileSamples.Lucja, new EoboTemplateRef("Podpis", "1.3.6.1.4.1.311.21.8.1.2", 100, 3));
    }
}
