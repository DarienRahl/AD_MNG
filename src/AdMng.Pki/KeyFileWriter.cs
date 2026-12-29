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
        var files = Plan(request, key, password);
        var problem = KeyFileReplacement.CheckPaths([.. files.Select(f => f.File)]);
        if (problem != KeyFilePathProblem.None)
        {
            return KeyFileReplacement.Failed(problem == KeyFilePathProblem.TooLong ? KeyFileErrorKind.PathTooLong : KeyFileErrorKind.InvalidName);
        }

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
        }
        catch (OperationCanceledException)
        {
            return KeyFileReplacement.Failed(KeyFileErrorKind.Cancelled);
        }
        catch (KeyFileException e)
        {
            return KeyFileReplacement.Failed(e.Kind);
        }

        return await KeyFileReplacement.WriteAsync(_store, request.FolderPath, [.. files.Select(f => f.File)], cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<PfxContent> ReadPfxAsync(string path, KeyFilePassword password, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(password);
        var content = await _store.ReadAsync(path, KeyFilePkcs12.MaxFileSize, cancellationToken).ConfigureAwait(false);
        return await Task.Run(() => KeyFilePkcs12.Read(content, password), cancellationToken).ConfigureAwait(false);
    }

    private static List<(ReplacedFile File, bool IsSig)> Plan(KeyFileWriteRequest request, HeldPrivateKey key, KeyFilePassword password)
    {
        var files = new List<(ReplacedFile, bool)>();
        if (request.Pfx is not null)
        {
            files.Add((ReplacedFile.Of(request.FolderPath, request.Layout.PfxFileName, request.BackupTime), false));
        }

        if (request.WriteSig)
        {
            files.Add((ReplacedFile.Of(request.FolderPath, request.Layout.SigFileName, request.BackupTime, sig => OpensWith(sig, key, password)), true));
        }

        return files;
    }

    private static void Seal(KeyFileWriteRequest request, List<(ReplacedFile File, bool IsSig)> files, HeldPrivateKey key, KeyFilePassword password)
    {
        foreach (var (file, isSig) in files)
        {
            file.Content = isSig
                ? SigContainer.Write(request.CertificateDer, key.Pkcs8, password, request.SigForcePasswordChange)
                : KeyFilePkcs12.Build(request.CertificateDer, request.Chain, key, password, Pkcs12Parameters.For(request.Pfx!.Value), request.FriendlyName);
        }
    }

    private static bool OpensWith(byte[] sig, HeldPrivateKey key, KeyFilePassword password)
    {
        using var decrypted = SigContainer.Decrypt(sig, password);
        return decrypted is not null && CryptographicOperations.FixedTimeEquals(decrypted.Span, key.Pkcs8);
    }
}
