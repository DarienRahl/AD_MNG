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
/// <para>While the window's keyboard behaviour takes the lines (<see cref="Behaviors.CardScanInput"/>, D4), it puts every
/// character of the scan box in itself, timed by the one clock of the input hook (<see cref="Insert"/>), and ends the line on
/// Enter or Tab wherever the focus is (<see cref="End"/>); the box's own handlers below then see nothing. They take the text
/// input and the keys raised on the box itself, and always those of the typed entry. Nothing is logged: the text is a card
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

    /// <summary>The box holds a line.</summary>
    internal bool HasText => _box.Text.Length > 0;

    /// <summary>The timing of the line so far: none once it changed other than key by key.</summary>
    internal KeyTiming Timing => _untimed ? KeyTiming.None : new KeyTiming(_timestamps);

    /// <summary>
    /// Puts text the window's keyboard behaviour took into the box (D4 b): at the caret when it was aimed at the box, else at the
    /// end of the line, each character timed at <paramref name="timestamp"/>.
    /// </summary>
    internal void Insert(string text, int timestamp, bool atCaret)
    {
        ArgumentNullException.ThrowIfNull(text);
        Put(text, atCaret ? _box.SelectionStart : _box.Text.Length, atCaret ? _box.SelectionLength : 0, timestamp);
    }

    /// <summary>Ends the line: its text and its timing go to the walk. False for an empty box, which ends nothing.</summary>
    internal bool End()
    {
        if (_box.Text.Length == 0)
        {
            return false;
        }

        var text = _box.Text;
        var timing = Timing;
        _timestamps.Clear();
        _untimed = false;
        if (_clearOnEnd)
        {
            _box.Clear();
        }

        _submit(text, timing);
        return true;
    }

    /// <summary>Drops the line without ending it (a line the reader did not end, D4).</summary>
    internal void Clear() => _box.Clear();

    private void OnPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        var text = e.Text;
        if (string.IsNullOrEmpty(text) || !_box.IsEnabled || _box.IsReadOnly || text.Any(char.IsControl))
        {
            return;
        }

        Put(text, _box.SelectionStart, _box.SelectionLength, e.Timestamp);
        e.Handled = true;
    }

    /// <summary>Puts <paramref name="text"/> in the place of <paramref name="length"/> characters at <paramref name="start"/>, each character timed.</summary>
    private void Put(string text, int start, int length, int timestamp)
    {
        _inserting = true;
        try
        {
            _box.Text = _box.Text.Remove(start, length).Insert(start, text);
        }
        finally
        {
            _inserting = false;
        }

        _box.CaretIndex = start + text.Length;
        for (var i = 0; i < text.Length; i++)
        {
            _timestamps.Add(timestamp);
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var ends = e.Key == Key.Enter || (_tabEndsTheLine && e.Key == Key.Tab);
        if (ends && Keyboard.Modifiers == ModifierKeys.None && End())
        {
            e.Handled = true;
        }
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
