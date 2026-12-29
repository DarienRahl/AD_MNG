using System.Runtime.CompilerServices;
using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Testing.Pki;

/// <summary>
/// An in-memory <see cref="IKeyFileStore"/> (docs/dev/p-certificate-services.md 3.3, 3.6) with Windows semantics: paths are
/// compared ordinal and case-insensitively, a new file needs its folder, a write and a move never replace an existing file.
/// Files can be locked (a sharing violation) and the next write can fail; folders can be marked as links; every change is
/// recorded in order (to see temp → <c>.bak</c> → move), and so is every listing. Paths are combined with <see cref="Path.Combine(string, string)"/> by the code under test. Thread-safe.
/// </summary>
public sealed class FakeKeyFileStore : IKeyFileStore
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, (byte[] Content, DateTimeOffset Written)> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _folders = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _operations = [];
    private readonly List<string> _listed = [];

    /// <param name="time">The clock of the write times (default: a manual clock at <see cref="PkiSamples.Now"/>).</param>
    public FakeKeyFileStore(TimeProvider? time = null) => Time = time ?? new ManualTimeProvider(PkiSamples.Now);

    public TimeProvider Time { get; }

    /// <summary>Files whose reads, writes, moves and deletes fail with <see cref="KeyFileErrorKind.Locked"/>.</summary>
    public HashSet<string> LockedFiles { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Folders whose listing fails with <see cref="KeyFileErrorKind.AccessDenied"/> (a share or folder the operator may not read).</summary>
    public HashSet<string> UnreadableFolders { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Folders listed as links (<see cref="KeyFileEntry.IsLink"/>: a symbolic link or a junction); their content is still listed
    /// when asked for directly, as through a real link.
    /// </summary>
    public HashSet<string> LinkedFolders { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The folders listed so far, in order (<see cref="ListAsync"/>).</summary>
    public IReadOnlyList<string> ListedFolders
    {
        get
        {
            lock (_gate)
            {
                return [.. _listed];
            }
        }
    }

    /// <summary>The next <see cref="WriteNewAsync"/> or <see cref="MoveAsync"/> fails with this kind.</summary>
    public KeyFileErrorKind? FailNextChange { get; set; }

    /// <summary>
    /// A failure chosen by the operation about to happen (<c>Write &lt;path&gt;</c>, <c>Move &lt;from&gt; -&gt; &lt;to&gt;</c>,
    /// <c>Delete &lt;path&gt;</c>): a kind fails it, null lets it run – to fail one step of a write in the middle.
    /// </summary>
    public Func<string, KeyFileErrorKind?>? FailChange { get; set; }

    /// <summary>The changes in order: <c>Write &lt;path&gt;</c>, <c>Move &lt;from&gt; -&gt; &lt;to&gt;</c>, <c>Delete &lt;path&gt;</c>, <c>Folder &lt;path&gt;</c>.</summary>
    public IReadOnlyList<string> Operations
    {
        get
        {
            lock (_gate)
            {
                return [.. _operations];
            }
        }
    }

    /// <summary>Every file path.</summary>
    public IReadOnlyList<string> Files
    {
        get
        {
            lock (_gate)
            {
                return [.. _files.Keys.Order(StringComparer.OrdinalIgnoreCase)];
            }
        }
    }

    /// <summary>Adds a file (and its folders) as if it were there before the test.</summary>
    public void AddFile(string path, byte[] content, DateTimeOffset? written = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        lock (_gate)
        {
            AddFolderLocked(Parent(path));
            _files[Normalize(path)] = (content, written ?? Time.GetUtcNow());
        }
    }

    /// <summary>Adds a folder (and its parents).</summary>
    public void AddFolder(string folder)
    {
        lock (_gate)
        {
            AddFolderLocked(Normalize(folder));
        }
    }

    /// <summary>A file's content, or null.</summary>
    public byte[]? Content(string path)
    {
        lock (_gate)
        {
            return _files.TryGetValue(Normalize(path), out var file) ? file.Content : null;
        }
    }

    public Task<bool> FolderExistsAsync(string folder, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return Task.FromResult(_folders.Contains(Normalize(folder)));
        }
    }

    public Task<IReadOnlyList<KeyFileEntry>> ListAsync(string folder, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var normalized = Normalize(folder);
        lock (_gate)
        {
            if (!_folders.Contains(normalized))
            {
                throw new KeyFileException(KeyFileErrorKind.NotFound);
            }

            if (UnreadableFolders.Contains(normalized))
            {
                throw new KeyFileException(KeyFileErrorKind.AccessDenied);
            }

            _listed.Add(normalized);
            IReadOnlyList<KeyFileEntry> entries =
            [
                .. _folders.Where(f => string.Equals(Parent(f), normalized, StringComparison.OrdinalIgnoreCase))
                    .Select(f => new KeyFileEntry(f, Path.GetFileName(f), 0, Time.GetUtcNow(), IsFolder: true) { IsLink = LinkedFolders.Contains(f) }),
                .. _files.Where(f => string.Equals(Parent(f.Key), normalized, StringComparison.OrdinalIgnoreCase))
                    .Select(f => new KeyFileEntry(f.Key, Path.GetFileName(f.Key), f.Value.Content.Length, f.Value.Written, IsFolder: false)),
            ];
            return Task.FromResult(entries);
        }
    }

    public async IAsyncEnumerable<KeyFileEntry> EnumerateFilesAsync(string root, bool recursive, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var normalized = Normalize(root);
        List<KeyFileEntry> entries;
        lock (_gate)
        {
            if (!_folders.Contains(normalized))
            {
                throw new KeyFileException(KeyFileErrorKind.NotFound);
            }

            // Recursively never through a linked folder below the root (as the real store).
            var links = LinkedFolders.Select(Normalize)
                .Where(l => l.StartsWith(normalized + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                .ToList();
            entries = [.. _files
                .Where(f => recursive
                    ? f.Key.StartsWith(normalized + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                        && !links.Any(l => f.Key.StartsWith(l + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    : string.Equals(Parent(f.Key), normalized, StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f.Key, StringComparer.OrdinalIgnoreCase)
                .Select(f => new KeyFileEntry(f.Key, Path.GetFileName(f.Key), f.Value.Content.Length, f.Value.Written, IsFolder: false))];
        }

        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return entry;
        }
    }

    public Task<byte[]> ReadAsync(string path, int maxBytes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var normalized = Normalize(path);
        lock (_gate)
        {
            ThrowIfLocked(normalized);
            if (!_files.TryGetValue(normalized, out var file))
            {
                throw new KeyFileException(KeyFileErrorKind.NotFound);
            }

            return file.Content.Length > maxBytes ? throw new KeyFileException(KeyFileErrorKind.TooLarge) : Task.FromResult<byte[]>([.. file.Content]);
        }
    }

    public Task CreateFolderAsync(string folder, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            _operations.Add("Folder " + Normalize(folder));
            AddFolderLocked(Normalize(folder));
        }

        return Task.CompletedTask;
    }

    public Task WriteNewAsync(string path, byte[] content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        cancellationToken.ThrowIfCancellationRequested();
        var normalized = Normalize(path);
        lock (_gate)
        {
            ThrowIfFailing();
            ThrowIfChosen("Write " + normalized);
            if (!_folders.Contains(Parent(normalized)))
            {
                throw new KeyFileException(KeyFileErrorKind.NotFound);
            }

            if (_files.ContainsKey(normalized))
            {
                throw new KeyFileException(KeyFileErrorKind.AlreadyExists);
            }

            _operations.Add("Write " + normalized);
            _files[normalized] = ([.. content], Time.GetUtcNow());
        }

        return Task.CompletedTask;
    }

    public Task MoveAsync(string source, string destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var from = Normalize(source);
        var to = Normalize(destination);
        lock (_gate)
        {
            ThrowIfFailing();
            ThrowIfChosen("Move " + from + " -> " + to);
            ThrowIfLocked(from);
            if (!_files.Remove(from, out var file))
            {
                throw new KeyFileException(KeyFileErrorKind.NotFound);
            }

            if (_files.ContainsKey(to))
            {
                _files[from] = file;
                throw new KeyFileException(KeyFileErrorKind.AlreadyExists);
            }

            _operations.Add("Move " + from + " -> " + to);
            _files[to] = file;
        }

        return Task.CompletedTask;
    }

    public Task DeleteAsync(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var normalized = Normalize(path);
        lock (_gate)
        {
            ThrowIfLocked(normalized);
            if (_files.ContainsKey(normalized))
            {
                ThrowIfChosen("Delete " + normalized);
            }

            if (_files.Remove(normalized))
            {
                _operations.Add("Delete " + normalized);
            }
        }

        return Task.CompletedTask;
    }

    private void ThrowIfFailing()
    {
        if (FailNextChange is { } kind)
        {
            FailNextChange = null;
            throw new KeyFileException(kind);
        }
    }

    private void ThrowIfChosen(string operation)
    {
        if (FailChange?.Invoke(operation) is { } kind)
        {
            throw new KeyFileException(kind);
        }
    }

    private void ThrowIfLocked(string path)
    {
        if (LockedFiles.Contains(path))
        {
            throw new KeyFileException(KeyFileErrorKind.Locked);
        }
    }

    private void AddFolderLocked(string folder)
    {
        for (var current = folder; !string.IsNullOrEmpty(current); current = Parent(current))
        {
            if (!_folders.Add(current))
            {
                break;
            }
        }
    }

    private static string Normalize(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return trimmed.Length == 0 ? path : trimmed;
    }

    private static string Parent(string path) => Path.GetDirectoryName(path) ?? string.Empty;

    public override string ToString() => $"{nameof(FakeKeyFileStore)}({Files.Count} files)";
}
