using AdMng.Core.Extraction;

namespace AdMng.Presentation.Sheets;

/// <summary>
/// How the spreadsheet editor is opened (docs/dev/p3-sheet-editor.md 9): the selected objects of a list, in the list's order.
/// Which of them become rows is decided when they are read (users, computers, groups and contacts). The DNs live only here
/// and in the window.
/// </summary>
public sealed record SheetStart
{
    /// <param name="distinguishedNames">The selected objects. A name listed twice counts once.</param>
    public SheetStart(IEnumerable<string> distinguishedNames)
    {
        DistinguishedNames = new ExtractionSource.Objects(distinguishedNames).DistinguishedNames;
    }

    /// <summary>The objects, without repetitions, in the order given.</summary>
    public IReadOnlyList<string> DistinguishedNames { get; }

    /// <summary>A count; no DN.</summary>
    public override string ToString() => $"SheetStart({DistinguishedNames.Count} objects)";
}
