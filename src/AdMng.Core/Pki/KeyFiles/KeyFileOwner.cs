using System.Globalization;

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
    /// <summary>The non-backup <c>.sig</c> files by name, parsed by <see cref="SigContainer.Read"/>.</summary>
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

    /// <summary>The verdict of a folder for a person.</summary>
    public static KeyFileOwnerResult Check(KeyFolderState folder, KeyFileLayout layout, KeyFilePerson person) =>
        throw new NotImplementedException("P2a A: KeyFileOwner.Check (3.3).");

    /// <summary>The <c>Key=Value</c> lines of an old marker (case-insensitive keys; other lines ignored); null when none is present.</summary>
    public static LegacyOwnerMarker? ParseLegacyMarker(string text) =>
        throw new NotImplementedException("P2a A: KeyFileOwner.ParseLegacyMarker (3.3).");

    /// <summary>Reads a person folder live (names, the non-backup <c>.sig</c> files capped at <see cref="SigContainer.MaxFileSize"/>, the marker).</summary>
    public static Task<KeyFolderState> ReadFolderAsync(IKeyFileStore store, string folderPath, CancellationToken cancellationToken) =>
        throw new NotImplementedException("P2a A: KeyFileOwner.ReadFolderAsync (3.3).");
}
