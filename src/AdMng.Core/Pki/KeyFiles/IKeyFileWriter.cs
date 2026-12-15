using System.Globalization;

namespace AdMng.Core.Pki.KeyFiles;

/// <summary>The encryption of a written <c>.pfx</c> (docs/dev/p-certificate-services.md 3.3, decision 8) – a per-run choice, not a setting.</summary>
public enum KeyFilePfxEncryption
{
    /// <summary>PBES2: AES-256-CBC with PBKDF2-HMAC-SHA256, MAC HMAC-SHA256, 2048 iterations (the default).</summary>
    Aes256Sha256,

    /// <summary><c>pbeWithSHAAnd3-KeyTripleDES-CBC</c>, SHA-1 MAC, 2000 iterations – an explicit, warned option for old readers.</summary>
    TripleDesSha1,
}

/// <summary>
/// What to write for one person (3.3, <i>Files</i>): the folder, the names, the certificate exactly as issued, the chain from
/// the snapshot (no downloads), which files and how. <see cref="ToString"/> prints flags and counts only.
/// </summary>
/// <param name="FolderPath">The person's folder (<c>&lt;root&gt;\&lt;sAMAccountName&gt;</c>), created when missing.</param>
/// <param name="Layout">The base name of the files.</param>
/// <param name="CertificateDer">The person's certificate.</param>
public sealed record KeyFileWriteRequest(string FolderPath, KeyFileLayout Layout, byte[] CertificateDer)
{
    /// <summary>The issuing CA and its parents (DER, issuer first) for the <c>.pfx</c>; never in the <c>.sig</c>.</summary>
    public IReadOnlyList<byte[]> Chain { get; init; } = [];

    /// <summary>The <c>.pfx</c> encryption; null writes no <c>.pfx</c> (<i>Utwórz .sig</i> without a new <c>.pfx</c>).</summary>
    public KeyFilePfxEncryption? Pfx { get; init; } = KeyFilePfxEncryption.Aes256Sha256;

    /// <summary>Write the <c>.sig</c> (3.2).</summary>
    public bool WriteSig { get; init; } = true;

    /// <summary>The <c>.sig</c> flag <c>00</c> (force a password change at first use) instead of <c>01</c>.</summary>
    public bool SigForcePasswordChange { get; init; }

    /// <summary>The <c>.pfx</c> bag attribute <i>friendlyName</i> (<c>EOBO - &lt;displayName&gt;</c>, the prefix from the resources).</summary>
    public string? FriendlyName { get; init; }

    /// <summary>The operator's local time of the run: the <c>.bak_&lt;yyyyMMdd_HHmmss&gt;</c> names of renamed earlier files.</summary>
    public DateTimeOffset BackupTime { get; init; }

    /// <summary>The person the folder must still belong to right before the write (3.3); null skips the re-check (<i>Utwórz .sig</i>).</summary>
    public KeyFilePerson? ExpectedOwner { get; init; }

    /// <summary>The operator ticked a folder without proof (<see cref="KeyFileOwnerVerdict.NoProof"/>) for this run.</summary>
    public bool OwnerConfirmed { get; init; }

    /// <summary>Flags and counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(KeyFileWriteRequest)}(pfx {Pfx?.ToString() ?? "none"}, sig {WriteSig}, {Chain.Count} chain certificates, owner check {ExpectedOwner is not null})");
}

/// <summary>What a write did (3.3): the files in place, the earlier files renamed, or why nothing changed. Counts in <see cref="ToString"/>.</summary>
/// <param name="Succeeded">Every requested file is in place.</param>
public sealed record KeyFileWriteOutcome(bool Succeeded)
{
    /// <summary>The full paths of the files written.</summary>
    public IReadOnlyList<string> WrittenFiles { get; init; } = [];

    /// <summary>The full paths the earlier files were renamed to (<c>.bak_&lt;time&gt;</c>).</summary>
    public IReadOnlyList<string> BackupFiles { get; init; } = [];

    /// <summary>Why the write failed; nothing was changed then (the temporary files were deleted, the old files kept).</summary>
    public KeyFileErrorKind? Error { get; init; }

    /// <summary>The re-check right before the write found the folder of another person.</summary>
    public KeyFileOwnerResult? OwnerMismatch { get; init; }

    /// <summary>Counts and the error kind only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(KeyFileWriteOutcome)}({(Succeeded ? "written" : "failed")}, {WrittenFiles.Count} files, {BackupFiles.Count} backups{(Error is { } error ? ", " + error : string.Empty)})");
}

/// <summary>How a <c>.pfx</c> was read for <i>Utwórz .sig z pliku .pfx…</i> (3.3).</summary>
public enum PfxReadStatus
{
    Ok,
    WrongPassword,

    /// <summary>No <i>ShroudedKeyBag</i> / key bag.</summary>
    NoKey,

    NoCertificate,

    /// <summary>The key does not belong to the end-entity certificate.</summary>
    KeyMismatch,

    /// <summary>A key algorithm other than RSA (3.11 item 6).</summary>
    UnsupportedKey,

    Unreadable,
}

/// <summary>
/// A <c>.pfx</c> read through <c>Pkcs12Info</c> (never a Windows key store, 3.3): the end-entity certificate, the chain and the
/// key held in memory until it is sealed into the new files. Dispose it to zero the key. <see cref="ToString"/> prints the
/// status only.
/// </summary>
public sealed class PfxContent : IDisposable
{
    public PfxContent(PfxReadStatus status, byte[]? certificateDer, IReadOnlyList<byte[]> chain, HeldPrivateKey? key)
    {
        Status = status;
        CertificateDer = certificateDer;
        Chain = chain ?? throw new ArgumentNullException(nameof(chain));
        Key = key;
        Certificate = certificateDer is null ? null : CertificateSummary.Of(certificateDer);
    }

    public PfxReadStatus Status { get; }

    /// <summary>The end-entity certificate (the one whose key is in the file).</summary>
    public byte[]? CertificateDer { get; }

    /// <summary>The certificate's fields.</summary>
    public CertificateSummary? Certificate { get; }

    /// <summary>The other certificates of the file.</summary>
    public IReadOnlyList<byte[]> Chain { get; }

    /// <summary>The key (null unless <see cref="PfxReadStatus.Ok"/>).</summary>
    public HeldPrivateKey? Key { get; }

    /// <summary>The encryption the file used, when it could be told.</summary>
    public KeyFilePfxEncryption? Encryption { get; init; }

    /// <summary>Zeroes the key.</summary>
    public void Dispose() => Key?.Dispose();

    /// <summary>The status only.</summary>
    public override string ToString() => $"{nameof(PfxContent)}({Status})";
}

/// <summary>
/// Seals a key into a person's files and writes them (3.3; implementation <c>KeyFileWriter</c> in <c>AdMng.Pki</c> over
/// <see cref="IKeyFileStore"/>): both new files to temporary names in the person's folder (encrypted content only), then the
/// earlier files renamed to <c>&lt;base&gt;.bak_&lt;time&gt;.pfx</c> / <c>.sig</c>, then the temporary files moved into place; a
/// failure before the last move deletes the temporary files and leaves the old ones as they were. Never throws for a file
/// error – the outcome says it; the key and the password are not disposed (the caller owns them).
/// </summary>
public interface IKeyFileWriter
{
    /// <summary>Writes the files of <paramref name="request"/> with <paramref name="key"/> sealed under <paramref name="password"/>.</summary>
    Task<KeyFileWriteOutcome> WriteAsync(KeyFileWriteRequest request, HeldPrivateKey key, KeyFilePassword password, CancellationToken cancellationToken);

    /// <summary>Reads a <c>.pfx</c> with its password (<i>Utwórz .sig z pliku .pfx…</i>); a wrong password is a status, not an exception.</summary>
    Task<PfxContent> ReadPfxAsync(string path, KeyFilePassword password, CancellationToken cancellationToken);
}
