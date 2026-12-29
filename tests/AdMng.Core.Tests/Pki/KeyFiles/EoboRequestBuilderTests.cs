using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AdMng.Core.Pki;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Testing.Pki;

namespace AdMng.Core.Tests.Pki.KeyFiles;

/// <summary>
/// The PKCS#10 of an issuance on behalf of another person (docs/dev/p-certificate-services.md 3.3, <i>The request</i>): the key
/// size of the template, the subject built with real escaping, the SAN with the UPN and the e-mail, the template information
/// extension, the signature-only key usage and the submit's attribute string.
/// </summary>
public sealed class EoboRequestBuilderTests
{
    private static readonly EoboTemplateRef Template = new("Podpis-dokumentów", "1.3.6.1.4.1.311.21.8.1.2", 100, 3);

    [Theory]
    [InlineData(null, 2048)]
    [InlineData(1024, 2048)]
    [InlineData(2048, 2048)]
    [InlineData(3072, 3072)]
    [InlineData(4096, 4096)]
    [InlineData(3000, 3008)]
    public void KeySize_IsTheTemplatesMinimum_AtLeast2048_InSteps(int? minimal, int expected)
    {
        var template = new CertificateTemplate { Dn = "CN=Podpis,CN=Certificate Templates", Cn = "Podpis", MinimalKeySize = minimal };

        Assert.Equal(expected, EoboRequestBuilder.KeySize(template));
    }

    [Fact]
    public void BuildSubject_IsTheDisplayNameAndTheMail_InTheScriptsOrder()
    {
        var subject = EoboRequestBuilder.BuildSubject(KeyFileSamples.Lucja);

        var rdns = subject.EnumerateRelativeDistinguishedNames().ToList();
        Assert.Equal(2, rdns.Count);
        Assert.Equal("2.5.4.3", rdns[0].GetSingleElementType().Value);
        Assert.Equal("Łucja Żółć-Nowak", rdns[0].GetSingleElementValue());
        Assert.Equal(EoboRequestBuilder.EmailAddressOid, rdns[1].GetSingleElementType().Value);
        Assert.Equal("lucja.zolc-nowak@contoso.test", rdns[1].GetSingleElementValue());
    }

    [Fact]
    public void BuildSubject_EncodesSpecialCharactersAsTheyAre()
    {
        // The scripts escaped only ","; the builder encodes the value itself, so + = " ; < > # \ need no escaping at all.
        var person = KeyFileSamples.Jan with { DisplayName = "  de la Cruz, Jan + \"Junior\" <#;=\\>  ", Mail = null };

        var rdns = EoboRequestBuilder.BuildSubject(person).EnumerateRelativeDistinguishedNames().ToList();

        Assert.Equal("de la Cruz, Jan + \"Junior\" <#;=\\>", Assert.Single(rdns).GetSingleElementValue());
    }

    [Fact]
    public void BuildSubject_WithoutADisplayName_IsTheAccountName_AndANonAsciiMailIsLeftOut()
    {
        var person = KeyFileSamples.Jan with { DisplayName = " ", Mail = "jan.źdźbło@contoso.test" };

        var rdn = Assert.Single(EoboRequestBuilder.BuildSubject(person).EnumerateRelativeDistinguishedNames());

        Assert.Equal("jan.delacruz", rdn.GetSingleElementValue());
    }

    [Fact]
    public void BuildPkcs10_IsSignedByTheKey_AndCarriesTheSanTheTemplateAndTheKeyUsage()
    {
        using var key = RSA.Create(2048);

        var der = EoboRequestBuilder.BuildPkcs10(key, KeyFileSamples.Lucja, Template);

        var request = CertificateRequest.LoadSigningRequest(der, HashAlgorithmName.SHA256, CertificateRequestLoadOptions.UnsafeLoadCertificateExtensions, RSASignaturePadding.Pkcs1);
        Assert.Equal(EoboRequestBuilder.BuildSubject(KeyFileSamples.Lucja).RawData, request.SubjectName.RawData);
        Assert.Equal(key.ExportSubjectPublicKeyInfo(), request.PublicKey.ExportSubjectPublicKeyInfo());
        var keyUsageExtension = request.CertificateExtensions.Single(e => e.Oid?.Value == "2.5.29.15");
        var keyUsage = new X509KeyUsageExtension();
        keyUsage.CopyFrom(keyUsageExtension);
        Assert.True(keyUsageExtension.Critical);
        Assert.Equal(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, keyUsage.KeyUsages);
        var template = request.CertificateExtensions.Single(e => e.Oid?.Value == EoboRequestBuilder.TemplateInformationOid);
        Assert.False(template.Critical);

        var summary = Certified(request);
        Assert.Equal(["lucja.zolc@contoso.test"], summary.SanUpn);
        Assert.Equal(["lucja.zolc-nowak@contoso.test"], summary.SanEmail);
        Assert.Equal(Template.Oid, summary.TemplateOid);
        Assert.Equal(100, summary.TemplateMajorVersion);
        Assert.Equal(3, summary.TemplateMinorVersion);
        Assert.Equal(2048, summary.KeySize);
        Assert.Empty(summary.Ekus);
    }

    [Fact]
    public void BuildPkcs10_WithoutUpnAndMail_HasNoSan_AndTheKeySizeIsTheKeys()
    {
        using var key = RSA.Create(3072);
        var person = KeyFileSamples.Disabled with { UserPrincipalName = null, Mail = null };

        var request = CertificateRequest.LoadSigningRequest(
            EoboRequestBuilder.BuildPkcs10(key, person, Template), HashAlgorithmName.SHA256, CertificateRequestLoadOptions.UnsafeLoadCertificateExtensions, RSASignaturePadding.Pkcs1);

        Assert.DoesNotContain(request.CertificateExtensions, e => e.Oid?.Value == "2.5.29.17");
        Assert.Equal(3072, Certified(request).KeySize);
    }

    [Fact]
    public void TheTemplateExtension_IsTheOidAndBothVersions()
    {
        var extension = EoboRequestBuilder.TemplateExtension(Template);

        var reader = new AsnReader(extension.RawData, AsnEncodingRules.DER);
        var sequence = reader.ReadSequence();
        Assert.False(reader.HasData);
        Assert.Equal(Template.Oid, sequence.ReadObjectIdentifier());
        Assert.True(sequence.TryReadInt32(out var major));
        Assert.True(sequence.TryReadInt32(out var minor));
        Assert.False(sequence.HasData);
        Assert.Equal((100, 3), (major, minor));
    }

    [Fact]
    public void TheSubmitAttributes_NameTheTemplate()
    {
        var attribute = Assert.Single(EoboRequestBuilder.SubmitAttributes(Template));

        Assert.Equal("CertificateTemplate", attribute.Name);
        Assert.Equal("Podpis-dokumentów", attribute.Value);
    }

    /// <summary>The request certified by a throwaway issuer, read back as the program reads certificates.</summary>
    private static CertificateSummary Certified(CertificateRequest request)
    {
        using var issuerKey = RSA.Create(2048);
        using var certificate = request.Create(
            new X500DistinguishedName("CN=Wystawca testowy"),
            X509SignatureGenerator.CreateForRSA(issuerKey, RSASignaturePadding.Pkcs1),
            PkiSamples.Now.AddDays(-1),
            PkiSamples.Now.AddDays(1),
            [0x01]);
        return CertificateSummary.Of(certificate.RawData)!;
    }
}
