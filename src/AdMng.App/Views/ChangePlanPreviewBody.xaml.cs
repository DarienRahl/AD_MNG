using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using AdMng.Presentation.Changes;

namespace AdMng.App.Views;

/// <summary>
/// The body of the change plan preview (design note docs/dev/k-computers-and-gpo.md 3.3), hosted by the preview window and
/// by "Copy user". Its DataContext is a <see cref="ChangePlanPreviewViewModel"/> (or null while its host has none): after
/// an execution the results tab is selected, for another plan the changes tab again.
/// </summary>
public partial class ChangePlanPreviewBody : UserControl
{
    private ChangePlanPreviewViewModel? _viewModel;

    public ChangePlanPreviewBody()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _viewModel = e.NewValue as ChangePlanPreviewViewModel;
        if (_viewModel is null)
        {
            return;
        }

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        ShowStep();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ChangePlanPreviewViewModel.Step))
        {
            ShowStep();
        }
    }

    private void ShowStep() => PreviewTabs.SelectedItem = _viewModel?.IsResultsStep == true ? ResultsTab : ChangesTab;
}
