using System.ComponentModel;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using AdMng.App.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.Settings;

namespace AdMng.App.Views;

/// <summary>
/// The settings window (<see cref="SettingsViewModel"/>, modal; docs/dev/v5-settings.md D1-D6, D8, D11, unit 2). Save writes
/// what changed and applies the language and the theme; <see cref="Result"/> is true after saving.
/// </summary>
/// <remarks>
/// What the view does itself: it gives every card its marks from the view model (<see cref="SettingsViewModel.Cards"/>), keeps
/// the window inside the work area, starts with the focus on the category opened, takes Ctrl+F and F3 to the search box, keeps
/// Enter and Esc of the search box from Save and Cancel (Enter opens the first result, Esc clears the text), opens the card of a
/// result or of the value that is not valid (its expander expanded, scrolled into view, its control focused, the card highlighted),
/// ends a search when a category is pressed, and announces the live regions
/// (WPF raises no live region event by itself). Focus never activates the window: in a window that is not active only its
/// logical focus moves (<see cref="SettingsCards.Focus"/>).
/// </remarks>
public partial class SettingsWindow : Window, IDialogResultWindow
{
    /// <summary>
    /// The cards the catalog has that no page shows on their own, by the card that holds them: the given names and the title
    /// table are in the Salutations expander, the confirmation of sending without TLS under the TLS choice.
    /// </summary>
    private static readonly Dictionary<string, string> HeldBy = new(StringComparer.Ordinal)
    {
        ["messages.salutationLists"] = "messages.salutations",
        ["messages.smtpInsecureConfirmed"] = "messages.smtpTls",
    };

    private readonly WindowViewModelLifecycle _lifecycle;
    private readonly List<ISettingsCard> _cards;

    public SettingsWindow(SettingsViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        DataContext = viewModel;

        // Every card of every page, shown or not: its marks are the view model's (the Custom pill, the unsaved change, the restore).
        _cards = [.. LogicalDescendants(SettingsTabs).OfType<ISettingsCard>()];
        foreach (var card in _cards)
        {
            if (card.CardId is { } id && viewModel.Cards.TryGetValue(id, out var state))
            {
                card.State = state;
            }
        }

        if (viewModel.Messages is { } messages)
        {
            messages.SmtpPasswordInput = new PasswordBoxInput(MessagesPasswordBox);
            Closed += (_, _) => MessagesPasswordBox.Clear();
        }

        FitToWorkArea();
        _lifecycle = new WindowViewModelLifecycle(this, viewModel);
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        Closed += (_, _) => viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        Loaded += OnLoaded;
        PreviewKeyDown += OnWindowPreviewKeyDown;
        SettingsSearchBox.PreviewKeyDown += OnSearchPreviewKeyDown;
        CategoryList.SelectionChanged += OnCategorySelectionChanged;
        CategoryList.PreviewMouseLeftButtonDown += OnCategoryListPreviewMouseDown;
    }

    public SettingsViewModel ViewModel { get; }

    public bool? Result => _lifecycle.Result;

    /// <summary>Completes when the view model finished loading.</summary>
    public Task Initialization => _lifecycle.Initialization;

    /// <summary>The cards of every page (for the tests: each is in the catalog, each control is named).</summary>
    internal IReadOnlyList<ISettingsCard> Cards => _cards;

    /// <summary>The card of <paramref name="cardId"/> (or the card that holds it), or null when no page shows it.</summary>
    internal FrameworkElement? CardElement(string cardId) =>
        Find(cardId) ?? (HeldBy.TryGetValue(cardId, out var holder) ? Find(holder) : null);

    /// <summary>
    /// Ctrl+F and F3 focus the search box with its text selected (D11). True when the key was the window's.
    /// </summary>
    internal bool HandleShortcut(Key key, ModifierKeys modifiers)
    {
        if ((key == Key.F && modifiers == ModifierKeys.Control) || (key == Key.F3 && modifiers == ModifierKeys.None))
        {
            SettingsCards.Focus(SettingsSearchBox);
            SettingsSearchBox.SelectAll();
            return true;
        }

        return false;
    }

    /// <summary>
    /// Enter in the search box opens the first result and Esc with text clears it (D8). Both are handled here, so the Save
    /// button (<c>IsDefault</c>) never sees the Enter and Cancel the Esc that cleared the box. True when the key was the box's.
    /// </summary>
    internal bool HandleSearchKey(Key key)
    {
        switch (key)
        {
            case Key.Enter:
                if (ViewModel.Results.Count > 0)
                {
                    ViewModel.OpenResultCommand.Execute(ViewModel.Results[0]);
                }

                return true;
            case Key.Escape when SettingsSearchBox.Text.Length > 0:
                ViewModel.ClearSearchCommand.Execute(null);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Opens the card <paramref name="cardId"/> on the page shown (D8, and <em>Show</em> of D11): the expanders around it expand -
    /// and the card itself when it is an expander (the given names and titles are in the body of Salutations, so is a title
    /// attribute that is not valid) - it is scrolled into view, its control takes the focus and the card is highlighted for
    /// <c>Motion.Highlight</c>.
    /// </summary>
    internal void OpenCard(string? cardId)
    {
        if (cardId is null || CardElement(cardId) is not { } element)
        {
            return;
        }

        if (element is Expander { IsExpanded: false } own)
        {
            own.IsExpanded = true;
        }

        for (var parent = LogicalTreeHelper.GetParent(element); parent is not null; parent = LogicalTreeHelper.GetParent(parent))
        {
            if (parent is Expander { IsExpanded: false } expander)
            {
                expander.IsExpanded = true;
            }
        }

        UpdateLayout();
        element.BringIntoView();
        var card = (ISettingsCard)element;
        if (card.PrimaryControl() is { IsVisible: true, IsEnabled: true } control)
        {
            SettingsCards.Focus(control);
        }

        card.Highlight();
    }

    /// <summary>
    /// The live regions a screen reader must hear: the count of unsaved changes and the count of results, when they change, and
    /// the empty state of a search without results; null otherwise.
    /// </summary>
    internal FrameworkElement? LiveRegionFor(string? propertyName) => propertyName switch
    {
        nameof(SettingsViewModel.UnsavedText) when ViewModel.UnsavedText is not null => UnsavedChangesText,
        nameof(SettingsViewModel.ResultsText) when ViewModel.ResultsText is not null => SearchResultsText,
        nameof(SettingsViewModel.NoResultsText) when ViewModel.NoResultsText is not null => SearchEmptyState,
        _ => null,
    };

    private FrameworkElement? Find(string cardId) =>
        _cards.FirstOrDefault(c => string.Equals(c.CardId, cardId, StringComparison.Ordinal)) as FrameworkElement;

    /// <summary>Every logical descendant of <paramref name="root"/> (the pages that are not shown included).</summary>
    private static IEnumerable<DependencyObject> LogicalDescendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var descendant in LogicalDescendants(child))
            {
                yield return descendant;
            }
        }
    }

    /// <summary>The window is never higher than the work area (D1: 1366 × 768 at 125 % leaves about 576 DIP under the taskbar).</summary>
    private void FitToWorkArea()
    {
        var workArea = SystemParameters.WorkArea.Height;
        if (workArea > 0)
        {
            MaxHeight = Math.Max(MinHeight, workArea);
            Height = Math.Min(Height, MaxHeight);
        }
    }

    /// <summary>The focus starts in the category list, on the category opened (D11).</summary>
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        FocusSelectedCategory();
    }

    private void FocusSelectedCategory()
    {
        if (CategoryList.SelectedItem is { } item && CategoryList.ItemContainerGenerator.ContainerFromItem(item) is ListBoxItem container)
        {
            SettingsCards.Focus(container);
        }
        else
        {
            SettingsCards.Focus(CategoryList);
        }
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!e.Handled && HandleShortcut(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers))
        {
            e.Handled = true;
        }
    }

    private void OnSearchPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!e.Handled && Keyboard.Modifiers == ModifierKeys.None && HandleSearchKey(e.Key))
        {
            e.Handled = true;
        }
    }

    /// <summary>Ctrl+Tab with the focus in the list: the focus goes with the selection.</summary>
    private void OnCategorySelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CategoryList.IsKeyboardFocusWithin
            && CategoryList.SelectedItem is { } item
            && CategoryList.ItemContainerGenerator.ContainerFromItem(item) is ListBoxItem { IsKeyboardFocused: false } container)
        {
            container.Focus();
        }
    }

    /// <summary>
    /// A press on a category during a search shows its page (the view model ends the search when the selection changes; a
    /// press on the category already selected changes nothing, so it ends the search here). The press goes on to the list.
    /// </summary>
    private void OnCategoryListPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (ViewModel.IsSearching
            && e.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement(CategoryList, source) is ListBoxItem)
        {
            ViewModel.ClearSearchCommand.Execute(null);
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(SettingsViewModel.HighlightedCardId) when ViewModel.HighlightedCardId is { } id:
                // After the layout of the page the result selected, or the category of the value that is not valid (Show).
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => OpenCard(id));
                break;
            case nameof(SettingsViewModel.SelectedCategoryId):
                // The page that had the focus went away (Ctrl+Tab in a page): the focus goes to the list, not to nowhere.
                Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
                {
                    if (IsActive && !IsKeyboardFocusWithin)
                    {
                        FocusSelectedCategory();
                    }
                });
                break;
        }

        if (LiveRegionFor(e.PropertyName) is { } region && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
                UIElementAutomationPeer.CreatePeerForElement(region)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged));
        }
    }
}
