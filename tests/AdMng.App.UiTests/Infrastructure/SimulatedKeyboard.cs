using System.Windows;
using System.Windows.Input;
using AdMng.App.Services;

namespace AdMng.App.UiTests.Infrastructure;

/// <summary>
/// Keys and text as a keyboard - or a reader in keyboard emulation - sends them (docs/dev/phase3-card-assignment.md D4, D5):
/// through the input manager, so the program's input hook (<see cref="CardScanGuard"/>) sees them first, and to the element that
/// has the keyboard focus, as Windows sends them - a key down, its character, the key up. Every key and text input is timed by a
/// clock the test moves (<see cref="CardScanGuard.Now"/>), so a line at reader speed is one on any runner, however busy, and no
/// test sleeps; the modifier keys are the ones the test says (a simulated key holds none). <see cref="Dispose"/> gives the hook
/// its own clock back.
/// </summary>
internal sealed class SimulatedKeyboard : IDisposable
{
    private ModifierKeys _modifiers;

    public SimulatedKeyboard()
    {
        CardScanGuard.Now = () => Now;
        CardScanGuard.Modifiers = () => _modifiers;
    }

    /// <summary>The time of the clock, in milliseconds.</summary>
    public int Now { get; private set; } = 7_000_000;

    /// <summary>Moves the clock on.</summary>
    public void Wait(int milliseconds) => Now += milliseconds;

    /// <summary>
    /// The characters of <paramref name="text"/>, each <paramref name="gap"/> ms after the one before (the first now): its key
    /// down, its character, its key up - a space as the Space key and its character.
    /// </summary>
    public void Chars(string text, int gap = 10)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (i > 0)
            {
                Wait(gap);
            }

            var key = KeyOf(text[i]);
            Raise(key, Keyboard.PreviewKeyDownEvent);
            TextCompositionManager.StartComposition(new TextComposition(InputManager.Current, Focused(), text[i].ToString()));
            Raise(key, Keyboard.PreviewKeyUpEvent);
        }
    }

    /// <summary>A line at reader speed: its characters (<see cref="Chars"/>), then Enter <paramref name="gap"/> ms after the last; the Enter's key down.</summary>
    public KeyEventArgs Line(string line, int gap = 10)
    {
        Chars(line, gap);
        Wait(gap);
        return Press(Key.Enter);
    }

    /// <summary>A key pressed and released (with <paramref name="modifiers"/> held); its key down says whether it was handled.</summary>
    public KeyEventArgs Press(Key key, ModifierKeys modifiers = ModifierKeys.None)
    {
        _modifiers = modifiers;
        try
        {
            var down = Raise(key, Keyboard.PreviewKeyDownEvent);
            Raise(key, Keyboard.PreviewKeyUpEvent);
            return down;
        }
        finally
        {
            _modifiers = ModifierKeys.None;
        }
    }

    public void Dispose()
    {
        CardScanGuard.Now = CardScanGuard.SystemNow;
        CardScanGuard.Modifiers = CardScanGuard.SystemModifiers;
    }

    /// <summary>A preview key event to the element with the keyboard focus, as the keyboard device raises it (no source of its own).</summary>
    private static KeyEventArgs Raise(Key key, RoutedEvent routedEvent)
    {
        var source = PresentationSource.FromDependencyObject((DependencyObject)Focused())
            ?? throw new InvalidOperationException("The element with the keyboard focus is not shown.");
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = routedEvent };
        InputManager.Current.ProcessInput(args);
        return args;
    }

    private static IInputElement Focused() =>
        Keyboard.FocusedElement ?? throw new InvalidOperationException("Nothing has the keyboard focus: activate the window and focus an element first.");

    private static Key KeyOf(char character) => character switch
    {
        >= '0' and <= '9' => Key.D0 + (character - '0'),
        >= 'A' and <= 'Z' => Key.A + (character - 'A'),
        >= 'a' and <= 'z' => Key.A + (character - 'a'),
        ' ' => Key.Space,
        _ => throw new ArgumentOutOfRangeException(nameof(character), "Only digits, letters and spaces are simulated."),
    };
}
