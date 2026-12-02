using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.BatchEditing.Cards;

/// <summary>
/// A card window of the keyboard (design note docs/dev/phase3-card-lookup.md L3): what the window's keyboard behaviour and the
/// process-wide guard of stray scans need from the view model behind a scan box – the card walk
/// (<see cref="CardAssignmentViewModel"/>) and <em>Find card owner</em> (<see cref="CardOwnerLookupViewModel"/>). Rules (b),
/// (c), (d) and (f) of D4 hold for both: text typed anywhere in the window goes to the scan box, Enter or Tab ends the line,
/// a reader's second line end within 150 ms is dropped, and each line comes with its <see cref="KeyTiming"/>.
/// </summary>
/// <remarks>
/// Every member is a UI-thread member. A line, a stray scan and a missing line end are shown and never logged (rule 1).
/// </remarks>
public interface ICardScanTarget
{
    /// <summary>Scan or typed by timing (the settings' scan gap, or the gap a check scan learned).</summary>
    KeyboardLineClassifier Classifier { get; }

    /// <summary>
    /// The view model takes lines from the scan box: the walk on its Edit step with the settings pane and the typed entry closed,
    /// the lookup while it is open and its settings pane is closed. The view adds its own part (the scan box is loaded). A target
    /// that takes lines rejects one itself while it cannot use it (the people being read, the session ended).
    /// </summary>
    bool TakesLines { get; }

    /// <summary>The window has the keyboard (the view sets it): the ready note says <em>Paused</em> while another window has it.</summary>
    bool HasKeyboard { get; set; }

    /// <summary><em>End lines after a pause</em>: 300 ms of silence end a line (D4).</summary>
    bool EndLinesAfterPause { get; }

    /// <summary>Ctrl+Z of the window (<em>Undo last scan</em> of the walk); null for a window without one.</summary>
    IRelayCommand? UndoCommand { get; }

    /// <summary>One finished line of the scan box, the line end removed, with the time of each character.</summary>
    void SubmitLine(string text, KeyTiming timing);

    /// <summary>
    /// The guard stopped a scan (D5): in this window while it took no lines (<paramref name="otherWindowTitle"/> null), or in
    /// another window of the program, with what it could restore there. The title is shown, never logged.
    /// </summary>
    void ReportStrayScan(string? otherWindowTitle = null, CardStrayOutcome outcome = CardStrayOutcome.NotRestored);

    /// <summary>A scan-speed run of 8 or more characters, then 1 s of silence: the reader sends no line end (D4).</summary>
    void ReportNoLineEnd();
}
