using System.Windows;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.Extraction;

namespace AdMng.App.Views;

/// <summary>
/// "Extract values" (<see cref="ExtractValuesViewModel"/>; docs/dev/p4-extract-values.md): values from many objects, ready
/// to paste or save. Modeless, a window of its own for every call, owned by this connection's main window.
/// </summary>
public partial class ExtractValuesWindow : Window, IDialogResultWindow
{
    private readonly WindowViewModelLifecycle _lifecycle;

    public ExtractValuesWindow(ExtractValuesViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = viewModel;
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        _lifecycle = new WindowViewModelLifecycle(this, viewModel);
        Loaded += OnLoaded;
    }

    public ExtractValuesViewModel ViewModel { get; }

    public bool? Result => _lifecycle.Result;

    /// <summary>Completes when the window is ready (tests).</summary>
    internal Task Initialization => _lifecycle.Initialization;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        SourceKindBox.Focus();
    }
}
