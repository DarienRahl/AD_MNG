using System.Windows.Input;

namespace AdMng.Presentation.BatchEditing.Cards;

/// <summary>How a note under the scan box looks and how it is announced (design note docs/dev/phase3-card-assignment.md D15).</summary>
public enum CardNoteKind
{
    /// <summary>A quiet note (<em>Same card again – ignored</em>), polite live region.</summary>
    Info,

    /// <summary><em>Digits only</em>, a stray scan, a question: assertive live region.</summary>
    Attention,

    /// <summary>A rejection or a conflict: assertive live region.</summary>
    Error,
}

/// <summary>A button of a note (<em>Move it here</em>, <em>Replace</em>, <em>Read input as decimal</em>…).</summary>
/// <param name="Label">The button's text.</param>
/// <param name="Command">What it does.</param>
/// <param name="Parameter">The command's parameter (a prefix to remove).</param>
public sealed record CardNoteAction(string Label, ICommand Command, object? Parameter = null)
{
    /// <summary>The label may hold a reader prefix: the command's type only.</summary>
    public override string ToString() => $"CardNoteAction {{ Command = {Command.GetType().Name} }}";
}

/// <summary>
/// A note under the scan box or a question of the walk (D3, D4, D6, D15): its look, the resource key it was built from and
/// its text, which may hold a card value or a name – shown, never logged (rule 1).
/// </summary>
/// <param name="Kind">The look and the live region.</param>
/// <param name="Key">The resource key of the main text (tests and diagnostics; never a value).</param>
/// <param name="Text">The text on screen.</param>
public sealed record CardWalkNote(CardNoteKind Kind, string Key, string Text)
{
    /// <summary>The buttons of the note.</summary>
    public IReadOnlyList<CardNoteAction> Actions { get; init; } = [];

    /// <summary>
    /// Builds the note again – in the UI language of that moment – when the walk can (D15): set for the notes and questions of
    /// the walk's own texts and arguments, null for a rejection whose reason was built elsewhere (it keeps its language until
    /// the next note).
    /// </summary>
    internal Func<CardWalkNote>? Rebuild { get; init; }

    /// <summary>The kind and the key only: the text may hold a card value or a name (rule 1).</summary>
    public override string ToString() => $"CardWalkNote {{ Kind = {Kind}, Key = {Key} }}";
}

/// <summary>
/// A row that turned out to be <em>In use</em> when the cards already assigned arrived (D3, late conflicts): the note stays
/// until it is dismissed.
/// </summary>
/// <param name="Row">The row.</param>
/// <param name="Text"><em>The card of Jan Kowalski (row 5) is already assigned to Anna Nowak</em>.</param>
public sealed record CardLateConflict(CardPersonRowViewModel Row, string Text)
{
    /// <summary>The row number only (rule 1).</summary>
    public override string ToString() => $"CardLateConflict {{ Row = {Row.Number} }}";
}

/// <summary>How the read of the cards already assigned stands (D12).</summary>
public enum CardIndexState
{
    /// <summary>Not read yet (the people are read first).</summary>
    NotRead,

    /// <summary>Being read: new scans are <em>Checking…</em>.</summary>
    Reading,

    /// <summary>Read: a scan is checked with a dictionary lookup.</summary>
    Ready,

    /// <summary>The read failed or was stopped: scans are <em>Not checked</em>, the preview checks again.</summary>
    Failed,
}

/// <summary>What the process-wide guard could undo of a scan that landed in another window (D5).</summary>
public enum CardStrayOutcome
{
    /// <summary>Nothing could be restored: <em>Check that window</em>.</summary>
    NotRestored,

    /// <summary>The text field (or the selection of a combo box) was restored: <em>The field was restored</em>.</summary>
    Restored,

    /// <summary>The run went into a password field, which is never read (rule 2).</summary>
    PasswordField,

    /// <summary>The run moved the selection of a list, which is not restored.</summary>
    ListSelection,
}

/// <summary>
/// The details of the row selected in the people list (D3: a click inspects, it does not make current): the current values
/// and, for <em>In use</em>, the holder, its DN, the stored value and how it matched.
/// </summary>
/// <param name="CurrentValues">The current values in one line, or <em>None</em>.</param>
/// <param name="Text">What the state means for this row (Already holds, Not found, Checking…, Not checked, In use), or null.</param>
public sealed record CardRowDetails(string CurrentValues, string? Text)
{
    /// <summary>For <em>In use</em>: the holder's name.</summary>
    public string? Holder { get; init; }

    /// <summary>For <em>In use</em>: the holder's DN (<em>Open holder</em>).</summary>
    public string? HolderDn { get; init; }

    /// <summary>For <em>In use</em>: the stored value that matched.</summary>
    public string? StoredValue { get; init; }

    /// <summary>For <em>In use</em>: how the stored value was read ("decimal, reversed").</summary>
    public string? Reading { get; init; }

    /// <summary>Directory data: nothing but whether there is a holder (rule 1).</summary>
    public override string ToString() => $"CardRowDetails {{ HasHolder = {HolderDn is not null} }}";
}

/// <summary>
/// The live preview of the settings pane (design note docs/dev/phase3-card-assignment.md D8): the last scan as the reader sent
/// it (invisible characters made visible), its bytes, the value in the draft's format, the largest gap between its characters
/// and the other formats – so the operator can match the number printed on a card. In memory only (rule 1).
/// </summary>
/// <param name="RawText">The line with spaces, tabs and control characters made visible.</param>
/// <param name="ByteCount">The bytes in the draft's input, or null when it does not parse.</param>
/// <param name="Value">The value in the draft's format, or null when it does not fit.</param>
/// <param name="LargestGap">The largest gap in milliseconds, or null for a line not timed key by key.</param>
/// <param name="OtherFormats">Every reading of the line.</param>
public sealed record CardLivePreview(string RawText, int? ByteCount, string? Value, int? LargestGap, IReadOnlyList<CardCheckReading> OtherFormats)
{
    /// <summary>Counts only: the texts are card values (rule 1).</summary>
    public override string ToString() => $"CardLivePreview {{ Bytes = {ByteCount}, Formats = {OtherFormats.Count} }}";
}
