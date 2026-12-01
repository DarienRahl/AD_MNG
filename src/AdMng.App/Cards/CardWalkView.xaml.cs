using System.ComponentModel;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AdMng.Presentation.BatchEditing.Cards;

namespace AdMng.App.Cards;

/// <summary>
/// The card step of the batch editor in Cards mode (DataContext: <see cref="CardAssignmentViewModel"/>, design note
/// docs/dev/phase3-card-assignment.md D3, D4, D15). Code-behind only where XAML cannot reach: the line end of the scan box and of
/// the typed entry (<see cref="CardLineInput"/>), the focus of the box that is shown, the current person scrolled into view, the
/// double-click that makes a row current, and the live regions, which WPF does not announce by itself.
/// </summary>
public partial class CardWalkView : UserControl
{
    private CardAssignmentViewModel? _walk;

    // The ready note last announced: the walk raises ReadyText with every change of the walk, the note is announced when its
    // words change.
    private string? _announcedReady;

    public CardWalkView()
    {
        InitializeComponent();
        ScanLine = new CardLineInput(ScanBox, tabEndsTheLine: true, clearOnEnd: true, (text, timing) => Walk?.SubmitLine(text, timing));
        TypedLine = new CardLineInput(TypedBox, tabEndsTheLine: false, clearOnEnd: false, (text, timing) => Walk?.SubmitTypedLine(text, timing));
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) =>
        {
            Observe(Walk);
            FocusInputLater();
        };
        Unloaded += (_, _) => Observe(null);
        ScanBox.IsVisibleChanged += OnInputVisibleChanged;
        TypedBox.IsVisibleChanged += OnInputVisibleChanged;
        SettingsPanel.IsVisibleChanged += OnInputVisibleChanged;
    }

    /// <summary>The walk shown (null before the view has its DataContext).</summary>
    internal CardAssignmentViewModel? Walk => DataContext as CardAssignmentViewModel;

    /// <summary>The line end of the scan box (tests).</summary>
    internal CardLineInput ScanLine { get; }

    /// <summary>The line end of the typed entry (tests).</summary>
    internal CardLineInput TypedLine { get; }

    /// <summary>
    /// The live region a screen reader must hear after <paramref name="propertyName"/> of the walk changed: the note under the
    /// scan box, the question, the ready note when its words changed; null otherwise (D15).
    /// </summary>
    internal FrameworkElement? LiveRegionFor(string? propertyName) => propertyName switch
    {
        nameof(CardAssignmentViewModel.Note) when _walk?.Note is not null => NoteTextOf(NoteHost),
        nameof(CardAssignmentViewModel.Question) when _walk?.Question is not null => NoteTextOf(QuestionHost),
        nameof(CardAssignmentViewModel.ReadyText) when _walk is { } walk && !string.Equals(walk.ReadyText, _announcedReady, StringComparison.Ordinal) => ReadyNoteText,
        _ => null,
    };

    /// <summary>Focuses the box the operator types into now: the typed entry while it is open, else the scan box (D4 (a)).</summary>
    internal void FocusInput()
    {
        if (SettingsPanel.IsVisible)
        {
            SettingsPanel.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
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
    /// The keyboard focus, or - in a window that is not active - the logical focus of the window, which WPF gives the keyboard
    /// when the window is activated (<see cref="UIElement.Focus"/> alone leaves an earlier logical focus in place).
    /// </summary>
    private static void Focus(TextBox box)
    {
        if (!box.Focus())
        {
            FocusManager.SetFocusedElement(FocusManager.GetFocusScope(box), box);
        }
    }

    private void FocusInputLater() => Dispatcher.BeginInvoke(DispatcherPriority.Input, FocusInput);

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
        }

        _walk = walk;
        _announcedReady = walk?.ReadyText;
        if (walk is not null)
        {
            walk.PropertyChanged += OnWalkPropertyChanged;
        }
    }

    private void OnWalkPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CardAssignmentViewModel.CurrentRow) && _walk?.CurrentRow is { } current)
        {
            PeopleList.ScrollIntoView(current);
        }

        if (LiveRegionFor(e.PropertyName) is { } region)
        {
            if (e.PropertyName == nameof(CardAssignmentViewModel.ReadyText))
            {
                _announcedReady = _walk?.ReadyText;
            }

            Announce(region);
        }
    }

    /// <summary>Raises the live region event once the binding updated the text (WPF raises none by itself).</summary>
    private void Announce(FrameworkElement region)
    {
        if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
                UIElementAutomationPeer.CreatePeerForElement(region)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged));
        }
    }

    /// <summary>A double-click on a row makes it current (D3: a deliberate action; a click only inspects).</summary>
    private void OnPersonDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListViewItem { DataContext: CardPersonRowViewModel row } && _walk?.MakeCurrentCommand is { } command && command.CanExecute(row))
        {
            command.Execute(row);
            e.Handled = true;
        }
    }

    /// <summary>The text of a note shown by <paramref name="host"/> (the template's <c>NoteText</c>), or the host itself.</summary>
    private static FrameworkElement NoteTextOf(ContentControl host) => Find<TextBlock>(host, "NoteText") ?? (FrameworkElement)host;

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
