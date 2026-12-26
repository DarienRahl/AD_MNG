using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AdMng.App.Connections;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.Connections;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Pki;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Shell;

namespace AdMng.App.Views.Pki;

/// <summary>
/// The <i>Certyfikaty</i> window (<see cref="CertificatesViewModel"/>, docs/dev/p-certificate-services.md 3.4; one per connection
/// window). The view model asks before it closes (a reminder while passwords were not handed out or keys are held) and pages
/// follow the connection's session by themselves - so the window shows the connection's current identity above them (a
/// snapshot, as other windows have, would name the previous domain after a reconnect).
/// </summary>
/// <remarks>
/// What the view does itself: it creates a page's view when the page is first shown and keeps it (only the shown one is
/// visible), it goes round the pages on Ctrl+Tab and Ctrl+Shift+Tab (the <c>.sig</c> page, which has no view, is skipped), moves
/// the keyboard to the page's search box on Ctrl+F and keeps the window inside the work area. A tab control inside a page (the
/// P1 overview) keeps its own Ctrl+Tab.
/// </remarks>
public partial class CertificatesWindow : Window, IDialogResultWindow
{
    private readonly WindowViewModelLifecycle _lifecycle;
    private readonly Dictionary<object, ContentControl> _views = new(ReferenceEqualityComparer.Instance);

    public CertificatesWindow(CertificatesViewModel viewModel, ConnectionContext? connection = null, ILocalizer? localizer = null)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        DataContext = viewModel;
        FitToWorkArea();
        if (connection is not null && localizer is not null)
        {
            FollowIdentity(connection, localizer);
        }

        _lifecycle = new WindowViewModelLifecycle(this, viewModel);
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        Closed += (_, _) => viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        KeyDown += OnWindowKeyDown;
        ShowPage(viewModel.CurrentPage);
    }

    public CertificatesViewModel ViewModel { get; }

    public bool? Result => _lifecycle.Result;

    /// <summary>Completes when the view model read what the page the window opened on reads first.</summary>
    public Task Initialization => _lifecycle.Initialization;

    /// <summary>Shows the next page of the list (<paramref name="forward"/>) or the previous one (Ctrl+Tab, Ctrl+Shift+Tab).</summary>
    internal void MovePage(bool forward)
    {
        var command = forward ? ViewModel.NextPageCommand : ViewModel.PreviousPageCommand;
        command.Execute(null);

        // The list does not show the .sig page (its feature is deferred, it has no view).
        if (ViewModel.CurrentKind == PkiPageKind.SigFromPfx)
        {
            command.Execute(null);
        }
    }

    /// <summary>Ctrl+F: the search box of the page shown; false when the page has none.</summary>
    internal bool FocusSearch()
    {
        if (ViewModel.CurrentPage is { } page && _views.TryGetValue(page, out var host) && FindSearchView(host) is { } view)
        {
            return view.FocusSearch();
        }

        if (ViewModel.CurrentPage is ISearchableDocument document)
        {
            document.FocusSearch();
            return true;
        }

        return false;
    }

    /// <summary>The window is never higher than the work area.</summary>
    private void FitToWorkArea()
    {
        var workArea = SystemParameters.WorkArea.Height;
        if (workArea > 0)
        {
            MaxHeight = Math.Max(MinHeight, workArea);
            Height = Math.Min(Height, MaxHeight);
        }
    }

    /// <summary>
    /// The strip and header of the connection's identity, again whenever it changes or the language does; dialogs over the window
    /// take the same identity.
    /// </summary>
    private void FollowIdentity(ConnectionContext connection, ILocalizer localizer)
    {
        void ShowIdentity()
        {
            var identity = connection.Identity;
            SetValue(ConnectionChrome.IdentityProperty, identity);
            IdentityHost.Content = ConnectionChrome.Banner(identity, localizer);
        }

        void OnChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(ShowIdentity);

        ShowIdentity();
        connection.Changed += OnChanged;
        localizer.CultureChanged += OnChanged;
        Closed += (_, _) =>
        {
            connection.Changed -= OnChanged;
            localizer.CultureChanged -= OnChanged;
        };
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CertificatesViewModel.CurrentPage))
        {
            ShowPage(ViewModel.CurrentPage);
        }
    }

    private void ShowPage(object? page)
    {
        ContentControl? shown = null;

        // The .sig page has no view: the pane stays empty.
        if (page is not null and not CertificatesSigFromPfxPageViewModel)
        {
            if (!_views.TryGetValue(page, out shown))
            {
                shown = new ContentControl { Content = page, Focusable = false, IsTabStop = false };
                _views[page] = shown;
                PageHost.Children.Add(shown);
            }
        }

        foreach (var view in _views.Values)
        {
            view.Visibility = ReferenceEquals(view, shown) ? Visibility.Visible : Visibility.Collapsed;
        }

        DocumentDescription.Visibility = page is PkiDocumentBase ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Handled)
        {
            return;
        }

        var modifiers = Keyboard.Modifiers;
        if (e.Key == Key.Tab && (modifiers == ModifierKeys.Control || modifiers == (ModifierKeys.Control | ModifierKeys.Shift)))
        {
            MovePage(forward: modifiers == ModifierKeys.Control);
            e.Handled = true;
        }
        else if (e.Key == Key.F && modifiers == ModifierKeys.Control)
        {
            e.Handled = FocusSearch();
        }
    }

    private static ICertificatesSearchView? FindSearchView(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ICertificatesSearchView view)
            {
                return view;
            }

            if (FindSearchView(child) is { } nested)
            {
                return nested;
            }
        }

        return null;
    }
}
