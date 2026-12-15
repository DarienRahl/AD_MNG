using System.Formats.Asn1;

namespace AdMng.Pki.Tests;

/// <summary>How one part of a PKCS#12 is encrypted: the scheme OID, for PBES2 the PRF and the cipher, and the iteration count.</summary>
internal sealed record PbeDescription(string Scheme, string? Prf, string? Cipher, int Iterations);

/// <summary>
/// The outer structure of a <c>.pfx</c> read with <see cref="AsnReader"/> (RFC 7292) – what <c>Pkcs12Info</c> does not expose:
/// the content type and encryption of every SafeContents, the MAC's digest and iteration count. Tests only.
/// </summary>
internal sealed record Pkcs12Structure(IReadOnlyList<(string ContentType, PbeDescription? Encryption)> Safes, string MacDigest, int MacIterations)
{
    public const string Data = "1.2.840.113549.1.7.1";
    public const string EncryptedData = "1.2.840.113549.1.7.6";
    public const string Pbes2 = "1.2.840.113549.1.5.13";
    public const string Pbkdf2 = "1.2.840.113549.1.5.12";
    public const string HmacSha1 = "1.2.840.113549.2.7";
    public const string HmacSha256 = "1.2.840.113549.2.9";
    public const string Aes256Cbc = "2.16.840.1.101.3.4.1.42";
    public const string TripleDesPbe = "1.2.840.113549.1.12.1.3";
    public const string Sha1 = "1.3.14.3.2.26";
    public const string Sha256 = "2.16.840.1.101.3.4.2.1";

    public static Pkcs12Structure Read(byte[] pfx)
    {
        var pfxReader = new AsnReader(pfx, AsnEncodingRules.BER).ReadSequence();
        pfxReader.ReadInteger();
        var authSafe = pfxReader.ReadSequence();
        Assert.Equal(Data, authSafe.ReadObjectIdentifier());
        var authenticatedSafe = new AsnReader(authSafe.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0)).ReadOctetString(), AsnEncodingRules.BER).ReadSequence();
        var safes = new List<(string, PbeDescription?)>();
        while (authenticatedSafe.HasData)
        {
            var contentInfo = authenticatedSafe.ReadSequence();
            var type = contentInfo.ReadObjectIdentifier();
            PbeDescription? encryption = null;
            if (type == EncryptedData)
            {
                var encrypted = contentInfo.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0)).ReadSequence();
                encrypted.ReadInteger();
                var encryptedContentInfo = encrypted.ReadSequence();
                encryptedContentInfo.ReadObjectIdentifier();
                encryption = Describe(encryptedContentInfo.ReadSequence());
            }

            safes.Add((type, encryption));
        }

        var mac = pfxReader.ReadSequence();
        var digestInfo = mac.ReadSequence();
        var digest = digestInfo.ReadSequence().ReadObjectIdentifier();
        mac.ReadOctetString();
        var iterations = mac.HasData ? (int)mac.ReadInteger() : 1;
        return new Pkcs12Structure(safes, digest, iterations);
    }

    /// <summary>An <c>AlgorithmIdentifier</c> of a password-based encryption.</summary>
    public static PbeDescription Describe(AsnReader algorithmIdentifier)
    {
        var scheme = algorithmIdentifier.ReadObjectIdentifier();
        var parameters = algorithmIdentifier.ReadSequence();
        if (scheme != Pbes2)
        {
            parameters.ReadOctetString();
            return new PbeDescription(scheme, null, null, (int)parameters.ReadInteger());
        }

        var kdf = parameters.ReadSequence();
        Assert.Equal(Pbkdf2, kdf.ReadObjectIdentifier());
        var pbkdf2 = kdf.ReadSequence();
        pbkdf2.ReadOctetString();
        var count = (int)pbkdf2.ReadInteger();
        if (pbkdf2.HasData && pbkdf2.PeekTag() == Asn1Tag.Integer)
        {
            pbkdf2.ReadInteger();
        }

        var prf = pbkdf2.HasData ? pbkdf2.ReadSequence().ReadObjectIdentifier() : HmacSha1;
        var cipher = parameters.ReadSequence().ReadObjectIdentifier();
        return new PbeDescription(scheme, prf, cipher, count);
    }

    /// <summary>The <c>AlgorithmIdentifier</c> of an <c>EncryptedPrivateKeyInfo</c>.</summary>
    public static PbeDescription DescribeEncryptedKey(ReadOnlyMemory<byte> encryptedPrivateKeyInfo) =>
        Describe(new AsnReader(encryptedPrivateKeyInfo, AsnEncodingRules.BER).ReadSequence().ReadSequence());

    public override string ToString() => $"{nameof(Pkcs12Structure)}({Safes.Count} safes)";
}
