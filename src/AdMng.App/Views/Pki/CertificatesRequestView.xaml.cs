using System.Windows;
using System.Windows.Controls;
using AdMng.App.Services;
using AdMng.Presentation.Pki.Certificates;

namespace AdMng.App.Views.Pki;

/// <summary>
/// <i>Wystaw certyfikat…</i> (DataContext: <see cref="CertificatesRequestPageViewModel"/>). The view hands the view model the two
/// password boxes of the server kind; it reads them only when the preview is made and clears them after it (rule 2). Choosing a
/// request file instead of a new key, and closing the window, clear them as well.
/// </summary>
public partial class CertificatesRequestView : UserControl
{
    private Window? _window;

    public CertificatesRequestView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += OnLoaded;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e) => HandBoxesOver(e.NewValue);

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        HandBoxesOver(DataContext);
        if (_window is null && Window.GetWindow(this) is { } window)
        {
            _window = window;
            window.Closed += (_, _) => ClearPasswordBoxes();
        }
    }

    private void HandBoxesOver(object? dataContext)
    {
        if (dataContext is CertificatesRequestPageViewModel viewModel)
        {
            viewModel.PasswordInput = new PasswordBoxInput(FirstPasswordBox);
            viewModel.RepeatPasswordInput = new PasswordBoxInput(RepeatPasswordBox);
        }
    }

    private void OnFromFileChecked(object sender, RoutedEventArgs e) => ClearPasswordBoxes();

    private void ClearPasswordBoxes()
    {
        FirstPasswordBox.Clear();
        RepeatPasswordBox.Clear();
    }
}
