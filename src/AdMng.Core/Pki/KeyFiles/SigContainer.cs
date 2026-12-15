using System.Globalization;

namespace AdMng.Core.Pki.KeyFiles;

/// <summary>How a <c>.sig</c> file was read (docs/dev/p-certificate-services.md 3.2, the reader).</summary>
public enum SigReadStatus
{
    /// <summary>Part 1 parsed strictly, part 2 is exactly one PEM certificate of <c>N</c> bytes, part 3 is a salted ciphertext.</summary>
    Valid,

    /// <summary>The first line does not match, but a PEM certificate is in the first 64 KiB (hand-made files): <i>nieznany nagłówek</i>.</summary>
    UnknownHeader,

    /// <summary>Anything else (too large, no certificate, a broken part 3): <i>nieczytelny</i>.</summary>
    Unreadable,
}

/// <summary>
/// A <c>.sig</c> file as <see cref="SigContainer.Read"/> parsed it, without a password: the certificate in clear, the flag and
/// the size of the encrypted key. In memory only (rule 1); <see cref="ToString"/> prints the status and sizes.
/// </summary>
/// <param name="Status">How the file was read.</param>
public sealed record SigFile(SigReadStatus Status)
{
    /// <summary><c>N</c> of part 1 (the byte count of the certificate PEM), null without a valid header.</summary>
    public int? DeclaredLength { get; init; }

    /// <summary><c>F</c> of part 1 as text (<c>01</c>, <c>00</c> or another two digits), null without a valid header.</summary>
    public string? Flag { get; init; }

    /// <summary>The certificate's DER (part 2), null when none was found.</summary>
    public byte[]? CertificateDer { get; init; }

    /// <summary>The certificate's fields, null when none was found or it does not parse.</summary>
    public CertificateSummary? Certificate { get; init; }

    /// <summary>The byte count of part 3 (<c>Salted__</c>, the salt and the ciphertext); 0 when absent.</summary>
    public int EncryptedLength { get; init; }

    /// <summary>The flag asks the signing application to force a password change at first use (<c>00</c>).</summary>
    public bool ForcesPasswordChange => string.Equals(Flag, SigContainer.FlagForcePasswordChange, StringComparison.Ordinal);

    /// <summary>The status and sizes only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(SigFile)}({Status}, certificate {Certificate is not null}, {EncryptedLength} B encrypted)");
}

/// <summary>
/// The owner's <c>.sig</c> key container (docs/dev/p-certificate-services.md 3.2), byte for byte what the owner's bash script
/// writes: <c>"&lt;N&gt;__&lt;F&gt;__\n"</c>, the person's certificate as PEM (exactly <c>N</c> bytes, 64-character lines, LF),
/// then <c>"Salted__" ‖ salt ‖ AES-256-CBC(PKCS#8 PEM of the key)</c> with <see cref="OpenSslEnc"/>. The key PEM is built in
/// a byte buffer and zeroed after encryption, never a <c>string</c>. Pure; no file I/O (the caller writes and reads).
/// </summary>
public static class SigContainer
{
    /// <summary>The flag of part 1 that forces no password change (the default of the per-run switch).</summary>
    public const string FlagNoForcedChange = "01";

    /// <summary>The flag of part 1 that makes the signing application force a password change at first use.</summary>
    public const string FlagForcePasswordChange = "00";

    /// <summary>The largest file the reader accepts (1 MiB).</summary>
    public const int MaxFileSize = 1024 * 1024;

    /// <summary>How far the tolerant reader looks for a PEM certificate when the first line does not match (64 KiB).</summary>
    public const int TolerantScanLength = 64 * 1024;

    /// <summary>The file extension.</summary>
    public const string Extension = ".sig";

    /// <summary>The file content for a certificate and its key, with a random 8-byte salt.</summary>
    /// <param name="certificateDer">The person's end-entity certificate, exactly as the CA issued it (never the chain).</param>
    /// <param name="pkcs8">The private key as PKCS#8 <c>PrivateKeyInfo</c> DER (its PEM is built and zeroed inside).</param>
    /// <param name="password">The password of the person's <c>.pfx</c> (decision 9).</param>
    /// <param name="forcePasswordChange">Write <see cref="FlagForcePasswordChange"/> instead of <see cref="FlagNoForcedChange"/>.</param>
    public static byte[] Write(ReadOnlySpan<byte> certificateDer, ReadOnlySpan<byte> pkcs8, KeyFilePassword password, bool forcePasswordChange) =>
        throw new NotImplementedException("P2a A: SigContainer.Write (3.2).");

    /// <summary>The golden-vector seam of 3.2 test 3: <see cref="Write(ReadOnlySpan{byte}, ReadOnlySpan{byte}, KeyFilePassword, bool)"/> with a fixed salt.</summary>
    internal static byte[] Write(ReadOnlySpan<byte> certificateDer, ReadOnlySpan<byte> pkcs8, KeyFilePassword password, bool forcePasswordChange, ReadOnlySpan<byte> salt) =>
        throw new NotImplementedException("P2a A: SigContainer.Write with a salt (3.2).");

    /// <summary>
    /// Parses a file without a password (3.2, the reader): part 1 strictly (<c>^[1-9][0-9]{0,5}__([0-9]{2})__\n</c>, the file at
    /// most <see cref="MaxFileSize"/>), exactly one <c>CERTIFICATE</c> block of <c>N</c> bytes, part 3 starting with
    /// <c>Salted__</c> and 16 + 16·k bytes long (k ≥ 1); else the tolerant <see cref="SigReadStatus.UnknownHeader"/> or
    /// <see cref="SigReadStatus.Unreadable"/>. Never throws for malformed content.
    /// </summary>
    public static SigFile Read(ReadOnlySpan<byte> content) =>
        throw new NotImplementedException("P2a A: SigContainer.Read (3.2).");

    /// <summary>
    /// Decrypts part 3 and returns the key's PKCS#8 DER in a buffer the caller disposes; null for a wrong password (a padding
    /// error or a plaintext that does not start with <c>-----BEGIN PRIVATE KEY-----</c>) or a file that is not
    /// <see cref="SigReadStatus.Valid"/>. Used by the interop tests and the check that a written file opens.
    /// </summary>
    public static SensitiveBuffer? Decrypt(ReadOnlySpan<byte> content, KeyFilePassword password) =>
        throw new NotImplementedException("P2a A: SigContainer.Decrypt (3.2).");
}

/// <summary>
/// <c>openssl enc -aes-256-cbc -salt -md sha256</c> without <c>-pbkdf2</c> (docs/dev/p-certificate-services.md 3.2): the key
/// and IV from <b>EVP_BytesToKey with SHA-256, one iteration</b> – <c>D1 = SHA-256(password ‖ salt)</c>,
/// <c>D2 = SHA-256(D1 ‖ password ‖ salt)</c>, key = <c>D1</c>, IV = the first 16 bytes of <c>D2</c> – and AES-256-CBC with
/// PKCS#7 padding; the output is <c>"Salted__" ‖ salt ‖ ciphertext</c>. The weak derivation is a fact of the format.
/// </summary>
public static class OpenSslEnc
{
    /// <summary>The salt length.</summary>
    public const int SaltLength = 8;

    /// <summary>The key length (AES-256).</summary>
    public const int KeyLength = 32;

    /// <summary>The IV length (one AES block).</summary>
    public const int IvLength = 16;

    /// <summary>The 8-byte marker before the salt.</summary>
    public static ReadOnlySpan<byte> Magic => "Salted__"u8;

    /// <summary>EVP_BytesToKey(SHA-256, 1 iteration): 32 key bytes and 16 IV bytes into the caller's (sensitive) spans.</summary>
    public static void DeriveKeyAndIv(ReadOnlySpan<byte> password, ReadOnlySpan<byte> salt, Span<byte> key, Span<byte> iv) =>
        throw new NotImplementedException("P2a A: OpenSslEnc.DeriveKeyAndIv (3.2).");

    /// <summary><c>"Salted__" ‖ salt ‖ AES-256-CBC(plaintext)</c>.</summary>
    public static byte[] Encrypt(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> password, ReadOnlySpan<byte> salt) =>
        throw new NotImplementedException("P2a A: OpenSslEnc.Encrypt (3.2).");

    /// <summary>The plaintext in a buffer the caller disposes; null on a padding error or a malformed input.</summary>
    public static SensitiveBuffer? Decrypt(ReadOnlySpan<byte> data, ReadOnlySpan<byte> password) =>
        throw new NotImplementedException("P2a A: OpenSslEnc.Decrypt (3.2).");
}
