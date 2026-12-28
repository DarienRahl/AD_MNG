using System.Globalization;
using System.Text;
using System.Xml;

namespace AdMng.Core.SavedQueries;

/// <summary>
/// The rules of the folder tree of saved queries, as pure functions over the flat list of folders that the settings hold.
/// A parent id of <see cref="RootId"/> is the node <em>Saved queries</em> itself, which is not a folder of the list.
/// Depth 0 is the root, a folder directly below it has depth 1. All functions end on a list that holds a cycle.
/// </summary>
public static class SavedQueryFolders
{
    /// <summary>The id of the node <em>Saved queries</em>.</summary>
    public const string RootId = "root";

    /// <summary>The most folders there may be (checked where folders are created or imported, not by <see cref="Repair"/>).</summary>
    public const int MaxFolders = 500;

    /// <summary>The deepest level a folder may have.</summary>
    public const int MaxDepth = 8;

    /// <summary>The longest name of a folder or of a query in a file, in UTF-16 units.</summary>
    public const int MaxNameLength = 128;

    private const string UnnamedFolder = "?";

    /// <summary>More than the length of the longest suffix <c> (n)</c> of a repeated name.</summary>
    private const int LongestSuffix = 16;

    /// <summary>
    /// A list that keeps the rules: unique ids, clean and unique sibling names, every parent known, no cycle, no folder
    /// deeper than <see cref="MaxDepth"/>. Nothing is deleted: an entry with a missing, reserved or repeated id gets a new
    /// one, a folder with an unknown parent, in a cycle or too deep moves to the root (with its subfolders), and a
    /// repeated sibling name gets a number. Only missing entries (null) are left out. Repairing twice changes nothing.
    /// </summary>
    public static IReadOnlyList<SavedQueryFolder> Repair(IEnumerable<SavedQueryFolder?>? folders)
    {
        var result = new List<SavedQueryFolder>();
        var byId = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var folder in folders ?? [])
        {
            if (folder is null)
            {
                continue;
            }

            var id = folder.Id;
            if (string.IsNullOrWhiteSpace(id) || id == RootId || byId.ContainsKey(id))
            {
                id = Guid.NewGuid().ToString("N");
            }

            var name = CleanName(folder.Name);
            var parent = string.IsNullOrWhiteSpace(folder.ParentId) ? RootId : folder.ParentId;
            byId.Add(id, result.Count);
            result.Add(new SavedQueryFolder(id, name.Length == 0 ? UnnamedFolder : name, parent));
        }

        for (var i = 0; i < result.Count; i++)
        {
            if (result[i].ParentId != RootId && !byId.ContainsKey(result[i].ParentId))
            {
                result[i] = result[i] with { ParentId = RootId };
            }
        }

        BreakCycles(result, byId);
        LimitDepth(result);
        MakeNamesUnique(result);
        return result;
    }

    /// <summary>The direct subfolders of a folder (or of the root), in stored order.</summary>
    public static IReadOnlyList<SavedQueryFolder> Children(IReadOnlyList<SavedQueryFolder> folders, string parentId)
    {
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(parentId);
        return [.. folders.Where(f => string.Equals(f.ParentId, parentId, StringComparison.Ordinal))];
    }

    /// <summary>
    /// The folder and everything below it, parents before children. For <see cref="RootId"/> all folders below the root
    /// (the root itself is no entry); an unknown id gives nothing.
    /// </summary>
    public static IReadOnlyList<SavedQueryFolder> Subtree(IReadOnlyList<SavedQueryFolder> folders, string folderId)
    {
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(folderId);
        var children = folders.ToLookup(f => f.ParentId, StringComparer.Ordinal);
        var queue = new Queue<SavedQueryFolder>(
            folderId == RootId ? children[RootId] : folders.Where(f => f.Id == folderId).Take(1));
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<SavedQueryFolder>();
        while (queue.TryDequeue(out var folder))
        {
            if (!seen.Add(folder.Id))
            {
                continue;
            }

            result.Add(folder);
            foreach (var child in children[folder.Id])
            {
                queue.Enqueue(child);
            }
        }

        return result;
    }

    /// <summary>The folders from the top level down to the folder itself; empty for the root and for an unknown id.</summary>
    public static IReadOnlyList<SavedQueryFolder> Path(IReadOnlyList<SavedQueryFolder> folders, string folderId)
    {
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(folderId);
        var path = new List<SavedQueryFolder>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var id = folderId;
        while (id != RootId && seen.Add(id) && folders.FirstOrDefault(f => f.Id == id) is { } folder)
        {
            path.Add(folder);
            id = folder.ParentId;
        }

        path.Reverse();
        return path;
    }

    /// <summary>The level of a folder; 0 for the root and for an unknown id.</summary>
    public static int Depth(IReadOnlyList<SavedQueryFolder> folders, string folderId) => Path(folders, folderId).Count;

    /// <summary>
    /// Whether the folder may move into the target: both exist, the target is neither the folder nor below it, and no
    /// folder of the moved branch would be deeper than <see cref="MaxDepth"/>. Names are not checked here
    /// (<see cref="FindChild"/>).
    /// </summary>
    public static bool CanMove(IReadOnlyList<SavedQueryFolder> folders, string folderId, string parentId)
    {
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(folderId);
        ArgumentNullException.ThrowIfNull(parentId);
        var branch = Subtree(folders, folderId);
        if (folderId == RootId || branch.Count == 0)
        {
            return false;
        }

        if (parentId != RootId && (!folders.Any(f => f.Id == parentId) || branch.Any(f => f.Id == parentId)))
        {
            return false;
        }

        var top = Depth(folders, folderId);
        var height = branch.Max(f => Depth(folders, f.Id) - top);
        return Depth(folders, parentId) + 1 + height <= MaxDepth;
    }

    /// <summary>The direct subfolder of that name (cleaned as <see cref="CleanName"/>, case ignored), or null.</summary>
    public static SavedQueryFolder? FindChild(IReadOnlyList<SavedQueryFolder> folders, string parentId, string name)
    {
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(parentId);
        var wanted = CleanName(name);
        return folders.FirstOrDefault(f =>
            string.Equals(f.ParentId, parentId, StringComparison.Ordinal)
            && string.Equals(f.Name, wanted, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// A name as it is stored: without control characters and characters that XML cannot hold, trimmed and cut to
    /// <see cref="MaxNameLength"/>. Empty when nothing is left.
    /// </summary>
    public static string CleanName(string? name) =>
        Cut(Sanitize(name, keepLineBreaks: false).Trim(), MaxNameLength).TrimEnd();

    /// <summary>The text without control characters (line breaks and tabs kept on request) and without what XML cannot hold.</summary>
    internal static string Sanitize(string? text, bool keepLineBreaks)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var result = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                result.Append(c).Append(text[++i]);
            }
            else if (XmlConvert.IsXmlChar(c) && (!char.IsControl(c) || (keepLineBreaks && c is '\n' or '\t')))
            {
                result.Append(c);
            }
        }

        return result.ToString();
    }

    /// <summary>The first <paramref name="length"/> UTF-16 units, never half of a surrogate pair.</summary>
    internal static string Cut(string text, int length)
    {
        if (text.Length <= length)
        {
            return text;
        }

        return text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];
    }

    private static void BreakCycles(List<SavedQueryFolder> folders, Dictionary<string, int> byId)
    {
        // 0 = not walked yet, 1 = on the walk now, 2 = leads to the root.
        var state = new byte[folders.Count];
        var walk = new List<int>();
        for (var start = 0; start < folders.Count; start++)
        {
            walk.Clear();
            var i = start;
            while (state[i] == 0)
            {
                state[i] = 1;
                walk.Add(i);
                if (folders[i].ParentId == RootId)
                {
                    break;
                }

                i = byId[folders[i].ParentId];
            }

            // The walk ran into itself: every folder of the loop moves to the root.
            if (state[i] == 1 && folders[i].ParentId != RootId)
            {
                foreach (var member in walk.Skip(walk.IndexOf(i)))
                {
                    folders[member] = folders[member] with { ParentId = RootId };
                }
            }

            foreach (var walked in walk)
            {
                state[walked] = 2;
            }
        }
    }

    private static void LimitDepth(List<SavedQueryFolder> folders)
    {
        var children = Enumerable.Range(0, folders.Count).ToLookup(i => folders[i].ParentId, StringComparer.Ordinal);
        var queue = new Queue<(int Index, int Depth)>(children[RootId].Select(i => (i, 1)));
        while (queue.TryDequeue(out var next))
        {
            var (index, depth) = next;
            foreach (var child in children[folders[index].Id])
            {
                if (depth == MaxDepth)
                {
                    folders[child] = folders[child] with { ParentId = RootId };
                    queue.Enqueue((child, 1));
                }
                else
                {
                    queue.Enqueue((child, depth + 1));
                }
            }
        }
    }

    private static void MakeNamesUnique(List<SavedQueryFolder> folders)
    {
        var used = new HashSet<(string Parent, string Name)>(SiblingName.Comparer);
        var repeated = new List<int>();
        for (var i = 0; i < folders.Count; i++)
        {
            if (!used.Add((folders[i].ParentId, folders[i].Name)))
            {
                repeated.Add(i);
            }
        }

        // The numbers are given after all first names are known, so that no number takes a later folder's name. The next
        // number is kept (a name repeated many times must not start at 2 each time), shared by the names that are equal up
        // to where the longest suffix cuts them, because those give the same numbered names.
        var next = new Dictionary<(string Parent, string Name), int>(SiblingName.Comparer);
        foreach (var i in repeated)
        {
            var folder = folders[i];
            var stem = (folder.ParentId, Cut(folder.Name, MaxNameLength - LongestSuffix));
            var number = next.GetValueOrDefault(stem, 2);
            string name;
            do
            {
                var suffix = string.Create(CultureInfo.InvariantCulture, $" ({number++})");
                name = Cut(folder.Name, MaxNameLength - suffix.Length).TrimEnd() + suffix;
            }
            while (!used.Add((folder.ParentId, name)));

            next[stem] = number;
            folders[i] = folder with { Name = name };
        }
    }

    private sealed class SiblingName : IEqualityComparer<(string Parent, string Name)>
    {
        public static SiblingName Comparer { get; } = new();

        public bool Equals((string Parent, string Name) x, (string Parent, string Name) y) =>
            string.Equals(x.Parent, y.Parent, StringComparison.Ordinal)
            && string.Equals(x.Name, y.Name, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Parent, string Name) value) =>
            HashCode.Combine(value.Parent, StringComparer.OrdinalIgnoreCase.GetHashCode(value.Name));
    }
}
