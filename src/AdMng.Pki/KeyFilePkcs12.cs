using System.Globalization;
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
/// <c>EphemeralKeySet</c> (that persists a key container under the profile on Windows); a test pins it.
/// </summary>
public static class KeyFilePkcs12
{
    /// <summary>The <c>.pfx</c> bytes of a certificate, its chain and its key, sealed under <paramref name="password"/>.</summary>
    public static byte[] Build(byte[] certificateDer, IReadOnlyList<byte[]> chain, HeldPrivateKey key, KeyFilePassword password, Pkcs12Parameters parameters, string? friendlyName) =>
        throw new NotImplementedException("P2a A: KeyFilePkcs12.Build (3.3).");

    /// <summary>Reads a <c>.pfx</c> (a wrong password is <see cref="PfxReadStatus.WrongPassword"/>, never an exception).</summary>
    public static PfxContent Read(ReadOnlySpan<byte> pfx, KeyFilePassword password) =>
        throw new NotImplementedException("P2a A: KeyFilePkcs12.Read (3.3).");
}
