using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace AdMng.Core.Pki.KeyFiles;

/// <summary>Whom an existing person folder belongs to (docs/dev/p-certificate-services.md 3.3, <i>Ownership of an existing folder</i>).</summary>
public enum KeyFileOwnerVerdict
{
    /// <summary>A missing or empty folder: fine.</summary>
    EmptyFolder,

    /// <summary>The folder's proof names this account.</summary>
    Matches,

    /// <summary>The folder's proof names another account: the person's row stops (another domain, a reused login).</summary>
    Mismatch,

    /// <summary>Files, but neither a readable <c>.sig</c> nor an old <c>_owner.txt</c>: the operator must tick the row explicitly.</summary>
    NoProof,
}

/// <summary>What decided a <see cref="KeyFileOwnerVerdict"/>.</summary>
public enum KeyFileOwnerEvidence
{
    None,

    /// <summary>The SID of the <c>.sig</c> certificate (the security extension or the SAN SID URL) against <c>objectSid</c>.</summary>
    CertificateSid,

    /// <summary>Without a SID: the SAN UPN against <c>userPrincipalName</c>.</summary>
    CertificateUpn,

    /// <summary>Without a SID and a UPN: the e-mail against <c>mail</c>.</summary>
    CertificateMail,

    /// <summary>No readable <c>.sig</c>: the <c>SamAccountName=</c>, <c>UserPrincipalName=</c>, <c>Mail=</c> lines of <c>_owner.txt</c>.</summary>
    LegacyMarker,
}

/// <summary>The ownership verdict of a folder. <see cref="ToString"/> prints the verdict and evidence kinds only.</summary>
/// <param name="Verdict">The verdict.</param>
/// <param name="Evidence">What decided it.</param>
public sealed record KeyFileOwnerResult(KeyFileOwnerVerdict Verdict, KeyFileOwnerEvidence Evidence)
{
    /// <summary>The file that gave the evidence (a <c>.sig</c> or <c>_owner.txt</c>), null without one.</summary>
    public string? EvidenceFileName { get; init; }

    /// <summary>The kinds only.</summary>
    public override string ToString() => $"{nameof(KeyFileOwnerResult)}({Verdict} by {Evidence})";
}

/// <summary>The lines of an old scripts' <c>_owner.txt</c> (read only – the program never writes or refreshes the marker).</summary>
/// <param name="SamAccountName">The <c>SamAccountName=</c> line.</param>
/// <param name="UserPrincipalName">The <c>UserPrincipalName=</c> line.</param>
/// <param name="Mail">The <c>Mail=</c> line.</param>
public sealed record LegacyOwnerMarker(string? SamAccountName, string? UserPrincipalName, string? Mail)
{
    /// <summary>Which lines are present (never their values).</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(LegacyOwnerMarker)}(sAMAccountName {SamAccountName is not null}, UPN {UserPrincipalName is not null}, mail {Mail is not null})");
}

/// <summary>
/// A person folder as <see cref="KeyFileOwner.ReadFolderAsync"/> read it right now (in memory only): the file names, every
/// non-backup <c>.sig</c> parsed without a password, and the text of an old <c>_owner.txt</c>. <see cref="ToString"/> prints counts.
/// </summary>
/// <param name="Exists">The folder exists.</param>
/// <param name="FileNames">The names of its files (not of sub-folders).</param>
public sealed record KeyFolderState(bool Exists, IReadOnlyList<string> FileNames)
{
    /// <summary>The non-<c>.bak</c> <c>.sig</c> files by name (the scripts' alternative <c>&lt;base&gt;_&lt;time&gt;.sig</c> included), parsed by <see cref="SigContainer.Read"/>.</summary>
    public IReadOnlyDictionary<string, SigFile> SigFiles { get; init; } = new Dictionary<string, SigFile>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The text of <see cref="KeyFileOwner.LegacyMarkerFileName"/>, null when there is none.</summary>
    public string? LegacyMarkerText { get; init; }

    /// <summary>A folder that does not exist.</summary>
    public static KeyFolderState Missing { get; } = new(false, []);

    /// <summary>Counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(KeyFolderState)}(exists {Exists}, {FileNames.Count} files, {SigFiles.Count} .sig, marker {LegacyMarkerText is not null})");
}

/// <summary>
/// The ownership rule of an existing person folder (3.3), checked in the plan's validation – before any CA call – and again
/// right before the files are written: (1) the <c>&lt;base&gt;.sig</c> (else any non-backup <c>*.sig</c>) – its certificate's SID
/// against <c>objectSid</c>, without a SID the SAN UPN, then the e-mail; (2) no readable <c>.sig</c> but an old
/// <c>_owner.txt</c> – its lines against the account; (3) a missing or empty folder – fine; (4) files without proof –
/// <see cref="KeyFileOwnerVerdict.NoProof"/>.
/// </summary>
public static class KeyFileOwner
{
    /// <summary>The ownership marker of the old scripts (read, never written – rule 1).</summary>
    public const string LegacyMarkerFileName = "_owner.txt";

    /// <summary>The largest marker the reader reads (64 KiB; the scripts' marker is a few hundred bytes).</summary>
    public const int MaxLegacyMarkerSize = 64 * 1024;

    private const string EmailAddressOid = "1.2.840.113549.1.9.1";

    /// <summary>
    /// The verdict of a folder for a person. A missing folder or one without files (the temporary files of an interrupted
    /// write do not count – the program wrote them – nor do <see cref="KeyFileNames.IsSystemMetadata"/> files such as
    /// <c>desktop.ini</c>, <c>Thumbs.db</c> or <c>.DS_Store</c>) is <see cref="KeyFileOwnerVerdict.EmptyFolder"/>.
    /// Then (1) the readable <c>&lt;base&gt;.sig</c> decides when its certificate carries an identity the account has: the SID
    /// (security extension, else the SAN SID URL) against <c>objectSid</c>, else the SAN UPNs against <c>userPrincipalName</c>,
    /// else the SAN and subject e-mail against <c>mail</c> (case-insensitive); else every other readable non-<c>.bak</c> <c>.sig</c>
    /// that decides – one of another person is a <see cref="KeyFileOwnerVerdict.Mismatch"/>; (2) else the old
    /// <c>_owner.txt</c>, whose <c>SamAccountName=</c>, <c>UserPrincipalName=</c> or <c>Mail=</c> must equal the account's (the
    /// scripts' rule: any one of them; a marker none of whose values match is a mismatch); (4) else
    /// <see cref="KeyFileOwnerVerdict.NoProof"/>.
    /// </summary>
    public static KeyFileOwnerResult Check(KeyFolderState folder, KeyFileLayout layout, KeyFilePerson person)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(person);
        if (!folder.Exists || folder.FileNames.All(n => KeyFileNames.IsTemporary(n) || KeyFileNames.IsSystemMetadata(n)))
        {
            return new KeyFileOwnerResult(KeyFileOwnerVerdict.EmptyFolder, KeyFileOwnerEvidence.None);
        }

        var readable = folder.SigFiles
            .Where(s => s.Value.Status != SigReadStatus.Unreadable && s.Value.Certificate is not null
                && !IsRenamedEarlierFile(s.Key) && !KeyFileNames.IsTemporary(s.Key))
            .OrderBy(s => s.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var own = readable.FirstOrDefault(s => string.Equals(s.Key, layout.SigFileName, StringComparison.OrdinalIgnoreCase));
        if (own.Value is not null && Decide(own.Value, person) is { } ownVerdict)
        {
            return new KeyFileOwnerResult(ownVerdict.Verdict, ownVerdict.Evidence) { EvidenceFileName = own.Key };
        }

        KeyFileOwnerResult? match = null;
        foreach (var (name, sig) in readable)
        {
            if (own.Value is not null && ReferenceEquals(sig, own.Value))
            {
                continue;
            }

            if (Decide(sig, person) is not { } verdict)
            {
                continue;
            }

            var result = new KeyFileOwnerResult(verdict.Verdict, verdict.Evidence) { EvidenceFileName = name };
            if (verdict.Verdict == KeyFileOwnerVerdict.Mismatch)
            {
                return result;
            }

            match ??= result;
        }

        if (match is not null)
        {
            return match;
        }

        if (folder.LegacyMarkerText is { } text && ParseLegacyMarker(text) is { } marker)
        {
            var matches = SameValue(marker.SamAccountName, person.SamAccountName)
                || SameValue(marker.UserPrincipalName, person.UserPrincipalName)
                || SameValue(marker.Mail, person.Mail);
            return new KeyFileOwnerResult(matches ? KeyFileOwnerVerdict.Matches : KeyFileOwnerVerdict.Mismatch, KeyFileOwnerEvidence.LegacyMarker)
            {
                EvidenceFileName = LegacyMarkerFileName,
            };
        }

        return new KeyFileOwnerResult(KeyFileOwnerVerdict.NoProof, KeyFileOwnerEvidence.None);
    }

    /// <summary>
    /// The verdict one readable <c>.sig</c> gives on its own (the scan of <i>W folderze</i>, 3.6, also for a <c>.bak</c> copy):
    /// <see cref="KeyFileOwnerVerdict.Matches"/> or <see cref="KeyFileOwnerVerdict.Mismatch"/> by the first identity the certificate
    /// and the account both carry – the SID, then the UPN, then the e-mail, as <see cref="Check"/> – or null when the file has no
    /// certificate or the certificate carries no identity the account has.
    /// </summary>
    public static KeyFileOwnerResult? CheckCertificate(SigFile sig, KeyFilePerson person)
    {
        ArgumentNullException.ThrowIfNull(sig);
        ArgumentNullException.ThrowIfNull(person);
        if (sig.Status == SigReadStatus.Unreadable || sig.Certificate is null)
        {
            return null;
        }

        return Decide(sig, person) is { } verdict ? new KeyFileOwnerResult(verdict.Verdict, verdict.Evidence) : null;
    }

    /// <summary>
    /// The <c>Key=Value</c> lines of an old marker (case-insensitive keys; values trimmed; <c>#</c> comments, a BOM, empty
    /// values and other lines ignored; the first of a repeated key wins); null when none of the three is present.
    /// </summary>
    public static LegacyOwnerMarker? ParseLegacyMarker(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string? samAccountName = null;
        string? userPrincipalName = null;
        string? mail = null;
        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.TrimStart('\uFEFF').Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var equals = line.IndexOf('=', StringComparison.Ordinal);
            if (equals <= 0)
            {
                continue;
            }

            var key = line[..equals].Trim();
            var value = line[(equals + 1)..].Trim();
            if (value.Length == 0)
            {
                continue;
            }

            if (string.Equals(key, "SamAccountName", StringComparison.OrdinalIgnoreCase))
            {
                samAccountName ??= value;
            }
            else if (string.Equals(key, "UserPrincipalName", StringComparison.OrdinalIgnoreCase))
            {
                userPrincipalName ??= value;
            }
            else if (string.Equals(key, "Mail", StringComparison.OrdinalIgnoreCase))
            {
                mail ??= value;
            }
        }

        return samAccountName is null && userPrincipalName is null && mail is null
            ? null
            : new LegacyOwnerMarker(samAccountName, userPrincipalName, mail);
    }

    /// <summary>
    /// Reads a person folder live (names, the non-<c>.bak</c> <c>.sig</c> files – the scripts' alternative
    /// <c>&lt;base&gt;_&lt;time&gt;.sig</c> included, an AppleDouble <c>._&lt;name&gt;.sig</c> not – capped at
    /// <see cref="SigContainer.MaxFileSize"/>, the marker). A missing folder is <see cref="KeyFolderState.Missing"/>; a <c>.sig</c> or marker that cannot be read (locked,
    /// denied, too large) is <see cref="SigReadStatus.Unreadable"/> or no marker; listing the folder itself throws the
    /// store's <see cref="KeyFileException"/>.
    /// </summary>
    public static async Task<KeyFolderState> ReadFolderAsync(IKeyFileStore store, string folderPath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentException.ThrowIfNullOrEmpty(folderPath);
        if (!await store.FolderExistsAsync(folderPath, cancellationToken).ConfigureAwait(false))
        {
            return KeyFolderState.Missing;
        }

        IReadOnlyList<KeyFileEntry> entries;
        try
        {
            entries = await store.ListAsync(folderPath, cancellationToken).ConfigureAwait(false);
        }
        catch (KeyFileException e) when (e.Kind == KeyFileErrorKind.NotFound)
        {
            return KeyFolderState.Missing;
        }

        var files = entries.Where(e => !e.IsFolder).OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var sigFiles = new Dictionary<string, SigFile>(StringComparer.OrdinalIgnoreCase);
        string? marker = null;
        foreach (var file in files)
        {
            if (string.Equals(Path.GetExtension(file.Name), KeyFileNames.SigExtension, StringComparison.OrdinalIgnoreCase)
                && !IsRenamedEarlierFile(file.Name) && !KeyFileNames.IsTemporary(file.Name) && !KeyFileNames.IsSystemMetadata(file.Name))
            {
                var content = await TryReadAsync(store, file.Path, SigContainer.MaxFileSize, cancellationToken).ConfigureAwait(false);
                sigFiles[file.Name] = content is null ? new SigFile(SigReadStatus.Unreadable) : SigContainer.Read(content);
            }
            else if (string.Equals(file.Name, LegacyMarkerFileName, StringComparison.OrdinalIgnoreCase))
            {
                var content = await TryReadAsync(store, file.Path, MaxLegacyMarkerSize, cancellationToken).ConfigureAwait(false);
                marker = content is null ? null : Encoding.UTF8.GetString(content);
            }
        }

        return new KeyFolderState(true, [.. files.Select(f => f.Name)]) { SigFiles = sigFiles, LegacyMarkerText = marker };
    }

    private static async Task<byte[]?> TryReadAsync(IKeyFileStore store, string path, int maxBytes, CancellationToken cancellationToken)
    {
        try
        {
            return await store.ReadAsync(path, maxBytes, cancellationToken).ConfigureAwait(false);
        }
        catch (KeyFileException e) when (e.Kind != KeyFileErrorKind.Cancelled)
        {
            return null;
        }
    }

    /// <summary>The verdict one certificate gives, or null when it carries no identity the account has.</summary>
    private static (KeyFileOwnerVerdict Verdict, KeyFileOwnerEvidence Evidence)? Decide(SigFile sig, KeyFilePerson person)
    {
        var certificate = sig.Certificate!;
        if ((certificate.SidExtension ?? certificate.SanSid) is { Length: > 0 } sid && person.ObjectSid is { Length: > 0 } objectSid)
        {
            return (Verdict(string.Equals(sid, objectSid, StringComparison.OrdinalIgnoreCase)), KeyFileOwnerEvidence.CertificateSid);
        }

        if (certificate.SanUpn.Count > 0 && person.UserPrincipalName is { Length: > 0 } upn)
        {
            return (Verdict(certificate.SanUpn.Any(u => SameValue(u, upn))), KeyFileOwnerEvidence.CertificateUpn);
        }

        var mails = certificate.SanEmail.Concat(SubjectEmails(sig.CertificateDer)).ToList();
        if (mails.Count > 0 && person.Mail is { Length: > 0 } mail)
        {
            return (Verdict(mails.Any(m => SameValue(m, mail))), KeyFileOwnerEvidence.CertificateMail);
        }

        return null;
    }

    /// <summary>
    /// A <c>.bak_&lt;time&gt;</c> file: no proof of the folder (it may be the previous owner's). The scripts' alternative
    /// <c>&lt;base&gt;_&lt;time&gt;.sig</c> – written for the same person when the <c>.sig</c> was locked – is a non-<c>.bak</c>
    /// <c>.sig</c> and counts.
    /// </summary>
    private static bool IsRenamedEarlierFile(string name) => name.Contains(KeyFileNames.BackupInfix, StringComparison.OrdinalIgnoreCase);

    private static KeyFileOwnerVerdict Verdict(bool matches) => matches ? KeyFileOwnerVerdict.Matches : KeyFileOwnerVerdict.Mismatch;

    /// <summary>Trimmed, case-insensitive, both non-empty (the scripts' comparison).</summary>
    private static bool SameValue(string? a, string? b) =>
        !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b) && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>The <c>E=</c> values of the certificate's subject (single-valued RDNs).</summary>
    private static IEnumerable<string> SubjectEmails(byte[]? der)
    {
        if (der is null)
        {
            return [];
        }

        try
        {
            using var certificate = X509CertificateLoader.LoadCertificate(der);
            return [.. certificate.SubjectName.EnumerateRelativeDistinguishedNames()
                .Where(r => !r.HasMultipleElements && r.GetSingleElementType().Value == EmailAddressOid)
                .Select(r => r.GetSingleElementValue())
                .OfType<string>()];
        }
        catch (CryptographicException)
        {
            return [];
        }
    }
}
