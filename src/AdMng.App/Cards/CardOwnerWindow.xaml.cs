using System.ComponentModel;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AdMng.App.Behaviors;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.BatchEditing.Cards;

namespace AdMng.App.Cards;

/// <summary>
/// The window of <em>Find card owner</em> (<see cref="CardOwnerLookupViewModel"/>, design note docs/dev/phase3-card-lookup.md L1–L14):
/// modeless, one per connection window. The window is a card window of the keyboard (<see cref="CardScanInput"/>, L3) and the view
/// of its own scan box (<see cref="ICardScanView"/>). Code-behind only where XAML cannot reach: the line end of the scan box
/// (<see cref="CardLineInput"/>), the focus of the box that never activates a window that is not active, the live regions, which
/// WPF does not announce by itself, the flash that is the visual twin of every tone, <em>Find</em> with the box's text, Up and
/// Down in the scan box (the selected result card, L9), the history's double-click and Enter, and the <em>Copy</em> menu.
/// </summary>
/// <remarks>Nothing of a line, a result or the history is kept here or logged: they are the view model's, in memory (rule 1).</remarks>
public partial class CardOwnerWindow : Window, IDialogResultWindow, ICardScanView
{
    /// <summary>How long the scan card flashes after a tone (D4).</summary>
    internal static readonly TimeSpan FlashTime = TimeSpan.FromMilliseconds(400);

    private readonly WindowViewModelLifecycle _lifecycle;
    private readonly DispatcherTimer _flash;

    // The ready note and the summary last announced: announced again when their words change.
    private string? _announcedReady;
    private string? _announcedSummary;

    // The focus waits for the activation of the window (FocusInput while it is not active).
    private bool _focusOnActivation;
    private bool _closed;

    public CardOwnerWindow(CardOwnerLookupViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        ScanLine = new CardLineInput(ScanBox, tabEndsTheLine: true, clearOnEnd: true, (text, timing) => ViewModel.SubmitLine(text, timing));
        _flash = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = FlashTime };
        _flash.Tick += (_, _) => EndFlash();
        DataContext = viewModel;
        _lifecycle = new WindowViewModelLifecycle(this, viewModel);
        _announcedReady = viewModel.ReadyText;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        viewModel.FeedbackGiven += OnFeedbackGiven;
        Loaded += OnLoaded;
        Activated += OnWindowActivated;
        Closed += OnWindowClosed;
        PreviewKeyDown += OnPreviewKeyDown;
        ScanBox.IsVisibleChanged += OnInputVisibleChanged;
        SettingsPanel.IsVisibleChanged += OnInputVisibleChanged;
    }

    public CardOwnerLookupViewModel ViewModel { get; }

    public bool? Result => _lifecycle.Result;

    /// <summary>Completes when the view model finished its initialization.</summary>
    public Task Initialization => _lifecycle.Initialization;

    /// <summary>The line end of the scan box (tests).</summary>
    internal CardLineInput ScanLine { get; }

    /// <summary>The live region announced last (tests; set also when no screen reader listens).</summary>
    internal FrameworkElement? LastAnnounced { get; private set; }

    /// <summary>Raised with each live region announced, once the layout has run (tests; raised also without a screen reader).</summary>
    internal event EventHandler<FrameworkElement>? Announced;

    /// <summary>The tone whose flash is shown now, or null (tests).</summary>
    internal ScanTone? Flashing { get; private set; }

    /// <summary>Whether the focus waits for the activation of the window (tests).</summary>
    internal bool IsFocusWaitingForActivation => _focusOnActivation;

    TextBox ICardScanView.ScanBox => ScanBox;

    CardLineInput ICardScanView.ScanLine => ScanLine;

    /// <summary>The lookup has no typed entry of its own: a typed number goes into the scan box (L3).</summary>
    TextBox? ICardScanView.OpenTypedBox => null;

    /// <summary>
    /// Focuses the box the operator types into now: the first field of the settings pane while it is open, else the scan box. In a
    /// window that is not active only the window's logical focus moves and the keyboard focus waits for the window's activation:
    /// focusing there would activate the window (Win32 <c>SetFocus</c>) and take the keyboard from the window or program the
    /// operator works in - only the guard brings the window to the front, after a scan typed elsewhere (D5).
    /// </summary>
    void ICardScanView.FocusInput() => FocusInput();

    internal void FocusInput()
    {
        if (!IsLoaded || _closed)
        {
            return;
        }

        if (!IsActive)
        {
            _focusOnActivation = true;
            if (!SettingsPanel.IsVisible && ScanBox.IsVisible)
            {
                SetLogicalFocus(ScanBox);
            }

            return;
        }

        _focusOnActivation = false;
        if (SettingsPanel.IsVisible)
        {
            // The first field of the draft, not Apply (the buttons come first in the pane's tree).
            if (!SettingsHost.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)))
            {
                SettingsPanel.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            }
        }
        else if (ScanBox.IsVisible && !ScanBox.Focus())
        {
            FocusManager.SetFocusedElement(FocusManager.GetFocusScope(ScanBox), ScanBox);
        }
    }

    /// <summary>
    /// The window's logical focus on <paramref name="box"/>, without the keyboard: <see cref="FocusManager.SetFocusedElement"/>
    /// also calls <see cref="Keyboard.Focus"/> when no element of the thread has the keyboard or the keyboard is in the same
    /// window, and that would activate the window; the box refuses its <c>PreviewGotKeyboardFocus</c> during the call, so only the
    /// logical focus moves. <see cref="OnWindowActivated"/> gives the keyboard to it when the window is activated.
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

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        CardScanInput.Of(this)?.Attach(this);
        FocusInputLater();
    }

    private void OnWindowActivated(object? sender, EventArgs e)
    {
        if (_focusOnActivation)
        {
            _focusOnActivation = false;
            FocusInputLater();
        }
    }

    private void OnInputVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) => FocusInputLater();

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _closed = true;
        CardScanInput.Of(this)?.Detach(this);
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        ViewModel.FeedbackGiven -= OnFeedbackGiven;
        Loaded -= OnLoaded;
        Activated -= OnWindowActivated;
        Closed -= OnWindowClosed;
        PreviewKeyDown -= OnPreviewKeyDown;
        EndFlash();
    }

    /// <summary>
    /// The live regions a screen reader must hear: the ready note when its words change (polite), the note under the scan box when
    /// it appears or changes, and the one-sentence summary of a lookup (assertive). The selected result card is scrolled into view.
    /// </summary>
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(CardOwnerLookupViewModel.ReadyText) or nameof(CardOwnerLookupViewModel.HasKeyboard) or "":
                if (!string.Equals(ViewModel.ReadyText, _announcedReady, StringComparison.Ordinal))
                {
                    _announcedReady = ViewModel.ReadyText;
                    Announce(() => ReadyNoteText);
                }

                break;
            case nameof(CardOwnerLookupViewModel.Note) when ViewModel.Note is not null:
                Announce(() => Find<TextBlock>(NoteHost, "NoteText"));
                break;
            case nameof(CardOwnerLookupViewModel.Announcement):
                if (ViewModel.Announcement is { } summary && !string.Equals(summary, _announcedSummary, StringComparison.Ordinal))
                {
                    _announcedSummary = summary;
                    Announce(() => AnnouncementText);
                }
                else if (ViewModel.Announcement is null)
                {
                    // Cleared when a lookup starts: the same answer again is announced again.
                    _announcedSummary = null;
                }

                break;
            case nameof(CardOwnerLookupViewModel.SelectedResult) when ViewModel.SelectedResult is { } selected:
                _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
                {
                    if (!_closed && ResultsList.ItemContainerGenerator.ContainerFromItem(selected) is FrameworkElement container)
                    {
                        container.BringIntoView();
                    }
                });
                break;
        }
    }

    /// <summary>
    /// Raises the live region event (WPF raises none by itself) once the layout has run: the element is chosen then, because a
    /// note's text exists only after its host has applied its template. An element that is not shown by then is not announced.
    /// </summary>
    private void Announce(Func<FrameworkElement?> region) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (!IsLoaded || _closed)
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

    /// <summary>The element named <paramref name="name"/> in the visual tree of <paramref name="root"/> (a note's text), or null.</summary>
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

    /// <summary>
    /// The visual twin of every tone (D4, L8), also with <em>Sounds</em> off: the scan box and the scan card take the accent, error
    /// or caution colour of the theme for a moment - in High Contrast the system colours the theme maps them to.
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
        ScanCard.SetResourceReference(Border.BorderBrushProperty, border);
        ScanCard.SetResourceReference(Border.BackgroundProperty, background);
        Flashing = tone;
        _flash.Stop();
        _flash.Start();
    }

    private void EndFlash()
    {
        _flash.Stop();
        Flashing = null;
        ScanBox.ClearValue(Control.BorderBrushProperty);
        ScanCard.ClearValue(Border.BorderBrushProperty);
        ScanCard.ClearValue(Border.BackgroundProperty);
    }

    /// <summary>
    /// <em>Find</em> pressed at rest: the command takes the box's text (a typed line), then the box is emptied - as the end of a
    /// line empties it. The click comes before the command runs, so the box is emptied after it.
    /// </summary>
    private void OnFindClick(object sender, RoutedEventArgs e) =>
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (!_closed)
            {
                ScanLine.Clear();
            }
        });

    /// <summary>Up and Down in the scan box move the selected result card - the one Alt+Enter acts on (L9).</summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Handled || Keyboard.Modifiers != ModifierKeys.None || !ReferenceEquals(e.OriginalSource, ScanBox)
            || e.Key is not (Key.Up or Key.Down) || ViewModel.Results.Count == 0)
        {
            return;
        }

        var index = ViewModel.SelectedResult is { } selected ? ViewModel.Results.IndexOf(selected) : -1;
        var next = Math.Clamp(index + (e.Key == Key.Down ? 1 : -1), 0, ViewModel.Results.Count - 1);
        ViewModel.SelectedResult = ViewModel.Results[next];
        e.Handled = true;
    }

    /// <summary>A double-click on a line of the history looks it up again (L11).</summary>
    private void OnHistoryDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListViewItem { DataContext: CardOwnerHistoryEntryViewModel entry } && ViewModel.LookUpAgainCommand.CanExecute(entry))
        {
            ViewModel.LookUpAgainCommand.Execute(entry);
            e.Handled = true;
        }
    }

    /// <summary>
    /// Enter on a line of the history looks it up again. Only an Enter that reached the list: a reader's line end is taken by the
    /// window's keyboard behaviour before it, and its echo within 150 ms is dropped there (D4).
    /// </summary>
    private void OnHistoryKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None
            && HistoryList.SelectedItem is CardOwnerHistoryEntryViewModel entry && ViewModel.LookUpAgainCommand.CanExecute(entry))
        {
            ViewModel.LookUpAgainCommand.Execute(entry);
            e.Handled = true;
        }
    }

    /// <summary><em>Copy</em> ▾ of a result card: its menu (name, login, DN, the card value) under the button.</summary>
    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: { } menu } button)
        {
            menu.PlacementTarget = button;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }
    }
}
