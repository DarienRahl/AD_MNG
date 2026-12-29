namespace AdMng.Core.SavedQueries;

/// <summary>Why a saved query file cannot be used at all.</summary>
public enum SavedQueryFileProblem
{
    /// <summary>The file is larger than <see cref="AducSavedQueryXml.MaxFileBytes"/>.</summary>
    TooLarge,

    /// <summary>Not XML that is read: not well formed, a DTD, nested too deeply or not valid in its encoding.</summary>
    NotXml,

    /// <summary>More queries than <see cref="AducSavedQueryXml.MaxQueries"/> or more folders than <see cref="SavedQueryFolders.MaxFolders"/>.</summary>
    TooMany,

    /// <summary>No query was found.</summary>
    NoQuery,
}

/// <summary>
/// A saved query file that cannot be used. It carries the problem code only, never a parser message, an inner exception or
/// text of the file, so it can be logged.
/// </summary>
public sealed class SavedQueryFileException : Exception
{
    public SavedQueryFileException(SavedQueryFileProblem problem)
        : base($"The saved query file cannot be used: {problem}.")
    {
        Problem = problem;
    }

    public SavedQueryFileProblem Problem { get; }
}
