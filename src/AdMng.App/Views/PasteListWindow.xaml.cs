using System.Windows;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.PasteList;

namespace AdMng.App.Views;

/// <summary>
/// "Paste a list" (<see cref="PasteListViewModel"/>; docs/dev/p3-paste-list.md): a pasted or loaded list looked up on the
/// window's domain controller and put into the basket. Modeless, one per connection window. The window hosts the view model
/// only; the list box takes the keyboard when it opens and Enter outside it runs "Find".
/// </summary>
public partial class PasteListWindow : Window, IDialogResultWindow
{
    private readonly WindowViewModelLifecycle _lifecycle;

    public PasteListWindow(PasteListViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        DataContext = viewModel;
        _lifecycle = new WindowViewModelLifecycle(this, viewModel);
        Loaded += (_, _) => ListText.Focus();
    }

    public PasteListViewModel ViewModel { get; }

    public bool? Result => _lifecycle.Result;

    /// <summary>Completes when the view model finished loading (nothing is read: the operator pastes).</summary>
    public Task Initialization => _lifecycle.Initialization;
}
