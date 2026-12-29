using AdMng.Core.Directory;

namespace AdMng.Core.SavedQueries;

/// <summary>One saved query as it is written to or read from a file.</summary>
/// <param name="Name">The name; queries of one folder may share it.</param>
/// <param name="Description">The description, or null.</param>
/// <param name="BaseDn">The search base: a DN, possibly with <c>{domain}</c> (<see cref="Ldap.DistinguishedName.DomainPlaceholder"/>).</param>
/// <param name="Scope">One level or subtree (<see cref="SearchScope.Base"/> is not a saved query scope).</param>
/// <param name="Filter">The LDAP filter, in parentheses.</param>
public sealed record SavedQueryDefinition(string Name, string? Description, string BaseDn, SearchScope Scope, string Filter);

/// <summary>A folder with its subfolders and queries, as it is exchanged in a file (no ids).</summary>
/// <param name="Name">The folder name; empty for the unnamed top of a file.</param>
/// <param name="Folders">The subfolders.</param>
/// <param name="Queries">The queries of this folder.</param>
public sealed record SavedQueryBranch(string Name, IReadOnlyList<SavedQueryBranch> Folders, IReadOnlyList<SavedQueryDefinition> Queries)
{
    /// <summary>
    /// The branch with at most <paramref name="folderLevels"/> levels of subfolders: what is deeper moves into the last
    /// level that is allowed (0 = every query of the branch in this folder). A file may nest folders deeper than
    /// <see cref="SavedQueryFolders.MaxDepth"/> allows below the folder that it is imported into.
    /// </summary>
    public SavedQueryBranch Flatten(int folderLevels)
    {
        if (folderLevels > 0)
        {
            return this with { Folders = [.. Folders.Select(f => f.Flatten(folderLevels - 1))] };
        }

        return this with { Folders = [], Queries = [.. AllQueries()] };
    }

    private IEnumerable<SavedQueryDefinition> AllQueries() => Queries.Concat(Folders.SelectMany(f => f.AllQueries()));
}

/// <summary>Why one query of a file cannot be taken over.</summary>
public enum SavedQueryRejectionReason
{
    /// <summary>No LDAP filter was found.</summary>
    NoFilter,

    /// <summary>The filter is not a valid LDAP filter.</summary>
    BadFilter,

    /// <summary>The filter is longer than <see cref="AducSavedQueryXml.MaxFilterLength"/>.</summary>
    FilterTooLong,

    /// <summary>The search base is no distinguished name.</summary>
    BadBaseDn,
}

/// <summary>A query of a file that was not taken over.</summary>
/// <param name="Name">Its name (the default name when it has none).</param>
/// <param name="Reason">Why.</param>
public sealed record SavedQueryRejection(string Name, SavedQueryRejectionReason Reason);

/// <summary>What a file holds.</summary>
/// <param name="Root">The top of the file with all accepted queries and their folders.</param>
/// <param name="Rejected">The queries that were not taken over, in file order.</param>
/// <param name="QueryCount">The number of accepted queries.</param>
public sealed record SavedQueryImport(SavedQueryBranch Root, IReadOnlyList<SavedQueryRejection> Rejected, int QueryCount);
