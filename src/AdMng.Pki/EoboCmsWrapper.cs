using System.Security.Cryptography.X509Certificates;

namespace AdMng.Pki;

/// <summary>
/// The CMS of an issuance on behalf of another person (docs/dev/p-certificate-services.md 3.3, <i>The request</i>; MS-WCCE
/// 05726113, the EOBO CMS + PKCS#10 section): <c>SignedCms</c>, not detached, <c>eContentType</c> <i>id-data</i> over the PKCS#10
/// DER; one <c>SignerInfo</c> by the agent certificate (issuer and serial number, SHA-256), the agent certificate in
/// <c>certificates</c>; signed attributes <i>contentType</i> and <i>messageDigest</i> (added by <c>CmsSigner</c>),
/// <c>Pkcs9SigningTime</c> added explicitly, and <c>szOID_ENROLLMENT_NAME_VALUE_PAIR</c> with the pair <c>RequesterName</c> =
/// <c>NETBIOS\sAMAccountName</c>, both BMPString. Submitted as <c>CR_IN_BINARY | CR_IN_PKCS7</c>.
/// </summary>
public static class EoboCmsWrapper
{
    /// <summary>The CMS DER of <paramref name="pkcs10"/> signed by <paramref name="agent"/> (with its private key) for <paramref name="requesterName"/>.</summary>
    public static byte[] Wrap(ReadOnlySpan<byte> pkcs10, X509Certificate2 agent, string requesterName, DateTimeOffset signingTime) =>
        throw new NotImplementedException("P2a A: EoboCmsWrapper.Wrap (3.3).");
}
