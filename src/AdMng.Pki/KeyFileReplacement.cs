using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Pki;

/// <summary>
/// The write order of key files (docs/dev/p-certificate-services.md 3.3, <i>Files</i>), shared by <see cref="KeyFileWriter"/>
/// and <see cref="ServerCertificateIssuer"/>: the folder created; every new file written to a temporary name and read back
/// (the content is already sealed: encrypted); then – no longer cancellable – the earlier files renamed to their
/// <c>.bak_&lt;time&gt;</c> names and the new ones moved into place. A failure in that last part moves back what was moved, in
/// reverse order; a failure or cancellation before it deletes the temporary files. Never throws for a file error.
/// </summary>
internal static class KeyFileReplacement
{
    /// <summary>The first path problem of a name any of the files may create (final, temporary, backup).</summary>
    public static KeyFilePathProblem CheckPaths(IReadOnlyList<ReplacedFile> files) => files
        .SelectMany(f => new[] { f.Final, f.Temporary, f.Backup })
        .Select(KeyFileNames.CheckPath)
        .FirstOrDefault(p => p != KeyFilePathProblem.None);

    public static async Task<KeyFileWriteOutcome> WriteAsync(
        IKeyFileStore store, string folder, IReadOnlyList<ReplacedFile> files, CancellationToken cancellationToken)
    {
        var temporaryWritten = false;
        try
        {
            await store.CreateFolderAsync(folder, cancellationToken).ConfigureAwait(false);
            temporaryWritten = true;
            foreach (var file in files)
            {
                await store.DeleteAsync(file.Temporary, cancellationToken).ConfigureAwait(false);
                await store.WriteNewAsync(file.Temporary, file.Content!, cancellationToken).ConfigureAwait(false);
            }

            foreach (var file in files)
            {
                var written = await store.ReadAsync(file.Temporary, file.Content!.Length, cancellationToken).ConfigureAwait(false);
                if (!written.AsSpan().SequenceEqual(file.Content) || file.Verify?.Invoke(written) == false)
                {
                    await DeleteTemporaryAsync(store, files).ConfigureAwait(false);
                    return Failed(KeyFileErrorKind.Io);
                }
            }

            var existing = (await store.ListAsync(folder, cancellationToken).ConfigureAwait(false))
                .Where(e => !e.IsFolder)
                .Select(e => e.Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            cancellationToken.ThrowIfCancellationRequested();
            return await ReplaceAsync(store, files, existing).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (temporaryWritten)
            {
                await DeleteTemporaryAsync(store, files).ConfigureAwait(false);
            }

            return Failed(KeyFileErrorKind.Cancelled);
        }
        catch (KeyFileException e)
        {
            if (temporaryWritten)
            {
                await DeleteTemporaryAsync(store, files).ConfigureAwait(false);
            }

            return Failed(e.Kind);
        }
    }

    public static KeyFileWriteOutcome Failed(KeyFileErrorKind kind) => new(false) { Error = kind };

    /// <summary>The earlier files renamed, the new ones moved into place; on a failure every move undone in reverse order.</summary>
    private static async Task<KeyFileWriteOutcome> ReplaceAsync(IKeyFileStore store, IReadOnlyList<ReplacedFile> files, HashSet<string> existing)
    {
        var done = new List<(string From, string To)>();
        var backups = new List<string>();
        try
        {
            foreach (var file in files.Where(f => existing.Contains(f.Name)))
            {
                await store.MoveAsync(file.Final, file.Backup, CancellationToken.None).ConfigureAwait(false);
                done.Add((file.Final, file.Backup));
                backups.Add(file.Backup);
            }

            foreach (var file in files)
            {
                await store.MoveAsync(file.Temporary, file.Final, CancellationToken.None).ConfigureAwait(false);
                done.Add((file.Temporary, file.Final));
            }

            return new KeyFileWriteOutcome(true) { WrittenFiles = [.. files.Select(f => f.Final)], BackupFiles = backups };
        }
        catch (KeyFileException e)
        {
            for (var i = done.Count - 1; i >= 0; i--)
            {
                await TryAsync(() => store.MoveAsync(done[i].To, done[i].From, CancellationToken.None)).ConfigureAwait(false);
            }

            await DeleteTemporaryAsync(store, files).ConfigureAwait(false);
            return Failed(e.Kind);
        }
    }

    private static async Task DeleteTemporaryAsync(IKeyFileStore store, IReadOnlyList<ReplacedFile> files)
    {
        foreach (var file in files)
        {
            await TryAsync(() => store.DeleteAsync(file.Temporary, CancellationToken.None)).ConfigureAwait(false);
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
}

/// <summary>One file of a write: its final, temporary and backup paths and the sealed (encrypted) content.</summary>
internal sealed class ReplacedFile
{
    public required string Name { get; init; }

    public required string Final { get; init; }

    public required string Temporary { get; init; }

    public required string Backup { get; init; }

    public byte[]? Content { get; set; }

    /// <summary>A further check of the temporary file read back (the content already compared); false fails the write.</summary>
    public Func<byte[], bool>? Verify { get; init; }

    public static ReplacedFile Of(string folder, string name, DateTimeOffset backupTime, Func<byte[], bool>? verify = null) => new()
    {
        Name = name,
        Final = Path.Combine(folder, name),
        Temporary = Path.Combine(folder, KeyFileNames.TemporaryFileName(name)),
        Backup = Path.Combine(folder, KeyFileNames.BackupFileName(name, backupTime)),
        Verify = verify,
    };

    /// <summary>The kind only (never a path).</summary>
    public override string ToString() => nameof(ReplacedFile);
}
