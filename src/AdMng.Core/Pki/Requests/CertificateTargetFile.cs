using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Core.Pki.Requests;

/// <summary>
/// The checks of a file the operator chose to be written (docs/dev/p2b-certificate-issuance.md 5, <i>Before the CA call</i>):
/// every name the write may create is usable, and the folder takes a file.
/// </summary>
public static class CertificateTargetFile
{
    /// <summary>A full path (not relative to a current folder or drive) that names a file.</summary>
    public static bool IsFullFilePath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Path.IsPathFullyQualified(path) && Path.GetFileName(path).Length > 0;
    }

    /// <summary>
    /// The path problem of the file, its temporary name and its <c>.bak</c> name (at <paramref name="time"/>); a relative path
    /// or one without a file name is <see cref="KeyFilePathProblem.InvalidCharacters"/>.
    /// </summary>
    public static KeyFilePathProblem CheckPath(string? path, DateTimeOffset time)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return KeyFilePathProblem.Empty;
        }

        var name = Path.GetFileName(path);
        var folder = Path.GetDirectoryName(path);
        if (!IsFullFilePath(path) || string.IsNullOrEmpty(folder))
        {
            return KeyFilePathProblem.InvalidCharacters;
        }

        return new[] { name, KeyFileNames.TemporaryFileName(name), KeyFileNames.BackupFileName(name, time) }
            .Select(n => KeyFileNames.CheckPath(Path.Combine(folder, n)))
            .FirstOrDefault(p => p != KeyFilePathProblem.None);
    }

    /// <summary>
    /// Creates and deletes the temporary file of <paramref name="path"/> in its folder: null when the folder takes a file,
    /// else why not. Nothing else is written.
    /// </summary>
    public static async Task<KeyFileErrorKind?> ProbeAsync(IKeyFileStore files, string path, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentException.ThrowIfNullOrEmpty(path);
        var temporary = Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, KeyFileNames.TemporaryFileName(Path.GetFileName(path)));
        try
        {
            await files.DeleteAsync(temporary, cancellationToken).ConfigureAwait(false);
            await files.WriteNewAsync(temporary, [0], cancellationToken).ConfigureAwait(false);
            await files.DeleteAsync(temporary, CancellationToken.None).ConfigureAwait(false);
            return null;
        }
        catch (KeyFileException e)
        {
            return e.Kind;
        }
    }
}
