using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using AdMng.App.Behaviors;
using AdMng.Presentation.BatchEditing.Cards;

namespace AdMng.App.Services;

/// <summary>
/// The process-wide guard of the card windows (design notes docs/dev/phase3-card-assignment.md D4, D5 and
/// docs/dev/phase3-card-lookup.md L3): the one input hook of the program. The card windows are of two kinds - a batch editor that
/// assigns cards (the walk) and the window of <em>Find card owner</em> (the lookup) - and the guard treats them alike: while at
/// least one of them is open, also when the lookup is the only one, it sees every key and every text input of the process through
/// <see cref="InputManager.PreProcessInput"/>, before any element does, and hands what is aimed at a card window to that window's
/// <see cref="CardScanInput"/> (which moves the text to the scan box, ends its lines and guards the window's other states). With a
/// walk and a lookup both open each takes its own lines. What
/// is aimed at any other window of the program - a property sheet, whose OK writes without a preview, the main list, where Enter
/// opens the selected row, a dialog, another connection's window - is watched for a scan: a run of characters at reader speed
/// ended by Enter or Tab (<see cref="StrayScanRuns"/>, 6 characters). Its line end is handled, so nothing is pressed or opened,
/// the field gets back what it held, and the card window activated last says so (<em>A card was read into "…" and was not
/// used</em>), plays the attention tone and comes to the front. A lookup left open keeps the guard on for every window of the
/// process: a password manager's auto-type into a field of another window (6 or more characters at reader speed, then Enter) gets
/// its Enter stopped too - said openly in the lookup's ready note and the guide (L3).
/// </summary>
/// <remarks>
/// <para><b>Subscribed only while needed.</b> The first card window that is shown subscribes the hook, the last one that closes
/// unsubscribes it (<see cref="Register"/>, <see cref="Unregister"/>): the guard keeps no window after it closed. Not a class
/// handler on <see cref="Window"/> (TaskbarProgress uses one): a class handler cannot be removed, and the popups of a window (its
/// menus and drop-downs) do not route through it.</para>
/// <para><b>One clock.</b> Every key and every text input is timed by <see cref="Now"/> when the hook sees it. A text input's own
/// timestamp is that time already, a key's is the time of its window message, which can lie before the text input of an earlier
/// key; on one clock a line end is never "before" its last character. Tests replace <see cref="Now"/> and
/// <see cref="Modifiers"/>.</para>
/// <para><b>Nothing kept.</b> The guard reads only what it restores, for the run (rule 1), never a password box (rule 2), and logs
/// nothing - not a character, not a window title. A run ends when it can no longer end a scan
/// (<see cref="StrayScanRuns.Lifetime"/>, at most 250 ms after its last character): every key and text input of the process,
/// and a timer that each input restarts, drop the runs past it with their snapshots (<see cref="ExpireRuns"/>) - those of the
/// other windows and those of every card window - so no field, window or text is held after a run, also of a window that
/// closed meanwhile.</para>
/// </remarks>
internal static class CardScanGuard
{
    private static readonly List<CardScanInput> CardWindows = [];
    private static readonly StrayScanRuns OtherWindows = new(KeyboardLineClassifier.GuardRunLength);
    private static InputManager? _hooked;

    // Drops the runs that can no longer end a scan when no input comes (subscribed with the hook).
    private static DispatcherTimer? _expiry;

    // The card window activated last: a stray scan in another window is reported there.
    private static CardScanInput? _front;

    /// <summary>The clock of every key and text input the hook sees, in milliseconds of the tick count (tests replace it).</summary>
    internal static Func<int> Now { get; set; } = SystemNow;

    /// <summary>The modifier keys held (tests replace it: a simulated key carries none).</summary>
    internal static Func<ModifierKeys> Modifiers { get; set; } = SystemModifiers;

    /// <summary>Whether the hook is subscribed (tests).</summary>
    internal static bool IsHooked => _hooked is not null;

    /// <summary>The card windows the guard knows (tests).</summary>
    internal static IReadOnlyList<CardScanInput> Windows => CardWindows;

    /// <summary>The runs in the other windows (tests).</summary>
    internal static StrayScanRuns OtherWindowRuns => OtherWindows;

    /// <summary>Whether a run is held and the timer that drops it runs (tests).</summary>
    internal static bool IsWaitingForExpiry => _expiry?.IsEnabled == true;

    /// <summary>
    /// The interval of the timer that drops the runs: the longest <see cref="StrayScanRuns.Lifetime"/> (the largest scan gap and
    /// the echo window), so its first tick after the last input finds every run past its lifetime.
    /// </summary>
    internal static TimeSpan ExpiryInterval { get; } =
        TimeSpan.FromMilliseconds(KeyboardLineClassifier.MaxScanGap + KeyboardLineClassifier.LineEndEchoWindow);

    internal static int SystemNow() => Environment.TickCount;

    internal static ModifierKeys SystemModifiers() => Keyboard.Modifiers;

    /// <summary>A card window was shown: the hook is subscribed with the first one.</summary>
    internal static void Register(CardScanInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (CardWindows.Contains(input))
        {
            return;
        }

        CardWindows.Add(input);
        _front ??= input;
        if (_hooked is null)
        {
            _hooked = InputManager.Current;
            _hooked.PreProcessInput += OnPreProcessInput;

            // Background: it waits for the input the thread has not yet processed (a run is never cut by its own late keys).
            _expiry = new DispatcherTimer(DispatcherPriority.Background, _hooked.Dispatcher) { Interval = ExpiryInterval };
            _expiry.Tick += OnExpiry;
        }
    }

    /// <summary>A card window closed: the hook is unsubscribed with the last one, and nothing of the window is kept.</summary>
    internal static void Unregister(CardScanInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        CardWindows.Remove(input);
        if (ReferenceEquals(_front, input))
        {
            _front = CardWindows.Count > 0 ? CardWindows[^1] : null;
        }

        if (CardWindows.Count == 0 && _hooked is { } hooked)
        {
            hooked.PreProcessInput -= OnPreProcessInput;
            _hooked = null;
            if (_expiry is { } expiry)
            {
                expiry.Stop();
                expiry.Tick -= OnExpiry;
                _expiry = null;
            }

            OtherWindows.Reset();
        }
    }

    /// <summary>
    /// Drops every run that can no longer end a scan at <paramref name="now"/> (<see cref="StrayScanRuns.Expire"/>): the run of
    /// the other windows and the runs of the card windows, each with its snapshot; the timer runs on while a run is held. Called
    /// for every key and text input of the process and by the timer; the UI tests call it with their clock.
    /// </summary>
    internal static void ExpireRuns(int now)
    {
        DropExpiredRuns(now);
        ArmExpiry();
    }

    private static void DropExpiredRuns(int now)
    {
        foreach (var card in CardWindows)
        {
            card.Runs.Expire(now, card.Classifier);
        }

        if (_front is { } front)
        {
            OtherWindows.Expire(now, front.Classifier);
        }
        else
        {
            OtherWindows.Reset();
        }
    }

    /// <summary>A card window was activated: stray scans are reported there from now on.</summary>
    internal static void Activated(CardScanInput input)
    {
        if (CardWindows.Contains(input))
        {
            _front = input;
        }
    }

    /// <summary>A text input that is a character of a line: not empty, no control character (Enter, Tab and Backspace come as keys).</summary>
    internal static bool IsPrintable(string? text) => !string.IsNullOrEmpty(text) && !text.Any(char.IsControl);

    /// <summary>The key of a key event (an Alt combination says its key in <see cref="KeyEventArgs.SystemKey"/>).</summary>
    internal static Key KeyOf(KeyEventArgs key) => key.Key switch
    {
        Key.System => key.SystemKey,
        Key.ImeProcessed => key.ImeProcessedKey,
        _ => key.Key,
    };

    /// <summary>
    /// The element an input goes to: its source when it names one (a text composition does), else the element the device aims
    /// at - the keyboard's focus.
    /// </summary>
    internal static DependencyObject? TargetOf(InputEventArgs input) =>
        input.Source as DependencyObject ?? input.Device?.Target as DependencyObject;

    /// <summary>What the guard decided for a key, done to the input: cancelled (not raised, its character still comes) or handled.</summary>
    internal static void Apply(PreProcessInputEventArgs e, KeyEventArgs key, StrayKeyVerdict verdict)
    {
        switch (verdict)
        {
            case StrayKeyVerdict.Cancel:
                e.Cancel();
                break;
            case StrayKeyVerdict.Drop or StrayKeyVerdict.Stop:
                key.Handled = true;
                break;
        }
    }

    private static void OnPreProcessInput(object sender, PreProcessInputEventArgs e)
    {
        var input = e.StagingItem.Input;
        if (input.RoutedEvent != Keyboard.PreviewKeyDownEvent && input.RoutedEvent != TextCompositionManager.PreviewTextInputEvent)
        {
            return;
        }

        if (TargetOf(input) is not { } target)
        {
            return;
        }

        var now = Now();
        DropExpiredRuns(now);
        var window = StrayScanRuns.WindowOf(target);
        if (window is not null && CardWindows.Find(w => ReferenceEquals(w.Window, window)) is { } card)
        {
            card.Process(e, input, target, now);
        }
        else
        {
            GuardOtherWindow(e, input, target, window, now);
        }

        ArmExpiry();
    }

    /// <summary>The timer runs from the last input while a run is held, and stops when none is.</summary>
    private static void ArmExpiry()
    {
        if (_expiry is not { } expiry)
        {
            return;
        }

        expiry.Stop();
        if (OtherWindows.HoldsRun || CardWindows.Exists(c => c.Runs.HoldsRun))
        {
            expiry.Start();
        }
    }

    private static void OnExpiry(object? sender, EventArgs e) => ExpireRuns(Now());

    /// <summary>A key or a text input of another window of the program (D5).</summary>
    private static void GuardOtherWindow(PreProcessInputEventArgs e, InputEventArgs input, DependencyObject target, Window? window, int now)
    {
        if (_front is not { } card)
        {
            return;
        }

        switch (input)
        {
            case TextCompositionEventArgs text when IsPrintable(text.Text):
                if (OtherWindows.OnText(target, text.Text, now, card.Classifier))
                {
                    text.Handled = true;
                }

                break;
            case KeyEventArgs key:
                var verdict = OtherWindows.OnKeyDown(target, KeyOf(key), Modifiers(), now, card.Classifier, out var outcome);
                Apply(e, key, verdict);
                if (verdict == StrayKeyVerdict.Stop)
                {
                    card.ReportStrayScan(TitleOf(window), outcome);
                }

                break;
        }
    }

    /// <summary>
    /// The title the note names: the window's, else (a popup whose window is not found) the active window's. Shown in the note,
    /// never logged (rule 1).
    /// </summary>
    private static string TitleOf(Window? window) =>
        (window ?? Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive))?.Title ?? string.Empty;

    /// <summary>Whether a modal dialog of this thread is open (a card window behind it is not brought to the front).</summary>
    internal static bool IsModal => ComponentDispatcher.IsThreadModal;
}
