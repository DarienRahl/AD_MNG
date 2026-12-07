using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using AdMng.Presentation.Settings;

namespace AdMng.App.Controls;

/// <summary>
/// The Fluent <see cref="Expander"/> as a settings card (docs/dev/v5-settings.md D5; style <c>Ad.SettingsExpander</c>): the
/// header is the card's row - a glyph, the title (<see cref="HeaderedContentControl.Header"/>), one line of description and an
/// optional value or control at the right (<see cref="HeaderValue"/>: <em>Direct SMTP</em> shows its server, <em>Motion</em> its
/// choice) - and the body holds the rows of the section (<c>Ad.SettingsRow</c> cards) on a lighter surface with dividers. A
/// section of a page (<em>Sender</em>, <em>Remote actions</em>) has no <see cref="CardId"/>; a card that keeps a longer
/// explanation in its body (<em>Motion</em>) has one, with the marks of a card (<see cref="State"/>).
/// </summary>
/// <remarks>
/// The whole header row expands and collapses it (a toggle button under the row, the expander's tab stop, named by the title);
/// the control of <see cref="HeaderValue"/> lies over that button and takes its own clicks and its own tab stop. Expanding is
/// not animated: motion is started from code only (Behaviors/Motion.cs), and the body simply appears.
/// </remarks>
public class SettingsExpander : Expander, ISettingsCard
{
    /// <summary>The resource key of the style in Themes/Controls.xaml.</summary>
    public const string StyleKey = "Ad.SettingsExpander";

    public static readonly DependencyProperty CardIdProperty = DependencyProperty.Register(
        nameof(CardId), typeof(string), typeof(SettingsExpander), new PropertyMetadata(null, OnCardIdChanged));

    public static readonly DependencyProperty DescriptionProperty = SettingsCard.DescriptionProperty.AddOwner(typeof(SettingsExpander));

    public static readonly DependencyProperty GlyphProperty = SettingsCard.GlyphProperty.AddOwner(typeof(SettingsExpander));

    public static readonly DependencyProperty StateProperty = DependencyProperty.Register(
        nameof(State), typeof(SettingsCardItem), typeof(SettingsExpander), new PropertyMetadata(null, OnStateChanged));

    public static readonly DependencyProperty HeaderValueProperty = DependencyProperty.Register(
        nameof(HeaderValue), typeof(object), typeof(SettingsExpander), new PropertyMetadata(null, OnHeaderValueChanged));

    public static readonly DependencyProperty IsReadOnlyProperty = SettingsCard.IsReadOnlyProperty.AddOwner(typeof(SettingsExpander));

    private static readonly DependencyPropertyKey StatusTextPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(StatusText), typeof(string), typeof(SettingsExpander), new PropertyMetadata(string.Empty));

    private static readonly DependencyPropertyKey IsHighlightedPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(IsHighlighted), typeof(bool), typeof(SettingsExpander), new PropertyMetadata(false));

    private static readonly DependencyPropertyKey ShowsHighlightOutlinePropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(ShowsHighlightOutline), typeof(bool), typeof(SettingsExpander), new PropertyMetadata(false));

    public static readonly DependencyProperty StatusTextProperty = StatusTextPropertyKey.DependencyProperty;

    public static readonly DependencyProperty IsHighlightedProperty = IsHighlightedPropertyKey.DependencyProperty;

    public static readonly DependencyProperty ShowsHighlightOutlineProperty = ShowsHighlightOutlinePropertyKey.DependencyProperty;

    private readonly SettingsCardHighlight _highlight;

    static SettingsExpander()
    {
        // The toggle button of the header is the tab stop, not the expander.
        FocusableProperty.OverrideMetadata(typeof(SettingsExpander), new FrameworkPropertyMetadata(false));
        IsTabStopProperty.OverrideMetadata(typeof(SettingsExpander), new FrameworkPropertyMetadata(false));
    }

    public SettingsExpander()
    {
        SetResourceReference(StyleProperty, StyleKey);
        _highlight = new SettingsCardHighlight(this, IsHighlightedPropertyKey, ShowsHighlightOutlinePropertyKey);
        Loaded += (_, _) =>
        {
            SettingsCards.NameControl(this, HeaderToggle(), HeaderProperty, DescriptionProperty, StatusTextProperty);
            SettingsCards.NameControl(this, SettingsCards.PrimaryControlOf(HeaderValue as DependencyObject), HeaderProperty, DescriptionProperty, StatusTextProperty);
        };
    }

    public string? CardId
    {
        get => (string?)GetValue(CardIdProperty);
        set => SetValue(CardIdProperty, value);
    }

    public string? Description
    {
        get => (string?)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    public string? Glyph
    {
        get => (string?)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    public SettingsCardItem? State
    {
        get => (SettingsCardItem?)GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    /// <summary>The value or the control of the header row, at the right (a combo box, the server of <em>Direct SMTP</em>).</summary>
    public object? HeaderValue
    {
        get => GetValue(HeaderValueProperty);
        set => SetValue(HeaderValueProperty, value);
    }

    public bool IsReadOnly
    {
        get => (bool)GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    public string StatusText => (string)GetValue(StatusTextProperty);

    public bool IsHighlighted => (bool)GetValue(IsHighlightedProperty);

    public bool ShowsHighlightOutline => (bool)GetValue(ShowsHighlightOutlineProperty);

    /// <inheritdoc />
    /// <remarks>The control of the header row, or the toggle button of the header when the row has none.</remarks>
    public Control? PrimaryControl() => SettingsCards.PrimaryControlOf(HeaderValue as DependencyObject) ?? HeaderToggle();

    /// <inheritdoc />
    public void Highlight() => _highlight.Start(GetTemplateChild(SettingsCard.TintPartName) as UIElement);

    /// <summary>The header value is a logical child like the header and the body: it inherits the data context also while the page is not shown.</summary>
    protected override System.Collections.IEnumerator LogicalChildren => SettingsCards.WithLogicalChild(base.LogicalChildren, HeaderValue);

    /// <summary>The toggle button of the header row (the template part <c>HeaderSite</c>).</summary>
    internal Control? HeaderToggle() => GetTemplateChild("HeaderSite") as Control;

    private static void OnHeaderValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var expander = (SettingsExpander)d;
        if (e.OldValue is not null)
        {
            expander.RemoveLogicalChild(e.OldValue);
        }

        if (e.NewValue is not null)
        {
            expander.AddLogicalChild(e.NewValue);
        }
    }

    private static void OnCardIdChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var expander = (SettingsExpander)d;
        SettingsCards.ApplyCardTexts(expander, e.NewValue as string, expander.State, HeaderProperty, DescriptionProperty);
    }

    private static void OnStateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var expander = (SettingsExpander)d;
        SettingsCards.FollowState(expander, e.OldValue as SettingsCardItem, e.NewValue as SettingsCardItem, expander.OnStatePropertyChanged);
        SettingsCards.ApplyCardTexts(expander, expander.CardId, expander.State, HeaderProperty, DescriptionProperty);
        expander.SetValue(StatusTextPropertyKey, SettingsCards.StatusTextOf(expander.State));
    }

    private void OnStatePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SettingsCardItem.IsCustom) or nameof(SettingsCardItem.IsNotSet) or null or "")
        {
            SetValue(StatusTextPropertyKey, SettingsCards.StatusTextOf(State));
        }
    }
}
