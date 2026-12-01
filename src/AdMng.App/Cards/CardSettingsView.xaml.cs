using System.Windows.Controls;

namespace AdMng.App.Cards;

/// <summary>
/// The settings pane of the card walk (DataContext: <see cref="Presentation.BatchEditing.Cards.CardSettingsDraftViewModel"/>,
/// docs/dev/phase3-card-assignment.md D8); Apply and Cancel are the card step's (<see cref="CardWalkView"/>).
/// </summary>
public partial class CardSettingsView : UserControl
{
    public CardSettingsView()
    {
        InitializeComponent();
    }
}
