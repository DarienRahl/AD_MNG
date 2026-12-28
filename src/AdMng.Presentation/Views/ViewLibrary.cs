using System.Text.Json;
using System.Text.Json.Serialization;
using AdMng.Core.Ldap;
using AdMng.Core.SavedQueries;
using AdMng.Presentation.Settings;

namespace AdMng.Presentation.Views;

/// <summary>Result of parsing a views file.</summary>
/// <param name="Views">Valid views (ids not yet de-duplicated).</param>
/// <param name="Rejected">Number of entries skipped (no name, invalid filter or base DN).</param>
/// <param name="Folders">The folders of <em>Saved queries</em> in the file (empty for a file without them), repaired.</param>
public sealed record ViewImportResult(IReadOnlyList<SavedView> Views, int Rejected, IReadOnlyList<SavedQueryFolder> Folders);

/// <summary>
/// Saved views and pinned containers of the operator (stored in settings): add, edit, delete, reorder, pin/unpin,
/// and JSON import/export for sharing views within the team. The folders of <em>Saved queries</em> and the queries in them
/// are in the other part of this class.
/// </summary>
public sealed partial class ViewLibrary
{
    /// <summary>The largest views file that is read (the limit of the XML saved query files).</summary>
    public const int MaxFileBytes = AducSavedQueryXml.MaxFileBytes;

    /// <summary>Format marker of exported files.</summary>
    public const string ExportFormat = "AdMng.Views";

    private readonly ISettingsStore _settings;
    private readonly Lock _gate = new();
    private string _lastSnapshot;

    public ViewLibrary(ISettingsStore settings)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _lastSnapshot = Snapshot();
        _settings.Changed += OnSettingsChanged;
    }

    /// <summary>
    /// Raised when views, folders or pinned containers changed (also after settings were reloaded) - not for unrelated
    /// settings such as column widths or recent containers, which change on every navigation and would rebuild the tree.
    /// </summary>
    public event EventHandler? Changed;

    public IReadOnlyList<SavedView> SavedViews => _settings.Current.SavedViews;

    public IReadOnlyList<PinnedContainer> PinnedContainers => _settings.Current.PinnedContainers;

    public SavedView? FindView(string id) => SavedViews.FirstOrDefault(v => string.Equals(v.Id, id, StringComparison.Ordinal));

    /// <summary>Adds a new view or replaces the view with the same id.</summary>
    public Task SaveViewAsync(SavedView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return _settings.UpdateAsync(s =>
        {
            var index = s.SavedViews.FindIndex(v => string.Equals(v.Id, view.Id, StringComparison.Ordinal));
            if (index >= 0)
            {
                s.SavedViews[index] = view;
            }
            else
            {
                s.SavedViews.Add(view);
            }
        });
    }

    public Task DeleteViewAsync(string id) =>
        _settings.UpdateAsync(s =>
        {
            s.SavedViews.RemoveAll(v => string.Equals(v.Id, id, StringComparison.Ordinal));
            s.ColumnLayouts.Remove(SavedView.LayoutKey(id));
        });

    /// <summary>
    /// Moves a view up (negative delta) or down in the navigation tree, among the views of its own place (<em>Views</em> or
    /// one folder of <em>Saved queries</em>): it swaps places with the view that many positions away there.
    /// </summary>
    public Task MoveViewAsync(string id, int delta) =>
        _settings.UpdateAsync(s =>
        {
            var index = s.SavedViews.FindIndex(v => string.Equals(v.Id, id, StringComparison.Ordinal));
            if (index < 0 || delta == 0)
            {
                return;
            }

            var folder = s.SavedViews[index].QueryFolderId;
            var same = Enumerable.Range(0, s.SavedViews.Count)
                .Where(i => string.Equals(s.SavedViews[i].QueryFolderId, folder, StringComparison.Ordinal))
                .ToList();
            var target = same.IndexOf(index) + delta;
            if (target >= 0 && target < same.Count)
            {
                (s.SavedViews[index], s.SavedViews[same[target]]) = (s.SavedViews[same[target]], s.SavedViews[index]);
            }
        });

    public bool IsPinned(string distinguishedName) =>
        PinnedContainers.Any(p => DistinguishedName.AreEqual(p.DistinguishedName, distinguishedName));

    public Task PinAsync(string distinguishedName, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(distinguishedName);
        if (IsPinned(distinguishedName))
        {
            return Task.CompletedTask;
        }

        return _settings.UpdateAsync(s => s.PinnedContainers.Add(new PinnedContainer(distinguishedName, name)));
    }

    public Task UnpinAsync(string distinguishedName) =>
        _settings.UpdateAsync(s => s.PinnedContainers.RemoveAll(p => DistinguishedName.AreEqual(p.DistinguishedName, distinguishedName)));

    public Task MovePinnedAsync(string distinguishedName, int delta) =>
        _settings.UpdateAsync(s => MoveItem(
            s.PinnedContainers,
            s.PinnedContainers.FindIndex(p => DistinguishedName.AreEqual(p.DistinguishedName, distinguishedName)),
            delta));

    /// <summary>
    /// Serializes views for sharing (all saved views when <paramref name="views"/> is null), with the folders of
    /// <em>Saved queries</em>: all of them for all views, else those that lead to the exported views.
    /// </summary>
    public string ExportJson(IEnumerable<SavedView>? views = null)
    {
        var folders = QueryFolders;
        List<SavedView> exported = [.. views ?? SavedViews];
        if (views is not null)
        {
            var needed = exported
                .SelectMany(v => SavedQueryFolders.Path(folders, v.QueryFolderId ?? SavedQueryFolders.RootId))
                .Select(f => f.Id)
                .ToHashSet(StringComparer.Ordinal);
            folders = [.. folders.Where(f => needed.Contains(f.Id))];
        }

        var file = new ViewsFile { Format = ExportFormat, Version = 1, Views = exported, Folders = folders.Count > 0 ? [.. folders] : null };
        return JsonSerializer.Serialize(file, JsonSettingsStore.SerializerOptions);
    }

    /// <summary>
    /// Parses and validates a views file. Throws <see cref="JsonException"/> / <see cref="FormatException"/> for unreadable
    /// files and for more than <see cref="SavedQueryFolders.MaxFolders"/> folders.
    /// </summary>
    public static ViewImportResult ParseImport(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        var file = JsonSerializer.Deserialize<ViewsFile>(json, JsonSettingsStore.SerializerOptions);
        if (file is null || !string.Equals(file.Format, ExportFormat, StringComparison.Ordinal) || file.Views is null)
        {
            throw new FormatException("Not a Sternik AD views file.");
        }

        // Parsing runs on the UI thread and works on every folder: more than the program can hold is refused.
        if (file.Folders?.Count > SavedQueryFolders.MaxFolders)
        {
            throw new FormatException("The views file has too many folders.");
        }

        var folders = SavedQueryFolders.Repair(file.Folders);
        var known = folders.Select(f => f.Id).ToHashSet(StringComparer.Ordinal);
        var valid = new List<SavedView>();
        var rejected = 0;
        foreach (var view in file.Views)
        {
            if (view is null || string.IsNullOrWhiteSpace(view.Name) || LdapFilter.Validate(view.Filter) is not null || !IsValidBase(view.BaseDn))
            {
                rejected++;
                continue;
            }

            var folder = string.IsNullOrWhiteSpace(view.QueryFolderId) ? null
                : view.QueryFolderId == SavedQueryFolders.RootId || known.Contains(view.QueryFolderId) ? view.QueryFolderId
                : SavedQueryFolders.RootId;
            valid.Add(view with { Columns = view.Columns ?? [], QueryFolderId = folder });
        }

        return new ViewImportResult(valid, rejected, folders);
    }

    /// <summary>
    /// Adds imported views; ids that already exist get a new id (imports never overwrite). Folders of the file are taken
    /// over: one with the name of an existing folder of the same parent is that folder. A view whose folder cannot be made
    /// (too deep, too many folders) goes to the nearest folder above it. Returns the number of views added.
    /// </summary>
    public async Task<int> ImportAsync(IReadOnlyList<SavedView> views, IReadOnlyList<SavedQueryFolder>? folders = null)
    {
        ArgumentNullException.ThrowIfNull(views);
        var added = 0;
        await _settings.UpdateAsync(s =>
        {
            var folderIds = ImportFolders(s, folders ?? []);
            var ids = new HashSet<string>(s.SavedViews.Select(v => v.Id), StringComparer.Ordinal);
            foreach (var view in views)
            {
                var copy = ids.Contains(view.Id) || string.IsNullOrWhiteSpace(view.Id) ? view with { Id = SavedView.NewId() } : view;
                if (copy.QueryFolderId is { } folder && folder != SavedQueryFolders.RootId)
                {
                    copy = copy with { QueryFolderId = folderIds.GetValueOrDefault(folder, SavedQueryFolders.RootId) };
                }

                ids.Add(copy.Id);
                s.SavedViews.Add(copy);
                added++;
            }
        }).ConfigureAwait(true);
        return added;
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        lock (_gate)
        {
            var snapshot = Snapshot();
            if (string.Equals(snapshot, _lastSnapshot, StringComparison.Ordinal))
            {
                return;
            }

            _lastSnapshot = snapshot;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// The views and pins in their stored form. Record equality is no use here: a view's column and chip lists compare by
    /// reference, and every settings update deserializes new ones (copy-on-write), so an edit, add, removal or move is
    /// detected by the serialized form.
    /// </summary>
    private string Snapshot()
    {
        var current = _settings.Current;
        return JsonSerializer.Serialize(current.SavedViews, JsonSettingsStore.SerializerOptions) + "\n"
            + JsonSerializer.Serialize(current.QueryFolders, JsonSettingsStore.SerializerOptions) + "\n"
            + JsonSerializer.Serialize(current.PinnedContainers, JsonSettingsStore.SerializerOptions);
    }

    private static bool IsValidBase(string? baseDn)
    {
        if (string.IsNullOrWhiteSpace(baseDn))
        {
            return false;
        }

        var probe = baseDn.Replace(SavedView.DomainPlaceholder, "DC=example,DC=com", StringComparison.OrdinalIgnoreCase);
        return DistinguishedName.TryParse(probe, out var dn) && !dn.IsRoot;
    }

    private static void MoveItem<T>(List<T> items, int index, int delta)
    {
        var target = index + delta;
        if (index < 0 || target < 0 || target >= items.Count || delta == 0)
        {
            return;
        }

        var item = items[index];
        items.RemoveAt(index);
        items.Insert(target, item);
    }

    private sealed class ViewsFile
    {
        public string? Format { get; set; }

        public int Version { get; set; }

        public List<SavedView>? Views { get; set; }

        /// <summary>The folders of <em>Saved queries</em>; an older file has none, and an older program ignores them.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<SavedQueryFolder>? Folders { get; set; }
    }
}
