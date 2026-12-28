namespace AdMng.Core.Sheets;

/// <summary>
/// What a paste did (docs/dev/p3-sheet-editor.md 5): the cells it wrote and counts of what it skipped. It holds positions and
/// counts only.
/// </summary>
public sealed record SheetPasteResult
{
    /// <summary>The cells whose value changed (one undo step).</summary>
    public IReadOnlyList<SheetCellRef> Cells { get; init; } = [];

    /// <summary>Read-only cells with a pasted value.</summary>
    public int ReadOnly { get; init; }

    /// <summary>Excel error values (<c>#N/D!</c>).</summary>
    public int Errors { get; init; }

    /// <summary>Values over the attribute's length limit.</summary>
    public int TooLong { get; init; }

    /// <summary>Pasted values in scientific notation (written and marked).</summary>
    public int Scientific { get; init; }

    /// <summary>Values beyond the last row or column: a paste adds neither.</summary>
    public int Outside { get; init; }

    /// <summary>
    /// The first row whose pasted name differs, when the block starts in the name column: then nothing was pasted
    /// (a list sorted in Excel would land on the wrong objects); null otherwise.
    /// </summary>
    public int? MismatchRow { get; init; }

    /// <summary>Cells written.</summary>
    public int Written => Cells.Count;

    /// <summary>The block was refused as a whole.</summary>
    public bool Rejected => MismatchRow is not null;

    public override string ToString() =>
        $"SheetPasteResult(written {Written}, read-only {ReadOnly}, errors {Errors}, too long {TooLong}, outside {Outside})";
}
