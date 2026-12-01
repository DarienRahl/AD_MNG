using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using AdMng.App.Cards;
using AdMng.App.Services;
using AdMng.Presentation.BatchEditing.Cards;

namespace AdMng.App.Behaviors;

/// <summary>
/// The keyboard of a card window (design note docs/dev/phase3-card-assignment.md D4): a reader in keyboard emulation types a card's
/// number and a line end into whatever has the focus, so the window - not the step - decides where every key goes. Set on the
/// batch editor's window (<c>b:CardScanInput.Walk="{Binding Cards}"</c>; null outside Cards mode). The process-wide guard
/// (<see cref="CardScanGuard"/>, the one input hook of the program) hands this window's keys and text inputs to
/// <see cref="Process"/> before any element sees them.
/// </summary>
/// <remarks>
/// <para><b>Taking lines</b> - the Edit step shown, the settings pane and the typed entry closed (the walk itself rejects a line
/// while its people are read, with a question pending or after the session ended, and the check scan takes its reads there):
/// (b) every character typed anywhere in the window - a button, the people list, the footer's Close or Preview, an open context
/// menu - goes to the scan box and the focus follows; while the box holds a line a Space aimed elsewhere is not raised as a key, so
/// no button, check box or list sees it, and its character joins the line; (c) Enter or Tab ends the line wherever the focus is;
/// (d) an Enter or Tab with an empty box within 150 ms of the last line end is a reader's suffix or repeat and is dropped, any
/// other goes to the focused control - an isolated Space still presses a focused button; (e) Ctrl+Z is <em>Undo last scan</em>
/// before any box sees it; (f) each character is timed by the hook's clock and the walk gets the line with its
/// <see cref="KeyTiming"/>. A reader that sends no line end - a run of 8 or more characters at reader speed, then 1 s of silence -
/// is reported (the line is dropped), and with <em>End lines after a pause</em> 300 ms of silence ends the line.</para>
/// <para><b>Not taking lines</b> - another step (Preview, Executing, Results), the settings pane, the typed entry's other controls:
/// the window is guarded like the other windows of the program (<see cref="StrayScanRuns"/>), with 4 characters enough for a
/// run: a scan's Space presses nothing, its line end is handled, the field it went into gets back what it held, and the walk
/// says <em>A card was read while the window was not ready – it was not used</em> with the attention tone. The typed entry's
/// own box keeps its line end: the walk rejects a line at reader speed there.</para>
/// <para><b>The focus</b> goes to the scan box when the window is activated and after every click (a button, a check box) while
/// the window takes lines and still has the keyboard - a click that opened another window leaves the keyboard there (D3, D4 a);
/// the step focuses the box itself when it is loaded or when the box, the entry or the pane appears.
/// <see cref="CardAssignmentViewModel.HasKeyboard"/> follows the activation: the ready note says <em>Paused – this window does
/// not have the keyboard</em> while another window has it.</para>
/// </remarks>
public sealed class CardScanInput
{
    /// <summary>The walk of the window; set on a <see cref="Window"/>, null for a window that assigns no cards.</summary>
    public static readonly DependencyProperty WalkProperty = DependencyProperty.RegisterAttached(
        "Walk", typeof(CardAssignmentViewModel), typeof(CardScanInput), new PropertyMetadata(null, OnWalkChanged));

    private static readonly DependencyProperty InputProperty = DependencyProperty.RegisterAttached(
        "Input", typeof(CardScanInput), typeof(CardScanInput), new PropertyMetadata(null));

    private readonly StrayScanRuns _runs = new(KeyboardLineClassifier.MinScanLength);
    private readonly DispatcherTimer _silence;
    private CardWalkView? _view;

    // The time of the last line end of the scan box (or of a suffix dropped after it): an Enter or Tab with an empty box within the
    // echo window is dropped (D4 d).
    private int? _lineEnd;
    private bool _registered;
    private bool _closed;

    private CardScanInput(Window window, CardAssignmentViewModel walk)
    {
        Window = window;
        Walk = walk;
        _silence = new DispatcherTimer(DispatcherPriority.Input, window.Dispatcher);
        _silence.Tick += OnSilence;
        window.Loaded += OnLoaded;
        window.Activated += OnActivated;
        window.Deactivated += OnDeactivated;
        window.Closed += OnClosed;
        window.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnClick), handledEventsToo: true);
        walk.HasKeyboard = window.IsActive;
        if (window.IsLoaded)
        {
            Register();
        }
    }

    /// <summary>The card window.</summary>
    internal Window Window { get; }

    /// <summary>The walk of the window.</summary>
    internal CardAssignmentViewModel Walk { get; }

    /// <summary>Scan or typed, with the window's scan gap.</summary>
    internal KeyboardLineClassifier Classifier => Walk.Classifier;

    /// <summary>The card step shown, or null.</summary>
    internal CardWalkView? View => _view;

    /// <summary>
    /// Lines go to the scan box: the step is loaded and shown, the settings pane and the typed entry are closed (the walk rejects a
    /// line itself while it cannot take one: its people being read, a question, the end of the session).
    /// </summary>
    internal bool TakesLines => !_closed && _view is not null && Walk.IsShown && !Walk.IsSettingsOpen && !Walk.IsTypedEntryOpen;

    /// <summary>The runs typed into this window while it takes no lines (tests).</summary>
    internal StrayScanRuns Runs => _runs;

    /// <summary>Whether the silence after the last character is being waited for (tests).</summary>
    internal bool IsWaitingForSilence => _silence.IsEnabled;

    public static CardAssignmentViewModel? GetWalk(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (CardAssignmentViewModel?)element.GetValue(WalkProperty);
    }

    public static void SetWalk(DependencyObject element, CardAssignmentViewModel? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(WalkProperty, value);
    }

    /// <summary>The keyboard behaviour of <paramref name="element"/>'s window, or null (no card window).</summary>
    internal static CardScanInput? Of(DependencyObject? element) =>
        StrayScanRuns.WindowOf(element) is { } window ? window.GetValue(InputProperty) as CardScanInput : null;

    /// <summary>The card step of the window was loaded: its scan box takes the lines.</summary>
    internal void Attach(CardWalkView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        _view = view;
    }

    /// <summary>The card step was unloaded.</summary>
    internal void Detach(CardWalkView view)
    {
        if (ReferenceEquals(_view, view))
        {
            _view = null;
            _silence.Stop();
        }
    }

    /// <summary>
    /// A key or a text input aimed at this window (or at one of its popups), before any element sees it, timed at
    /// <paramref name="now"/> (the guard's clock).
    /// </summary>
    internal void Process(PreProcessInputEventArgs e, InputEventArgs input, DependencyObject target, int now)
    {
        ArgumentNullException.ThrowIfNull(e);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(target);
        if (_closed)
        {
            return;
        }

        if (TakesLines && _view is { } view)
        {
            switch (input)
            {
                case TextCompositionEventArgs text when CardScanGuard.IsPrintable(text.Text):
                    TakeText(view, text, target, now);
                    break;
                case KeyEventArgs key:
                    TakeKey(e, view, key, target, now);
                    break;
            }

            return;
        }

        // The typed entry ends its own line, and the walk rejects a line at reader speed there (D4).
        if (Walk.IsTypedEntryOpen && _view is { } entry && ReferenceEquals(target, entry.TypedBox))
        {
            return;
        }

        switch (input)
        {
            case TextCompositionEventArgs text when CardScanGuard.IsPrintable(text.Text):
                if (_runs.OnText(target, text.Text, now, Classifier))
                {
                    text.Handled = true;
                }

                break;
            case KeyEventArgs key:
                var verdict = _runs.OnKeyDown(target, CardScanGuard.KeyOf(key), CardScanGuard.Modifiers(), now, Classifier, out _);
                CardScanGuard.Apply(e, key, verdict);
                if (verdict == StrayKeyVerdict.Stop)
                {
                    // The field the run went into got back what it held; the note says that the card was not used.
                    Walk.ReportStrayScan();
                }

                break;
        }
    }

    /// <summary>
    /// A stray scan in another window of the program (D5): the walk says where it went and what became of it, with the attention
    /// tone, and the window comes to the front (not over a modal dialog, which is in front for a reason).
    /// </summary>
    internal void ReportStrayScan(string otherWindowTitle, CardStrayOutcome outcome)
    {
        if (_closed)
        {
            return;
        }

        Walk.ReportStrayScan(otherWindowTitle, outcome);
        _ = Window.Dispatcher.BeginInvoke(DispatcherPriority.Input, BringToFront);
    }

    /// <summary>
    /// The silence after the last character of the scan box at <paramref name="now"/> (D4): with <em>End lines after a pause</em>
    /// 300 ms end the line; else a run of 8 or more characters at reader speed followed by 1 s is a reader that sends no line end
    /// - the note says so and offers the option, and the line is dropped (the next scan would be joined to it).
    /// </summary>
    internal void CheckSilence(int now)
    {
        if (!TakesLines || _view is not { } view || !view.ScanLine.HasText)
        {
            return;
        }

        var timing = view.ScanLine.Timing;
        if (Walk.EndLinesAfterPause)
        {
            if (KeyboardLineClassifier.PauseEndsLine(timing, now))
            {
                _lineEnd = now;
                view.ScanLine.End();
            }

            return;
        }

        if (Classifier.LooksUnended(timing, now))
        {
            view.ScanLine.Clear();
            Walk.ReportNoLineEnd();
        }
    }

    /// <summary>A character typed anywhere in the window joins the line of the scan box, and the focus follows it (D4 b, f).</summary>
    private void TakeText(CardWalkView view, TextCompositionEventArgs text, DependencyObject target, int now)
    {
        text.Handled = true;
        var atTheBox = ReferenceEquals(target, view.ScanBox);
        view.ScanLine.Insert(text.Text, now, atCaret: atTheBox);
        if (!atTheBox)
        {
            FocusTheScanBoxLater();
        }

        _silence.Stop();
        _silence.Interval = TimeSpan.FromMilliseconds(Walk.EndLinesAfterPause ? KeyboardLineClassifier.PauseLineEnd : KeyboardLineClassifier.UnendedSilence);
        _silence.Start();
    }

    /// <summary>Ctrl+Z, the line end, its echo and a Space inside the line (D4 c, d, e).</summary>
    private void TakeKey(PreProcessInputEventArgs e, CardWalkView view, KeyEventArgs key, DependencyObject target, int now)
    {
        var pressed = CardScanGuard.KeyOf(key);
        var modifiers = CardScanGuard.Modifiers();
        if (pressed == Key.Z && modifiers == ModifierKeys.Control)
        {
            key.Handled = true;
            if (Walk.UndoLastScanCommand.CanExecute(null))
            {
                Walk.UndoLastScanCommand.Execute(null);
            }

            return;
        }

        if (modifiers != ModifierKeys.None)
        {
            return;
        }

        if (pressed is Key.Enter or Key.Tab)
        {
            if (view.ScanLine.HasText)
            {
                key.Handled = true;
                _lineEnd = now;
                _silence.Stop();
                view.ScanLine.End();
            }
            else if (_lineEnd is { } end && KeyboardLineClassifier.IsLineEndEcho(end, now))
            {
                key.Handled = true;
                _lineEnd = now;
            }

            return;
        }

        if (pressed == Key.Space && view.ScanLine.HasText && !ReferenceEquals(target, view.ScanBox))
        {
            // Not raised as a key: no button, check box or list sees it; its character comes as text and joins the line.
            e.Cancel();
        }
    }

    /// <summary>
    /// The scan box gets the focus once what the action did has run - only while this window still has the keyboard: a click
    /// that opened another window (<em>Open holder</em>, a dialog) leaves the keyboard there (D3), since focusing the box would
    /// activate this window again; <see cref="OnActivated"/> brings the focus back when the operator returns.
    /// </summary>
    private void FocusTheScanBoxLater() =>
        _ = Window.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (TakesLines && Window.IsActive && !CardScanGuard.IsModal)
            {
                _view?.FocusInput();
            }
        });

    private void BringToFront()
    {
        if (_closed || CardScanGuard.IsModal)
        {
            return;
        }

        if (Window.WindowState == WindowState.Minimized)
        {
            Window.WindowState = WindowState.Normal;
        }

        Window.Activate();
    }

    private void Register()
    {
        if (!_registered && !_closed)
        {
            _registered = true;
            CardScanGuard.Register(this);
            if (Window.IsActive)
            {
                CardScanGuard.Activated(this);
            }
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => Register();

    private void OnActivated(object? sender, EventArgs e)
    {
        CardScanGuard.Activated(this);
        Walk.HasKeyboard = true;
        FocusTheScanBoxLater();
    }

    private void OnDeactivated(object? sender, EventArgs e) => Walk.HasKeyboard = false;

    /// <summary>
    /// After every action - a button, a check box, a link of a note - the scan box has the focus again (D4 a). The parts of other
    /// controls that are buttons too (the toggle of a combo box, a column header, the arrows of a scroll bar) are no action: a
    /// drop-down that opens keeps its focus.
    /// </summary>
    private void OnClick(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is Button or CheckBox)
        {
            FocusTheScanBoxLater();
        }
    }

    private void OnSilence(object? sender, EventArgs e)
    {
        _silence.Stop();
        CheckSilence(CardScanGuard.Now());
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _closed = true;
        _silence.Stop();
        _silence.Tick -= OnSilence;
        Window.Loaded -= OnLoaded;
        Window.Activated -= OnActivated;
        Window.Deactivated -= OnDeactivated;
        Window.Closed -= OnClosed;
        Window.RemoveHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnClick));
        _view = null;
        _runs.Reset();
        if (_registered)
        {
            _registered = false;
            CardScanGuard.Unregister(this);
        }
    }

    private static void OnWalkChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Window window)
        {
            return;
        }

        if (window.GetValue(InputProperty) is CardScanInput old)
        {
            old.OnClosed(window, EventArgs.Empty);
            window.ClearValue(InputProperty);
        }

        if (e.NewValue is CardAssignmentViewModel walk)
        {
            window.SetValue(InputProperty, new CardScanInput(window, walk));
        }
    }

    public override string ToString() => $"CardScanInput {{ TakesLines = {TakesLines} }}";
}
