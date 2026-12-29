using System.Formats.Asn1;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using AdMng.Core.Pki.Requests;
using AdMng.Testing.Pki;

namespace AdMng.Core.Tests.Pki.Requests;

/// <summary>
/// <see cref="CertificateRequestReader"/> (docs/dev/p2b-certificate-issuance.md 3): every input form, the decoded fields and
/// every refusal that needs no directory.
/// </summary>
public sealed class CertificateRequestReaderTests
{
    private static readonly byte[] WebRequest = RequestSamples.Pkcs10("CN=www.contoso.test, O=Kontoso, C=PL", r =>
    {
        r.CertificateExtensions.Add(RequestSamples.San(s =>
        {
            s.AddDnsName("www.contoso.test");
            s.AddDnsName("sklep.contoso.test");
            s.AddIpAddress(IPAddress.Parse("10.20.30.40"));
        }));
        r.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(PkiSamples.ServerAuthentication)], critical: false));
    });

    public static TheoryData<string> Forms => new("der", "pem", "newpem", "base64", "utf8bom", "utf16le", "utf16be");

    [Theory]
    [MemberData(nameof(Forms))]
    public void EveryInputForm_GivesTheSameDer(string form)
    {
        var pem = PemEncoding.WriteString("CERTIFICATE REQUEST", WebRequest);
        var file = form switch
        {
            "der" => WebRequest,
            "pem" => Encoding.ASCII.GetBytes("Requested by the web team\n" + pem + "\n"),
            "newpem" => Encoding.ASCII.GetBytes(PemEncoding.WriteString("NEW CERTIFICATE REQUEST", WebRequest).Replace("\n", "\r\n", StringComparison.Ordinal)),
            "base64" => Encoding.ASCII.GetBytes(Convert.ToBase64String(WebRequest, Base64FormattingOptions.InsertLineBreaks) + "\r\n"),
            "utf8bom" => [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(pem)],
            "utf16le" => [0xFF, 0xFE, .. Encoding.Unicode.GetBytes(pem)],
            _ => [0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(pem)],
        };

        var reading = CertificateRequestReader.Read(file);

        Assert.True(reading.IsAccepted, reading.ToString());
        Assert.Equal(WebRequest, reading.Request!.Der);
    }

    [Fact]
    public void TheFields_AreDecoded()
    {
        var request = CertificateRequestReader.Read(WebRequest).Request!;

        Assert.Equal("CN=www.contoso.test, O=Kontoso, C=PL", request.Subject);
        Assert.Equal(["www.contoso.test"], request.CommonNames);
        Assert.Equal(
            [(RequestNameKind.Dns, "www.contoso.test"), (RequestNameKind.Dns, "sklep.contoso.test"), (RequestNameKind.IpAddress, "10.20.30.40")],
            request.Names.Select(n => (n.Kind, n.Value)));
        Assert.Equal((RequestKeyAlgorithm.Rsa, 2048), (request.KeyAlgorithm, request.KeySize));
        Assert.True(request.SignatureValid);
        Assert.Equal([PkiSamples.ServerAuthentication], request.Purposes);
        Assert.False(request.CarriesApplicationPolicies);
        Assert.False(request.Template.IsNamed);
        Assert.False(request.HasChallengePassword);
        Assert.DoesNotContain("contoso", request.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AnEcdsaRequest_IsRead()
    {
        var request = CertificateRequestReader.Read(RequestSamples.Ecdsa()).Request!;

        Assert.Equal((RequestKeyAlgorithm.Ecdsa, 256, true), (request.KeyAlgorithm, request.KeySize, request.SignatureValid));
    }

    [Fact]
    public void AChallengePassword_IsOnlyReportedAsPresent()
    {
        const string secret = "Sekret-ABC123";
        var der = RequestSamples.Pkcs10(configure: r => r.OtherRequestAttributes.Add(RequestSamples.ChallengePassword(secret)));

        var reading = CertificateRequestReader.Read(der);

        Assert.True(reading.IsAccepted);
        var request = reading.Request!;
        Assert.True(request.HasChallengePassword);
        var texts = new[]
        {
            request.ToString(), request.Subject, string.Join(";", request.CommonNames), string.Join(";", request.Purposes),
            string.Join(";", request.OtherExtensions), string.Join(";", request.Names.Select(n => n.Value)), string.Join(";", request.Template.Names),
        };
        Assert.DoesNotContain(texts, t => t.Contains(secret, StringComparison.Ordinal));
    }

    [Fact]
    public void TheTemplateNamedInside_IsReported()
    {
        var der = RequestSamples.Pkcs10(configure: r =>
        {
            r.CertificateExtensions.Add(RequestSamples.TemplateInformation("1.3.6.1.4.1.311.21.8.1.2.3"));
            r.CertificateExtensions.Add(RequestSamples.TemplateName("WebServer"));
            r.OtherRequestAttributes.Add(RequestSamples.NameValuePair("CertificateTemplate", "Inny-Szablon"));
        });

        var request = CertificateRequestReader.Read(der).Request!;

        Assert.Equal(["1.3.6.1.4.1.311.21.8.1.2.3"], request.Template.Oids);
        // The attributes are a SET: their order is the encoding's.
        Assert.Equal(["Inny-Szablon", "WebServer"], request.Template.Names.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void ApplicationPolicies_ArePurposes()
    {
        var der = RequestSamples.Pkcs10(configure: r => r.CertificateExtensions.Add(RequestSamples.ApplicationPolicies(PkiSamples.ClientAuthentication)));

        var request = CertificateRequestReader.Read(der).Request!;

        Assert.True(request.CarriesApplicationPolicies);
        Assert.Equal([PkiSamples.ClientAuthentication], request.Purposes);
    }

    public static TheoryData<string> IdentityClaims => new("upn", "othername", "sidurl", "sidextension", "microsoft-attribute");

    [Theory]
    [MemberData(nameof(IdentityClaims))]
    public void AUserIdentity_IsRefused(string claim)
    {
        var der = RequestSamples.Pkcs10(configure: r =>
        {
            switch (claim)
            {
                case "upn":
                    r.CertificateExtensions.Add(RequestSamples.San(s => s.AddUserPrincipalName("administrator@contoso.test")));
                    break;
                case "othername":
                    r.CertificateExtensions.Add(RequestSamples.SanOtherName("1.3.6.1.4.1.311.25.2.1", "S-1-5-21-1-2-3-500"));
                    break;
                case "sidurl":
                    r.CertificateExtensions.Add(RequestSamples.San(s => s.AddUri(new Uri("tag:microsoft.com,2022-09-14:sid:S-1-5-21-1-2-3-500"))));
                    break;
                case "sidextension":
                    r.CertificateExtensions.Add(new X509Extension("1.3.6.1.4.1.311.25.2", [0x30, 0x00], critical: false));
                    break;
                default:
                    r.OtherRequestAttributes.Add(RequestSamples.MicrosoftExtensions(
                        RequestSamples.San(s => s.AddUserPrincipalName("administrator@contoso.test"))));
                    break;
            }
        });

        var reading = CertificateRequestReader.Read(der);

        Assert.Equal([RequestRefusal.ClaimsUserIdentity], reading.Refusals);
    }

    [Theory]
    [InlineData("SAN")]
    [InlineData("san")]
    [InlineData("CertificateUsage")]
    public void NamesOrPurposesInTheAttributes_AreRefused(string name)
    {
        var der = RequestSamples.Pkcs10(configure: r => r.OtherRequestAttributes.Add(RequestSamples.NameValuePair(name, "upn=administrator@contoso.test")));

        Assert.Equal([RequestRefusal.ValuesInAttributes], CertificateRequestReader.Read(der).Refusals);
    }

    [Fact]
    public void ACaRequest_ASmallKey_AndNoName_AreRefused()
    {
        var ca = RequestSamples.Pkcs10(configure: r => r.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, critical: true)));
        using var small = RSA.Create(1024);
        var weak = RequestSamples.Pkcs10(key: small);
        var noName = RequestSamples.Pkcs10("O=Kontoso");

        Assert.Equal([RequestRefusal.CertificationAuthority], CertificateRequestReader.Read(ca).Refusals);
        Assert.Equal([RequestRefusal.KeyTooSmall], CertificateRequestReader.Read(weak).Refusals);
        Assert.Equal([RequestRefusal.NoName], CertificateRequestReader.Read(noName).Refusals);
        // An end-entity basic constraints is not a CA request.
        var endEntity = RequestSamples.Pkcs10(configure: r => r.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, critical: false)));
        Assert.True(CertificateRequestReader.Read(endEntity).IsAccepted);
    }

    [Fact]
    public void ABadSignature_IsRefused()
    {
        var der = (byte[])WebRequest.Clone();
        der[^1] ^= 0x01;

        var reading = CertificateRequestReader.Read(der);

        Assert.False(reading.Request!.SignatureValid);
        Assert.Equal([RequestRefusal.BadSignature], reading.Refusals);
    }

    [Fact]
    public void WhatIsNoRequest_IsRefused()
    {
        var certificate = PkiSamples.IssuingCaDer;
        var certificatePem = Encoding.ASCII.GetBytes(PemEncoding.WriteString("CERTIFICATE", certificate));
        var keyPem = Encoding.ASCII.GetBytes(PemEncoding.WriteString("PRIVATE KEY", [0x30, 0x03, 0x02, 0x01, 0x00]));

        Assert.Equal([RequestRefusal.NotPkcs10], CertificateRequestReader.Read(certificate).Refusals);
        Assert.Equal([RequestRefusal.NotPkcs10], CertificateRequestReader.Read(certificatePem).Refusals);
        Assert.Equal([RequestRefusal.NotPkcs10], CertificateRequestReader.Read(keyPem).Refusals);
        Assert.Equal([RequestRefusal.Unreadable], CertificateRequestReader.Read("to nie jest żądanie"u8).Refusals);
        Assert.Equal([RequestRefusal.Unreadable], CertificateRequestReader.Read([]).Refusals);
        Assert.Equal([RequestRefusal.TooLarge], CertificateRequestReader.Read(new byte[CertificateRequestReader.MaximumSize + 1]).Refusals);
        Assert.Null(CertificateRequestReader.Read(certificate).Request);
    }

    [Fact]
    public void APemWithAKeyBeforeTheRequest_ReadsTheRequest()
    {
        var text = PemEncoding.WriteString("PRIVATE KEY", [0x30, 0x03, 0x02, 0x01, 0x00]) + "\n" + PemEncoding.WriteString("CERTIFICATE REQUEST", WebRequest);

        Assert.True(CertificateRequestReader.Read(Encoding.ASCII.GetBytes(text)).IsAccepted);
    }

    [Fact]
    public void TrailingDataInsideAnExtensionValue_IsNoRequest()
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteCharacterString(UniversalTagNumber.IA5String, "www.contoso.test", new Asn1Tag(TagClass.ContextSpecific, 2));
        }

        byte[] value = [.. writer.Encode(), 0x05, 0x00];
        var der = RequestSamples.Pkcs10(configure: r => r.CertificateExtensions.Add(new X509Extension("2.5.29.17", value, critical: false)));

        Assert.Equal([RequestRefusal.NotPkcs10], CertificateRequestReader.Read(der).Refusals);
    }

    public static TheoryData<string> UnreadableNames => new("nul-in-dns", "universal-string-cn", "newline-in-cn");

    [Theory]
    [MemberData(nameof(UnreadableNames))]
    public void ANameThatCannotBeChecked_IsNoRequest(string what)
    {
        var der = what switch
        {
            "nul-in-dns" => RequestSamples.Pkcs10(configure: r => r.CertificateExtensions.Add(DnsNameExtension("dc01.contoso.test\0.example"))),
            "newline-in-cn" => RequestSamples.Pkcs10("CN=\"dc01\n.contoso.test\""),
            _ => SubjectRequest(writer => writer.WriteEncodedValue([0x1C, 0x08, 0, 0, 0, 0x64, 0, 0, 0, 0x63])),
        };

        Assert.Equal([RequestRefusal.NotPkcs10], CertificateRequestReader.Read(der).Refusals);
    }

    /// <summary>A SAN with one DNS name written as it is (the .NET builder refuses a NUL).</summary>
    private static X509Extension DnsNameExtension(string name)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteCharacterString(UniversalTagNumber.IA5String, name, new Asn1Tag(TagClass.ContextSpecific, 2));
        }

        return new X509Extension("2.5.29.17", writer.Encode(), critical: false);
    }

    /// <summary>A signed request whose one common name is what <paramref name="value"/> writes.</summary>
    private static byte[] SubjectRequest(Action<AsnWriter> value)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        using (writer.PushSetOf())
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier("2.5.4.3");
            value(writer);
        }

        var request = new CertificateRequest(new X500DistinguishedName(writer.Encode()), RequestSamples.Key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return request.CreateSigningRequest();
    }

    [Fact]
    public void DomainControllerAndDomainNames_AreRefused_WithTheDirectoryNames()
    {
        var names = new ProtectedNames(["dc01.contoso.test", "dc01", "DC01"], ["contoso.test"]);
        CertificateRequestInfo Read(byte[] der) => CertificateRequestReader.Read(der).Request!;

        Assert.Equal([RequestRefusal.DomainName], RequestRefusals.Of(Read(RequestSamples.Web("DC01.contoso.test.")), names));
        Assert.Equal([RequestRefusal.DomainName], RequestRefusals.Of(Read(RequestSamples.Web("contoso.test")), names));
        Assert.Equal([RequestRefusal.DomainName], RequestRefusals.Of(Read(RequestSamples.Pkcs10("CN=DC01")), names));
        Assert.Empty(RequestRefusals.Of(Read(RequestSamples.Web("www.contoso.test")), names));
        Assert.True(names.WildcardCovers("*.contoso.test"));
        Assert.False(names.WildcardCovers("*.apps.contoso.test"));
        Assert.False(names.WildcardCovers("contoso.test"));
    }

    [Fact]
    public void ProtectedNames_OfTheSession_HoldHostsShortNamesAndDomains()
    {
        var names = ProtectedNames.Of(
            new AdMng.Testing.FakeDirectorySession().Info,
            [new AdMng.Core.Pki.PkiDomainController("CN=DC02,OU=Domain Controllers,DC=contoso,DC=test", "dc02.contoso.test", false, [])]);

        Assert.True(names.Matches("dc02.contoso.test"));
        Assert.True(names.Matches("DC02"));
        Assert.True(names.Matches("Contoso.Test"));
        Assert.False(names.Matches("www.contoso.test"));
    }
}
