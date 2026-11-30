using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using AdMng.App.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.UiTests.Infrastructure;

namespace AdMng.App.UiTests;

/// <summary>
/// The note (track V, stage V2b; docs/dev/v-interface-renewal.md, "V2b-1 as built"): the look of a sentence that belongs
/// to one field or one section - the styles <c>Ad.Note.Info</c>, <c>Ad.Note.Attention</c> and <c>Ad.Note.Error</c> on a
/// <see cref="ContentControl"/>. Quiet and inline: a glyph of the severity in its status colour and the content, no
/// fill and no border - not a banner, not the status line. Property checks on the named parts of the template.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class NoteUiTests
{
    private const string Weak = "Słabe mapowania: 1. Przy pełnym wymuszaniu silnego powiązania certyfikatów kontroler domeny je odrzuca – zastąp je mapowaniem wystawcy i numeru seryjnego.";

    [Theory]
    [InlineData("Ad.Note.Info", "TextFillColorSecondaryBrush", "TextFillColorSecondaryBrush")]
    [InlineData("Ad.Note.Attention", "SystemFillColorCautionBrush", "TextFillColorPrimaryBrush")]
    [InlineData("Ad.Note.Error", "SystemFillColorCriticalBrush", "TextFillColorPrimaryBrush")]
    public Task ANote_IsAGlyphInItsStatusColourAndItsContent_WithoutASurface(string styleKey, string glyphColourKey, string textColourKey) =>
        WpfTestHost.RunAsync(async () =>
        {
            var text = new TextBlock { Text = Weak, TextWrapping = TextWrapping.Wrap };
            var note = new ContentControl { Style = (Style)Application.Current.FindResource(styleKey), Content = text, Width = 320 };
            var window = ControlHost.Show(note);
            try
            {
                await UiTestSupport.WaitForIdleAsync(rounds: 2);
                var glyph = ControlHost.Part<TextBlock>(note, "PART_Glyph");
                var presenter = ControlHost.Part<ContentPresenter>(note, "PART_Text");

                // The glyph of the severity - told by its shape, not only by its colour - in the status colour.
                Assert.Equal(GlyphOf(styleKey), glyph.Text);
                Assert.Equal(GlyphOf(styleKey), Assert.IsType<string>(note.Tag));
                Assert.Equal(12d, glyph.FontSize);
                Assert.True(glyph.IsVisible);
                Assert.True(glyph.ActualWidth > 0, "the glyph of the note takes no room");
                Assert.Equal(ControlHost.ThemeColor(note, glyphColourKey), ControlHost.ColorOf(glyph.Foreground));

                // The content: the text of the note in the text colour of its severity, wrapped under itself - to the
                // right of the glyph, which stays on the first line.
                Assert.Same(text, presenter.Content);
                Assert.Equal(ControlHost.ThemeColor(note, textColourKey), ControlHost.ColorOf(text.Foreground));
                Assert.True(text.ActualHeight > glyph.ActualHeight * 2, "the text of the note did not wrap");
                Assert.True(LeftOf(text, note) >= glyph.ActualWidth + 6, "the text of the note starts under its glyph");
                Assert.True(TopOf(glyph, note) < glyph.ActualHeight, "the glyph is not on the first line of the note");
                Assert.Equal(320d, note.ActualWidth);

                // Quiet: no fill, no border, no element of a banner - and nothing to stop at with the keyboard.
                Assert.Null(note.Background);
                Assert.Equal(new Thickness(0), note.BorderThickness);
                Assert.Empty(UiWait.Descendants<Border>(note));
                Assert.False(note.Focusable);
                Assert.False(note.IsTabStop);

                // For a screen reader the note is its text; the glyph, a part of the template, is no element of its own.
                var peer = Assert.IsAssignableFrom<AutomationPeer>(UIElementAutomationPeer.CreatePeerForElement(text));
                Assert.Equal(Weak, peer.GetName());
                Assert.False(Assert.IsAssignableFrom<AutomationPeer>(UIElementAutomationPeer.CreatePeerForElement(glyph)).IsControlElement());
            }
            finally
            {
                window.Close();
            }
        });

    [Fact]
    public Task TheThreeSeverities_DifferInTheirGlyph_AndShareOneTemplate() => WpfTestHost.RunAsync(() =>
    {
        var info = (Style)Application.Current.FindResource("Ad.Note.Info");
        var attention = (Style)Application.Current.FindResource("Ad.Note.Attention");
        var error = (Style)Application.Current.FindResource("Ad.Note.Error");

        Assert.All([info, attention, error], style => Assert.Equal(typeof(ContentControl), style.TargetType));
        Assert.Same(info, attention.BasedOn);
        Assert.Same(info, error.BasedOn);
        Assert.Equal(3, new[] { GlyphOf("Ad.Note.Info"), GlyphOf("Ad.Note.Attention"), GlyphOf("Ad.Note.Error") }.Distinct(StringComparer.Ordinal).Count());
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheGlyphOfEachSeverity_IsTheGlyphTheStatusLineShowsForIt() => WpfTestHost.RunAsync(() =>
    {
        // A note and the status line tell a severity by the same shape: information, attention, error. (A note has no glyph of
        // its own to choose - an information note in a list of cautions is an Ad.Note.Info, with its colour too.)
        foreach (var (styleKey, kind) in new[]
        {
            ("Ad.Note.Info", AdMng.Presentation.Feedback.PageStatusKind.Idle),
            ("Ad.Note.Attention", AdMng.Presentation.Feedback.PageStatusKind.Attention),
            ("Ad.Note.Error", AdMng.Presentation.Feedback.PageStatusKind.Error),
        })
        {
            var style = (Style)Application.Current.FindResource(styleKey);
            var tag = Assert.Single(AllSetters(style), setter => setter.Property == FrameworkElement.TagProperty);
            Assert.Equal(GlyphOf(styleKey), Assert.IsType<string>(tag.Value));
            Assert.Equal(StatusLine.IconOf(kind).Glyph, GlyphOf(styleKey));
        }

        return Task.CompletedTask;
    });

    /// <summary>The setters of a style and of the styles it is based on, the style's own first (the first one of a property wins).</summary>
    private static IEnumerable<Setter> AllSetters(Style style)
    {
        var own = style.Setters.OfType<Setter>().ToList();
        var inherited = style.BasedOn is { } basedOn ? AllSetters(basedOn).Where(setter => own.All(o => o.Property != setter.Property)) : [];
        return own.Concat(inherited);
    }

    private static string GlyphOf(string styleKey) => styleKey switch
    {
        "Ad.Note.Info" => Glyphs.Info,
        "Ad.Note.Attention" => Glyphs.Warning,
        _ => Glyphs.Error,
    };

    private static double LeftOf(FrameworkElement element, UIElement relativeTo) => element.TranslatePoint(new Point(0, 0), relativeTo).X;

    private static double TopOf(FrameworkElement element, UIElement relativeTo) => element.TranslatePoint(new Point(0, 0), relativeTo).Y;
}
