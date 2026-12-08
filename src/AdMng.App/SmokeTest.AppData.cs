using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using AdMng.App.Services;
using AdMng.Core.Messaging.Images;
using AdMng.Presentation.Correspondence;
using AdMng.Presentation.Settings;
using AdMng.Presentation.UserMessages;
using Microsoft.Win32.SafeHandles;

namespace AdMng.App;

/// <summary>
/// Probe P3 of the Microsoft Store package, the AppData matrix (docs/dev/microsoft-store.md D14, F1), and P4, the temp file another
/// program must see (D15, F2). The install test runs the unpackaged program with <c>--smoke-appdata seed &lt;folder&gt;</c> - the
/// state a computer has after using the zip edition: a settings file, a journal with its key and an entry older than the retention, a
/// message image, written by the program's own classes - and then the packaged program with <c>--smoke-appdata probe &lt;folder&gt;</c>,
/// which (a) reads every seeded file, (b) loads the journal - the old entry is pruned: a temporary file moved over the existing one - and
/// appends to it in place, (c) saves the settings (temporary file + move), (d) adds an image to the existing folder, (e) makes a new
/// folder with a file in the seeded one, (f) writes the same set into a fresh folder, (g) writes settings into the package's own
/// <c>LocalState</c> by its real path (the folder of Q8's O2) and (P4) a file into <c>%TEMP%</c>. Every file is reported as one
/// <see cref="AppDataFile.Line"/> - its path, SHA-256 and the final path of its handle -, and the install test looks for each from
/// outside the package: in the real folder, in the package's private folders, in both or nowhere. The probe never touches the
/// operator's settings: every folder and file it writes is named <c>AdMng-smoke-…</c>, and the install test deletes them after it looked.
/// </summary>
internal static partial class SmokeTest
{
    /// <summary>The start of the name of every folder and file the probes write.</summary>
    public const string ProbePrefix = "AdMng-smoke-";

    /// <summary>A recent container the seed saves in the settings: the probe reads it back (a).</summary>
    internal const string SeedMarker = "OU=AdMng-smoke-seed,DC=contoso,DC=test";

    /// <summary>A recent container the probe adds when it saves the settings (c, f, g).</summary>
    internal const string ProbeMarker = "OU=AdMng-smoke-probe,DC=contoso,DC=test";

    /// <summary>The seed's journal keeps everything; the probe's retention drops the seed's old entry.</summary>
    private static readonly TimeSpan SeedRetention = TimeSpan.FromDays(3650);

    private static readonly TimeSpan ProbeRetention = TimeSpan.FromDays(30);

    private static readonly TimeSpan OldEntryAge = TimeSpan.FromDays(400);

    /// <summary>A full path whose last part is named <c>AdMng-smoke-…</c> (with something after the prefix) and holds no <c>..</c>: the
    /// only folders and files the probes write.</summary>
    internal static bool IsProbePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
        {
            return false;
        }

        var trimmed = Path.TrimEndingDirectorySeparator(path);
        var name = Path.GetFileName(trimmed);
        return string.Equals(Path.GetFullPath(trimmed), trimmed, StringComparison.OrdinalIgnoreCase)
            && name.Length > ProbePrefix.Length
            && name.StartsWith(ProbePrefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The seeded folder of the matrix and the names derived from it, so the install test knows where to look.</summary>
    /// <param name="Folder">The seeded folder, <c>…\AdMng-smoke-&lt;id&gt;</c>.</param>
    /// <param name="Id">What follows the prefix in its name.</param>
    internal sealed record ProbeNames(string Folder, string Id)
    {
        /// <exception cref="ArgumentException"><paramref name="folder"/> is no probe path (<see cref="IsProbePath"/>).</exception>
        public static ProbeNames Of(string folder)
        {
            if (!IsProbePath(folder))
            {
                throw new ArgumentException($"{folder} is no full path of a folder named {ProbePrefix}….", nameof(folder));
            }

            var full = Path.TrimEndingDirectorySeparator(folder);
            return new ProbeNames(full, Path.GetFileName(full)[ProbePrefix.Length..]);
        }

        /// <summary>(f): a folder beside the seeded one that nothing wrote before.</summary>
        public string FreshFolder => Path.Combine(Path.GetDirectoryName(Folder)!, ProbePrefix + "fresh-" + Id);

        /// <summary>P4: the temp file another program (Outlook) must be able to open.</summary>
        public string TempFile => Path.Combine(Path.GetTempPath(), ProbePrefix + "visible-" + Id + ".txt");

        /// <summary>P4: a new folder in <c>%TEMP%</c>, as Outlook's images and the template extractor get one.</summary>
        public string TempFolder => Path.Combine(Path.GetTempPath(), ProbePrefix + "visible-" + Id);

        /// <summary>P6: the file the child writes.</summary>
        public string ChildFile => Path.Combine(Path.GetTempPath(), ProbePrefix + "child-" + Id + ".txt");

        /// <summary>(g): the name of the probe's folder in the package's <c>LocalState</c> - not the seeded folder's name: the install
        /// test tells the files of two probe folders apart by their path from the <c>AdMng-smoke-…</c> folder on.</summary>
        public string PackageFolderName => ProbePrefix + "local-" + Id;

        /// <summary>P6: the file the parent writes under <paramref name="root"/> for the child to look for (<see cref="SmokeChild"/>).</summary>
        public string ParentFile(Environment.SpecialFolder root) => Path.Combine(Environment.GetFolderPath(root), Path.GetFileName(ChildFile));

        /// <summary>(g): <c>%LOCALAPPDATA%\Packages\&lt;family&gt;\LocalState\AdMng-smoke-&lt;id&gt;</c> by its real path.</summary>
        public string LocalStateFolder(string packageFamily) =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", packageFamily, "LocalState", PackageFolderName);
    }

    /// <summary>One file a probe wrote or read: <see cref="Line"/> is what the install test parses.</summary>
    /// <param name="Operation">seed, a-g, P4, P6.</param>
    /// <param name="Path">The path the program used.</param>
    /// <param name="Sha256">The SHA-256 of what the program reads there now (lower-case hex).</param>
    /// <param name="FinalPath">The final path of its handle (<c>GetFinalPathNameByHandle</c>), or "-".</param>
    internal sealed record AppDataFile(string Operation, string Path, string Sha256, string FinalPath)
    {
        public string Line => $"appdata\t{Operation}\t{Path}\t{Sha256}\t{FinalPath}";
    }

    /// <summary>
    /// The seed (run unpackaged): settings with <see cref="SeedMarker"/>, a journal with its key, an entry older than the probe's
    /// retention and a current one, and a message image, in <paramref name="folder"/>, which must not exist yet.
    /// </summary>
    /// <exception cref="InvalidOperationException">The folder or its fresh sibling exists.</exception>
    internal static async Task<IReadOnlyList<AppDataFile>> SeedAppDataAsync(string folder, ICorrespondenceKeyProtector protector, CancellationToken cancellationToken)
    {
        var names = ProbeNames.Of(folder);
        if (System.IO.Directory.Exists(names.Folder) || System.IO.Directory.Exists(names.FreshFolder))
        {
            throw new InvalidOperationException($"{names.Folder} or {names.FreshFolder} exists: the seed writes into a new folder only.");
        }

        var paths = new AppPaths(names.Folder);
        var settings = new JsonSettingsStore(paths);
        await settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        await settings.UpdateAsync(s => s.AddRecentContainer(SeedMarker), cancellationToken).ConfigureAwait(false);

        var old = new CorrespondenceJournal(paths, protector, new ShiftedTime(-OldEntryAge));
        await old.LoadAsync(SeedRetention, cancellationToken).ConfigureAwait(false);
        await old.AppendAsync("seed.old@contoso.test", "seed old", cancellationToken).ConfigureAwait(false);
        var journal = new CorrespondenceJournal(paths, protector, TimeProvider.System);
        await journal.LoadAsync(SeedRetention, cancellationToken).ConfigureAwait(false);
        await journal.AppendAsync("seed.new@contoso.test", "seed new", cancellationToken).ConfigureAwait(false);

        await new MessageImageStore(paths, TimeProvider.System).SaveAsync([Image(0x1f, 0x6f, 0xb3)], cancellationToken).ConfigureAwait(false);
        return Describe("seed", FilesOf(names.Folder));
    }

    /// <summary>
    /// The probe (in the package; unpackaged in the tests): operations a-g and P4 on the seeded folder of <paramref name="names"/>; what
    /// fails is added to <paramref name="failures"/> - a missing seed, a seed the probe cannot read, a journal key that does not open
    /// (P5) -, where each write lands is for the install test to see. Without <paramref name="packageFamily"/> there is no (g).
    /// </summary>
    internal static async Task<IReadOnlyList<AppDataFile>> ProbeAppDataAsync(
        ProbeNames names, string? packageFamily, ICorrespondenceKeyProtector protector, List<string> failures, CancellationToken cancellationToken)
    {
        var files = new List<AppDataFile>();
        if (!System.IO.Directory.Exists(names.Folder) || System.IO.Directory.Exists(names.FreshFolder))
        {
            failures.Add($"P3: the seeded folder {names.Folder} is missing or its fresh sibling {names.FreshFolder} exists (run --smoke-appdata seed first).");
            return files;
        }

        // (a) Every seeded file, as this process reads it.
        files.AddRange(Describe("a", FilesOf(names.Folder)));
        var paths = new AppPaths(names.Folder);
        var settings = new JsonSettingsStore(paths);
        await settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (!settings.Current.RecentContainers.Contains(SeedMarker, StringComparer.Ordinal))
        {
            failures.Add("P3 (a): the settings the seed saved were not read.");
        }

        // (b) and P5: the seed's journal key opens here; the old entry is pruned (temporary file + move), one entry appended in place.
        var journal = new CorrespondenceJournal(paths, protector, TimeProvider.System);
        var load = await journal.LoadAsync(ProbeRetention, cancellationToken).ConfigureAwait(false);
        if (load.ResetBackup is not null)
        {
            failures.Add("P5: the journal key the seed protected outside the package did not open here (the journal was reset).");
        }

        if ((load.Pruned, load.Entries) != (1, 1))
        {
            failures.Add($"P3 (b): the seeded journal gave {load.Entries} entries and {load.Pruned} pruned, not 1 and 1.");
        }

        await journal.AppendAsync("probe@contoso.test", "probe", cancellationToken).ConfigureAwait(false);
        files.AddRange(Describe("b", [journal.FilePath, journal.KeyPath]));

        // (c) The settings saved over the seeded file; (d) an image beside the seeded one; (e) a new folder with a file.
        await settings.UpdateAsync(s => s.AddRecentContainer(ProbeMarker), cancellationToken).ConfigureAwait(false);
        files.AddRange(Describe("c", [Path.Combine(names.Folder, JsonSettingsStore.FileName)]));
        var images = new MessageImageStore(paths, TimeProvider.System);
        var image = Image(0xe8, 0x8a, 0x1a);
        await images.SaveAsync([image], cancellationToken).ConfigureAwait(false);
        files.AddRange(Describe("d", [images.PathOf(image.Sha256, image.MediaType)]));
        var created = Path.Combine(names.Folder, ProbePrefix + "new", "new.txt");
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(created)!);
        await File.WriteAllTextAsync(created, "Sternik AD probe (e)", cancellationToken).ConfigureAwait(false);
        files.AddRange(Describe("e", [created]));

        // (f) The same set in a folder that nothing wrote before.
        files.AddRange(await WriteSetAsync("f", names.FreshFolder, protector, cancellationToken).ConfigureAwait(false));

        // (g) The package's own LocalState by its real path (the folder of Q8's O2).
        if (packageFamily is not null)
        {
            var local = new JsonSettingsStore(new AppPaths(names.LocalStateFolder(packageFamily)));
            await local.LoadAsync(cancellationToken).ConfigureAwait(false);
            await local.UpdateAsync(s => s.AddRecentContainer(ProbeMarker), cancellationToken).ConfigureAwait(false);
            files.AddRange(Describe("g", [local.FilePath]));
        }

        // P4: a file in %TEMP% and one in a new folder there, which Outlook must be able to open by their paths (D15).
        await File.WriteAllTextAsync(names.TempFile, "Sternik AD probe (P4)", cancellationToken).ConfigureAwait(false);
        var inFolder = Path.Combine(System.IO.Directory.CreateDirectory(names.TempFolder).FullName, "file.txt");
        await File.WriteAllTextAsync(inFolder, "Sternik AD probe (P4, a new folder)", cancellationToken).ConfigureAwait(false);
        files.AddRange(Describe("P4", [names.TempFile, inFolder]));
        return files;
    }

    /// <summary>(f): settings, a journal with its key and an entry, an image and a new folder with a file, in a new folder.</summary>
    private static async Task<IReadOnlyList<AppDataFile>> WriteSetAsync(string operation, string folder, ICorrespondenceKeyProtector protector, CancellationToken cancellationToken)
    {
        var paths = new AppPaths(folder);
        var settings = new JsonSettingsStore(paths);
        await settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        await settings.UpdateAsync(s => s.AddRecentContainer(ProbeMarker), cancellationToken).ConfigureAwait(false);
        var journal = new CorrespondenceJournal(paths, protector, TimeProvider.System);
        await journal.LoadAsync(ProbeRetention, cancellationToken).ConfigureAwait(false);
        await journal.AppendAsync("probe@contoso.test", "probe", cancellationToken).ConfigureAwait(false);
        await new MessageImageStore(paths, TimeProvider.System).SaveAsync([Image(0xe8, 0x8a, 0x1a)], cancellationToken).ConfigureAwait(false);
        var created = Path.Combine(folder, ProbePrefix + "new", "new.txt");
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(created)!);
        await File.WriteAllTextAsync(created, "Sternik AD probe (" + operation + ")", cancellationToken).ConfigureAwait(false);
        return Describe(operation, FilesOf(folder));
    }

    private static IEnumerable<string> FilesOf(string folder) =>
        System.IO.Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase);

    /// <summary>Each file as this process reads it: its SHA-256 and the final path of its handle.</summary>
    private static List<AppDataFile> Describe(string operation, IEnumerable<string> files)
    {
        var described = new List<AppDataFile>();
        foreach (var file in files)
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            described.Add(new AppDataFile(operation, file, Convert.ToHexStringLower(SHA256.HashData(stream)), FinalPathOf(stream.SafeFileHandle)));
        }

        return described;
    }

    /// <summary>The path Windows gives the open file (after any redirection the file system applied), or "-".</summary>
    private static string FinalPathOf(SafeFileHandle handle)
    {
        var buffer = new char[1024];
        var length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Length, 0);
        return length is > 0 and < 1024 ? new string(buffer, 0, (int)length) : "-";
    }

    /// <summary>A 4 × 4 PNG of one colour - a message image of operator content, as the store takes it (validated and hashed).</summary>
    private static MessageImage Image(byte red, byte green, byte blue)
    {
        const int Size = 4;
        var raw = new byte[Size * (1 + (Size * 4))];
        for (var y = 0; y < Size; y++)
        {
            var row = y * (1 + (Size * 4));
            for (var x = 0; x < Size; x++)
            {
                raw[row + 1 + (x * 4)] = red;
                raw[row + 2 + (x * 4)] = green;
                raw[row + 3 + (x * 4)] = blue;
                raw[row + 4 + (x * 4)] = 0xff;
            }
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(raw);
        }

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]);
        Chunk(png, "IHDR", [0, 0, 0, Size, 0, 0, 0, Size, 8, 6, 0, 0, 0]);
        Chunk(png, "IDAT", compressed.ToArray());
        Chunk(png, "IEND", []);
        return MessageImage.Create(png.ToArray(), "probe.png");
    }

    private static void Chunk(Stream png, string type, byte[] data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(number, (uint)data.Length);
        png.Write(number);
        var typed = new byte[4 + data.Length];
        Encoding.ASCII.GetBytes(type, typed);
        data.CopyTo(typed, 4);
        png.Write(typed);
        BinaryPrimitives.WriteUInt32BigEndian(number, Crc32(typed));
        png.Write(number);
    }

    /// <summary>CRC-32 as PNG uses it (ISO 3309), bit by bit: a few hundred bytes, once per run.</summary>
    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        var crc = 0xffffffffu;
        foreach (var value in data)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? 0xedb88320u ^ (crc >> 1) : crc >> 1;
            }
        }

        return crc ^ 0xffffffffu;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetFinalPathNameByHandleW", ExactSpelling = true)]
    private static extern uint GetFinalPathNameByHandle(SafeFileHandle file, [Out] char[] path, uint length, uint flags);

    /// <summary>The system clock moved by an offset: the seed's entry older than the probe's retention.</summary>
    private sealed class ShiftedTime(TimeSpan offset) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => TimeProvider.System.GetUtcNow() + offset;
    }
}
