using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Text;

namespace AdMng.Core.Pki.Requests;

/// <summary>The file a certificate is saved to (docs/dev/p2b-certificate-issuance.md 2).</summary>
public enum CertificateFileFormat
{
    /// <summary>PEM: the certificate and then its chain.</summary>
    Pem,

    /// <summary>PKCS#7 (certificates only): the certificate and its chain.</summary>
    P7b,

    /// <summary>DER: the certificate only.</summary>
    Cer,
}

/// <summary>Encodes an issued certificate and its chain for a file the operator chose. Pure; no certificate store.</summary>
public static class CertificateFileEncoder
{
    private const string SignedDataOid = "1.2.840.113549.1.7.2";
    private const string DataOid = "1.2.840.113549.1.7.1";

    private static readonly Asn1Tag Context0 = new(TagClass.ContextSpecific, 0, isConstructed: true);

    /// <summary>The file name extension of a format, with its dot.</summary>
    public static string Extension(CertificateFileFormat format) => format switch
    {
        CertificateFileFormat.Pem => ".pem",
        CertificateFileFormat.P7b => ".p7b",
        _ => ".cer",
    };

    /// <summary>The format of a chosen file name (<c>.p7b</c>, <c>.cer</c> and <c>.der</c>, else PEM).</summary>
    public static CertificateFileFormat FormatOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var extension = Path.GetExtension(path).ToUpperInvariant();
        return extension switch
        {
            ".P7B" or ".P7C" => CertificateFileFormat.P7b,
            ".CER" or ".DER" => CertificateFileFormat.Cer,
            _ => CertificateFileFormat.Pem,
        };
    }

    /// <summary>
    /// The content of the file: <paramref name="certificate"/>, and for PEM and PKCS#7 the <paramref name="chain"/> after it
    /// (nearest issuer first).
    /// </summary>
    /// <exception cref="ArgumentException">There is no certificate.</exception>
    public static byte[] Encode(CertificateFileFormat format, byte[] certificate, IReadOnlyList<byte[]> chain)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        ArgumentNullException.ThrowIfNull(chain);
        if (certificate.Length == 0)
        {
            throw new ArgumentException("There is no certificate.", nameof(certificate));
        }

        return format switch
        {
            CertificateFileFormat.Cer => [.. certificate],
            CertificateFileFormat.P7b => Pkcs7([certificate, .. chain]),
            _ => Pem([certificate, .. chain]),
        };
    }

    private static byte[] Pem(IEnumerable<byte[]> certificates)
    {
        var text = new StringBuilder();
        foreach (var der in certificates)
        {
            text.Append(PemEncoding.WriteString("CERTIFICATE", der)).Append('\n');
        }

        return Encoding.ASCII.GetBytes(text.ToString());
    }

    /// <summary>A degenerate SignedData (RFC 2315 9.1): certificates and no signers, as <c>certutil</c> writes a <c>.p7b</c>.</summary>
    private static byte[] Pkcs7(IReadOnlyList<byte[]> certificates)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(SignedDataOid);
            using (writer.PushSequence(Context0))
            using (writer.PushSequence())
            {
                writer.WriteInteger(1);
                using (writer.PushSetOf())
                {
                }

                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier(DataOid);
                }

                using (writer.PushSetOf(Context0))
                {
                    foreach (var der in certificates)
                    {
                        writer.WriteEncodedValue(der);
                    }
                }

                using (writer.PushSetOf())
                {
                }
            }
        }

        return writer.Encode();
    }
}
