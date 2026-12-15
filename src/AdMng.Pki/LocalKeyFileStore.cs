using System.IO.Enumeration;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Pki;

/// <summary>
/// <see cref="IKeyFileStore"/> over System.IO (docs/dev/p-certificate-services.md 3.3, 3.6): the root folder the operator chose,
/// local or a UNC share – nothing needs elevation, nothing is deleted at reboot, no permission is set (the preparation guide's
/// share permissions protect the folder). I/O errors become <see cref="KeyFileException"/> (a sharing violation is
/// <see cref="KeyFileErrorKind.Locked"/>); messages never carry a path.
/// </summary>
/// <remarks>
/// Every blocking call runs on the thread pool (a share may answer slowly, rule 6); cancellation throws
/// <see cref="OperationCanceledException"/>. The original exception is not attached to the <see cref="KeyFileException"/>: its
/// message names the path, and the store's errors must stay value-free wherever they are logged. Hidden and system files are
/// listed and enumerated like any other (the default <see cref="EnumerationOptions"/> skip them – a hidden <c>&lt;base&gt;.sig</c>
/// must still prove the folder's owner and be renamed to <c>.bak</c>); a symbolic link or a junction is marked
/// <see cref="KeyFileEntry.IsLink"/>, and the recursive enumeration never descends into a linked folder.
/// </remarks>
public sealed class LocalKeyFileStore : IKeyFileStore
{
    /// <summary>How many entries the streamed enumeration buffers ahead of its reader.</summary>
    private const int EnumerationBuffer = 256;

    // Win32 errors of a file open in another program.
    private const int ErrorSharingViolation = 32;
    private const int ErrorLockViolation = 33;

    // Win32 errors of an existing destination.
    private const int ErrorFileExists = 80;
    private const int ErrorAlreadyExists = 183;

    /// <inheritdoc />
    public Task<bool> FolderExistsAsync(string folder, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        return Run(() => Directory.Exists(folder), cancellationToken);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<KeyFileEntry>> ListAsync(string folder, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        return Run<IReadOnlyList<KeyFileEntry>>(() =>
        {
            var directory = new DirectoryInfo(folder);
            if (!directory.Exists)
            {
                throw new KeyFileException(KeyFileErrorKind.NotFound);
            }

            // A folder the operator may not list is AccessDenied, never an empty folder (the ownership check reads it). Hidden and
            // system files are listed (the default options skip them): the ownership rule, the .bak renames and the scan must see
            // every .sig of the folder.
            return [.. directory.EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = false, IgnoreInaccessible = false, AttributesToSkip = 0 })
                .Select(Entry)];
        }, cancellationToken);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<KeyFileEntry> EnumerateFilesAsync(string root, bool recursive, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var channel = Channel.CreateBounded<KeyFileEntry>(new BoundedChannelOptions(EnumerationBuffer) { SingleReader = true, SingleWriter = true });
        var producer = Task.Run(async () =>
        {
            try
            {
                var directory = new DirectoryInfo(root);
                if (!directory.Exists)
                {
                    throw new KeyFileException(KeyFileErrorKind.NotFound);
                }

                // The root must be readable (AccessDenied otherwise); sub-folders other operators' permissions close are skipped.
                using (var probe = directory.EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = 0 }).GetEnumerator())
                {
                    probe.MoveNext();
                }

                foreach (var file in Files(directory, recursive))
                {
                    stop.Token.ThrowIfCancellationRequested();
                    await channel.Writer.WriteAsync(Entry(file), stop.Token).ConfigureAwait(false);
                }

                channel.Writer.TryComplete();
            }
            catch (Exception e)
            {
                channel.Writer.TryComplete(e is OperationCanceledException or KeyFileException ? e : Translate(e));
            }
        }, CancellationToken.None);

        try
        {
            await foreach (var entry in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                yield return entry;
            }
        }
        finally
        {
            await stop.CancelAsync().ConfigureAwait(false);
            await producer.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    /// <inheritdoc />
    public async Task<byte[]> ReadAsync(string path, int maxBytes, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var options = new FileStreamOptions
            {
                Mode = FileMode.Open,
                Access = FileAccess.Read,
                Share = FileShare.ReadWrite | FileShare.Delete,
                Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
            };
            await using var stream = await Run(() => new FileStream(path, options), cancellationToken).ConfigureAwait(false);
            if (stream.Length > maxBytes)
            {
                throw new KeyFileException(KeyFileErrorKind.TooLarge);
            }

            var content = new byte[stream.Length];
            var read = 0;
            while (read < content.Length)
            {
                var count = await stream.ReadAsync(content.AsMemory(read), cancellationToken).ConfigureAwait(false);
                if (count == 0)
                {
                    break;
                }

                read += count;
            }

            // A file that grew while it was read is read again by the next scan; one that shrank is returned as read.
            return read == content.Length ? content : content[..read];
        }
        catch (Exception e) when (e is not (OperationCanceledException or KeyFileException))
        {
            throw Translate(e);
        }
    }

    /// <inheritdoc />
    public Task CreateFolderAsync(string folder, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        return Run(() => Directory.CreateDirectory(folder), cancellationToken);
    }

    /// <inheritdoc />
    public async Task WriteNewAsync(string path, byte[] content, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(content);
        cancellationToken.ThrowIfCancellationRequested();
        FileStream? stream = null;
        try
        {
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
                Options = FileOptions.Asynchronous,
                PreallocationSize = content.Length,
            };
            // Not through Run: the catch below must see the raw failure to tell an existing file apart.
            stream = await Task.Run(() => new FileStream(path, options), cancellationToken).ConfigureAwait(false);
            await stream.WriteAsync(content, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            stream.Flush(flushToDisk: true);
            await stream.DisposeAsync().ConfigureAwait(false);
            stream = null;
        }
        catch (Exception e) when (e is not KeyFileException)
        {
            if (stream is not null)
            {
                // Our own new file, half written: remove it so that a retry can create it again.
                await stream.DisposeAsync().ConfigureAwait(false);
                TryDelete(path);
            }

            if (e is OperationCanceledException)
            {
                throw;
            }

            throw IsExisting(e, path) ? new KeyFileException(KeyFileErrorKind.AlreadyExists) : Translate(e);
        }
    }

    /// <inheritdoc />
    public Task MoveAsync(string source, string destination, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(source);
        ArgumentException.ThrowIfNullOrEmpty(destination);
        return Run(() =>
        {
            if (Path.Exists(destination))
            {
                throw new KeyFileException(KeyFileErrorKind.AlreadyExists);
            }

            try
            {
                File.Move(source, destination, overwrite: false);
            }
            catch (Exception e) when (e is not KeyFileException && File.Exists(source) && IsExisting(e, destination))
            {
                throw new KeyFileException(KeyFileErrorKind.AlreadyExists);
            }
        }, cancellationToken);
    }

    /// <inheritdoc />
    public Task DeleteAsync(string path, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return Run(() =>
        {
            try
            {
                File.Delete(path);
            }
            catch (DirectoryNotFoundException)
            {
                // A missing file is no error, nor is a missing folder.
            }
        }, cancellationToken);
    }

    /// <summary>The kind of an I/O failure (never its message, which names the path).</summary>
    internal static KeyFileException Translate(Exception exception) => new(exception switch
    {
        KeyFileException known => known.Kind,
        FileNotFoundException or DirectoryNotFoundException => KeyFileErrorKind.NotFound,
        UnauthorizedAccessException => KeyFileErrorKind.AccessDenied,
        PathTooLongException => KeyFileErrorKind.PathTooLong,
        ArgumentException or NotSupportedException => KeyFileErrorKind.InvalidName,
        IOException io when Win32Error(io) is ErrorSharingViolation or ErrorLockViolation => KeyFileErrorKind.Locked,
        IOException io when Win32Error(io) is ErrorFileExists or ErrorAlreadyExists => KeyFileErrorKind.AlreadyExists,
        _ => KeyFileErrorKind.Io,
    });

    /// <summary>The Win32 error of an I/O failure on Windows (HRESULT <c>0x8007xxxx</c>); -1 elsewhere (Unix carries errno).</summary>
    private static int Win32Error(IOException exception) =>
        OperatingSystem.IsWindows() && (exception.HResult & 0xFFFF0000) == 0x80070000 ? exception.HResult & 0xFFFF : -1;

    /// <summary>A failure because <paramref name="path"/> exists (the Win32 error, or – on Unix – a plain I/O error and the path is there).</summary>
    private static bool IsExisting(Exception exception, string path) =>
        exception is IOException io
        && (Win32Error(io) is ErrorFileExists or ErrorAlreadyExists || (exception.GetType() == typeof(IOException) && Path.Exists(path)));

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Best effort: the caller reports the write's own failure.
        }
    }

    /// <summary>
    /// The files below <paramref name="directory"/>, hidden and system ones included; recursively without descending into a linked
    /// folder (a symbolic link or a junction back to the root would repeat the tree until the path is too long).
    /// </summary>
    private static FileSystemEnumerable<FileSystemInfo> Files(DirectoryInfo directory, bool recursive) =>
        new(directory.FullName, static (ref FileSystemEntry entry) => entry.ToFileSystemInfo(), new EnumerationOptions
        {
            RecurseSubdirectories = recursive,
            IgnoreInaccessible = true,
            AttributesToSkip = 0,
        })
        {
            ShouldIncludePredicate = static (ref FileSystemEntry entry) => !entry.IsDirectory,
            ShouldRecursePredicate = static (ref FileSystemEntry entry) =>
                (entry.Attributes & FileAttributes.ReparsePoint) == 0 || !IsLink(entry.ToFileSystemInfo()),
        };

    /// <summary>
    /// A symbolic link or a junction: a reparse point with a link target (a cloud-file placeholder has none). A reparse point
    /// whose target cannot be read counts as a link (the scan does not descend into it).
    /// </summary>
    private static bool IsLink(FileSystemInfo info)
    {
        if ((info.Attributes & FileAttributes.ReparsePoint) == 0)
        {
            return false;
        }

        try
        {
            return info.LinkTarget is not null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static KeyFileEntry Entry(FileSystemInfo info) => new(
        info.FullName,
        info.Name,
        info is FileInfo file ? file.Length : 0,
        new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero),
        info is DirectoryInfo)
    {
        IsLink = IsLink(info),
    };

    private static Task Run(Action action, CancellationToken cancellationToken) =>
        Run<object?>(() =>
        {
            action();
            return null;
        }, cancellationToken);

    private static async Task<T> Run<T>(Func<T> function, CancellationToken cancellationToken)
    {
        try
        {
            return await Task.Run(function, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not (OperationCanceledException or KeyFileException))
        {
            throw Translate(e);
        }
    }
}
