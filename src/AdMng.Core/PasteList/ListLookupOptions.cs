using AdMng.Core.Extraction;

namespace AdMng.Core.PasteList;

/// <summary>How a list is looked up (docs/dev/p3-paste-list.md 4 and 5).</summary>
public sealed record ListLookupOptions
{
    /// <summary>Users, computers, groups and contacts.</summary>
    public const ExtractionObjectTypes AllTypes = ExtractionObjectTypes.Users | ExtractionObjectTypes.Computers
        | ExtractionObjectTypes.Groups | ExtractionObjectTypes.Contacts;

    /// <summary>The object types looked for.</summary>
    public ExtractionObjectTypes Types { get; init; } = AllTypes;

    /// <summary>What the list holds.</summary>
    public ListContent Content { get; init; } = ListContent.Automatic;

    /// <summary>The page size of the searches (<c>AppSettings.PageSize</c>).</summary>
    public int PageSize { get; init; } = 500;
}
