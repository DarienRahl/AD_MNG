using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace AdMng.Core.Pki.Requests;

/// <summary>
/// The PKCS#10 of a server certificate (docs/dev/p2b-certificate-issuance.md 5): SHA-256 with PKCS#1 v1.5, the subject of
/// <see cref="ServerSubject.Build"/>, the SAN with the DNS names and addresses, key usage <i>digitalSignature</i> and
/// <i>keyEncipherment</i>. Purposes, validity and the rest come from the template at the CA; the template is named only by the
/// request attribute of the submit. Pure; the key is the caller's and stays in memory.
/// </summary>
public static class ServerRequestBuilder
{
    /// <summary>The request DER for <paramref name="subject"/> and <paramref name="names"/>, signed by <paramref name="key"/>.</summary>
    public static byte[] Build(RSA key, ServerSubject subject, IReadOnlyList<ServerName> names)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(names);
        var request = new CertificateRequest(subject.Build(names), key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        foreach (var name in names)
        {
            if (name.Kind == ServerNameKind.IpAddress)
            {
                san.AddIpAddress(IPAddress.Parse(name.Value));
            }
            else
            {
                san.AddDnsName(name.Value);
            }
        }

        if (names.Count > 0)
        {
            request.CertificateExtensions.Add(san.Build());
        }

        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, critical: true));
        return request.CreateSigningRequest();
    }
}
