using System.Globalization;
using AdMng.Core.Directory;
using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Core.Pki.Inventory;

/// <summary>What a row of <i>W folderze</i> is (docs/dev/p-certificate-services.md 3.6).</summary>
public enum KeyFileRowKind
{
    /// <summary>A person's current <c>.sig</c> (with its <c>.pfx</c> when present).</summary>
    Current,

    /// <summary>A renamed earlier file (<c>.bak_&lt;time&gt;</c>), listed only with <i>Pokaż kopie .bak</i>.</summary>
    Backup,

    /// <summary>A script's alternative <c>&lt;base&gt;_&lt;time&gt;.sig</c>, grouped with the person as an older copy.</summary>
    OlderCopy,

    /// <summary>A <c>.pfx</c> without a sibling <c>.sig</c>: <i>nieznany – brak .sig</i> (never a password to scan).</summary>
    PfxWithoutSig,
}

/// <summary>How the folder's owner compares with AD (3.6: the folder's <c>sAMAccountName</c>, then 3.3's ownership rule).</summary>
public enum KeyFolderOwnerState
{
    /// <summary>The certificate belongs to the folder's account.</summary>
    Matches,

    /// <summary><i>inna osoba</i>.</summary>
    OtherPerson,

    /// <summary><i>konto wyłączone</i>.</summary>
    AccountDisabled,

    /// <summary><i>brak konta</i>.</summary>
    NoAccount,

    /// <summary>Not checked yet (the AD pass runs after the scan).</summary>
    NotChecked,
}

/// <summary>
/// One key file of the root folder (3.6), read live; in memory only (rule 1). <see cref="ToString"/> prints the kind and
/// state only.
/// </summary>
/// <param name="FolderName">The person folder's name (a <c>sAMAccountName</c> by the scripts' rule).</param>
/// <param name="Kind">The kind.</param>
/// <param name="State">The state.</param>
public sealed record FolderKeyFileRow(string FolderName, KeyFileRowKind Kind, CertificateState State)
{
    /// <summary>The person folder's full path.</summary>
    public string? FolderPath { get; init; }

    /// <summary>The <c>.sig</c> file's full path, null for <see cref="KeyFileRowKind.PfxWithoutSig"/>.</summary>
    public string? SigPath { get; init; }

    /// <summary>The <c>.pfx</c> beside it, null when none.</summary>
    public string? PfxPath { get; init; }

    /// <summary>The <c>.sig</c> as read (<see cref="SigReadStatus.UnknownHeader"/>: <i>nieznany nagłówek</i>).</summary>
    public SigFile? Sig { get; init; }

    /// <summary>The certificate's fields (from the <c>.sig</c>).</summary>
    public CertificateSummary? Certificate { get; init; }

    /// <summary>The revocation answer (CRL index or CA database).</summary>
    public RevocationStatus? Revocation { get; init; }

    /// <summary>The owner check against AD.</summary>
    public KeyFolderOwnerState Owner { get; init; } = KeyFolderOwnerState.NotChecked;

    /// <summary>The account's DN when it resolved.</summary>
    public string? AccountDn { get; init; }

    /// <summary>The number of <c>.bak</c> copies of the person.</summary>
    public int BackupCount { get; init; }

    /// <summary>The oldest <c>.bak</c> copy's time, null without one.</summary>
    public DateTimeOffset? OldestBackup { get; init; }

    /// <summary>The file's last write time.</summary>
    public DateTimeOffset? LastWriteTime { get; init; }

    /// <summary>Days to expiry (negative after).</summary>
    public int? DaysLeft { get; init; }

    /// <summary>The kind, state and owner state only.</summary>
    public override string ToString() => $"{nameof(FolderKeyFileRow)}({Kind}, {State}, {Owner})";
}

/// <summary>The options of a folder scan (3.6). <see cref="ToString"/> prints flags only.</summary>
/// <param name="Now">The window's clock.</param>
/// <param name="WarningDays">The expiry threshold.</param>
public sealed record KeyFolderScanOptions(DateTimeOffset Now, int WarningDays)
{
    /// <summary><i>Pokaż kopie .bak</i>.</summary>
    public bool IncludeBackups { get; init; }

    /// <summary>The CRL index (null: the revocation is not looked up).</summary>
    public CrlRevocationIndex? Revocation { get; init; }

    /// <summary>Rows per batch.</summary>
    public int BatchSize { get; init; } = 100;

    /// <summary>Flags only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{nameof(KeyFolderScanOptions)}({WarningDays} days, backups {IncludeBackups})");
}

/// <summary>
/// <i>W folderze</i> (3.6): the root folder scanned <b>live, asynchronously and streamed</b> every time (no inventory file) –
/// each <c>*.sig</c> recursively (skipping <c>.bak_</c> files unless asked, the <c>_logs</c> folder the scripts left and the
/// temporary files of an interrupted write) read by <see cref="SigContainer.Read"/>; a <c>.pfx</c> without a sibling
/// <c>.sig</c> is <see cref="KeyFileRowKind.PfxWithoutSig"/>. Then the owner pass against AD on the session DC
/// (<see cref="CheckOwnersAsync"/>).
/// </summary>
public static class KeyFolderScanner
{
    /// <summary>The rows of <paramref name="root"/>, in batches as the files are read.</summary>
    public static IAsyncEnumerable<IReadOnlyList<FolderKeyFileRow>> ScanAsync(IKeyFileStore store, string root, KeyFolderScanOptions options, CancellationToken cancellationToken) =>
        throw new NotImplementedException("P2a A: KeyFolderScanner.ScanAsync (3.6).");

    /// <summary>
    /// The owner check of scanned rows: the folder's <c>sAMAccountName</c> looked up in the window's domain (through
    /// <c>LdapFilter</c>), then 3.3's ownership rule against the row's certificate.
    /// </summary>
    public static Task<IReadOnlyList<FolderKeyFileRow>> CheckOwnersAsync(IDirectoryReader reader, string domainDn, IReadOnlyList<FolderKeyFileRow> rows, CancellationToken cancellationToken) =>
        throw new NotImplementedException("P2a A: KeyFolderScanner.CheckOwnersAsync (3.6).");
}
