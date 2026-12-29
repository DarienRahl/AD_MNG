using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.SavedQueries;
using AdMng.Presentation.Settings;

namespace AdMng.Presentation.Views;

/// <summary>Why an operation on the folders of saved queries did nothing.</summary>
public enum QueryFolderProblem
{
    /// <summary>The name is empty (also when only characters that are not stored remain).</summary>
    NameEmpty,

    /// <summary>The name is longer than <see cref="SavedQueryFolders.MaxNameLength"/>.</summary>
    NameTooLong,

    /// <summary>A folder of this name is already in the same folder (case ignored).</summary>
    NameTaken,

    /// <summary>A folder would be deeper than <see cref="SavedQueryFolders.MaxDepth"/>.</summary>
    TooDeep,

    /// <summary>There would be more than <see cref="SavedQueryFolders.MaxFolders"/> folders.</summary>
    TooMany,

    /// <summary>A folder cannot move into itself or into a folder below it.</summary>
    IntoItself,

    /// <summary>The folder no longer exists (another window changed the tree).</summary>
    NotFound,

    /// <summary>What the folder holds changed since the operator was asked about it.</summary>
    Changed,
}

/// <summary>A new folder, or why none was made.</summary>
public sealed record QueryFolderResult(SavedQueryFolder? Folder, QueryFolderProblem? Problem);

/// <summary>What an import of saved queries adds (or added).</summary>
/// <param name="Folders">The new folders, parents before children.</param>
/// <param name="Queries">The new views, with their folder.</param>
/// <param name="Skipped">Queries that are already in their folder (same name, base, scope and filter).</param>
/// <param name="Flattened">Folders of the file were too deep and their queries go into the last allowed level.</param>
/// <param name="Problem">Why nothing can be added at all, or null.</param>
public sealed record SavedQueryImportPlan(
    IReadOnlyList<SavedQueryFolder> Folders,
    IReadOnlyList<SavedView> Queries,
    int Skipped,
    bool Flattened,
    QueryFolderProblem? Problem);

/// <summary>Saved queries in the form of a file.</summary>
/// <param name="Branch">The queries and folders, with the domain of the window in place of <c>{domain}</c>.</param>
/// <param name="QueryCount">The number of queries.</param>
/// <param name="WithoutFilters">Queries whose quick filters or saved filters are not part of the file format.</param>
public sealed record SavedQueryExport(SavedQueryBranch Branch, int QueryCount, int WithoutFilters);

/// <summary>
/// The folders of the tree node <em>Saved queries</em> (docs/dev/p4-saved-queries.md). A query is a <see cref="SavedView"/> with a
/// <see cref="SavedView.QueryFolderId"/>. Every operation checks its rules again inside the settings update, because other
/// windows share the settings.
/// </summary>
public sealed partial class ViewLibrary
{
    /// <summary>The folders, in stored order.</summary>
    public IReadOnlyList<SavedQueryFolder> QueryFolders => _settings.Current.QueryFolders;

    /// <summary>Why a folder cannot have this name in <paramref name="parentId"/> (null = it can). <paramref name="folderId"/> is the folder that is renamed.</summary>
    public QueryFolderProblem? CheckFolderName(string name, string parentId, string? folderId = null) =>
        CheckFolderName(QueryFolders, name, parentId, folderId);

    /// <summary>Why a folder cannot be made in <paramref name="parentId"/>, whatever its name (null = it can).</summary>
    public QueryFolderProblem? CheckNewFolder(string parentId) => CheckNewFolder(QueryFolders, parentId);

    public async Task<QueryFolderResult> CreateFolderAsync(string name, string parentId)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(parentId);
        var result = new QueryFolderResult(null, QueryFolderProblem.NotFound);
        await _settings.UpdateAsync(s =>
        {
            var problem = CheckNewFolder(s.QueryFolders, parentId) ?? CheckFolderName(s.QueryFolders, name, parentId, null);
            if (problem is not null)
            {
                result = new QueryFolderResult(null, problem);
                return;
            }

            var folder = new SavedQueryFolder(SavedView.NewId(), SavedQueryFolders.CleanName(name), parentId);
            s.QueryFolders.Add(folder);
            result = new QueryFolderResult(folder, null);
        }).ConfigureAwait(true);
        return result;
    }

    public async Task<QueryFolderProblem?> RenameFolderAsync(string id, string name)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(name);
        QueryFolderProblem? problem = null;
        await _settings.UpdateAsync(s =>
        {
            var index = s.QueryFolders.FindIndex(f => f.Id == id);
            problem = index < 0 ? QueryFolderProblem.NotFound : CheckFolderName(s.QueryFolders, name, s.QueryFolders[index].ParentId, id);
            if (problem is null)
            {
                s.QueryFolders[index] = s.QueryFolders[index] with { Name = SavedQueryFolders.CleanName(name) };
            }
        }).ConfigureAwait(true);
        return problem;
    }

    public async Task<QueryFolderProblem?> MoveFolderAsync(string id, string parentId)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(parentId);
        QueryFolderProblem? problem = null;
        await _settings.UpdateAsync(s =>
        {
            var index = s.QueryFolders.FindIndex(f => f.Id == id);
            if (index < 0 || !FolderExists(s.QueryFolders, parentId))
            {
                problem = QueryFolderProblem.NotFound;
                return;
            }

            var folder = s.QueryFolders[index];
            if (folder.ParentId == parentId)
            {
                return;
            }

            problem = SavedQueryFolders.Subtree(s.QueryFolders, id).Any(f => f.Id == parentId) ? QueryFolderProblem.IntoItself
                : !SavedQueryFolders.CanMove(s.QueryFolders, id, parentId) ? QueryFolderProblem.TooDeep
                : SavedQueryFolders.FindChild(s.QueryFolders, parentId, folder.Name) is not null ? QueryFolderProblem.NameTaken
                : null;
            if (problem is null)
            {
                s.QueryFolders[index] = folder with { ParentId = parentId };
            }
        }).ConfigureAwait(true);
        return problem;
    }

    /// <summary>The queries (with those of subfolders) and the subfolders that deleting a folder removes.</summary>
    public (int Queries, int Subfolders) FolderContents(string id) => FolderContents(QueryFolders, SavedViews, id);

    /// <summary>
    /// Deletes a folder with everything in it, and the column layouts of the deleted queries. With
    /// <paramref name="confirmed"/> (the counts the operator was asked about) nothing is deleted when they changed.
    /// </summary>
    public async Task<QueryFolderProblem?> DeleteFolderAsync(string id, (int Queries, int Subfolders)? confirmed = null)
    {
        ArgumentNullException.ThrowIfNull(id);
        QueryFolderProblem? problem = null;
        await _settings.UpdateAsync(s =>
        {
            if (id == SavedQueryFolders.RootId || !s.QueryFolders.Any(f => f.Id == id))
            {
                problem = QueryFolderProblem.NotFound;
                return;
            }

            if (confirmed is { } counts && counts != FolderContents(s.QueryFolders, s.SavedViews, id))
            {
                problem = QueryFolderProblem.Changed;
                return;
            }

            var ids = SubtreeIds(s.QueryFolders, id);
            foreach (var view in s.SavedViews.Where(v => v.QueryFolderId is { } folder && ids.Contains(folder)))
            {
                s.ColumnLayouts.Remove(SavedView.LayoutKey(view.Id));
            }

            s.SavedViews.RemoveAll(v => v.QueryFolderId is { } folder && ids.Contains(folder));
            s.QueryFolders.RemoveAll(f => ids.Contains(f.Id));
        }).ConfigureAwait(true);
        return problem;
    }

    /// <summary>
    /// Moves a view to a folder of <em>Saved queries</em> (<see cref="SavedQueryFolders.RootId"/> = its root) or back to
    /// <em>Views</em> (null), at the end of that place. False when the view or the folder is gone.
    /// </summary>
    public async Task<bool> MoveViewToFolderAsync(string viewId, string? folderId)
    {
        ArgumentNullException.ThrowIfNull(viewId);
        var moved = false;
        await _settings.UpdateAsync(s =>
        {
            var index = s.SavedViews.FindIndex(v => string.Equals(v.Id, viewId, StringComparison.Ordinal));
            if (index < 0 || (folderId is not null && !FolderExists(s.QueryFolders, folderId)))
            {
                return;
            }

            moved = true;
            var view = s.SavedViews[index];
            if (string.Equals(view.QueryFolderId, folderId, StringComparison.Ordinal))
            {
                return;
            }

            s.SavedViews.RemoveAt(index);
            s.SavedViews.Add(view with { QueryFolderId = folderId });
        }).ConfigureAwait(true);
        return moved;
    }

    /// <summary>What <see cref="ImportQueriesAsync"/> would add now (nothing is changed).</summary>
    public SavedQueryImportPlan PlanImport(SavedQueryBranch branch, string targetId)
    {
        var current = _settings.Current;
        return Plan(current.QueryFolders, current.SavedViews, branch, targetId);
    }

    /// <summary>
    /// Adds the queries of a file to <paramref name="targetId"/>: a named top of the file is a folder there. Nothing is
    /// overwritten: a folder of the same name is used, and a query that is already in its folder (same name, base, scope
    /// and filter) is skipped. The bases are already in portable form (<c>{domain}</c>). Returns what was added.
    /// </summary>
    public async Task<SavedQueryImportPlan> ImportQueriesAsync(SavedQueryBranch branch, string targetId)
    {
        ArgumentNullException.ThrowIfNull(branch);
        ArgumentNullException.ThrowIfNull(targetId);
        var plan = Failed(QueryFolderProblem.NotFound);
        await _settings.UpdateAsync(s =>
        {
            plan = Plan(s.QueryFolders, s.SavedViews, branch, targetId);
            if (plan.Problem is null)
            {
                s.QueryFolders.AddRange(plan.Folders);
                s.SavedViews.AddRange(plan.Queries);
            }
        }).ConfigureAwait(true);
        return plan;
    }

    /// <summary>A folder (the root: everything) as it is written to a file, with the domain of the window in the bases.</summary>
    public SavedQueryExport ToBranch(string folderId, string defaultNamingContext)
    {
        ArgumentNullException.ThrowIfNull(folderId);
        ArgumentNullException.ThrowIfNull(defaultNamingContext);
        var folders = QueryFolders;
        var views = SavedViews;
        var exported = new List<SavedView>();
        SavedQueryBranch Build(string id, string name)
        {
            var own = views.Where(v => v.QueryFolderId == id).ToList();
            exported.AddRange(own);
            return new SavedQueryBranch(
                name,
                [.. SavedQueryFolders.Children(folders, id).OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).Select(f => Build(f.Id, f.Name))],
                [.. own.Select(v => Definition(v, defaultNamingContext))]);
        }

        var name = folderId == SavedQueryFolders.RootId ? string.Empty : folders.FirstOrDefault(f => f.Id == folderId)?.Name;
        var branch = name is null ? new SavedQueryBranch(string.Empty, [], []) : Build(folderId, name);
        return new SavedQueryExport(branch, exported.Count, exported.Count(HasFilters));
    }

    /// <summary>One view as a file with one query.</summary>
    public static SavedQueryExport ToBranch(SavedView view, string defaultNamingContext)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(defaultNamingContext);
        return new SavedQueryExport(
            new SavedQueryBranch(string.Empty, [], [Definition(view, defaultNamingContext)]),
            1,
            HasFilters(view) ? 1 : 0);
    }

    private static SavedQueryDefinition Definition(SavedView view, string defaultNamingContext) => new(
        view.Name,
        view.Description,
        (view.BaseDn ?? SavedView.DomainPlaceholder).Replace(SavedView.DomainPlaceholder, defaultNamingContext, StringComparison.OrdinalIgnoreCase),
        view.Scope,
        LdapFilter.Wrap(view.Filter ?? string.Empty));

    private static bool HasFilters(SavedView view) => view.QuickFilters is { Count: > 0 } || view.SavedFilters is { Count: > 0 };

    private static bool FolderExists(IReadOnlyList<SavedQueryFolder> folders, string id) =>
        id == SavedQueryFolders.RootId || folders.Any(f => f.Id == id);

    private static HashSet<string> SubtreeIds(IReadOnlyList<SavedQueryFolder> folders, string id) =>
        SavedQueryFolders.Subtree(folders, id).Select(f => f.Id).ToHashSet(StringComparer.Ordinal);

    private static (int Queries, int Subfolders) FolderContents(IReadOnlyList<SavedQueryFolder> folders, IReadOnlyList<SavedView> views, string id)
    {
        var ids = SubtreeIds(folders, id);
        return (views.Count(v => v.QueryFolderId is { } folder && ids.Contains(folder)), Math.Max(0, ids.Count - 1));
    }

    private static QueryFolderProblem? CheckFolderName(IReadOnlyList<SavedQueryFolder> folders, string name, string parentId, string? folderId)
    {
        var clean = SavedQueryFolders.CleanName(name);
        if (clean.Length == 0)
        {
            return QueryFolderProblem.NameEmpty;
        }

        if (name.Trim().Length > SavedQueryFolders.MaxNameLength)
        {
            return QueryFolderProblem.NameTooLong;
        }

        return SavedQueryFolders.FindChild(folders, parentId, clean) is { } other && other.Id != folderId ? QueryFolderProblem.NameTaken : null;
    }

    private static QueryFolderProblem? CheckNewFolder(IReadOnlyList<SavedQueryFolder> folders, string parentId) =>
        !FolderExists(folders, parentId) ? QueryFolderProblem.NotFound
        : SavedQueryFolders.Depth(folders, parentId) >= SavedQueryFolders.MaxDepth ? QueryFolderProblem.TooDeep
        : folders.Count >= SavedQueryFolders.MaxFolders ? QueryFolderProblem.TooMany
        : null;

    private static SavedQueryImportPlan Failed(QueryFolderProblem problem) => new([], [], 0, false, problem);

    private static SavedQueryImportPlan Plan(
        IReadOnlyList<SavedQueryFolder> folders,
        IReadOnlyList<SavedView> views,
        SavedQueryBranch branch,
        string targetId)
    {
        if (!FolderExists(folders, targetId))
        {
            return Failed(QueryFolderProblem.NotFound);
        }

        var top = SavedQueryFolders.CleanName(branch.Name).Length > 0 ? new SavedQueryBranch(string.Empty, [branch], []) : branch;
        var fitting = top.Flatten(SavedQueryFolders.MaxDepth - SavedQueryFolders.Depth(folders, targetId));
        var flattened = CountFolders(fitting) < CountFolders(top);

        var all = folders.ToList();
        var newFolders = new List<SavedQueryFolder>();
        var newViews = new List<SavedView>();
        var present = views.Where(v => v.QueryFolderId is not null).Select(v => Key(v.QueryFolderId!, v.Name, v.BaseDn, v.Scope, v.Filter)).ToHashSet();
        var skipped = 0;

        bool Walk(SavedQueryBranch node, string parentId)
        {
            foreach (var query in node.Queries)
            {
                if (!present.Add(Key(parentId, query.Name, query.BaseDn, query.Scope, query.Filter)))
                {
                    skipped++;
                    continue;
                }

                newViews.Add(new SavedView
                {
                    Name = query.Name,
                    Description = query.Description,
                    BaseDn = query.BaseDn,
                    Scope = query.Scope,
                    Filter = LdapFilter.Wrap(query.Filter),
                    QueryFolderId = parentId,
                });
            }

            foreach (var sub in node.Folders)
            {
                var name = SavedQueryFolders.CleanName(sub.Name);
                var id = parentId;
                if (name.Length > 0)
                {
                    var folder = SavedQueryFolders.FindChild(all, parentId, name);
                    if (folder is null)
                    {
                        if (all.Count >= SavedQueryFolders.MaxFolders)
                        {
                            return false;
                        }

                        folder = new SavedQueryFolder(SavedView.NewId(), name, parentId);
                        all.Add(folder);
                        newFolders.Add(folder);
                    }

                    id = folder.Id;
                }

                if (!Walk(sub, id))
                {
                    return false;
                }
            }

            return true;
        }

        return Walk(fitting, targetId)
            ? new SavedQueryImportPlan(newFolders, newViews, skipped, flattened, null)
            : Failed(QueryFolderProblem.TooMany);
    }

    private static (string Folder, string Name, string Base, SearchScope Scope, string Filter) Key(
        string folderId,
        string name,
        string? baseDn,
        SearchScope scope,
        string? filter) =>
        (folderId, name, (baseDn ?? string.Empty).ToUpperInvariant(), scope, LdapFilter.Wrap(filter ?? string.Empty));

    private static int CountFolders(SavedQueryBranch branch) => branch.Folders.Sum(f => 1 + CountFolders(f));

    /// <summary>Takes over the folders of a views file: id in the file → id here.</summary>
    private static Dictionary<string, string> ImportFolders(AppSettings settings, IReadOnlyList<SavedQueryFolder> folders)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal) { [SavedQueryFolders.RootId] = SavedQueryFolders.RootId };
        var file = SavedQueryFolders.Repair(folders);
        foreach (var folder in SavedQueryFolders.Subtree(file, SavedQueryFolders.RootId))
        {
            var parent = map.GetValueOrDefault(folder.ParentId, SavedQueryFolders.RootId);
            if (SavedQueryFolders.FindChild(settings.QueryFolders, parent, folder.Name) is { } existing)
            {
                map[folder.Id] = existing.Id;
            }
            else if (CheckNewFolder(settings.QueryFolders, parent) is null)
            {
                var id = settings.QueryFolders.Any(f => f.Id == folder.Id) ? SavedView.NewId() : folder.Id;
                settings.QueryFolders.Add(folder with { Id = id, ParentId = parent });
                map[folder.Id] = id;
            }
            else
            {
                map[folder.Id] = parent;
            }
        }

        return map;
    }
}
