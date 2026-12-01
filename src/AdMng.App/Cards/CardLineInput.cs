using System.Windows.Controls;
using System.Windows.Input;
using AdMng.Presentation.BatchEditing.Cards;

namespace AdMng.App.Cards;

/// <summary>
/// The line of one text box of the card step (design note docs/dev/phase3-card-assignment.md D4): the characters come from text
/// input, each with its <see cref="InputEventArgs.Timestamp"/>, and Enter (in the scan box also Tab) ends the line
/// when the box holds text. The line and its timing go to the walk, which tells a scan from a typed line by them
/// (<see cref="KeyboardLineClassifier"/>).
/// </summary>
/// <remarks>
/// <para>The box inserts nothing itself: this class puts every text input at the caret and marks it handled, so each character
/// is timed exactly once. A change that did not come key by key – a paste, a drop, Backspace, Delete, a cut – makes the line
/// untimed until the box is empty again: it goes on without timing (<see cref="KeyTiming.None"/>), and the walk takes it as
/// typed (D4), also when the box still holds as many timestamps as characters (a paste over a selection of its own length).</para>
/// <para>This is the line end only (unit 4, first half). The keyboard behaviour of D4 – the focus after every action, text
/// aimed at another control moved to the scan box, the echo of a line end within 150 ms, a reader that sends no line end – and
/// the guard of D5 are the second half (<c>CardScanInput</c>, <c>CardScanGuard</c>). Nothing is logged: the text is a card
/// value (rule 1).</para>
/// </remarks>
internal sealed class CardLineInput
{
    private readonly TextBox _box;
    private readonly bool _tabEndsTheLine;
    private readonly bool _clearOnEnd;
    private readonly Action<string, KeyTiming> _submit;
    private readonly List<int> _timestamps = [];

    // A text input of this class is being put into the box (its own change, timed).
    private bool _inserting;

    // The box changed other than key by key since it was last empty: the line has no timing.
    private bool _untimed;

    /// <param name="box">The text box.</param>
    /// <param name="tabEndsTheLine">Tab ends the line too (the scan box: a reader may end its lines with Tab, D4 (c)).</param>
    /// <param name="clearOnEnd">The box is emptied when the line ends (the scan box); else the walk empties it when it takes the line.</param>
    /// <param name="submit">Takes the finished line and its timing.</param>
    public CardLineInput(TextBox box, bool tabEndsTheLine, bool clearOnEnd, Action<string, KeyTiming> submit)
    {
        _box = box ?? throw new ArgumentNullException(nameof(box));
        _submit = submit ?? throw new ArgumentNullException(nameof(submit));
        _tabEndsTheLine = tabEndsTheLine;
        _clearOnEnd = clearOnEnd;
        _box.PreviewTextInput += OnPreviewTextInput;
        _box.PreviewKeyDown += OnPreviewKeyDown;
        _box.TextChanged += OnTextChanged;
    }

    /// <summary>How many characters of the line were timed (tests).</summary>
    internal int TimedCount => _timestamps.Count;

    private void OnPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        var text = e.Text;
        if (string.IsNullOrEmpty(text) || !_box.IsEnabled || _box.IsReadOnly || text.Any(char.IsControl))
        {
            return;
        }

        var start = _box.SelectionStart;
        _inserting = true;
        try
        {
            _box.Text = _box.Text.Remove(start, _box.SelectionLength).Insert(start, text);
        }
        finally
        {
            _inserting = false;
        }

        _box.CaretIndex = start + text.Length;
        for (var i = 0; i < text.Length; i++)
        {
            _timestamps.Add(e.Timestamp);
        }

        e.Handled = true;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var ends = e.Key == Key.Enter || (_tabEndsTheLine && e.Key == Key.Tab);
        if (!ends || Keyboard.Modifiers != ModifierKeys.None || _box.Text.Length == 0)
        {
            return;
        }

        var text = _box.Text;
        var timing = _untimed ? KeyTiming.None : new KeyTiming(_timestamps);
        _timestamps.Clear();
        _untimed = false;
        if (_clearOnEnd)
        {
            _box.Clear();
        }

        e.Handled = true;
        _submit(text, timing);
    }

    /// <summary>
    /// An empty box starts a new line (cleared by the walk, by Undo or by the end of a line); any other change that is not a
    /// text input of this class leaves the line without timing.
    /// </summary>
    private void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_box.Text.Length == 0)
        {
            _timestamps.Clear();
            _untimed = false;
        }
        else if (!_inserting)
        {
            _untimed = true;
        }
    }
}
