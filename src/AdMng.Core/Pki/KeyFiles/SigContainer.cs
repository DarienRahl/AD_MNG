using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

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

    /// <summary>The largest <c>N</c> part 1 can carry (<c>[1-9][0-9]{0,5}</c>).</summary>
    public const int MaxDeclaredLength = 999_999;

    private const string CertificateLabel = "CERTIFICATE";
    private const string PrivateKeyLabel = "PRIVATE KEY";
    private const int PemLineLength = 64;
    private const int PemLineBytes = PemLineLength / 4 * 3;

    /// <summary>The file content for a certificate and its key, with a random 8-byte salt.</summary>
    /// <param name="certificateDer">The person's end-entity certificate, exactly as the CA issued it (never the chain).</param>
    /// <param name="pkcs8">The private key as PKCS#8 <c>PrivateKeyInfo</c> DER (its PEM is built and zeroed inside).</param>
    /// <param name="password">The password of the person's <c>.pfx</c> (decision 9).</param>
    /// <param name="forcePasswordChange">Write <see cref="FlagForcePasswordChange"/> instead of <see cref="FlagNoForcedChange"/>.</param>
    public static byte[] Write(ReadOnlySpan<byte> certificateDer, ReadOnlySpan<byte> pkcs8, KeyFilePassword password, bool forcePasswordChange)
    {
        Span<byte> salt = stackalloc byte[OpenSslEnc.SaltLength];
        RandomNumberGenerator.Fill(salt);
        return Write(certificateDer, pkcs8, password, forcePasswordChange, salt);
    }

    /// <summary>The golden-vector seam of 3.2 test 3: <see cref="Write(ReadOnlySpan{byte}, ReadOnlySpan{byte}, KeyFilePassword, bool)"/> with a fixed salt.</summary>
    internal static byte[] Write(ReadOnlySpan<byte> certificateDer, ReadOnlySpan<byte> pkcs8, KeyFilePassword password, bool forcePasswordChange, ReadOnlySpan<byte> salt)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (certificateDer.IsEmpty)
        {
            throw new ArgumentException("The certificate is empty.", nameof(certificateDer));
        }

        if (pkcs8.IsEmpty)
        {
            throw new ArgumentException("The key is empty.", nameof(pkcs8));
        }

        if (salt.Length != OpenSslEnc.SaltLength)
        {
            throw new ArgumentException("The salt must be 8 bytes.", nameof(salt));
        }

        var certificatePem = Pem(CertificateLabel, certificateDer);
        if (certificatePem.Length > MaxDeclaredLength)
        {
            throw new ArgumentException("The certificate is too large for a .sig file.", nameof(certificateDer));
        }

        var flag = forcePasswordChange ? FlagForcePasswordChange : FlagNoForcedChange;
        var header = Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{certificatePem.Length}__{flag}__\n"));
        byte[]? keyPem = null;
        try
        {
            keyPem = Pem(PrivateKeyLabel, pkcs8);
            using var passwordBytes = password.ToUtf8();
            var encrypted = OpenSslEnc.Encrypt(keyPem, passwordBytes.Span, salt);
            var content = new byte[header.Length + certificatePem.Length + encrypted.Length];
            header.CopyTo(content, 0);
            certificatePem.CopyTo(content, header.Length);
            encrypted.CopyTo(content, header.Length + certificatePem.Length);
            return content;
        }
        finally
        {
            if (keyPem is not null)
            {
                CryptographicOperations.ZeroMemory(keyPem);
            }
        }
    }

    /// <summary>
    /// Parses a file without a password (3.2, the reader): part 1 strictly (<c>^[1-9][0-9]{0,5}__([0-9]{2})__\n</c>, the file at
    /// most <see cref="MaxFileSize"/>), exactly one <c>CERTIFICATE</c> block of <c>N</c> bytes, part 3 starting with
    /// <c>Salted__</c> and 16 + 16·k bytes long (k ≥ 1); else the tolerant <see cref="SigReadStatus.UnknownHeader"/> or
    /// <see cref="SigReadStatus.Unreadable"/>. Never throws for malformed content.
    /// </summary>
    /// <remarks>
    /// A file whose first line matches is read strictly: a broken part 2 or 3 is <see cref="SigReadStatus.Unreadable"/> (only
    /// <see cref="SigFile.DeclaredLength"/> and <see cref="SigFile.Flag"/> are set). A file whose first line does not match is
    /// <see cref="SigReadStatus.UnknownHeader"/> when the first <see cref="TolerantScanLength"/> bytes hold a PEM certificate that
    /// parses (the first such block; <see cref="SigFile.EncryptedLength"/> from a <c>Salted__</c> after it, else 0).
    /// </remarks>
    public static SigFile Read(ReadOnlySpan<byte> content) => Parse(content, out _);

    /// <summary>
    /// Decrypts part 3 and returns the key's PKCS#8 DER in a buffer the caller disposes; null for a wrong password (a padding
    /// error or a plaintext that does not start with <c>-----BEGIN PRIVATE KEY-----</c>) or a file that is not
    /// <see cref="SigReadStatus.Valid"/>. Used by the interop tests and the check that a written file opens.
    /// </summary>
    public static SensitiveBuffer? Decrypt(ReadOnlySpan<byte> content, KeyFilePassword password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var file = Parse(content, out var encryptedOffset);
        if (file.Status != SigReadStatus.Valid)
        {
            return null;
        }

        using var passwordBytes = password.ToUtf8();
        using var plaintext = OpenSslEnc.Decrypt(content[encryptedOffset..], passwordBytes.Span);
        return plaintext is null ? null : DecodePrivateKeyPem(plaintext.Span);
    }

    private static SigFile Parse(ReadOnlySpan<byte> content, out int encryptedOffset)
    {
        encryptedOffset = -1;
        if (content.IsEmpty || content.Length > MaxFileSize)
        {
            return new SigFile(SigReadStatus.Unreadable);
        }

        if (!TryParseHeader(content, out var headerLength, out var declaredLength, out var flag))
        {
            return ReadTolerant(content);
        }

        var unreadable = new SigFile(SigReadStatus.Unreadable) { DeclaredLength = declaredLength, Flag = flag };
        if (headerLength + declaredLength > content.Length)
        {
            return unreadable;
        }

        var der = DecodeSingleCertificate(content.Slice(headerLength, declaredLength));
        var certificate = der is null ? null : CertificateSummary.Of(der);
        var encrypted = content[(headerLength + declaredLength)..];
        if (certificate is null || !IsSaltedCiphertext(encrypted))
        {
            return unreadable;
        }

        encryptedOffset = headerLength + declaredLength;
        return new SigFile(SigReadStatus.Valid)
        {
            DeclaredLength = declaredLength,
            Flag = flag,
            CertificateDer = der,
            Certificate = certificate,
            EncryptedLength = encrypted.Length,
        };
    }

    /// <summary><c>^[1-9][0-9]{0,5}__([0-9]{2})__\n</c>.</summary>
    private static bool TryParseHeader(ReadOnlySpan<byte> content, out int headerLength, out int declaredLength, out string flag)
    {
        headerLength = 0;
        declaredLength = 0;
        flag = string.Empty;
        if (content.IsEmpty || content[0] is < (byte)'1' or > (byte)'9')
        {
            return false;
        }

        var position = 0;
        while (position < content.Length && position < 6 && IsDigit(content[position]))
        {
            declaredLength = (declaredLength * 10) + (content[position] - '0');
            position++;
        }

        if (content.Length < position + 7
            || content[position] != '_' || content[position + 1] != '_'
            || !IsDigit(content[position + 2]) || !IsDigit(content[position + 3])
            || content[position + 4] != '_' || content[position + 5] != '_' || content[position + 6] != '\n')
        {
            return false;
        }

        flag = Encoding.ASCII.GetString(content.Slice(position + 2, 2));
        headerLength = position + 7;
        return true;
    }

    private static bool IsDigit(byte value) => value is >= (byte)'0' and <= (byte)'9';

    /// <summary>Part 3: <c>Salted__</c>, the salt and at least one cipher block, in whole blocks.</summary>
    private static bool IsSaltedCiphertext(ReadOnlySpan<byte> encrypted) =>
        encrypted.Length >= OpenSslEnc.HeaderLength + OpenSslEnc.BlockLength
        && (encrypted.Length - OpenSslEnc.HeaderLength) % OpenSslEnc.BlockLength == 0
        && encrypted.StartsWith(OpenSslEnc.Magic);

    /// <summary>The DER of part 2 when it is exactly one <c>CERTIFICATE</c> PEM block (whitespace after it allowed), else null.</summary>
    private static byte[]? DecodeSingleCertificate(ReadOnlySpan<byte> pem)
    {
        foreach (var value in pem)
        {
            if (value >= 0x80)
            {
                return null;
            }
        }

        var text = Encoding.ASCII.GetString(pem);
        if (!PemEncoding.TryFind(text, out var fields))
        {
            return null;
        }

        var (start, length) = fields.Location.GetOffsetAndLength(text.Length);
        if (start != 0 || !text.AsSpan(fields.Label).SequenceEqual(CertificateLabel) || !text.AsSpan(start + length).IsWhiteSpace())
        {
            return null;
        }

        return Decode(text, fields);
    }

    /// <summary>The tolerant scan: the first PEM certificate in the first <see cref="TolerantScanLength"/> bytes that parses.</summary>
    private static SigFile ReadTolerant(ReadOnlySpan<byte> content)
    {
        var window = content[..Math.Min(content.Length, TolerantScanLength)];

        // Latin-1 maps every byte to one char, so char offsets are byte offsets.
        var text = Encoding.Latin1.GetString(window);
        var offset = 0;
        while (offset < text.Length && PemEncoding.TryFind(text.AsSpan(offset), out var fields))
        {
            var remaining = text.AsSpan(offset);
            var (start, length) = fields.Location.GetOffsetAndLength(remaining.Length);
            if (remaining[fields.Label].SequenceEqual(CertificateLabel)
                && Decode(remaining, fields) is { } der
                && CertificateSummary.Of(der) is { } certificate)
            {
                var end = offset + start + length;
                var magic = content[end..].IndexOf(OpenSslEnc.Magic);
                return new SigFile(SigReadStatus.UnknownHeader)
                {
                    CertificateDer = der,
                    Certificate = certificate,
                    EncryptedLength = magic < 0 ? 0 : content.Length - end - magic,
                };
            }

            offset += start + length;
        }

        return new SigFile(SigReadStatus.Unreadable);
    }

    private static byte[]? Decode(ReadOnlySpan<char> text, PemFields fields)
    {
        var der = new byte[fields.DecodedDataLength];
        return Convert.TryFromBase64Chars(text[fields.Base64Data], der, out var written) && written == der.Length ? der : null;
    }

    /// <summary>
    /// The PEM of <paramref name="data"/> as bytes – <c>-----BEGIN &lt;label&gt;-----\n</c>, base64 in 64-character lines each
    /// ended by LF, <c>-----END &lt;label&gt;-----\n</c> – what <c>openssl x509</c> and <c>openssl pkey</c> print. Encoded straight
    /// into the byte buffer (no <c>string</c>), so the caller can zero the PEM of a key.
    /// </summary>
    private static byte[] Pem(string label, ReadOnlySpan<byte> data)
    {
        var begin = Encoding.ASCII.GetBytes("-----BEGIN " + label + "-----\n");
        var end = Encoding.ASCII.GetBytes("-----END " + label + "-----\n");
        var base64Length = Base64.GetMaxEncodedToUtf8Length(data.Length);
        var lines = (base64Length + PemLineLength - 1) / PemLineLength;
        var pem = new byte[begin.Length + base64Length + lines + end.Length];
        begin.CopyTo(pem, 0);
        var position = begin.Length;
        for (var offset = 0; offset < data.Length; offset += PemLineBytes)
        {
            var chunk = data.Slice(offset, Math.Min(PemLineBytes, data.Length - offset));
            Base64.EncodeToUtf8(chunk, pem.AsSpan(position), out _, out var written);
            position += written;
            pem[position++] = (byte)'\n';
        }

        end.CopyTo(pem, position);
        return pem;
    }

    /// <summary>
    /// The DER of a decrypted <c>-----BEGIN PRIVATE KEY-----</c> PEM (one DER <c>SEQUENCE</c>), null when the plaintext is not
    /// one (a wrong password whose padding happened to check). Every intermediate buffer is zeroed.
    /// </summary>
    private static SensitiveBuffer? DecodePrivateKeyPem(ReadOnlySpan<byte> pem)
    {
        var begin = Encoding.ASCII.GetBytes("-----BEGIN " + PrivateKeyLabel + "-----");
        var end = Encoding.ASCII.GetBytes("-----END " + PrivateKeyLabel + "-----");
        if (!pem.StartsWith(begin))
        {
            return null;
        }

        var body = pem[begin.Length..];
        var endIndex = body.IndexOf(end);
        if (endIndex < 0 || !IsAsciiWhiteSpace(body[(endIndex + end.Length)..]))
        {
            return null;
        }

        body = body[..endIndex];
        var base64 = new byte[body.Length];
        byte[]? der = null;
        try
        {
            var count = 0;
            foreach (var value in body)
            {
                if (value is not ((byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n'))
                {
                    base64[count++] = value;
                }
            }

            der = new byte[Base64.GetMaxDecodedFromUtf8Length(count)];
            if (Base64.DecodeFromUtf8(base64.AsSpan(0, count), der, out var consumed, out var written) != System.Buffers.OperationStatus.Done
                || consumed != count
                || !IsSingleSequence(der.AsSpan(0, written)))
            {
                return null;
            }

            return SensitiveBuffer.Copy(der.AsSpan(0, written));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(base64);
            if (der is not null)
            {
                CryptographicOperations.ZeroMemory(der);
            }
        }
    }

    private static bool IsAsciiWhiteSpace(ReadOnlySpan<byte> bytes)
    {
        foreach (var value in bytes)
        {
            if (value is not ((byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsSingleSequence(ReadOnlySpan<byte> der)
    {
        try
        {
            return System.Formats.Asn1.AsnDecoder.TryReadEncodedValue(der, System.Formats.Asn1.AsnEncodingRules.DER, out var tag, out _, out _, out var consumed)
                && tag == System.Formats.Asn1.Asn1Tag.Sequence
                && consumed == der.Length;
        }
        catch (System.Formats.Asn1.AsnContentException)
        {
            return false;
        }
    }
}

/// <summary>
/// <c>openssl enc -aes-256-cbc -salt -md sha256</c> without <c>-pbkdf2</c> (docs/dev/p-certificate-services.md 3.2): the key
/// and IV from <b>EVP_BytesToKey with SHA-256, one iteration</b> – <c>D1 = SHA-256(password ‖ salt)</c>,
/// <c>D2 = SHA-256(D1 ‖ password ‖ salt)</c>, key = <c>D1</c>, IV = the first 16 bytes of <c>D2</c> – and AES-256-CBC with
/// PKCS#7 padding; the output is <c>"Salted__" ‖ salt ‖ ciphertext</c>. The weak derivation is a fact of the format. Every
/// intermediate buffer (the password ‖ salt input, the digests, the key and the IV) is zeroed.
/// </summary>
public static class OpenSslEnc
{
    /// <summary>The salt length.</summary>
    public const int SaltLength = 8;

    /// <summary>The key length (AES-256).</summary>
    public const int KeyLength = 32;

    /// <summary>The IV length (one AES block).</summary>
    public const int IvLength = 16;

    /// <summary>The AES block length.</summary>
    public const int BlockLength = 16;

    /// <summary>The length of <c>"Salted__" ‖ salt</c> before the ciphertext.</summary>
    public const int HeaderLength = 8 + SaltLength;

    private const int DigestLength = 32;

    /// <summary>The 8-byte marker before the salt.</summary>
    public static ReadOnlySpan<byte> Magic => "Salted__"u8;

    /// <summary>EVP_BytesToKey(SHA-256, 1 iteration): 32 key bytes and 16 IV bytes into the caller's (sensitive) spans.</summary>
    /// <exception cref="ArgumentException">A salt other than 8 bytes, a key span other than 32 or an IV span other than 16.</exception>
    public static void DeriveKeyAndIv(ReadOnlySpan<byte> password, ReadOnlySpan<byte> salt, Span<byte> key, Span<byte> iv)
    {
        CheckSalt(salt);
        if (key.Length != KeyLength)
        {
            throw new ArgumentException("The key must be 32 bytes.", nameof(key));
        }

        if (iv.Length != IvLength)
        {
            throw new ArgumentException("The IV must be 16 bytes.", nameof(iv));
        }

        // D1 ‖ password ‖ salt in one buffer: D1 hashes its tail, D2 the whole.
        var input = new byte[DigestLength + password.Length + salt.Length];
        Span<byte> d1 = stackalloc byte[DigestLength];
        Span<byte> d2 = stackalloc byte[DigestLength];
        try
        {
            password.CopyTo(input.AsSpan(DigestLength));
            salt.CopyTo(input.AsSpan(DigestLength + password.Length));
            SHA256.HashData(input.AsSpan(DigestLength), d1);
            d1.CopyTo(input);
            SHA256.HashData(input, d2);
            d1.CopyTo(key);
            d2[..IvLength].CopyTo(iv);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(input);
            CryptographicOperations.ZeroMemory(d1);
            CryptographicOperations.ZeroMemory(d2);
        }
    }

    /// <summary><c>"Salted__" ‖ salt ‖ AES-256-CBC(plaintext)</c>.</summary>
    /// <exception cref="ArgumentException">A salt other than 8 bytes.</exception>
    public static byte[] Encrypt(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> password, ReadOnlySpan<byte> salt)
    {
        CheckSalt(salt);
        Span<byte> key = stackalloc byte[KeyLength];
        Span<byte> iv = stackalloc byte[IvLength];
        try
        {
            DeriveKeyAndIv(password, salt, key, iv);
            using var aes = Aes.Create();
            aes.SetKey(key);
            var output = new byte[HeaderLength + aes.GetCiphertextLengthCbc(plaintext.Length, PaddingMode.PKCS7)];
            Magic.CopyTo(output);
            salt.CopyTo(output.AsSpan(Magic.Length));
            aes.EncryptCbc(plaintext, iv, output.AsSpan(HeaderLength), PaddingMode.PKCS7);
            return output;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(iv);
        }
    }

    /// <summary>The plaintext in a buffer the caller disposes; null on a padding error or a malformed input.</summary>
    public static SensitiveBuffer? Decrypt(ReadOnlySpan<byte> data, ReadOnlySpan<byte> password)
    {
        if (data.Length < HeaderLength + BlockLength || (data.Length - HeaderLength) % BlockLength != 0 || !data.StartsWith(Magic))
        {
            return null;
        }

        var ciphertext = data[HeaderLength..];
        Span<byte> key = stackalloc byte[KeyLength];
        Span<byte> iv = stackalloc byte[IvLength];
        var plaintext = new byte[ciphertext.Length];
        try
        {
            DeriveKeyAndIv(password, data.Slice(Magic.Length, SaltLength), key, iv);
            using var aes = Aes.Create();
            aes.SetKey(key);
            int written;
            try
            {
                written = aes.DecryptCbc(ciphertext, iv, plaintext, PaddingMode.PKCS7);
            }
            catch (CryptographicException)
            {
                return null;
            }

            return SensitiveBuffer.Copy(plaintext.AsSpan(0, written));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(iv);
        }
    }

    private static void CheckSalt(ReadOnlySpan<byte> salt)
    {
        if (salt.Length != SaltLength)
        {
            throw new ArgumentException("The salt must be 8 bytes.", nameof(salt));
        }
    }
}
