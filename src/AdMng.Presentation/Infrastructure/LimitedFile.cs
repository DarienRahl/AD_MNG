namespace AdMng.Presentation.Infrastructure;

/// <summary>Reads a file that the operator chose into memory, up to a limit.</summary>
public static class LimitedFile
{
    /// <summary>
    /// The content of the file, or null when it is longer than <paramref name="maxBytes"/> (a file that grows while it is
    /// read is cut off there, not read on).
    /// </summary>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">No access to the file.</exception>
    public static async Task<byte[]?> ReadAsync(string path, int maxBytes, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        if (file.CanSeek && file.Length > maxBytes)
        {
            return null;
        }

        using var content = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await file.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (content.Length + read > maxBytes)
            {
                return null;
            }

            content.Write(buffer, 0, read);
        }

        return content.ToArray();
    }
}
