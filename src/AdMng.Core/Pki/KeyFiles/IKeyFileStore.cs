using System.Globalization;

namespace AdMng.Core.Pki.KeyFiles;

/// <summary>Why a key-file operation failed (docs/dev/p-certificate-services.md 3.3: a locked file is a row error with <i>Ponów</i>).</summary>
public enum KeyFileErrorKind
{
    NotFound,
    AlreadyExists,
    AccessDenied,

    /// <summary>The file is open in another program (a sharing violation).</summary>
    Locked,

    PathTooLong,
    InvalidName,

    /// <summary>A file larger than the reader's cap (<see cref="SigContainer.MaxFileSize"/>, a <c>.pfx</c> cap).</summary>
    TooLarge,

    /// <summary>The disk or the share failed (full, disconnected, another I/O error).</summary>
    Io,

    Cancelled,
}

/// <summary>
/// A failed key-file operation. The message is a fixed English text of the kind – never a path, a file name or content
/// (diagnostic logs stay value-free, rule 1).
/// </summary>
public sealed class KeyFileException : IOException
{
    public KeyFileException(KeyFileErrorKind kind, Exception? innerException = null)
        : base(DefaultMessage(kind), innerException)
    {
        Kind = kind;
    }

    public KeyFileException()
        : this(KeyFileErrorKind.Io)
    {
    }

    public KeyFileException(string message)
        : base(message)
    {
        Kind = KeyFileErrorKind.Io;
    }

    public KeyFileException(string message, Exception innerException)
        : base(message, innerException)
    {
        Kind = KeyFileErrorKind.Io;
    }

    public KeyFileErrorKind Kind { get; }

    private static string DefaultMessage(KeyFileErrorKind kind) => kind switch
    {
        KeyFileErrorKind.NotFound => "The key file or folder does not exist.",
        KeyFileErrorKind.AlreadyExists => "The key file already exists.",
        KeyFileErrorKind.AccessDenied => "Access to the key file or folder was denied.",
        KeyFileErrorKind.Locked => "The key file is open in another program.",
        KeyFileErrorKind.PathTooLong => "The path of the key file is too long.",
        KeyFileErrorKind.InvalidName => "The name of the key file or folder is not valid.",
        KeyFileErrorKind.TooLarge => "The file is too large to be a key file.",
        KeyFileErrorKind.Cancelled => "The key file operation was cancelled.",
        _ => "The key file could not be read or written.",
    };
}

/// <summary>One file or folder of the root folder (3.6). <see cref="ToString"/> prints no path or name.</summary>
/// <param name="Path">The full path.</param>
/// <param name="Name">The file or folder name.</param>
/// <param name="Length">The size in bytes (0 for a folder).</param>
/// <param name="LastWriteTime">The last write time.</param>
/// <param name="IsFolder">A folder.</param>
public sealed record KeyFileEntry(string Path, string Name, long Length, DateTimeOffset LastWriteTime, bool IsFolder)
{
    /// <summary>
    /// A symbolic link or a junction (a reparse point with a link target – not, for example, a cloud-file placeholder). The scan
    /// of <i>W folderze</i> never descends into a linked folder, so a link back to the root cannot repeat its folders.
    /// </summary>
    public bool IsLink { get; init; }

    /// <summary>The kind and size only.</summary>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{nameof(KeyFileEntry)}({(IsFolder ? "folder" : "file")}, {Length} B)");
}

/// <summary>
/// The file system of the key files (docs/dev/p-certificate-services.md 3.3, 3.6; rule 1): the root folder the operator chose –
/// a local folder or a UNC share – read live and written only by an issuance step or <i>Utwórz .sig z pliku .pfx…</i>. The
/// App's implementation is <c>LocalKeyFileStore</c> (<c>AdMng.Pki</c>, System.IO, no elevation, nothing deleted at reboot);
/// tests use <c>FakeKeyFileStore</c>. Paths are combined with <see cref="System.IO.Path.Combine(string, string)"/>. Failures
/// throw <see cref="KeyFileException"/>; every call is cancellable.
/// </summary>
public interface IKeyFileStore
{
    /// <summary>Whether the folder exists.</summary>
    Task<bool> FolderExistsAsync(string folder, CancellationToken cancellationToken);

    /// <summary>
    /// The direct children of a folder (files and folders – hidden and system ones too, links marked
    /// <see cref="KeyFileEntry.IsLink"/>); <see cref="KeyFileErrorKind.NotFound"/> when it does not exist.
    /// </summary>
    Task<IReadOnlyList<KeyFileEntry>> ListAsync(string folder, CancellationToken cancellationToken);

    /// <summary>
    /// The files below <paramref name="root"/> (recursively when asked – never into a linked folder), hidden and system ones
    /// too, streamed as they are found.
    /// </summary>
    IAsyncEnumerable<KeyFileEntry> EnumerateFilesAsync(string root, bool recursive, CancellationToken cancellationToken);

    /// <summary>A file's content; <see cref="KeyFileErrorKind.TooLarge"/> above <paramref name="maxBytes"/>.</summary>
    Task<byte[]> ReadAsync(string path, int maxBytes, CancellationToken cancellationToken);

    /// <summary>Creates a folder and its missing parents (an existing folder is no error).</summary>
    Task CreateFolderAsync(string folder, CancellationToken cancellationToken);

    /// <summary>Writes a new file (it must not exist: <see cref="KeyFileErrorKind.AlreadyExists"/>), flushed to the disk or share.</summary>
    Task WriteNewAsync(string path, byte[] content, CancellationToken cancellationToken);

    /// <summary>Renames or moves a file within its folder; the destination must not exist.</summary>
    Task MoveAsync(string source, string destination, CancellationToken cancellationToken);

    /// <summary>Deletes a file (a missing file is no error) – only the temporary files of a failed write.</summary>
    Task DeleteAsync(string path, CancellationToken cancellationToken);
}
