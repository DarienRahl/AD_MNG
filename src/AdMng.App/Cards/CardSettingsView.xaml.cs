using System.Windows.Controls;

namespace AdMng.App.Cards;

/// <summary>
/// The card settings pane (DataContext: <see cref="Presentation.BatchEditing.Cards.CardSettingsDraftViewModel"/>,
/// docs/dev/phase3-card-assignment.md D8, docs/dev/phase3-card-lookup.md section 5), shown by both card windows; Apply and
/// Cancel are the window's (<see cref="CardWalkView"/>, <see cref="CardOwnerWindow"/>).
/// </summary>
public partial class CardSettingsView : UserControl
{
    public CardSettingsView()
    {
        InitializeComponent();
    }
}
