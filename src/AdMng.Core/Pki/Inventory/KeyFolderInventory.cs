using System.Globalization;
using System.Runtime.CompilerServices;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Core.Pki.Inventory;

/// <summary>What a row of <i>W folderze</i> is (docs/dev/p-certificate-services.md 3.6).</summary>
public enum KeyFileRowKind
{
    /// <summary>A person's current <c>.sig</c> (with its <c>.pfx</c> when present).</summary>
    Current,

    /// <summary>A renamed earlier file (<c>.bak_&lt;time&gt;</c>), listed only with <i>Pokaż kopie .bak</i>.</summary>
    Backup,

    /// <summary>
    /// An older copy kept beside the current files: a script's alternative <c>&lt;base&gt;_&lt;time&gt;.sig</c>, grouped with
    /// the person, or a <c>.sig</c> whose <c>.pfx</c> was written after it (<see cref="FolderKeyFileRow.NewerPfxPath"/>).
    /// </summary>
    OlderCopy,

    /// <summary>
    /// A <c>.pfx</c> without a <c>.sig</c> of its own – none of the same name, or one that is older than it
    /// (<see cref="FolderKeyFileRow.NewerPfxPath"/>): <i>nieznany – brak .sig</i> (never a password to scan).
    /// </summary>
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

    /// <summary>
    /// The <c>.pfx</c> of the <c>.sig</c>'s name that was written after it (<see cref="KeyFolderScanner.PfxRewriteTolerance"/>), so
    /// the two no longer belong together: the program cannot tell which certificate that <c>.pfx</c> holds. Then
    /// <see cref="PfxPath"/> is null, the <c>.pfx</c> has a row of its own and this <c>.sig</c> is an
    /// <see cref="KeyFileRowKind.OlderCopy"/> that <i>Kontrole</i> do not call expiring. Null otherwise.
    /// </summary>
    public string? NewerPfxPath { get; init; }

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
/// each <c>*.sig</c> recursively (skipping <c>.bak_</c> files unless asked, the <c>_logs</c> folder the scripts left, the
/// temporary files of an interrupted write and the operating system's files, <see cref="KeyFileNames.IsSystemMetadata"/>) read by <see cref="SigContainer.Read"/>; a <c>.pfx</c> without a sibling
/// <c>.sig</c>, or written after it, is <see cref="KeyFileRowKind.PfxWithoutSig"/>. Then the owner pass against AD on the session DC
/// (<see cref="CheckOwnersAsync"/>).
/// </summary>
public static class KeyFolderScanner
{
    /// <summary>The deepest folder level below the root the scan descends to (the scripts write one).</summary>
    public const int MaxDepth = 8;

    /// <summary>
    /// How much later than its <c>.sig</c> a <c>.pfx</c> has to be written to count as another one. A <c>.sig</c> is built from
    /// its <c>.pfx</c>, so it is never the older of the two unless the <c>.pfx</c> was replaced since (a re-issue that wrote no
    /// <c>.sig</c>); the margin covers coarse file times and a copy of the folder that stamps the files with the time of copying.
    /// </summary>
    public static readonly TimeSpan PfxRewriteTolerance = TimeSpan.FromMinutes(1);

    /// <summary>The <c>sAMAccountName</c> values looked up per search of the owner pass.</summary>
    private const int LookupBatchSize = 50;

    /// <summary>The rows of <paramref name="root"/>, in batches as the files are read.</summary>
    /// <remarks>
    /// The folders are walked depth first in name order (<see cref="IKeyFileStore.ListAsync"/>; at most <see cref="MaxDepth"/>
    /// levels; the scripts' <see cref="KeyFileNames.LegacyLogsFolder"/> skipped; a linked folder – <see cref="KeyFileEntry.IsLink"/>,
    /// a symbolic link or a junction – never descended into, so a link back to the root repeats no folder). Hidden and system
    /// files count like any other. Per folder: every <c>.sig</c> is read without a
    /// password (capped at <see cref="SigContainer.MaxFileSize"/>; one that cannot be read is <see cref="SigReadStatus.Unreadable"/>)
    /// – <see cref="KeyFileRowKind.Current"/>, a scripts' alternative <c>&lt;base&gt;_&lt;time&gt;.sig</c>
    /// (<see cref="KeyFileNames.IsBackup"/>) <see cref="KeyFileRowKind.OlderCopy"/>, a <c>.bak_&lt;time&gt;</c> copy
    /// <see cref="KeyFileRowKind.Backup"/> (only with <see cref="KeyFolderScanOptions.IncludeBackups"/>); its <c>.pfx</c> is the
    /// <c>.pfx</c> of the same name – unless that was written more than <see cref="PfxRewriteTolerance"/> after a current
    /// <c>.sig</c>: then the <c>.sig</c> is an <see cref="KeyFileRowKind.OlderCopy"/> without it
    /// (<see cref="FolderKeyFileRow.NewerPfxPath"/>). A <c>.pfx</c> without a <c>.sig</c> of its own is
    /// <see cref="KeyFileRowKind.PfxWithoutSig"/> in the state <see cref="CertificateState.Unknown"/> (never a password to scan).
    /// The state comes from
    /// <see cref="CertificateStates.Evaluate"/> with the CRL index's answer when <see cref="KeyFolderScanOptions.Revocation"/> is
    /// set. Every row of a folder carries the folder's <c>.bak</c> copies (<see cref="FolderKeyFileRow.BackupCount"/>: the
    /// distinct <c>&lt;base&gt;.bak_&lt;time&gt;</c> names of its <c>.pfx</c> and <c>.sig</c> files, and the oldest time).
    /// A sub-folder that cannot be listed is one row of the state <see cref="CertificateState.Unknown"/> with an unreadable
    /// <see cref="FolderKeyFileRow.Sig"/> and no file; a root that cannot be listed throws the store's
    /// <see cref="KeyFileException"/>. Nothing is written.
    /// </remarks>
    public static async IAsyncEnumerable<IReadOnlyList<FolderKeyFileRow>> ScanAsync(
        IKeyFileStore store,
        string root,
        KeyFolderScanOptions options,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentNullException.ThrowIfNull(options);
        var batchSize = Math.Max(1, options.BatchSize);
        var batch = new List<FolderKeyFileRow>(batchSize);
        var rootEntries = await ListAsync(store, root, cancellationToken).ConfigureAwait(false);
        var folders = new Stack<(string Path, int Depth, IReadOnlyList<KeyFileEntry>? Entries)>();
        folders.Push((root, 0, rootEntries));
        while (folders.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (folder, depth, known) = folders.Pop();
            var entries = known ?? await TryListAsync(store, folder, cancellationToken).ConfigureAwait(false);
            if (entries is null)
            {
                batch.Add(new FolderKeyFileRow(FolderName(folder), KeyFileRowKind.Current, CertificateState.Unknown)
                {
                    FolderPath = folder,
                    Sig = new SigFile(SigReadStatus.Unreadable),
                });
            }
            else
            {
                await foreach (var row in FolderRowsAsync(store, folder, entries, options, cancellationToken).ConfigureAwait(false))
                {
                    batch.Add(row);
                    if (batch.Count >= batchSize)
                    {
                        yield return batch;
                        batch = new List<FolderKeyFileRow>(batchSize);
                    }
                }

                if (depth < MaxDepth)
                {
                    foreach (var sub in entries
                        .Where(e => e.IsFolder && !e.IsLink && !string.Equals(e.Name, KeyFileNames.LegacyLogsFolder, StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(e => e.Name, StringComparer.OrdinalIgnoreCase))
                    {
                        folders.Push((sub.Path, depth + 1, null));
                    }
                }
            }

            if (batch.Count >= batchSize)
            {
                yield return batch;
                batch = new List<FolderKeyFileRow>(batchSize);
            }
        }

        if (batch.Count > 0)
        {
            yield return batch;
        }
    }

    /// <summary>
    /// The owner check of scanned rows: the folder's <c>sAMAccountName</c> looked up in the window's domain (through
    /// <c>LdapFilter</c>), then 3.3's ownership rule against the row's certificate.
    /// </summary>
    /// <remarks>
    /// The distinct folder names are looked up in batches under <paramref name="domainDn"/> (subtree,
    /// <see cref="IssuancePeopleReader.PersonFilter"/>, <c>sAMAccountName</c> through <see cref="LdapFilter.Equal(string, string)"/>).
    /// Per row: no account – <see cref="KeyFolderOwnerState.NoAccount"/>; a certificate whose identity names another account
    /// (<see cref="KeyFileOwner.CheckCertificate"/>: the SID, else the UPN, else the e-mail) – <see cref="KeyFolderOwnerState.OtherPerson"/>;
    /// else a disabled account – <see cref="KeyFolderOwnerState.AccountDisabled"/>; a certificate of the account –
    /// <see cref="KeyFolderOwnerState.Matches"/>; no readable certificate or none with an identity the account has –
    /// <see cref="KeyFolderOwnerState.NotChecked"/>. <see cref="FolderKeyFileRow.AccountDn"/> is the folder's account when it
    /// resolved. The rows come back in their order, as new instances.
    /// </remarks>
    public static async Task<IReadOnlyList<FolderKeyFileRow>> CheckOwnersAsync(IDirectoryReader reader, string domainDn, IReadOnlyList<FolderKeyFileRow> rows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentException.ThrowIfNullOrWhiteSpace(domainDn);
        ArgumentNullException.ThrowIfNull(rows);
        var names = rows.Select(r => r.FolderName).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var accounts = new Dictionary<string, KeyFilePerson>(StringComparer.OrdinalIgnoreCase);
        foreach (var chunk in names.Chunk(LookupBatchSize))
        {
            var search = new DirectorySearch
            {
                BaseDn = domainDn,
                Scope = SearchScope.Subtree,
                Filter = LdapFilter.And(IssuancePeopleReader.PersonFilter, LdapFilter.Or(chunk.Select(n => LdapFilter.Equal(Attr.SamAccountName, n)))),
                Attributes = IssuancePeopleReader.PersonAttributes,
                PageSize = LookupBatchSize * 2,
            };
            await foreach (var account in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
            {
                if (account.Kind == ObjectKind.User && account.GetString(Attr.SamAccountName) is { Length: > 0 } sam)
                {
                    accounts.TryAdd(sam, IssuancePeopleReader.ToPerson(account));
                }
            }
        }

        var result = new List<FolderKeyFileRow>(rows.Count);
        foreach (var row in rows)
        {
            if (!accounts.TryGetValue(row.FolderName, out var person))
            {
                result.Add(row with { Owner = KeyFolderOwnerState.NoAccount, AccountDn = null });
                continue;
            }

            var verdict = row.Sig is { } sig ? KeyFileOwner.CheckCertificate(sig, person) : null;
            var owner = verdict?.Verdict == KeyFileOwnerVerdict.Mismatch ? KeyFolderOwnerState.OtherPerson
                : person.IsDisabled ? KeyFolderOwnerState.AccountDisabled
                : verdict?.Verdict == KeyFileOwnerVerdict.Matches ? KeyFolderOwnerState.Matches
                : KeyFolderOwnerState.NotChecked;
            result.Add(row with { Owner = owner, AccountDn = person.DistinguishedName });
        }

        return result;
    }

    /// <summary>
    /// The rows of one folder's files, in name order (a <c>.sig</c> with its <c>.pfx</c>, then the <c>.pfx</c> files without a
    /// <c>.sig</c> of their own).
    /// </summary>
    private static async IAsyncEnumerable<FolderKeyFileRow> FolderRowsAsync(
        IKeyFileStore store,
        string folder,
        IReadOnlyList<KeyFileEntry> entries,
        KeyFolderScanOptions options,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var files = entries
            .Where(e => !e.IsFolder && !KeyFileNames.IsTemporary(e.Name) && !KeyFileNames.IsSystemMetadata(e.Name))
            .OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var sigs = files.Where(f => HasExtension(f.Name, KeyFileNames.SigExtension)).ToList();
        var pfxs = files.Where(f => HasExtension(f.Name, KeyFileNames.PfxExtension)).ToList();
        if (sigs.Count == 0 && pfxs.Count == 0)
        {
            yield break;
        }

        var (backupCount, oldestBackup) = Backups([.. sigs, .. pfxs]);
        var folderName = FolderName(folder);
        var replaced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in sigs)
        {
            var kind = IsRenamedEarlierFile(file.Name) ? KeyFileRowKind.Backup
                : KeyFileNames.IsBackup(file.Name) ? KeyFileRowKind.OlderCopy
                : KeyFileRowKind.Current;
            if (kind == KeyFileRowKind.Backup && !options.IncludeBackups)
            {
                continue;
            }

            var sig = await ReadSigAsync(store, file.Path, cancellationToken).ConfigureAwait(false);
            var revocation = sig.Certificate is not null && sig.CertificateDer is { } der && options.Revocation is { } index ? index.Check(der) : null;
            var pfx = pfxs.FirstOrDefault(p => SameStem(p.Name, file.Name));
            var newerPfx = kind == KeyFileRowKind.Current && pfx is not null && pfx.LastWriteTime - file.LastWriteTime > PfxRewriteTolerance ? pfx : null;
            if (newerPfx is not null)
            {
                kind = KeyFileRowKind.OlderCopy;
                pfx = null;
                replaced.Add(newerPfx.Path);
            }

            yield return new FolderKeyFileRow(folderName, kind, CertificateStates.Evaluate(sig.Certificate, revocation, options.Now, options.WarningDays))
            {
                FolderPath = folder,
                SigPath = file.Path,
                PfxPath = pfx?.Path,
                NewerPfxPath = newerPfx?.Path,
                Sig = sig,
                Certificate = sig.Certificate,
                Revocation = revocation,
                BackupCount = backupCount,
                OldestBackup = oldestBackup,
                LastWriteTime = file.LastWriteTime,
                DaysLeft = CertificateStates.DaysLeft(sig.Certificate, options.Now),
            };
        }

        foreach (var file in pfxs.Where(p => replaced.Contains(p.Path) || !sigs.Any(s => SameStem(s.Name, p.Name))))
        {
            if (IsRenamedEarlierFile(file.Name) && !options.IncludeBackups)
            {
                continue;
            }

            yield return new FolderKeyFileRow(folderName, KeyFileRowKind.PfxWithoutSig, CertificateState.Unknown)
            {
                FolderPath = folder,
                PfxPath = file.Path,
                BackupCount = backupCount,
                OldestBackup = oldestBackup,
                LastWriteTime = file.LastWriteTime,
            };
        }
    }

    /// <summary>The distinct <c>&lt;base&gt;.bak_&lt;time&gt;</c> copies and the oldest one's time (the stamp, else the file's write time).</summary>
    private static (int Count, DateTimeOffset? Oldest) Backups(IReadOnlyList<KeyFileEntry> files)
    {
        var copies = files
            .Where(f => IsRenamedEarlierFile(f.Name))
            .GroupBy(f => Path.GetFileNameWithoutExtension(f.Name), StringComparer.OrdinalIgnoreCase)
            .Select(g => KeyFileNames.BackupTime(g.Key + KeyFileNames.SigExtension) is { } stamp
                ? new DateTimeOffset(stamp, TimeZoneInfo.Local.GetUtcOffset(stamp))
                : g.Min(f => f.LastWriteTime))
            .ToList();
        return (copies.Count, copies.Count == 0 ? null : copies.Min());
    }

    private static async Task<SigFile> ReadSigAsync(IKeyFileStore store, string path, CancellationToken cancellationToken)
    {
        byte[] content;
        try
        {
            content = await store.ReadAsync(path, SigContainer.MaxFileSize, cancellationToken).ConfigureAwait(false);
        }
        catch (KeyFileException e) when (e.Kind == KeyFileErrorKind.Cancelled)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (KeyFileException)
        {
            return new SigFile(SigReadStatus.Unreadable);
        }

        return SigContainer.Read(content);
    }

    /// <summary>The root's listing; its failures are the caller's (the page shows them).</summary>
    private static async Task<IReadOnlyList<KeyFileEntry>> ListAsync(IKeyFileStore store, string folder, CancellationToken cancellationToken)
    {
        try
        {
            return await store.ListAsync(folder, cancellationToken).ConfigureAwait(false);
        }
        catch (KeyFileException e) when (e.Kind == KeyFileErrorKind.Cancelled)
        {
            throw new OperationCanceledException(cancellationToken);
        }
    }

    /// <summary>A sub-folder's listing, or null when it cannot be listed (denied, locked, gone, an I/O error).</summary>
    private static async Task<IReadOnlyList<KeyFileEntry>?> TryListAsync(IKeyFileStore store, string folder, CancellationToken cancellationToken)
    {
        try
        {
            return await ListAsync(store, folder, cancellationToken).ConfigureAwait(false);
        }
        catch (KeyFileException)
        {
            return null;
        }
    }

    /// <summary>The last component of a folder path (separators at the end ignored; both separators count).</summary>
    private static string FolderName(string folder)
    {
        var trimmed = folder.TrimEnd('\\', '/');
        var separator = trimmed.LastIndexOfAny(['\\', '/']);
        return separator < 0 ? trimmed : trimmed[(separator + 1)..];
    }

    private static bool HasExtension(string name, string extension) =>
        string.Equals(Path.GetExtension(name), extension, StringComparison.OrdinalIgnoreCase);

    private static bool SameStem(string a, string b) =>
        string.Equals(Path.GetFileNameWithoutExtension(a), Path.GetFileNameWithoutExtension(b), StringComparison.OrdinalIgnoreCase);

    private static bool IsRenamedEarlierFile(string name) => name.Contains(KeyFileNames.BackupInfix, StringComparison.OrdinalIgnoreCase);
}
