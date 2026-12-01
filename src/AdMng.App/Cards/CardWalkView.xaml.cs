using System.Collections.Specialized;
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
    private CardCheckScanViewModel? _check;
    private CardSettingsDraftViewModel? _settings;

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

    /// <summary>The live region announced last (tests; set also when no screen reader listens).</summary>
    internal FrameworkElement? LastAnnounced { get; private set; }

    /// <summary>Raised with each live region announced, once the layout has run (tests; raised also without a screen reader).</summary>
    internal event EventHandler<FrameworkElement>? Announced;

    /// <summary>Focuses the box the operator types into now: the typed entry while it is open, else the scan box (D4 (a)).</summary>
    internal void FocusInput()
    {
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
            old.LateConflicts.CollectionChanged -= OnLateConflictsChanged;
        }

        _walk = walk;
        _announcedReady = walk?.ReadyText;
        ObserveCheck(walk?.CheckScan);
        ObserveSettings(walk?.SettingsPane);
        if (walk is not null)
        {
            walk.PropertyChanged += OnWalkPropertyChanged;
            walk.LateConflicts.CollectionChanged += OnLateConflictsChanged;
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
