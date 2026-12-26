using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace AdMng.App.Views.Pki;

/// <summary>
/// Step <i>Wyniki</i> (DataContext: the wizard's page view model). When the QR panel opens, the keyboard goes to the phone number.
/// </summary>
public partial class IssueResultsStepView : UserControl
{
    public IssueResultsStepView()
    {
        InitializeComponent();
    }

    private void OnSmsPanelVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            // After the panel's bindings filled it.
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (SmsNumberBox.IsVisible)
                {
                    SmsNumberBox.Focus();
                }
            });
        }
    }
}
