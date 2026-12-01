using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using AdMng.Presentation.BatchEditing.Cards;

namespace AdMng.App.Services;

/// <summary>What the guard does with a key (design note docs/dev/phase3-card-assignment.md D4, D5).</summary>
internal enum StrayKeyVerdict
{
    /// <summary>The key goes where it was aimed.</summary>
    Pass,

    /// <summary>
    /// A Space inside a run at reader speed aimed at something that is no text field: the key is not raised (no button, check
    /// box or list sees it), while its character still comes as text (<see cref="PreProcessInputEventArgs.Cancel"/>).
    /// </summary>
    Cancel,

    /// <summary>The rest of a stopped run - a second line end of the reader (Enter+Tab, Tab+Enter, a repeat): handled, gone.</summary>
    Drop,

    /// <summary>The line end of a run at reader speed: handled, the field restored, the stray scan reported.</summary>
    Stop,
}

/// <summary>
/// The runs of characters typed into the fields of the windows the guard watches (design note
/// docs/dev/phase3-card-assignment.md D5): every window of the program but a card window that takes lines, and a card window
/// outside that state (another step, the settings pane, the typed entry's other controls). One run at a time: the characters
/// that arrive in one field with no gap larger than the scan gap. When an Enter or Tab comes within the scan gap after a run of at
/// least <see cref="MinimumRun"/> characters, it ends a scan: the key is handled - no OK, no default button, no list opens its
/// row - the field gets back what it held before the run's first character, and the rest of the run (a second line end) is
/// dropped.
/// </summary>
/// <remarks>
/// The snapshot of a field lives in memory only, for the run, and nothing of it is ever logged (rule 1): a slower key starts a
/// new run and drops it, and a run no key came for in <see cref="Lifetime"/> - it can no longer end a scan - is dropped with it
/// (<see cref="Expire"/>, which the guard calls on every input of the process and on a timer), so neither the field nor its
/// window nor its text is kept after the run (under a second).
/// A <see cref="PasswordBox"/> is never read (rule 2), and the selection of a list is not restored: the outcome says so. A
/// restore keeps the field's bindings: a field shown OneWay goes on following its source, and a TwoWay source gets the old
/// value back as typing would give it.
/// </remarks>
internal sealed class StrayScanRuns
{
    // How far up the trees a walk goes at most: a popup placed on an element of its own content would make the walk a circle.
    private const int MaxDepth = 1_000;

    private readonly List<int> _times = [];
    private DependencyObject? _field;
    private FieldSnapshot? _snapshot;

    // When a run's line end was stopped (or the last of its rest dropped): what follows within the echo window is its rest.
    private int? _stoppedAt;

    /// <param name="minimumRun">The shortest run whose line end is stopped: 6 in other windows, 4 in the card window (D5).</param>
    public StrayScanRuns(int minimumRun)
    {
        MinimumRun = minimumRun;
    }

    /// <summary>The shortest run whose line end is stopped.</summary>
    public int MinimumRun { get; }

    /// <summary>The field the last run was typed into (tests), or null.</summary>
    internal DependencyObject? Field => _field;

    /// <summary>The characters of the run so far (tests).</summary>
    internal int Count => _times.Count;

    /// <summary>A run is followed: its field and its snapshot are held until it ends.</summary>
    internal bool HoldsRun => _field is not null || _times.Count > 0;

    /// <summary>
    /// How long after its last character a run is kept, in milliseconds: its line end must come within the scan gap, and the echo
    /// window gives the timer of the guard room; after that the run can end no scan.
    /// </summary>
    public static int Lifetime(KeyboardLineClassifier classifier)
    {
        ArgumentNullException.ThrowIfNull(classifier);
        return classifier.ScanGap + KeyboardLineClassifier.LineEndEchoWindow;
    }

    /// <summary>
    /// Forgets the run and its snapshot when <see cref="Lifetime"/> has passed since its last character at
    /// <paramref name="now"/>: nothing is restored (a run that ends no scan is the operator's typing). True when a run was
    /// forgotten. The end of a stopped run (its echo window) is kept: it holds no field.
    /// </summary>
    public bool Expire(int now, KeyboardLineClassifier classifier)
    {
        if (!HoldsRun || (_times.Count > 0 && Gap(_times[^1], now) < Lifetime(classifier)))
        {
            return false;
        }

        Reset();
        return true;
    }

    /// <summary>
    /// A text input aimed at <paramref name="target"/> at <paramref name="now"/>: it extends the run of its field or starts a new
    /// one (the field's snapshot is taken now, before the input changes it). True when it is the rest of a stopped run and must
    /// be dropped.
    /// </summary>
    public bool OnText(DependencyObject target, string text, int now, KeyboardLineClassifier classifier)
    {
        if (_stoppedAt is { } stopped && KeyboardLineClassifier.IsLineEndEcho(stopped, now))
        {
            _stoppedAt = now;
            return true;
        }

        _stoppedAt = null;
        var field = FieldOf(target);
        if (!ReferenceEquals(field, _field) || _times.Count == 0 || Gap(_times[^1], now) > classifier.ScanGap)
        {
            Reset();
            _field = field;
            _snapshot = FieldSnapshot.Take(field);
        }

        for (var i = 0; i < text.Length; i++)
        {
            _times.Add(now);
        }

        return false;
    }

    /// <summary>
    /// A key aimed at <paramref name="target"/> at <paramref name="now"/>. <paramref name="outcome"/> says, for
    /// <see cref="StrayKeyVerdict.Stop"/>, what became of the field.
    /// </summary>
    public StrayKeyVerdict OnKeyDown(DependencyObject target, Key key, ModifierKeys modifiers, int now, KeyboardLineClassifier classifier, out CardStrayOutcome outcome)
    {
        outcome = CardStrayOutcome.NotRestored;
        if (modifiers != ModifierKeys.None)
        {
            return StrayKeyVerdict.Pass;
        }

        if (key is Key.Enter or Key.Tab)
        {
            if (_stoppedAt is { } stopped && KeyboardLineClassifier.IsLineEndEcho(stopped, now))
            {
                _stoppedAt = now;
                return StrayKeyVerdict.Drop;
            }

            _stoppedAt = null;
            var ends = ReferenceEquals(FieldOf(target), _field) && classifier.EndsScanRun(new KeyTiming(_times), now, MinimumRun);
            var snapshot = _snapshot;
            Reset();
            if (!ends)
            {
                return StrayKeyVerdict.Pass;
            }

            outcome = snapshot?.Restore() ?? CardStrayOutcome.NotRestored;
            _stoppedAt = now;
            return StrayKeyVerdict.Stop;
        }

        // A Space inside a run at reader speed: harmless in a text field, a press anywhere else (D5).
        if (key == Key.Space && !IsTextField(target) && ReferenceEquals(FieldOf(target), _field)
            && classifier.IsScanRun(new KeyTiming(_times), 2) && _times.Count > 0 && Gap(_times[^1], now) <= classifier.ScanGap)
        {
            return StrayKeyVerdict.Cancel;
        }

        return StrayKeyVerdict.Pass;
    }

    /// <summary>The milliseconds from <paramref name="from"/> to <paramref name="to"/> of the tick count (unchecked: its wrap does not matter); a step back is no gap.</summary>
    internal static int Gap(int from, int to) => Math.Max(unchecked(to - from), 0);

    /// <summary>Forgets the run and its snapshot.</summary>
    public void Reset()
    {
        _times.Clear();
        _field = null;
        _snapshot = null;
    }

    /// <summary>
    /// The field of an element the keyboard aims at: a combo box for its text box, its items and its drop-down; a list (a
    /// selector or a tree) for its items - type-ahead moves the focus from item to item, and the run must stay one; anything
    /// else is itself.
    /// </summary>
    internal static DependencyObject FieldOf(DependencyObject target)
    {
        if (target is TextBox { TemplatedParent: ComboBox combo })
        {
            return combo;
        }

        if (target is ListBoxItem or TreeViewItem or ComboBoxItem or DataGridCell or DataGridRow)
        {
            var steps = 0;
            for (var current = Up(target); current is not null && steps++ < MaxDepth; current = Up(current))
            {
                if (current is Selector or TreeView)
                {
                    return current;
                }
            }
        }

        return target;
    }

    /// <summary>A field that takes text: a text box (also of a date picker or an editable combo box) or a password box.</summary>
    internal static bool IsTextField(DependencyObject target) => target is TextBoxBase or PasswordBox;

    /// <summary>
    /// The window of an element, also of one in a popup (a context menu, the drop-down of a combo box): through the element the
    /// popup belongs to. Null when there is none.
    /// </summary>
    internal static Window? WindowOf(DependencyObject? element)
    {
        var steps = 0;
        for (var current = element; current is not null && steps++ < MaxDepth; current = Up(current))
        {
            if (current is Window window)
            {
                return window;
            }
        }

        return null;
    }

    /// <summary>One step up: from a context menu or a popup to what it was opened for, else the visual, then the logical parent.</summary>
    internal static DependencyObject? Up(DependencyObject current) => current switch
    {
        ContextMenu { PlacementTarget: { } target } => target,
        ToolTip { PlacementTarget: { } target } => target,
        Popup { PlacementTarget: { } target } => target,
        FrameworkElement { Parent: Popup popup } => popup,
        Visual or Visual3D when VisualTreeHelper.GetParent(current) is { } parent => parent,
        _ => LogicalTreeHelper.GetParent(current) ?? (current as FrameworkElement)?.TemplatedParent,
    };

    /// <summary>What a field held when a run started, and how to put it back.</summary>
    private sealed class FieldSnapshot
    {
        private readonly CardStrayOutcome _outcome;
        private readonly Action? _restore;

        private FieldSnapshot(CardStrayOutcome outcome, Action? restore)
        {
            _outcome = outcome;
            _restore = restore;
        }

        /// <remarks>
        /// The restore writes current values (<see cref="DependencyObject.SetCurrentValue"/>), never local ones, and only what
        /// changed: a local value would replace a OneWay binding - the field would stop following its view model and show a
        /// stale value - while a current value keeps every binding and reaches a TwoWay source as typing does. A read-only text
        /// box is never written: typing cannot change it.
        /// </remarks>
        public static FieldSnapshot Take(DependencyObject field)
        {
            switch (field)
            {
                case PasswordBox:
                    return new FieldSnapshot(CardStrayOutcome.PasswordField, null);
                case TextBox { IsReadOnly: true }:
                    return new FieldSnapshot(CardStrayOutcome.Restored, null);
                case TextBox box:
                    {
                        var (text, start, length) = (box.Text, box.SelectionStart, box.SelectionLength);
                        return new FieldSnapshot(CardStrayOutcome.Restored, () =>
                        {
                            if (!string.Equals(box.Text, text, StringComparison.Ordinal))
                            {
                                box.SetCurrentValue(TextBox.TextProperty, text);
                            }

                            box.Select(Math.Min(start, text.Length), Math.Min(length, Math.Max(text.Length - start, 0)));
                        });
                    }

                case ComboBox combo:
                    {
                        var (index, text, editable) = (combo.SelectedIndex, combo.Text, combo.IsEditable);
                        return new FieldSnapshot(CardStrayOutcome.Restored, () =>
                        {
                            if (combo.SelectedIndex != index)
                            {
                                combo.SetCurrentValue(Selector.SelectedIndexProperty, index);
                            }

                            if (editable && !string.Equals(combo.Text, text, StringComparison.Ordinal))
                            {
                                combo.SetCurrentValue(ComboBox.TextProperty, text);
                            }
                        });
                    }

                case Selector or TreeView:
                    return new FieldSnapshot(CardStrayOutcome.ListSelection, null);
                default:
                    return new FieldSnapshot(CardStrayOutcome.NotRestored, null);
            }
        }

        /// <summary>Puts the field back where it can; what became of it.</summary>
        public CardStrayOutcome Restore()
        {
            _restore?.Invoke();
            return _outcome;
        }

        public override string ToString() => $"FieldSnapshot {{ Outcome = {_outcome} }}";
    }

    public override string ToString() => $"StrayScanRuns {{ MinimumRun = {MinimumRun}, Count = {Count} }}";
}
