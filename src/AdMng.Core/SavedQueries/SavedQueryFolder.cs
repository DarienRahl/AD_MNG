namespace AdMng.Core.SavedQueries;

/// <summary>A folder of the tree node <em>Saved queries</em>. Persisted in settings: names and ids only.</summary>
/// <param name="Id">Stable id, compared ordinally (never <see cref="SavedQueryFolders.RootId"/>).</param>
/// <param name="Name">The name, unique among the siblings (case ignored).</param>
/// <param name="ParentId">The id of the parent folder, or <see cref="SavedQueryFolders.RootId"/>.</param>
public sealed record SavedQueryFolder(string Id, string Name, string ParentId);
