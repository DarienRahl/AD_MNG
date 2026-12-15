using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Pki;

/// <summary>
/// <see cref="IKeyFileStore"/> over System.IO (docs/dev/p-certificate-services.md 3.3, 3.6): the root folder the operator chose,
/// local or a UNC share – nothing needs elevation, nothing is deleted at reboot, no permission is set (the preparation guide's
/// share permissions protect the folder). I/O errors become <see cref="KeyFileException"/> (a sharing violation is
/// <see cref="KeyFileErrorKind.Locked"/>); messages never carry a path.
/// </summary>
public sealed class LocalKeyFileStore : IKeyFileStore
{
    /// <inheritdoc />
    public Task<bool> FolderExistsAsync(string folder, CancellationToken cancellationToken) =>
        throw new NotImplementedException("P2a A: LocalKeyFileStore.FolderExistsAsync (3.3).");

    /// <inheritdoc />
    public Task<IReadOnlyList<KeyFileEntry>> ListAsync(string folder, CancellationToken cancellationToken) =>
        throw new NotImplementedException("P2a A: LocalKeyFileStore.ListAsync (3.3).");

    /// <inheritdoc />
    public IAsyncEnumerable<KeyFileEntry> EnumerateFilesAsync(string root, bool recursive, CancellationToken cancellationToken) =>
        throw new NotImplementedException("P2a A: LocalKeyFileStore.EnumerateFilesAsync (3.6).");

    /// <inheritdoc />
    public Task<byte[]> ReadAsync(string path, int maxBytes, CancellationToken cancellationToken) =>
        throw new NotImplementedException("P2a A: LocalKeyFileStore.ReadAsync (3.3).");

    /// <inheritdoc />
    public Task CreateFolderAsync(string folder, CancellationToken cancellationToken) =>
        throw new NotImplementedException("P2a A: LocalKeyFileStore.CreateFolderAsync (3.3).");

    /// <inheritdoc />
    public Task WriteNewAsync(string path, byte[] content, CancellationToken cancellationToken) =>
        throw new NotImplementedException("P2a A: LocalKeyFileStore.WriteNewAsync (3.3).");

    /// <inheritdoc />
    public Task MoveAsync(string source, string destination, CancellationToken cancellationToken) =>
        throw new NotImplementedException("P2a A: LocalKeyFileStore.MoveAsync (3.3).");

    /// <inheritdoc />
    public Task DeleteAsync(string path, CancellationToken cancellationToken) =>
        throw new NotImplementedException("P2a A: LocalKeyFileStore.DeleteAsync (3.3).");
}
