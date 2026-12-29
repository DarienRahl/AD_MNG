using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace AdMng.Testing.Pki;

/// <summary>
/// PKCS#10 requests for the P2b tests (docs/dev/p2b-certificate-issuance.md 10), signed with a key shared by the process
/// (in memory only). Synthetic names only.
/// </summary>
public static class RequestSamples
{
    public const string UpnOtherNameOid = "1.3.6.1.4.1.311.20.2.3";

    private static readonly Lazy<RSA> LazyKey = new(() => RSA.Create(2048));

    /// <summary>The shared RSA 2048 key – never dispose it.</summary>
    public static RSA Key => LazyKey.Value;

    /// <summary>A request with <paramref name="subject"/>, changed by <paramref name="configure"/>.</summary>
    public static byte[] Pkcs10(string subject = "CN=www.contoso.test", Action<CertificateRequest>? configure = null, RSA? key = null)
    {
        var request = new CertificateRequest(new X500DistinguishedName(subject), key ?? Key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        configure?.Invoke(request);
        return request.CreateSigningRequest();
    }

    /// <summary>A web server request: CN the first name, SAN with every name.</summary>
    public static byte[] Web(params string[] dnsNames) => Pkcs10("CN=" + dnsNames[0], r => r.CertificateExtensions.Add(San(s =>
    {
        foreach (var name in dnsNames)
        {
            s.AddDnsName(name);
        }
    })));

    /// <summary>An ECDSA P-256 request.</summary>
    public static byte[] Ecdsa(string dnsName = "www.contoso.test")
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest(new X500DistinguishedName("CN=" + dnsName), key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(San(s => s.AddDnsName(dnsName)));
        return request.CreateSigningRequest();
    }

    /// <summary>A SAN extension.</summary>
    public static X509Extension San(Action<SubjectAlternativeNameBuilder> add)
    {
        ArgumentNullException.ThrowIfNull(add);
        var builder = new SubjectAlternativeNameBuilder();
        add(builder);
        return builder.Build();
    }

    /// <summary>A SAN with one <c>otherName</c> of <paramref name="oid"/> (UTF8String value).</summary>
    public static X509Extension SanOtherName(string oid, string value)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true)))
        {
            writer.WriteObjectIdentifier(oid);
            using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true)))
            {
                writer.WriteCharacterString(UniversalTagNumber.UTF8String, value);
            }
        }

        return new X509Extension("2.5.29.17", writer.Encode(), critical: false);
    }

    /// <summary>The template information extension naming <paramref name="templateOid"/>.</summary>
    public static X509Extension TemplateInformation(string templateOid)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(templateOid);
            writer.WriteInteger(100);
            writer.WriteInteger(3);
        }

        return new X509Extension("1.3.6.1.4.1.311.21.7", writer.Encode(), critical: false);
    }

    /// <summary>The version 1 template name extension.</summary>
    public static X509Extension TemplateName(string cn)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        writer.WriteCharacterString(UniversalTagNumber.BMPString, cn);
        return new X509Extension("1.3.6.1.4.1.311.20.2", writer.Encode(), critical: false);
    }

    /// <summary>The application policies extension.</summary>
    public static X509Extension ApplicationPolicies(params string[] oids)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            foreach (var oid in oids)
            {
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier(oid);
                }
            }
        }

        return new X509Extension("1.3.6.1.4.1.311.21.10", writer.Encode(), critical: false);
    }

    /// <summary>A challenge password attribute (PKCS#9).</summary>
    public static AsnEncodedData ChallengePassword(string password)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        writer.WriteCharacterString(UniversalTagNumber.PrintableString, password);
        return new AsnEncodedData(new Oid("1.2.840.113549.1.9.7"), writer.Encode());
    }

    /// <summary>An enrollment name-value pair attribute (MS-WCCE).</summary>
    public static AsnEncodedData NameValuePair(string name, string value)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteCharacterString(UniversalTagNumber.BMPString, name);
            writer.WriteCharacterString(UniversalTagNumber.BMPString, value);
        }

        return new AsnEncodedData(new Oid("1.3.6.1.4.1.311.13.2.1"), writer.Encode());
    }

    /// <summary>Microsoft's extension attribute (<c>1.3.6.1.4.1.311.2.1.14</c>) with <paramref name="extensions"/>.</summary>
    public static AsnEncodedData MicrosoftExtensions(params X509Extension[] extensions)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            foreach (var extension in extensions)
            {
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier(extension.Oid!.Value!);
                    writer.WriteOctetString(extension.RawData);
                }
            }
        }

        return new AsnEncodedData(new Oid("1.3.6.1.4.1.311.2.1.14"), writer.Encode());
    }
}
