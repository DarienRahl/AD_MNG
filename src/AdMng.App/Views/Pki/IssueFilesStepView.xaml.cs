using System.Windows;
using System.Windows.Controls;
using AdMng.App.Services;
using AdMng.Presentation.Pki.Certificates;

namespace AdMng.App.Views.Pki;

/// <summary>
/// Step <i>Pliki i hasła</i> (DataContext: the wizard's page view model). The view hands the view model the two password boxes of a
/// typed password; it reads them only when the plan is made and clears them after it (rule 2). Unticking the typed password and
/// closing the window clear them as well.
/// </summary>
public partial class IssueFilesStepView : UserControl
{
    private Window? _window;

    public IssueFilesStepView()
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
        if (dataContext is CertificatesIssuePageViewModel viewModel)
        {
            viewModel.PasswordInput = new PasswordBoxInput(FirstPasswordBox);
            viewModel.RepeatPasswordInput = new PasswordBoxInput(RepeatPasswordBox);
        }
    }

    private void OnTypedPasswordUnchecked(object sender, RoutedEventArgs e) => ClearPasswordBoxes();

    private void ClearPasswordBoxes()
    {
        FirstPasswordBox.Clear();
        RepeatPasswordBox.Clear();
    }
}
