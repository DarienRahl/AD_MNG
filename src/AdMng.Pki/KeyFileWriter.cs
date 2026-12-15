using System.Security.Cryptography;
using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Pki;

/// <summary>
/// <see cref="IKeyFileWriter"/> over <see cref="IKeyFileStore"/> (docs/dev/p-certificate-services.md 3.3, <i>Files</i>): the
/// <c>.pfx</c> (<see cref="KeyFilePkcs12"/>) and the <c>.sig</c> (<see cref="SigContainer"/>) sealed in memory, written to
/// temporary names in the person's folder, the earlier files renamed to <c>.bak_&lt;time&gt;</c>, the new files moved into place;
/// a failure before the last move deletes the temporary files and keeps the old ones. The <c>.sig</c> written is read back
/// with <see cref="SigContainer.Decrypt"/> before it is moved into place.
/// </summary>
/// <remarks>
/// The order: the path checks of every name the write creates; the sealing (on <see cref="Task.Run(Action)"/>, rule 6); the
/// ownership re-check of <see cref="KeyFileWriteRequest.ExpectedOwner"/>; the folder created; stale temporary files of an
/// interrupted write deleted; both temporary files written and read back; then – no longer cancellable – the earlier files
/// renamed and the new ones moved into place. A failure in that last part moves back what was moved, in reverse order, and
/// deletes the temporary files (best effort). Cancellation before it deletes the temporary files and reports
/// <see cref="KeyFileErrorKind.Cancelled"/>. Nothing is logged; the outcome carries kinds and the caller's paths only.
/// </remarks>
public sealed class KeyFileWriter(IKeyFileStore store) : IKeyFileWriter
{
    private readonly IKeyFileStore _store = store ?? throw new ArgumentNullException(nameof(store));

    /// <inheritdoc />
    public async Task<KeyFileWriteOutcome> WriteAsync(KeyFileWriteRequest request, HeldPrivateKey key, KeyFilePassword password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(password);
        if (request.Pfx is null && !request.WriteSig)
        {
            throw new ArgumentException("The request writes no file.", nameof(request));
        }

        // Every name the write may create: the final, temporary and backup paths (a backup only when the file exists, but a
        // name that could not take one is refused up front).
        var files = Plan(request);
        var problem = files.SelectMany(f => new[] { f.Final, f.Temporary, f.Backup })
            .Select(KeyFileNames.CheckPath)
            .FirstOrDefault(p => p != KeyFilePathProblem.None);
        if (problem != KeyFilePathProblem.None)
        {
            return Failed(problem == KeyFilePathProblem.TooLong ? KeyFileErrorKind.PathTooLong : KeyFileErrorKind.InvalidName);
        }

        var temporaryWritten = false;
        try
        {
            await Task.Run(() => Seal(request, files, key, password), cancellationToken).ConfigureAwait(false);

            if (request.ExpectedOwner is { } owner)
            {
                var state = await KeyFileOwner.ReadFolderAsync(_store, request.FolderPath, cancellationToken).ConfigureAwait(false);
                var verdict = KeyFileOwner.Check(state, request.Layout, owner);
                if (verdict.Verdict == KeyFileOwnerVerdict.Mismatch || (verdict.Verdict == KeyFileOwnerVerdict.NoProof && !request.OwnerConfirmed))
                {
                    return new KeyFileWriteOutcome(false) { OwnerMismatch = verdict };
                }
            }

            await _store.CreateFolderAsync(request.FolderPath, cancellationToken).ConfigureAwait(false);
            temporaryWritten = true;
            foreach (var file in files)
            {
                await _store.DeleteAsync(file.Temporary, cancellationToken).ConfigureAwait(false);
                await _store.WriteNewAsync(file.Temporary, file.Content!, cancellationToken).ConfigureAwait(false);
            }

            foreach (var file in files)
            {
                var written = await _store.ReadAsync(file.Temporary, file.Content!.Length, cancellationToken).ConfigureAwait(false);
                if (!written.AsSpan().SequenceEqual(file.Content) || (file.IsSig && !OpensWith(written, key, password)))
                {
                    await DeleteTemporaryAsync(files).ConfigureAwait(false);
                    return Failed(KeyFileErrorKind.Io);
                }
            }

            var existing = (await _store.ListAsync(request.FolderPath, cancellationToken).ConfigureAwait(false))
                .Where(e => !e.IsFolder)
                .Select(e => e.Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            cancellationToken.ThrowIfCancellationRequested();
            return await ReplaceAsync(files, existing).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (temporaryWritten)
            {
                await DeleteTemporaryAsync(files).ConfigureAwait(false);
            }

            return Failed(KeyFileErrorKind.Cancelled);
        }
        catch (KeyFileException e)
        {
            if (temporaryWritten)
            {
                await DeleteTemporaryAsync(files).ConfigureAwait(false);
            }

            return Failed(e.Kind);
        }
    }

    /// <inheritdoc />
    public async Task<PfxContent> ReadPfxAsync(string path, KeyFilePassword password, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(password);
        var content = await _store.ReadAsync(path, KeyFilePkcs12.MaxFileSize, cancellationToken).ConfigureAwait(false);
        return await Task.Run(() => KeyFilePkcs12.Read(content, password), cancellationToken).ConfigureAwait(false);
    }

    private static List<PlannedFile> Plan(KeyFileWriteRequest request)
    {
        var files = new List<PlannedFile>();
        if (request.Pfx is not null)
        {
            files.Add(PlannedFile.Of(request, request.Layout.PfxFileName, isSig: false));
        }

        if (request.WriteSig)
        {
            files.Add(PlannedFile.Of(request, request.Layout.SigFileName, isSig: true));
        }

        return files;
    }

    private static void Seal(KeyFileWriteRequest request, List<PlannedFile> files, HeldPrivateKey key, KeyFilePassword password)
    {
        foreach (var file in files)
        {
            file.Content = file.IsSig
                ? SigContainer.Write(request.CertificateDer, key.Pkcs8, password, request.SigForcePasswordChange)
                : KeyFilePkcs12.Build(request.CertificateDer, request.Chain, key, password, Pkcs12Parameters.For(request.Pfx!.Value), request.FriendlyName);
        }
    }

    private static bool OpensWith(byte[] sig, HeldPrivateKey key, KeyFilePassword password)
    {
        using var decrypted = SigContainer.Decrypt(sig, password);
        return decrypted is not null && CryptographicOperations.FixedTimeEquals(decrypted.Span, key.Pkcs8);
    }

    /// <summary>The earlier files renamed, the new ones moved into place; on a failure every move undone in reverse order.</summary>
    private async Task<KeyFileWriteOutcome> ReplaceAsync(List<PlannedFile> files, HashSet<string> existing)
    {
        var done = new List<(string From, string To)>();
        var backups = new List<string>();
        try
        {
            foreach (var file in files.Where(f => existing.Contains(f.Name)))
            {
                await _store.MoveAsync(file.Final, file.Backup, CancellationToken.None).ConfigureAwait(false);
                done.Add((file.Final, file.Backup));
                backups.Add(file.Backup);
            }

            foreach (var file in files)
            {
                await _store.MoveAsync(file.Temporary, file.Final, CancellationToken.None).ConfigureAwait(false);
                done.Add((file.Temporary, file.Final));
            }

            return new KeyFileWriteOutcome(true) { WrittenFiles = [.. files.Select(f => f.Final)], BackupFiles = backups };
        }
        catch (KeyFileException e)
        {
            for (var i = done.Count - 1; i >= 0; i--)
            {
                await TryAsync(() => _store.MoveAsync(done[i].To, done[i].From, CancellationToken.None)).ConfigureAwait(false);
            }

            await DeleteTemporaryAsync(files).ConfigureAwait(false);
            return Failed(e.Kind);
        }
    }

    private async Task DeleteTemporaryAsync(List<PlannedFile> files)
    {
        foreach (var file in files)
        {
            await TryAsync(() => _store.DeleteAsync(file.Temporary, CancellationToken.None)).ConfigureAwait(false);
        }
    }

    private static async Task TryAsync(Func<Task> action)
    {
        try
        {
            await action().ConfigureAwait(false);
        }
        catch (KeyFileException)
        {
            // Best effort while undoing a failed write; the outcome already reports the first failure.
        }
    }

    private static KeyFileWriteOutcome Failed(KeyFileErrorKind kind) => new(false) { Error = kind };

    /// <summary>One file of a write: its final, temporary and backup paths and the sealed (encrypted) content.</summary>
    private sealed class PlannedFile
    {
        public required string Name { get; init; }

        public required string Final { get; init; }

        public required string Temporary { get; init; }

        public required string Backup { get; init; }

        public required bool IsSig { get; init; }

        public byte[]? Content { get; set; }

        public static PlannedFile Of(KeyFileWriteRequest request, string name, bool isSig) => new()
        {
            Name = name,
            Final = Path.Combine(request.FolderPath, name),
            Temporary = Path.Combine(request.FolderPath, KeyFileNames.TemporaryFileName(name)),
            Backup = Path.Combine(request.FolderPath, KeyFileNames.BackupFileName(name, request.BackupTime)),
            IsSig = isSig,
        };

        /// <summary>The kind only.</summary>
        public override string ToString() => IsSig ? "PlannedFile(.sig)" : "PlannedFile(.pfx)";
    }
}
