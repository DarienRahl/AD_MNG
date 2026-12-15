using System.Formats.Asn1;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Pki;

/// <summary>
/// The PKCS#12 parameters of an encryption (docs/dev/p-certificate-services.md 3.3, <i>The .pfx</i>) – pinned by the tests and
/// read back with <c>Pkcs12Info</c>. <see cref="ToString"/> prints the parameters (no secret).
/// </summary>
/// <param name="Encryption">The encryption.</param>
/// <param name="Iterations">The PBKDF2 (or PKCS#12 KDF) iteration count.</param>
/// <param name="MacIterations">The MAC iteration count.</param>
public sealed record Pkcs12Parameters(KeyFilePfxEncryption Encryption, int Iterations, int MacIterations)
{
    /// <summary>PBES2 AES-256-CBC, PBKDF2-HMAC-SHA256, MAC HMAC-SHA256, 2048 iterations (OpenSSL's default; more adds nothing next to the <c>.sig</c>, 3.2).</summary>
    public static Pkcs12Parameters Aes256 { get; } = new(KeyFilePfxEncryption.Aes256Sha256, 2048, 2048);

    /// <summary><c>pbeWithSHAAnd3-KeyTripleDES-CBC</c>, SHA-1 MAC, 2000 iterations (Windows Server 2016, old Java and macOS readers).</summary>
    public static Pkcs12Parameters TripleDes { get; } = new(KeyFilePfxEncryption.TripleDesSha1, 2000, 2000);

    /// <summary>The parameters of an encryption.</summary>
    public static Pkcs12Parameters For(KeyFilePfxEncryption encryption) =>
        encryption == KeyFilePfxEncryption.TripleDesSha1 ? TripleDes : Aes256;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{nameof(Pkcs12Parameters)}({Encryption}, {Iterations}/{MacIterations})");
}

/// <summary>
/// The <c>.pfx</c> of a person (3.3): <c>Pkcs12Builder</c> with one SafeContents holding the person's certificate and the chain
/// and one holding a <i>ShroudedKeyBag</i>, both encrypted with <see cref="Pkcs12Parameters"/>; bag attributes
/// <i>localKeyId</i> (the key and the person's certificate) and <i>friendlyName</i>. Reading goes through <c>Pkcs12Info</c>
/// (decrypt, take the PKCS#8 of the bag) – never <c>new X509Certificate2(bytes, password)</c> or <c>LoadPkcs12</c> without
/// <c>EphemeralKeySet</c> (that persists a key container under the profile on Windows); a test pins it. Keys are imported only
/// into in-memory <see cref="RSA"/> objects; every password and key buffer is zeroed.
/// </summary>
public static class KeyFilePkcs12
{
    /// <summary>The largest <c>.pfx</c> the reader accepts (1 MiB; a person's file with its chain is a few KiB).</summary>
    public const int MaxFileSize = 1024 * 1024;

    /// <summary><c>rsaEncryption</c>.</summary>
    internal const string RsaOid = "1.2.840.113549.1.1.1";

    /// <summary>PBES2 (PKCS#5).</summary>
    internal const string Pbes2Oid = "1.2.840.113549.1.5.13";

    /// <summary>PBKDF2 (PKCS#5).</summary>
    internal const string Pbkdf2Oid = "1.2.840.113549.1.5.12";

    /// <summary><c>hmacWithSHA256</c>, the PRF of PBKDF2.</summary>
    internal const string HmacSha256Oid = "1.2.840.113549.2.9";

    /// <summary><c>aes256-CBC</c>.</summary>
    internal const string Aes256CbcOid = "2.16.840.1.101.3.4.1.42";

    /// <summary><c>pbeWithSHAAnd3-KeyTripleDES-CBC</c> (PKCS#12).</summary>
    internal const string TripleDesPbeOid = "1.2.840.113549.1.12.1.3";

    /// <summary>The <i>friendlyName</i> bag attribute (PKCS#9).</summary>
    internal const string FriendlyNameOid = "1.2.840.113549.1.9.20";

    /// <summary>The <c>.pfx</c> bytes of a certificate, its chain and its key, sealed under <paramref name="password"/>.</summary>
    /// <param name="certificateDer">The person's certificate (its public key must be the key's).</param>
    /// <param name="chain">The issuing CA and its parents (DER), written after the person's certificate.</param>
    /// <param name="key">The RSA key (not disposed).</param>
    /// <param name="password">The password (not cleared).</param>
    /// <param name="parameters">The encryption (<see cref="Pkcs12Parameters.Aes256"/> unless the operator chose 3DES).</param>
    /// <param name="friendlyName">The <i>friendlyName</i> of the certificate and key bags; null writes none.</param>
    /// <exception cref="ArgumentException">The certificate does not parse, the key is no RSA key or not the certificate's.</exception>
    public static byte[] Build(byte[] certificateDer, IReadOnlyList<byte[]> chain, HeldPrivateKey key, KeyFilePassword password, Pkcs12Parameters parameters, string? friendlyName)
    {
        ArgumentNullException.ThrowIfNull(certificateDer);
        ArgumentNullException.ThrowIfNull(chain);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(parameters);

        using var certificate = LoadCertificate(certificateDer) ?? throw new ArgumentException("The certificate does not parse.", nameof(certificateDer));
        using var rsa = ImportRsa(key.Pkcs8) ?? throw new ArgumentException("The key is not an RSA key.", nameof(key));
        if (!SamePublicKey(certificate, rsa))
        {
            throw new ArgumentException("The key does not belong to the certificate.", nameof(key));
        }

        var pbe = parameters.Encryption == KeyFilePfxEncryption.TripleDesSha1
            ? new PbeParameters(PbeEncryptionAlgorithm.TripleDes3KeyPkcs12, HashAlgorithmName.SHA1, parameters.Iterations)
            : new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, parameters.Iterations);
        var macHash = parameters.Encryption == KeyFilePfxEncryption.TripleDesSha1 ? HashAlgorithmName.SHA1 : HashAlgorithmName.SHA256;
        var localKeyId = certificate.GetCertHash();

        using var characters = PasswordCharacters.Of(password);
        var certificates = new Pkcs12SafeContents();
        var certificateBag = certificates.AddCertificate(certificate);
        AddBagAttributes(certificateBag, localKeyId, friendlyName);
        foreach (var der in chain)
        {
            using var issuer = LoadCertificate(der) ?? throw new ArgumentException("A chain certificate does not parse.", nameof(chain));
            certificates.AddCertificate(issuer);
        }

        var keys = new Pkcs12SafeContents();
        var keyBag = keys.AddShroudedKey(rsa, characters.Span, pbe);
        AddBagAttributes(keyBag, localKeyId, friendlyName);

        var builder = new Pkcs12Builder();
        builder.AddSafeContentsEncrypted(certificates, characters.Span, pbe);
        builder.AddSafeContentsUnencrypted(keys);
        builder.SealWithMac(characters.Span, macHash, parameters.MacIterations);
        return builder.Encode();
    }

    /// <summary>
    /// Reads a <c>.pfx</c> (a wrong password is <see cref="PfxReadStatus.WrongPassword"/>, never an exception): the MAC checked,
    /// the encrypted SafeContents decrypted, the first key bag's PKCS#8 imported into an in-memory <see cref="RSA"/> and
    /// exported into the returned <see cref="HeldPrivateKey"/>; the end-entity certificate is the one whose public key is the
    /// key's, the other certificates are the chain (in file order).
    /// </summary>
    public static PfxContent Read(ReadOnlySpan<byte> pfx, KeyFilePassword password)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (pfx.IsEmpty || pfx.Length > MaxFileSize)
        {
            return Failed(PfxReadStatus.Unreadable);
        }

        // The copy is zeroed at the end: a file may carry an unencrypted key bag (so is a plain key bag that came out of a
        // decrypted SafeContents).
        var copy = pfx.ToArray();
        var keyBags = new List<Pkcs12SafeBag>();
        using var characters = PasswordCharacters.Of(password);
        try
        {
            Pkcs12Info info;
            try
            {
                info = Pkcs12Info.Decode(copy, out var consumed, skipCopy: true);
                if (consumed != copy.Length)
                {
                    return Failed(PfxReadStatus.Unreadable);
                }
            }
            catch (CryptographicException)
            {
                return Failed(PfxReadStatus.Unreadable);
            }

            if (info.IntegrityMode == Pkcs12IntegrityMode.PublicKey)
            {
                return Failed(PfxReadStatus.Unreadable);
            }

            if (info.IntegrityMode == Pkcs12IntegrityMode.Password && !info.VerifyMac(characters.Span))
            {
                return Failed(PfxReadStatus.WrongPassword);
            }

            var certificates = new List<byte[]>();
            foreach (var contents in info.AuthenticatedSafe)
            {
                if (contents.ConfidentialityMode == Pkcs12ConfidentialityMode.Password)
                {
                    contents.Decrypt(characters.Span);
                }
                else if (contents.ConfidentialityMode != Pkcs12ConfidentialityMode.None)
                {
                    continue;
                }

                foreach (var bag in contents.GetBags())
                {
                    if (bag is Pkcs12CertBag { IsX509Certificate: true } certificateBag)
                    {
                        using var certificate = certificateBag.GetCertificate();
                        certificates.Add(certificate.RawData);
                    }
                    else if (bag is Pkcs12ShroudedKeyBag or Pkcs12KeyBag)
                    {
                        keyBags.Add(bag);
                    }
                }
            }

            return Assemble(certificates, keyBags, characters.Span);
        }
        catch (CryptographicException)
        {
            // The MAC matched (or there is none) but a SafeContents does not decrypt with the password.
            return Failed(PfxReadStatus.WrongPassword);
        }
        finally
        {
            foreach (var bag in keyBags.OfType<Pkcs12KeyBag>())
            {
                if (MemoryMarshal.TryGetArray(bag.Pkcs8PrivateKey, out var segment))
                {
                    CryptographicOperations.ZeroMemory(segment.AsSpan());
                }
            }

            CryptographicOperations.ZeroMemory(copy);
        }
    }

    private static PfxContent Assemble(List<byte[]> certificates, List<Pkcs12SafeBag> keyBags, ReadOnlySpan<char> password)
    {
        var endEntity = certificates.FirstOrDefault(IsEndEntity) ?? certificates.FirstOrDefault();
        if (certificates.Count == 0)
        {
            return Failed(PfxReadStatus.NoCertificate);
        }

        if (keyBags.Count == 0)
        {
            return Failed(PfxReadStatus.NoKey, endEntity, certificates);
        }

        var status = PfxReadStatus.KeyMismatch;
        foreach (var bag in keyBags)
        {
            var (rsa, bagStatus) = ImportBag(bag, password);
            if (rsa is null)
            {
                status = status == PfxReadStatus.KeyMismatch ? bagStatus : status;
                continue;
            }

            using (rsa)
            {
                var owner = certificates.FirstOrDefault(c => SamePublicKey(c, rsa));
                if (owner is null)
                {
                    continue;
                }

                var key = new HeldPrivateKey(new SensitiveBuffer(rsa.ExportPkcs8PrivateKey()), "RSA", rsa.KeySize);
                return new PfxContent(PfxReadStatus.Ok, owner, [.. certificates.Where(c => !ReferenceEquals(c, owner))], key)
                {
                    Encryption = EncryptionOf(bag),
                };
            }
        }

        return Failed(status, endEntity, certificates);
    }

    /// <summary>The RSA key of a bag, or null with why: another algorithm, a wrong password, a malformed key.</summary>
    private static (RSA? Rsa, PfxReadStatus Status) ImportBag(Pkcs12SafeBag bag, ReadOnlySpan<char> password)
    {
        var rsa = RSA.Create();
        try
        {
            if (bag is Pkcs12ShroudedKeyBag shrouded)
            {
                rsa.ImportEncryptedPkcs8PrivateKey(password, shrouded.EncryptedPkcs8PrivateKey.Span, out _);
            }
            else
            {
                rsa.ImportPkcs8PrivateKey(((Pkcs12KeyBag)bag).Pkcs8PrivateKey.Span, out _);
            }

            return (rsa, PfxReadStatus.Ok);
        }
        catch (CryptographicException)
        {
            rsa.Dispose();
            return (null, Classify(bag, password));
        }
    }

    /// <summary>Why a key bag did not import as RSA: it decrypts to another algorithm, it does not decrypt, or it is malformed.</summary>
    private static PfxReadStatus Classify(Pkcs12SafeBag bag, ReadOnlySpan<char> password)
    {
        Pkcs8PrivateKeyInfo? info = null;
        try
        {
            info = bag is Pkcs12ShroudedKeyBag shrouded
                ? Pkcs8PrivateKeyInfo.DecryptAndDecode(password, shrouded.EncryptedPkcs8PrivateKey, out _)
                : Pkcs8PrivateKeyInfo.Decode(((Pkcs12KeyBag)bag).Pkcs8PrivateKey, out _, skipCopy: true);
            return info.AlgorithmId.Value == RsaOid ? PfxReadStatus.Unreadable : PfxReadStatus.UnsupportedKey;
        }
        catch (CryptographicException)
        {
            return bag is Pkcs12ShroudedKeyBag ? PfxReadStatus.WrongPassword : PfxReadStatus.Unreadable;
        }
        finally
        {
            if (info is not null && bag is Pkcs12ShroudedKeyBag && MemoryMarshal.TryGetArray(info.PrivateKeyBytes, out var segment))
            {
                CryptographicOperations.ZeroMemory(segment.AsSpan());
            }
        }
    }

    /// <summary>The encryption of a shrouded key bag when it is one of the two of <see cref="KeyFilePfxEncryption"/>.</summary>
    internal static KeyFilePfxEncryption? EncryptionOf(Pkcs12SafeBag bag)
    {
        if (bag is not Pkcs12ShroudedKeyBag shrouded)
        {
            return null;
        }

        try
        {
            // EncryptedPrivateKeyInfo ::= SEQUENCE { AlgorithmIdentifier, OCTET STRING }
            var reader = new AsnReader(shrouded.EncryptedPkcs8PrivateKey, AsnEncodingRules.BER).ReadSequence();
            var algorithm = reader.ReadSequence();
            var oid = algorithm.ReadObjectIdentifier();
            if (oid == TripleDesPbeOid)
            {
                return KeyFilePfxEncryption.TripleDesSha1;
            }

            if (oid != Pbes2Oid)
            {
                return null;
            }

            // PBES2-params ::= SEQUENCE { keyDerivationFunc { PBKDF2, PBKDF2-params }, encryptionScheme { aes256-CBC, iv } }
            var pbes2 = algorithm.ReadSequence();
            var kdf = pbes2.ReadSequence();
            if (kdf.ReadObjectIdentifier() != Pbkdf2Oid)
            {
                return null;
            }

            var pbkdf2 = kdf.ReadSequence();
            pbkdf2.ReadEncodedValue(); // salt
            pbkdf2.ReadEncodedValue(); // iterationCount
            if (pbkdf2.HasData && pbkdf2.PeekTag() == Asn1Tag.Integer)
            {
                pbkdf2.ReadEncodedValue(); // keyLength
            }

            var prf = pbkdf2.HasData ? pbkdf2.ReadSequence().ReadObjectIdentifier() : "1.2.840.113549.2.7";
            var scheme = pbes2.ReadSequence().ReadObjectIdentifier();
            return prf == HmacSha256Oid && scheme == Aes256CbcOid ? KeyFilePfxEncryption.Aes256Sha256 : null;
        }
        catch (AsnContentException)
        {
            return null;
        }
    }

    private static PfxContent Failed(PfxReadStatus status, byte[]? certificate = null, IReadOnlyList<byte[]>? certificates = null) =>
        new(status, certificate, certificates is null ? [] : [.. certificates.Where(c => !ReferenceEquals(c, certificate))], key: null);

    private static bool IsEndEntity(byte[] der)
    {
        using var certificate = LoadCertificate(der);
        return certificate is not null
            && certificate.Extensions.OfType<X509BasicConstraintsExtension>().FirstOrDefault() is not { CertificateAuthority: true };
    }

    private static X509Certificate2? LoadCertificate(byte[] der)
    {
        try
        {
            return X509CertificateLoader.LoadCertificate(der);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    private static RSA? ImportRsa(ReadOnlySpan<byte> pkcs8)
    {
        var rsa = RSA.Create();
        try
        {
            rsa.ImportPkcs8PrivateKey(pkcs8, out var read);
            if (read == pkcs8.Length)
            {
                return rsa;
            }
        }
        catch (CryptographicException)
        {
        }

        rsa.Dispose();
        return null;
    }

    private static bool SamePublicKey(byte[] certificateDer, RSA key)
    {
        using var certificate = LoadCertificate(certificateDer);
        return certificate is not null && SamePublicKey(certificate, key);
    }

    private static bool SamePublicKey(X509Certificate2 certificate, RSA key)
    {
        using var publicKey = certificate.GetRSAPublicKey();
        if (publicKey is null)
        {
            return false;
        }

        var certificateParameters = publicKey.ExportParameters(includePrivateParameters: false);
        var keyParameters = key.ExportParameters(includePrivateParameters: false);
        return certificateParameters.Modulus.AsSpan().SequenceEqual(keyParameters.Modulus)
            && certificateParameters.Exponent.AsSpan().SequenceEqual(keyParameters.Exponent);
    }

    private static void AddBagAttributes(Pkcs12SafeBag bag, byte[] localKeyId, string? friendlyName)
    {
        bag.Attributes.Add(new Pkcs9LocalKeyId(localKeyId));
        if (!string.IsNullOrEmpty(friendlyName))
        {
            var writer = new AsnWriter(AsnEncodingRules.DER);
            writer.WriteCharacterString(UniversalTagNumber.BMPString, friendlyName);
            bag.Attributes.Add(new Pkcs9AttributeObject(new Oid(FriendlyNameOid), writer.Encode()));
        }
    }
}

/// <summary>
/// The characters of a <see cref="KeyFilePassword"/> for the PKCS#12 APIs (which take a <c>ReadOnlySpan&lt;char&gt;</c>), in a
/// <c>char[]</c> zeroed on dispose – decoded from <see cref="KeyFilePassword.ToUtf8"/>, never through a <c>string</c>.
/// </summary>
internal sealed class PasswordCharacters : IDisposable
{
    private readonly char[] _characters;

    private PasswordCharacters(char[] characters) => _characters = characters;

    public ReadOnlySpan<char> Span => _characters;

    public static PasswordCharacters Of(KeyFilePassword password)
    {
        using var utf8 = password.ToUtf8();
        var characters = new char[Encoding.UTF8.GetCharCount(utf8.Span)];
        Encoding.UTF8.GetChars(utf8.Span, characters);
        return new PasswordCharacters(characters);
    }

    public void Dispose() => CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(_characters.AsSpan()));

    /// <summary>The kind only.</summary>
    public override string ToString() => nameof(PasswordCharacters);
}
