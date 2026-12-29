namespace AdMng.Presentation.Extraction;

/// <summary>
/// How the value extraction window is opened: with the source preset from where it was opened (a container, a saved view, a
/// group or the selection of a list). The selection lives only here and in the window.
/// </summary>
public sealed record ExtractValuesStart
{
    private ExtractValuesStart(ExtractionSourceKind kind)
    {
        Kind = kind;
    }

    public ExtractionSourceKind Kind { get; }

    /// <summary>The container or group (DN of the window's domain), null for the other kinds.</summary>
    public string? Dn { get; private init; }

    /// <summary>The saved view.</summary>
    public string? ViewId { get; private init; }

    /// <summary>The selected objects, in the order of the list.</summary>
    public IReadOnlyList<string> Selection { get; private init; } = [];

    public static ExtractValuesStart ForContainer(string containerDn)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(containerDn);
        return new(ExtractionSourceKind.Container) { Dn = containerDn };
    }

    public static ExtractValuesStart ForSavedView(string viewId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(viewId);
        return new(ExtractionSourceKind.SavedView) { ViewId = viewId };
    }

    public static ExtractValuesStart ForGroup(string groupDn)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupDn);
        return new(ExtractionSourceKind.Group) { Dn = groupDn };
    }

    public static ExtractValuesStart ForSelection(IEnumerable<string> distinguishedNames)
    {
        ArgumentNullException.ThrowIfNull(distinguishedNames);
        return new(ExtractionSourceKind.Selection) { Selection = [.. distinguishedNames] };
    }

    /// <summary>The kind and a count: no DN.</summary>
    public override string ToString() => $"ExtractValuesStart({Kind}, {Selection.Count} selected)";
}
