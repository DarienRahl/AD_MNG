using System.Windows;
using System.Windows.Controls;

namespace AdMng.App.Views;

/// <summary>
/// The list of "Paste a list" (text, column, what to look for and one row per entry), hosted by <see cref="PasteListWindow"/>
/// and by <see cref="GroupSyncWindow"/>. Its DataContext is a <see cref="Presentation.PasteList.PasteListViewModel"/>.
/// </summary>
public partial class PasteListBody : UserControl
{
    /// <summary>Whether the boxes of the object types are shown (a host with its own choice of the types hides them).</summary>
    public static readonly DependencyProperty ShowTypesProperty = DependencyProperty.Register(
        nameof(ShowTypes), typeof(bool), typeof(PasteListBody), new PropertyMetadata(true));

    public PasteListBody() => InitializeComponent();

    public bool ShowTypes
    {
        get => (bool)GetValue(ShowTypesProperty);
        set => SetValue(ShowTypesProperty, value);
    }
}
