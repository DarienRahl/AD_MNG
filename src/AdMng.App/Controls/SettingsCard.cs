using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AdMng.App.Behaviors;
using AdMng.App.Localization;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Settings.Catalog;

namespace AdMng.App.Controls;

/// <summary>
/// A card of the settings window or an expander of it (<see cref="SettingsCard"/>, <see cref="SettingsExpander"/>): what the
/// window needs of both - the id of the card in the catalog, the state the window's view model keeps for it, the control that
/// takes the card's name, and the highlight of a search result.
/// </summary>
internal interface ISettingsCard
{
    /// <summary>The id of the card in the catalog (<c>lists.inactiveDays</c>), or null for a section.</summary>
    string? CardId { get; }

    /// <summary>The marks of the card (<em>Custom</em>, unsaved, restore), set by the window from its view model.</summary>
    SettingsCardItem? State { get; set; }

    /// <summary>The control the card is about: the first control of its content that takes the keyboard.</summary>
    Control? PrimaryControl();

    /// <summary>"Look here": the tint fades over <c>Motion.Highlight</c>, or without motion the outline shows for that time.</summary>
    void Highlight();
}

/// <summary>
/// A card of the settings window (docs/dev/v5-settings.md D5; style <c>Ad.SettingsCard</c>, as a row of an expander
/// <c>Ad.SettingsRow</c>): a 20 px glyph in the text colour, the title (<see cref="HeaderedContentControl.Header"/>) and one line
/// of description, the control (<see cref="ContentControl.Content"/>) at the right - or under the text for a wide one
/// (<see cref="IsWide"/>) - then the <em>Custom</em> pill of a preference that differs from its default (D6) and the card's
/// <em>Restore the default</em> (D9), both from <see cref="State"/>. An optional <see cref="Footer"/> under it holds a note.
/// </summary>
/// <remarks>
/// <para><see cref="CardId"/> names the card in the catalog: the title and the description are the catalog's texts
/// (<c>Settings.Card.{id}.Title</c>, <c>.Description</c>) until the window sets <see cref="State"/>, whose description has the
/// counts of saved items filled in.</para>
/// <para>The card is not a tab stop; its control is, named by the card's title, described by its description and carrying
/// <em>Custom</em> as its item status (D11) - unless the markup named the control itself. A click on the card outside its
/// control focuses the control, and toggles it when it is a switch.</para>
/// </remarks>
public class SettingsCard : HeaderedContentControl, ISettingsCard
{
    /// <summary>The resource key of the style of a card on a page.</summary>
    public const string StyleKey = "Ad.SettingsCard";

    /// <summary>The style of a card that is a row in the body of an expander (no surface of its own, a divider above).</summary>
    public const string RowStyleKey = "Ad.SettingsRow";

    /// <summary>The tint layer of the template that the highlight fades.</summary>
    internal const string TintPartName = "PART_Tint";

    public static readonly DependencyProperty CardIdProperty = DependencyProperty.Register(
        nameof(CardId), typeof(string), typeof(SettingsCard), new PropertyMetadata(null, OnCardIdChanged));

    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(
        nameof(Description), typeof(string), typeof(SettingsCard), new PropertyMetadata(null));

    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(string), typeof(SettingsCard), new PropertyMetadata(null));

    public static readonly DependencyProperty StateProperty = DependencyProperty.Register(
        nameof(State), typeof(SettingsCardItem), typeof(SettingsCard), new PropertyMetadata(null, OnStateChanged));

    public static readonly DependencyProperty FooterProperty = DependencyProperty.Register(
        nameof(Footer), typeof(object), typeof(SettingsCard), new PropertyMetadata(null, OnFooterChanged));

    public static readonly DependencyProperty IsWideProperty = DependencyProperty.Register(
        nameof(IsWide), typeof(bool), typeof(SettingsCard), new PropertyMetadata(false));

    public static readonly DependencyProperty IsReadOnlyProperty = DependencyProperty.Register(
        nameof(IsReadOnly), typeof(bool), typeof(SettingsCard), new PropertyMetadata(false));

    public static readonly DependencyProperty IsRowProperty = DependencyProperty.Register(
        nameof(IsRow), typeof(bool), typeof(SettingsCard), new PropertyMetadata(false));

    private static readonly DependencyPropertyKey StatusTextPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(StatusText), typeof(string), typeof(SettingsCard), new PropertyMetadata(string.Empty));

    private static readonly DependencyPropertyKey IsHighlightedPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(IsHighlighted), typeof(bool), typeof(SettingsCard), new PropertyMetadata(false));

    private static readonly DependencyPropertyKey ShowsHighlightOutlinePropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(ShowsHighlightOutline), typeof(bool), typeof(SettingsCard), new PropertyMetadata(false));

    /// <summary><em>Custom</em> while the card's preference differs from its default, else empty: the item status of the control.</summary>
    public static readonly DependencyProperty StatusTextProperty = StatusTextPropertyKey.DependencyProperty;

    /// <summary>A search result or a link opened the card, for <c>Motion.Highlight</c>.</summary>
    public static readonly DependencyProperty IsHighlightedProperty = IsHighlightedPropertyKey.DependencyProperty;

    /// <summary>The highlight without motion: a 2 px outline in the focus colour for the same time.</summary>
    public static readonly DependencyProperty ShowsHighlightOutlineProperty = ShowsHighlightOutlinePropertyKey.DependencyProperty;

    private readonly SettingsCardHighlight _highlight;

    static SettingsCard()
    {
        // The card is no tab stop: its control is.
        FocusableProperty.OverrideMetadata(typeof(SettingsCard), new FrameworkPropertyMetadata(false));
        IsTabStopProperty.OverrideMetadata(typeof(SettingsCard), new FrameworkPropertyMetadata(false));
    }

    public SettingsCard()
    {
        SetResourceReference(StyleProperty, StyleKey);
        _highlight = new SettingsCardHighlight(this, IsHighlightedPropertyKey, ShowsHighlightOutlinePropertyKey);
        Loaded += (_, _) => SettingsCards.NameControl(this, PrimaryControl(), HeaderProperty, DescriptionProperty, StatusTextProperty);
    }

    /// <summary>The id of the card in the catalog: the title, the description and the search result that opens it.</summary>
    public string? CardId
    {
        get => (string?)GetValue(CardIdProperty);
        set => SetValue(CardIdProperty, value);
    }

    /// <summary>The one line under the title (secondary text, wraps).</summary>
    public string? Description
    {
        get => (string?)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    /// <summary>The glyph of the icon font before the title (a constant of <see cref="Glyphs"/>), or null.</summary>
    public string? Glyph
    {
        get => (string?)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    /// <summary>The marks of the card, from the window's view model (<see cref="SettingsViewModel.Cards"/>), or null.</summary>
    public SettingsCardItem? State
    {
        get => (SettingsCardItem?)GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    /// <summary>What stands under the card's row: a note that belongs to its value.</summary>
    public object? Footer
    {
        get => GetValue(FooterProperty);
        set => SetValue(FooterProperty, value);
    }

    /// <summary>The control stands under the title and the description, as wide as the card (lists, longer texts, tables).</summary>
    public bool IsWide
    {
        get => (bool)GetValue(IsWideProperty);
        set => SetValue(IsWideProperty, value);
    }

    /// <summary>The card shows a value that is changed elsewhere: no restore button of its own.</summary>
    public bool IsReadOnly
    {
        get => (bool)GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    /// <summary>A row in the body of an expander (set by <c>Ad.SettingsRow</c>): square corners, a divider above, no surface.</summary>
    public bool IsRow
    {
        get => (bool)GetValue(IsRowProperty);
        set => SetValue(IsRowProperty, value);
    }

    public string StatusText => (string)GetValue(StatusTextProperty);

    public bool IsHighlighted => (bool)GetValue(IsHighlightedProperty);

    public bool ShowsHighlightOutline => (bool)GetValue(ShowsHighlightOutlineProperty);

    /// <inheritdoc />
    public Control? PrimaryControl() => SettingsCards.PrimaryControlOf(Content as DependencyObject);

    /// <inheritdoc />
    public void Highlight() => _highlight.Start(GetTemplateChild(TintPartName) as UIElement);

    /// <summary>The footer is a logical child like the header and the content: it inherits the data context and finds the resources of the page also while the page is not shown.</summary>
    protected override System.Collections.IEnumerator LogicalChildren => SettingsCards.WithLogicalChild(base.LogicalChildren, Footer);

    /// <summary>
    /// A click on the card outside its control: the control takes the focus, and a switch toggles. A control of the card that
    /// takes its own clicks (a box, a button, the restore) has handled the press before it gets here.
    /// </summary>
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseDown(e);
        if (!e.Handled && e.ChangedButton == MouseButton.Left
            && SettingsCards.ActivateFromClick(this, PrimaryControl(), e.OriginalSource as DependencyObject))
        {
            e.Handled = true;
        }
    }

    private static void OnFooterChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var card = (SettingsCard)d;
        if (e.OldValue is not null)
        {
            card.RemoveLogicalChild(e.OldValue);
        }

        if (e.NewValue is not null)
        {
            card.AddLogicalChild(e.NewValue);
        }
    }

    private static void OnCardIdChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var card = (SettingsCard)d;
        SettingsCards.ApplyCardTexts(card, e.NewValue as string, card.State, HeaderProperty, DescriptionProperty);
    }

    private static void OnStateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var card = (SettingsCard)d;
        SettingsCards.FollowState(card, e.OldValue as SettingsCardItem, e.NewValue as SettingsCardItem, card.OnStatePropertyChanged);
        SettingsCards.ApplyCardTexts(card, card.CardId, card.State, HeaderProperty, DescriptionProperty);
        card.SetValue(StatusTextPropertyKey, SettingsCards.StatusTextOf(card.State));
    }

    private void OnStatePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SettingsCardItem.IsCustom) or nameof(SettingsCardItem.IsNotSet) or null or "")
        {
            SetValue(StatusTextPropertyKey, SettingsCards.StatusTextOf(State));
        }
    }
}

/// <summary>
/// The highlight of a settings card (D8): <c>Motion.Highlight</c> fades the card's tint; without motion the card shows its
/// outline. Either way <c>IsHighlighted</c> is true for the time of the token and false after it.
/// </summary>
internal sealed class SettingsCardHighlight(Control owner, DependencyPropertyKey isHighlighted, DependencyPropertyKey showsOutline)
{
    private DispatcherTimer? _timer;

    public void Start(UIElement? tint)
    {
        if (Motion.TimeOf(Motion.HighlightKey) is not { } time)
        {
            return;
        }

        var fades = tint is not null && Motion.Highlight(tint);
        owner.SetValue(isHighlighted, true);
        owner.SetValue(showsOutline, !fades);
        _timer?.Stop();
        _timer = new DispatcherTimer(DispatcherPriority.Background, owner.Dispatcher) { Interval = time };
        _timer.Tick += OnTick;
        _timer.Start();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (sender is DispatcherTimer timer)
        {
            timer.Stop();
            timer.Tick -= OnTick;
        }

        if (ReferenceEquals(sender, _timer))
        {
            _timer = null;
            owner.SetValue(isHighlighted, false);
            owner.SetValue(showsOutline, false);
        }
    }
}

/// <summary>What <see cref="SettingsCard"/> and <see cref="SettingsExpander"/> share: texts, the named control, the click, the focus.</summary>
internal static class SettingsCards
{
    /// <summary>
    /// The title and the description of the card <paramref name="id"/>: the catalog's texts, the description from
    /// <paramref name="state"/> once the window gave it (the counts filled in). A text the markup set itself is kept.
    /// </summary>
    public static void ApplyCardTexts(FrameworkElement card, string? id, SettingsCardItem? state, DependencyProperty header, DependencyProperty description)
    {
        if (string.IsNullOrEmpty(id))
        {
            return;
        }

        // An id the catalog does not know throws: a typing error in the markup fails the window's first test.
        var definition = SettingsCatalog.Card(id);
        if (IsOurs(card, header))
        {
            card.SetBinding(header, new TrBinding(definition.TitleKey));
        }

        if (IsOurs(card, description))
        {
            card.SetBinding(description, state is null
                ? new TrBinding(definition.DescriptionKey)
                : new Binding(nameof(SettingsCardItem.Description)) { Source = state, Mode = BindingMode.OneWay });
        }
    }

    /// <summary>The logical children of <paramref name="children"/> and <paramref name="extra"/> (a footer, a header value), if any.</summary>
    public static System.Collections.IEnumerator WithLogicalChild(System.Collections.IEnumerator? children, object? extra)
    {
        var all = new List<object>();
        while (children?.MoveNext() == true)
        {
            all.Add(children.Current);
        }

        if (extra is not null)
        {
            all.Add(extra);
        }

        return all.GetEnumerator();
    }

    /// <summary>Follows the item status of the card's state (unsubscribes from the old one).</summary>
    public static void FollowState(FrameworkElement card, SettingsCardItem? old, SettingsCardItem? state, PropertyChangedEventHandler handler)
    {
        if (old is not null)
        {
            old.PropertyChanged -= handler;
        }

        if (state is not null)
        {
            state.PropertyChanged += handler;
        }
    }

    /// <summary>
    /// The item status of the control (D6): <em>Custom</em> for a preference that differs from its default, <em>Not set</em>
    /// for a configuration value that is empty, else empty.
    /// </summary>
    public static string StatusTextOf(SettingsCardItem? state) => state switch
    {
        { IsCustom: true } => TranslationSource.Localizer[L.Settings.Marks.Custom],
        { IsNotSet: true } => TranslationSource.Localizer[L.Settings.Marks.NotSet],
        _ => string.Empty,
    };

    /// <summary>
    /// The first control of <paramref name="root"/> that takes the keyboard (the box, the list, the switch), in the order of the
    /// visual tree, or of the logical tree while the content is not shown yet; null when the card has no control.
    /// </summary>
    public static Control? PrimaryControlOf(DependencyObject? root)
    {
        if (root is null)
        {
            return null;
        }

        // A scroll viewer around a list is no control of the card's: the list in it is.
        if (root is Control { Focusable: true, IsTabStop: true } control and not ScrollViewer)
        {
            return control;
        }

        var visualChildren = root is Visual ? VisualTreeHelper.GetChildrenCount(root) : 0;
        if (visualChildren > 0)
        {
            for (var i = 0; i < visualChildren; i++)
            {
                if (PrimaryControlOf(VisualTreeHelper.GetChild(root, i)) is { } found)
                {
                    return found;
                }
            }

            return null;
        }

        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (PrimaryControlOf(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>
    /// The control is named by the card's title, described by its description and carries <em>Custom</em> as its item status
    /// (D11) - each only where the markup gave it nothing of its own (a button or a check box keeps the words on it). A card
    /// or an expander without a description (or a status) gives an empty text: the automation properties take no null.
    /// </summary>
    public static void NameControl(FrameworkElement card, Control? control, DependencyProperty header, DependencyProperty description, DependencyProperty status)
    {
        if (control is null)
        {
            return;
        }

        // A button or a check box with words of its own is named by them; a box, a list, a switch by the card.
        if (control is not ContentControl { Content: not null } && IsUnset(control, AutomationProperties.NameProperty))
        {
            BindingOperations.SetBinding(control, AutomationProperties.NameProperty, new Binding { Path = new PropertyPath(header), Source = card, Mode = BindingMode.OneWay, TargetNullValue = string.Empty });
        }

        if (IsUnset(control, AutomationProperties.HelpTextProperty))
        {
            BindingOperations.SetBinding(control, AutomationProperties.HelpTextProperty, new Binding { Path = new PropertyPath(description), Source = card, Mode = BindingMode.OneWay, TargetNullValue = string.Empty });
        }

        if (IsUnset(control, AutomationProperties.ItemStatusProperty))
        {
            BindingOperations.SetBinding(control, AutomationProperties.ItemStatusProperty, new Binding { Path = new PropertyPath(status), Source = card, Mode = BindingMode.OneWay, TargetNullValue = string.Empty });
        }
    }

    /// <summary>
    /// A click on the card that no control of it took: the card's control takes the focus, and a switch toggles. True when the
    /// click was the card's.
    /// </summary>
    public static bool ActivateFromClick(FrameworkElement card, Control? control, DependencyObject? source)
    {
        if (control is not { IsEnabled: true, IsVisible: true } || IsInsideAControl(source, card))
        {
            return false;
        }

        Focus(control);
        if (control is CheckBox box)
        {
            box.SetCurrentValue(ToggleButton.IsCheckedProperty, box.IsChecked != true);
        }

        return true;
    }

    /// <summary>
    /// Focuses <paramref name="element"/>: the keyboard focus in the active window; in a window that is not active only the
    /// window's logical focus moves - focusing an element of an inactive window activates it on Windows (the lesson of 0.17.0).
    /// The window gives the keyboard to it when it is activated.
    /// </summary>
    public static void Focus(UIElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (Window.GetWindow(element) is { IsActive: true })
        {
            element.Focus();
            return;
        }

        element.PreviewGotKeyboardFocus += RefuseKeyboardFocus;
        try
        {
            FocusManager.SetFocusedElement(FocusManager.GetFocusScope(element), element);
        }
        finally
        {
            element.PreviewGotKeyboardFocus -= RefuseKeyboardFocus;
        }
    }

    private static void RefuseKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => e.Handled = true;

    /// <summary>The source of a click is inside a control of the card (a box, a button, the restore button): that control's click.</summary>
    private static bool IsInsideAControl(DependencyObject? source, FrameworkElement card)
    {
        for (var node = source; node is not null && !ReferenceEquals(node, card); node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
        {
            if (node is Control { Focusable: true })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The value is ours to set: none yet, or one this class set (a binding to the card).</summary>
    private static bool IsOurs(FrameworkElement card, DependencyProperty property)
    {
        var local = card.ReadLocalValue(property);
        return local == DependencyProperty.UnsetValue
            || BindingOperations.GetBinding(card, property) is TrBinding or { Source: SettingsCardItem };
    }

    /// <summary>The markup gave the control nothing of its own for <paramref name="property"/>: no value, or the card's binding.</summary>
    private static bool IsUnset(DependencyObject element, DependencyProperty property) =>
        element.ReadLocalValue(property) == DependencyProperty.UnsetValue
        || BindingOperations.GetBinding(element, property) is { Source: ISettingsCard };
}
