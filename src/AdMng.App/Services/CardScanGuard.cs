using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using AdMng.App.Behaviors;
using AdMng.Presentation.BatchEditing.Cards;

namespace AdMng.App.Services;

/// <summary>
/// The process-wide guard of the card windows (design note docs/dev/phase3-card-assignment.md D4, D5): the one input hook of the
/// program. While at least one card window is open it sees every key and every text input of the process through
/// <see cref="InputManager.PreProcessInput"/>, before any element does, and hands what is aimed at a card window to that window's
/// <see cref="CardScanInput"/> (which moves the text to the scan box, ends its lines and guards the window's other states). What
/// is aimed at any other window of the program - a property sheet, whose OK writes without a preview, the main list, where Enter
/// opens the selected row, a dialog, another connection's window - is watched for a scan: a run of characters at reader speed
/// ended by Enter or Tab (<see cref="StrayScanRuns"/>, 6 characters). Its line end is handled, so nothing is pressed or opened,
/// the field gets back what it held, and the card window activated last says so (<em>A card was read into "…" and was not
/// used</em>), plays the attention tone and comes to the front.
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
/// nothing - not a character, not a window title.</para>
/// </remarks>
internal static class CardScanGuard
{
    private static readonly List<CardScanInput> CardWindows = [];
    private static readonly StrayScanRuns OtherWindows = new(KeyboardLineClassifier.GuardRunLength);
    private static InputManager? _hooked;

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
        var window = StrayScanRuns.WindowOf(target);
        if (window is not null && CardWindows.Find(w => ReferenceEquals(w.Window, window)) is { } card)
        {
            card.Process(e, input, target, now);
            return;
        }

        GuardOtherWindow(e, input, target, window, now);
    }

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
