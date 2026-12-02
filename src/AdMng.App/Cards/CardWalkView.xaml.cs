using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AdMng.App.Behaviors;
using AdMng.Presentation.BatchEditing.Cards;

namespace AdMng.App.Cards;

/// <summary>
/// The card step of the batch editor in Cards mode (DataContext: <see cref="CardAssignmentViewModel"/>, design note
/// docs/dev/phase3-card-assignment.md D3, D4, D15). Code-behind only where XAML cannot reach: the line end of the scan box and of
/// the typed entry (<see cref="CardLineInput"/>), the focus of the box that is shown, the current person scrolled into view, the
/// double-click that makes a row current, the live regions, which WPF does not announce by itself, the flash that is the visual
/// twin of every tone (D4) and the brief highlight of the row the Last line names (D3). The window's keyboard behaviour
/// (<see cref="CardScanInput"/>) takes the lines of the scan box while the step is loaded: the step is the view of its scan box
/// (<see cref="ICardScanView"/>).
/// </summary>
public partial class CardWalkView : UserControl, ICardScanView
{
    /// <summary>How long the scan box and the current person flash after a tone (D4).</summary>
    internal static readonly TimeSpan FlashTime = TimeSpan.FromMilliseconds(400);

    /// <summary>How long the row the Last line names keeps its background (D3).</summary>
    internal static readonly TimeSpan HighlightTime = TimeSpan.FromSeconds(2);

    private readonly DispatcherTimer _flash;
    private readonly DispatcherTimer _highlight;
    private CardAssignmentViewModel? _walk;
    private CardCheckScanViewModel? _check;
    private CardSettingsDraftViewModel? _settings;

    // The Last line last seen: a new one starts the brief highlight of its row.
    private string? _lastText;

    // The ready note last announced: the walk raises ReadyText with every change of the walk, the note is announced when its
    // words change.
    private string? _announcedReady;

    // The window whose activation the focus waits for (FocusInput in a window that is not active), or null.
    private Window? _focusOnActivation;

    public CardWalkView()
    {
        InitializeComponent();
        ScanLine = new CardLineInput(ScanBox, tabEndsTheLine: true, clearOnEnd: true, (text, timing) => Walk?.SubmitLine(text, timing));
        TypedLine = new CardLineInput(TypedBox, tabEndsTheLine: false, clearOnEnd: false, (text, timing) => Walk?.SubmitTypedLine(text, timing));
        _flash = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = FlashTime };
        _flash.Tick += (_, _) => EndFlash();
        _highlight = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = HighlightTime };
        _highlight.Tick += (_, _) => EndHighlight();
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) =>
        {
            Observe(Walk);
            CardScanInput.Of(this)?.Attach(this);
            FocusInputLater();
        };
        Unloaded += (_, _) =>
        {
            StopWaitingForActivation();
            CardScanInput.Of(this)?.Detach(this);
            Observe(null);
            EndFlash();
            _highlight.Stop();
        };
        ScanBox.IsVisibleChanged += OnInputVisibleChanged;
        TypedBox.IsVisibleChanged += OnInputVisibleChanged;
        SettingsPanel.IsVisibleChanged += OnInputVisibleChanged;
    }

    /// <summary>The walk shown (null before the view has its DataContext).</summary>
    internal CardAssignmentViewModel? Walk => DataContext as CardAssignmentViewModel;

    /// <summary>The line end of the scan box (tests).</summary>
    internal CardLineInput ScanLine { get; }

    TextBox ICardScanView.ScanBox => ScanBox;

    CardLineInput ICardScanView.ScanLine => ScanLine;

    /// <summary>The typed entry's box while the entry is open: it ends its own lines (D4).</summary>
    TextBox? ICardScanView.OpenTypedBox => Walk?.IsTypedEntryOpen == true ? TypedBox : null;

    void ICardScanView.FocusInput() => FocusInput();

    /// <summary>The line end of the typed entry (tests).</summary>
    internal CardLineInput TypedLine { get; }

    /// <summary>The live region announced last (tests; set also when no screen reader listens).</summary>
    internal FrameworkElement? LastAnnounced { get; private set; }

    /// <summary>Raised with each live region announced, once the layout has run (tests; raised also without a screen reader).</summary>
    internal event EventHandler<FrameworkElement>? Announced;

    /// <summary>The tone whose flash is shown now, or null (tests).</summary>
    internal ScanTone? Flashing { get; private set; }

    /// <summary>Whether the row the Last line names is still highlighted by the step (tests).</summary>
    internal bool IsHighlighting => _highlight.IsEnabled;

    /// <summary>
    /// Focuses the box the operator types into now: the typed entry while it is open, else the scan box (D4 (a)). In a window
    /// that is not active only the window's logical focus moves and the keyboard focus waits for the window's activation:
    /// focusing there would activate the window (Win32 <c>SetFocus</c>) and take the keyboard from the window or program the
    /// operator works in - only the guard brings the card window to the front, after a scan typed elsewhere (D5).
    /// </summary>
    internal void FocusInput()
    {
        if (!IsLoaded)
        {
            return;
        }

        if (Window.GetWindow(this) is { IsActive: false } window)
        {
            // First: an activation that happens while the focus moves is not missed.
            WaitForActivation(window);
            if (!SettingsPanel.IsVisible && (TypedBox.IsVisible ? TypedBox : ScanBox.IsVisible ? ScanBox : null) is { } box)
            {
                SetLogicalFocus(box);
            }

            return;
        }

        StopWaitingForActivation();
        if (SettingsPanel.IsVisible)
        {
            // The first field of the draft, not Apply (the buttons come first in the pane's tree).
            if (!SettingsHost.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)))
            {
                SettingsPanel.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            }
        }
        else if (TypedBox.IsVisible)
        {
            Focus(TypedBox);
        }
        else if (ScanBox.IsVisible)
        {
            Focus(ScanBox);
        }
    }

    /// <summary>
    /// The keyboard focus in the active window, or - if the box cannot take it - the window's logical focus
    /// (<see cref="UIElement.Focus"/> alone leaves an earlier logical focus in place).
    /// </summary>
    private static void Focus(TextBox box)
    {
        if (!box.Focus())
        {
            FocusManager.SetFocusedElement(FocusManager.GetFocusScope(box), box);
        }
    }

    /// <summary>
    /// The window's logical focus on <paramref name="box"/>, without the keyboard: <see cref="FocusManager.SetFocusedElement"/>
    /// also calls <see cref="Keyboard.Focus"/> when no element of the thread has the keyboard or the keyboard is in the same
    /// window, and that would activate the window; the box refuses its <c>PreviewGotKeyboardFocus</c> during the call, so only the
    /// logical focus moves. WPF gives the keyboard to it when the window is activated the first time; later activations are
    /// handled by <see cref="OnWindowActivated"/>.
    /// </summary>
    private static void SetLogicalFocus(TextBox box)
    {
        box.PreviewGotKeyboardFocus += RefuseKeyboardFocus;
        try
        {
            FocusManager.SetFocusedElement(FocusManager.GetFocusScope(box), box);
        }
        finally
        {
            box.PreviewGotKeyboardFocus -= RefuseKeyboardFocus;
        }
    }

    private static void RefuseKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => e.Handled = true;

    private void FocusInputLater() => Dispatcher.BeginInvoke(DispatcherPriority.Input, FocusInput);

    /// <summary>Whether the focus waits for the activation of the window (tests).</summary>
    internal bool IsFocusWaitingForActivation => _focusOnActivation is not null;

    private void WaitForActivation(Window window)
    {
        if (ReferenceEquals(_focusOnActivation, window))
        {
            return;
        }

        StopWaitingForActivation();
        _focusOnActivation = window;
        window.Activated += OnWindowActivated;
    }

    private void StopWaitingForActivation()
    {
        if (_focusOnActivation is { } window)
        {
            window.Activated -= OnWindowActivated;
            _focusOnActivation = null;
        }
    }

    private void OnWindowActivated(object? sender, EventArgs e)
    {
        StopWaitingForActivation();
        FocusInputLater();
    }

    private void OnInputVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true || ReferenceEquals(sender, SettingsPanel) || ReferenceEquals(sender, TypedBox))
        {
            FocusInputLater();
        }
    }

    /// <summary>The view listens to the walk while it is loaded (the walk is the window's; the view must not keep it).</summary>
    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsLoaded)
        {
            Observe(e.NewValue as CardAssignmentViewModel);
        }
    }

    private void Observe(CardAssignmentViewModel? walk)
    {
        if (ReferenceEquals(walk, _walk))
        {
            return;
        }

        if (_walk is { } old)
        {
            old.PropertyChanged -= OnWalkPropertyChanged;
            old.LateConflicts.CollectionChanged -= OnLateConflictsChanged;
            old.FeedbackGiven -= OnFeedbackGiven;
        }

        _walk = walk;
        _announcedReady = walk?.ReadyText;
        _lastText = walk?.LastText;
        ObserveCheck(walk?.CheckScan);
        ObserveSettings(walk?.SettingsPane);
        if (walk is not null)
        {
            walk.PropertyChanged += OnWalkPropertyChanged;
            walk.LateConflicts.CollectionChanged += OnLateConflictsChanged;
            walk.FeedbackGiven += OnFeedbackGiven;
        }
    }

    /// <summary>
    /// The visual twin of every tone (D4), also with <em>Sounds</em> off and over a remote session without audio: the scan box and
    /// the panel of the current person (or of the check scan) take the accent, error or caution colour of the theme for a moment -
    /// in High Contrast the system colours the theme maps them to. Information, not motion: not behind the motion switch.
    /// </summary>
    private void OnFeedbackGiven(object? sender, ScanTone tone)
    {
        var (border, background) = tone switch
        {
            ScanTone.Accepted => ("AccentFillColorDefaultBrush", "SystemFillColorAttentionBackgroundBrush"),
            ScanTone.Rejected => ("SystemFillColorCriticalBrush", "SystemFillColorCriticalBackgroundBrush"),
            _ => ("SystemFillColorCautionBrush", "SystemFillColorCautionBackgroundBrush"),
        };
        ScanBox.SetResourceReference(Control.BorderBrushProperty, border);
        foreach (var panel in (Border[])[CurrentPersonPanel, CheckPanel])
        {
            panel.SetResourceReference(Border.BorderBrushProperty, border);
            panel.SetResourceReference(Border.BackgroundProperty, background);
        }

        Flashing = tone;
        _flash.Stop();
        _flash.Start();
    }

    private void EndFlash()
    {
        _flash.Stop();
        Flashing = null;
        ScanBox.ClearValue(Control.BorderBrushProperty);
        foreach (var panel in (Border[])[CurrentPersonPanel, CheckPanel])
        {
            panel.ClearValue(Border.BorderBrushProperty);
            panel.ClearValue(Border.BackgroundProperty);
        }
    }

    /// <summary>
    /// A new Last line (a scan, an Undo) highlights its row for <see cref="HighlightTime"/> (D3): the walk keeps the row
    /// highlighted until the next scan, the step makes it brief.
    /// </summary>
    private void OnLastTextChanged()
    {
        if (_walk is not { } walk)
        {
            return;
        }

        if (!string.Equals(walk.LastText, _lastText, StringComparison.Ordinal))
        {
            _lastText = walk.LastText;
            _highlight.Stop();
        }

        // A row highlighted while the step does not time a highlight is a new one (also the same line again after an Undo).
        if (!_highlight.IsEnabled && walk.Rows.Any(r => r.IsHighlighted))
        {
            _highlight.Start();
        }
    }

    /// <summary>The highlight of the Last line's row ends (tests call it instead of waiting).</summary>
    internal void EndHighlight()
    {
        _highlight.Stop();
        if (_walk is { } walk)
        {
            foreach (var row in walk.Rows.Where(r => r.IsHighlighted).ToList())
            {
                row.IsHighlighted = false;
            }
        }
    }

    private void ObserveCheck(CardCheckScanViewModel? check)
    {
        if (ReferenceEquals(check, _check))
        {
            return;
        }

        if (_check is { } old)
        {
            old.PropertyChanged -= OnCheckPropertyChanged;
        }

        _check = check;
        if (check is not null)
        {
            check.PropertyChanged += OnCheckPropertyChanged;
        }
    }

    private void ObserveSettings(CardSettingsDraftViewModel? settings)
    {
        if (ReferenceEquals(settings, _settings))
        {
            return;
        }

        if (_settings is { } old)
        {
            old.PropertyChanged -= OnSettingsPropertyChanged;
        }

        _settings = settings;
        if (settings is not null)
        {
            settings.PropertyChanged += OnSettingsPropertyChanged;
        }
    }

    /// <summary>
    /// The current person and the row of <em>Go to row</em> scrolled into view; the live regions a screen reader must hear (D15):
    /// the note under the scan box and the question when they appear or change, the ready note when its words change.
    /// </summary>
    private void OnWalkPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(CardAssignmentViewModel.CurrentRow) when _walk?.CurrentRow is { } current:
                PeopleList.ScrollIntoView(current);
                break;
            case nameof(CardAssignmentViewModel.SelectedRow) when _walk?.SelectedRow is { } selected:
                PeopleList.ScrollIntoView(selected);
                break;
            case nameof(CardAssignmentViewModel.LastText):
                OnLastTextChanged();
                break;
            case nameof(CardAssignmentViewModel.Note) when _walk?.Note is not null:
                Announce(() => NoteTextOf(NoteHost));
                break;
            case nameof(CardAssignmentViewModel.Question) when _walk?.Question is not null:
                Announce(() => NoteTextOf(QuestionHost));
                break;
            case nameof(CardAssignmentViewModel.ReadyText) when _walk is { } walk && !string.Equals(walk.ReadyText, _announcedReady, StringComparison.Ordinal):
                _announcedReady = walk.ReadyText;
                Announce(() => ReadyNoteText);
                break;
            case nameof(CardAssignmentViewModel.CheckScan):
                ObserveCheck(_walk?.CheckScan);
                break;
            case nameof(CardAssignmentViewModel.SettingsPane):
                ObserveSettings(_walk?.SettingsPane);
                break;
        }
    }

    /// <summary>A late conflict is announced by its own text (D15: assertive).</summary>
    private void OnLateConflictsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add || e.NewItems is null)
        {
            return;
        }

        foreach (var conflict in e.NewItems)
        {
            Announce(() => LateConflictsList.ItemContainerGenerator.ContainerFromItem(conflict) is DependencyObject container
                ? Find<TextBlock>(container, "ConflictText")
                : null);
        }
    }

    /// <summary>The problem of the check scan (a random ID, an unstable reader) is announced when it appears.</summary>
    private void OnCheckPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CardCheckScanViewModel.Problem) && _check?.Problem is not null)
        {
            Announce(() => CheckProblemText);
        }
    }

    /// <summary>Why the settings cannot be applied is announced when it appears or changes.</summary>
    private void OnSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CardSettingsDraftViewModel.Error) && _settings?.Error is not null)
        {
            Announce(() => SettingsErrorText);
        }
    }

    /// <summary>
    /// Raises the live region event (WPF raises none by itself) once the layout has run: the element is chosen then, because a
    /// note's text exists only after its host - collapsed and empty until the first note - has applied its template. An element
    /// that is not shown by then is not announced.
    /// </summary>
    private void Announce(Func<FrameworkElement?> region) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (!IsLoaded)
            {
                return;
            }

            UpdateLayout();
            if (region() is not { IsVisible: true } element)
            {
                return;
            }

            LastAnnounced = element;
            Announced?.Invoke(this, element);
            if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
            {
                UIElementAutomationPeer.CreatePeerForElement(element)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
        });

    /// <summary>A double-click on a row makes it current (D3: a deliberate action; a click only inspects).</summary>
    private void OnPersonDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListViewItem { DataContext: CardPersonRowViewModel row } && _walk?.MakeCurrentCommand is { } command && command.CanExecute(row))
        {
            command.Execute(row);
            e.Handled = true;
        }
    }

    /// <summary>The text of the note shown by <paramref name="host"/> (the template's <c>NoteText</c>), or null before it exists.</summary>
    private static TextBlock? NoteTextOf(ContentControl host) => Find<TextBlock>(host, "NoteText");

    private static T? Find<T>(DependencyObject root, string name)
        where T : FrameworkElement
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T element && element.Name == name)
            {
                return element;
            }

            if (Find<T>(child, name) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
