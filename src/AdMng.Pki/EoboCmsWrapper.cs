using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Pki;

/// <summary>
/// The CMS of an issuance on behalf of another person (docs/dev/p-certificate-services.md 3.3, <i>The request</i>; MS-WCCE
/// 05726113, the EOBO CMS + PKCS#10 section): <c>SignedCms</c>, not detached, <c>eContentType</c> <i>id-data</i> over the PKCS#10
/// DER; one <c>SignerInfo</c> by the agent certificate (issuer and serial number, SHA-256), the agent certificate in
/// <c>certificates</c>; signed attributes <i>contentType</i> and <i>messageDigest</i> (added by <c>CmsSigner</c>),
/// <c>Pkcs9SigningTime</c> added explicitly, and <c>szOID_ENROLLMENT_NAME_VALUE_PAIR</c> with the pair <c>RequesterName</c> =
/// <c>NETBIOS\sAMAccountName</c>, both BMPString. Submitted with <see cref="AdMng.Core.Pki.Ca.CaRequestFormat.Pkcs7"/>; the CA
/// client sends the DER as base64 text, <c>CR_IN_BASE64 | CR_IN_PKCS7</c> (a late-bound <c>BSTR</c> cannot carry a DER of odd
/// length as <c>CR_IN_BINARY</c>).
/// </summary>
public static class EoboCmsWrapper
{
    /// <summary><i>id-data</i> – the <c>eContentType</c> of the encapsulated PKCS#10.</summary>
    public const string DataContentTypeOid = "1.2.840.113549.1.7.1";

    /// <summary>SHA-256, the digest of the signer.</summary>
    public const string Sha256Oid = "2.16.840.1.101.3.4.2.1";

    /// <summary>
    /// The CMS DER of <paramref name="pkcs10"/> signed by <paramref name="agent"/> (with its private key) for
    /// <paramref name="requesterName"/>. A smart-card key makes Windows ask for the PIN here (the signature is not silent).
    /// </summary>
    /// <exception cref="ArgumentException">No PKCS#10, no requester name, or an agent certificate without its private key.</exception>
    /// <exception cref="CryptographicException">The agent's key could not sign (a smart card missing, the PIN refused or cancelled).</exception>
    public static byte[] Wrap(ReadOnlySpan<byte> pkcs10, X509Certificate2 agent, string requesterName, DateTimeOffset signingTime)
    {
        ArgumentNullException.ThrowIfNull(agent);
        ArgumentException.ThrowIfNullOrWhiteSpace(requesterName);
        if (pkcs10.IsEmpty)
        {
            throw new ArgumentException("The request is empty.", nameof(pkcs10));
        }

        if (!agent.HasPrivateKey)
        {
            throw new ArgumentException("The agent certificate has no private key.", nameof(agent));
        }

        var cms = new SignedCms(new ContentInfo(new Oid(DataContentTypeOid), pkcs10.ToArray()), detached: false);
        var signer = new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, agent)
        {
            DigestAlgorithm = new Oid(Sha256Oid),
            IncludeOption = X509IncludeOption.EndCertOnly,
        };
        signer.SignedAttributes.Add(new Pkcs9SigningTime(signingTime.UtcDateTime));
        signer.SignedAttributes.Add(new AsnEncodedData(
            new Oid(EoboRequestBuilder.EnrollmentNameValuePairOid),
            NameValuePair(EoboRequestBuilder.RequesterNameAttribute, requesterName)));
        cms.ComputeSignature(signer, silent: false);
        return cms.Encode();
    }

    /// <summary>
    /// One value of <c>szOID_ENROLLMENT_NAME_VALUE_PAIR</c> (MS-WCCE 2.2.2.7.10):
    /// <c>SEQUENCE { name BMPString, value BMPString }</c>.
    /// </summary>
    public static byte[] NameValuePair(string name, string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(value);
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteCharacterString(UniversalTagNumber.BMPString, name);
            writer.WriteCharacterString(UniversalTagNumber.BMPString, value);
        }

        return writer.Encode();
    }
}
