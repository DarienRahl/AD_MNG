using System.Windows;
using System.Windows.Controls;

namespace AdMng.App.Controls;

/// <summary>
/// The size of the interface text, for the context menus (Themes/Menus.xaml), which must not take the font of the element
/// they belong to. No window of the application sets a font, so every window shows its text in the defaults of the text
/// properties: the system message font (<see cref="SystemFonts.MessageFontFamilyKey"/>, a resource key) at the size the
/// Fluent theme gives it - the message font's size × 14/12, so 14 at the usual 9 pt. That size has no resource key; it is
/// the default of <see cref="Control.FontSizeProperty"/> on a window, read here.
/// It is read once, at start, when the application's resources are loaded: if the size of the system's message font changes
/// while the program runs, WPF gives the windows the new size (it coerces the font size of a window that sets none), and
/// the menus take it after a restart. The family, style and weight are dynamic resources and follow at once.
/// </summary>
public static class UiFont
{
    /// <summary>The font size of a window's text (and of every element that inherits it, such as the main menu).</summary>
    public static double Size => (double)Control.FontSizeProperty.GetMetadata(typeof(Window)).DefaultValue;
}
