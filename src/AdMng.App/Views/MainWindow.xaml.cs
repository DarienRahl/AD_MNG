using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using AdMng.App.Behaviors;
using AdMng.App.Connections;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.Connections;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Services;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Views;

namespace AdMng.App.Views;

/// <summary>
/// The ADUC-style main window over <see cref="ShellViewModel"/>: menu, toolbar, address bar, global search, navigation
/// tree, document tabs, details pane, status bar with identity banner and activity center, command palette and toasts.
/// Keyboard shortcuts come from the shell's command descriptors (object commands only while a list has the focus).
/// One main window per connection window (design note docs/dev/multi-window.md): the title starts with the domain, a
/// strip and a badge show the connection colour, closing it ends only its connection.
/// </summary>
public partial class MainWindow : Window
{
    private readonly IDialogService _dialogs;
    private readonly ViewLibrary _views;
    private readonly ILocalizer _localizer;
    private readonly ToolWindows _tools;
    private readonly IAppDistribution _distribution;
    private readonly ConnectionWindowManager? _windows;
    private readonly IObjectLocator? _locator;
    private GridLength _detailsWidth = new(300);
    private bool _closeConfirmed;
    private bool _confirmingClose;
    private bool _closed;
    private bool _addressPicked;
    private TreeViewItem? _dropTarget;
    private TaskCompletionSource<bool>? _closeRequest;

    /// <remarks>
    /// <c>connection</c> and <c>windows</c>: this window's connection and the application's connection windows (null in
    /// hosts without them). The shell is the scope's: a second main window of the same scope, or one over a shell whose
    /// window already closed, fails (<see cref="ShellViewModel.AttachToWindow"/>). <c>locator</c>: <em>Show in the tree</em> of
    /// the connection's windows (docs/dev/phase3-card-lookup.md L9) - the shell selects the object, this window comes to the front.
    /// </remarks>
    public MainWindow(
        ShellViewModel shell,
        NotificationService notifications,
        AppearanceService appearance,
        IDialogService dialogs,
        ViewLibrary views,
        ILocalizer localizer,
        ToolWindows tools,
        IAppDistribution distribution,
        ConnectionContext? connection = null,
        ConnectionWindowManager? windows = null,
        IObjectLocator? locator = null)
    {
        ArgumentNullException.ThrowIfNull(notifications);
        ArgumentNullException.ThrowIfNull(appearance);
        Shell = shell ?? throw new ArgumentNullException(nameof(shell));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _views = views ?? throw new ArgumentNullException(nameof(views));
        _localizer = localizer ?? throw new ArgumentNullException(nameof(localizer));
        _tools = tools ?? throw new ArgumentNullException(nameof(tools));
        _distribution = distribution ?? throw new ArgumentNullException(nameof(distribution));
        _windows = windows;
        shell.AttachToWindow();
        ConnectionChrome.SetConnectionId(this, connection?.Id ?? shell.Connection?.Id);

        InitializeComponent();
        UiLanguage.ApplyTo(this);

        // Menus over other view models get their DataContext before the window's, so they never bind to the shell.
        ThemeMenu.DataContext = appearance;
        LanguageMenu.DataContext = appearance;
        ToastHost.ItemsSource = notifications.Toasts;
        DataContext = shell;

        BuildKeyBindings();
        UpdateDetailsPane();
        UpdateTaskbar();
        ExitAllMenuItem.Visibility = windows is null ? Visibility.Collapsed : Visibility.Visible;

        shell.FocusRequested += OnFocusRequested;
        shell.RenameRequested += OnRenameRequested;
        shell.PropertyChanged += OnShellPropertyChanged;
        shell.CommandPalette.PropertyChanged += OnPaletteChanged;

        // The shell answers Show in the tree itself (it is subscribed with its own locator); the window comes to the front.
        _locator = locator;
        if (locator is not null)
        {
            locator.Requested += OnObjectLocatorRequested;
        }
    }

    /// <summary>The shell view model (DataContext).</summary>
    public ShellViewModel Shell { get; }

    /// <summary>The list view of the selected document (null when no tab is open or it is not realized yet).</summary>
    public ObjectListView? SelectedListView => FindListView(Shell.SelectedDocument);

    /// <summary>The list view showing <paramref name="document"/>.</summary>
    public ObjectListView? FindListView(ObjectListViewModel? document)
    {
        if (document is null || DocumentHost.ItemContainerGenerator.ContainerFromItem(document) is not ContentPresenter presenter)
        {
            return null;
        }

        return VisualTreeHelper.GetChildrenCount(presenter) > 0 ? VisualTreeHelper.GetChild(presenter, 0) as ObjectListView : null;
    }

    /// <summary>
    /// Closes the window after its questions (running operations, unsaved generated passwords, certificate passwords and keys
    /// of the connection, unsaved tabs). True when it closed, false when the operator kept it open ("Zakończ program" stops at
    /// the first refusal).
    /// </summary>
    public Task<bool> TryCloseAsync()
    {
        if (_closed)
        {
            return Task.FromResult(true);
        }

        _closeRequest ??= new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var request = _closeRequest.Task;
        Close();
        if (_closed)
        {
            _closeRequest?.TrySetResult(true);
        }

        return request;
    }

    /// <summary>
    /// The view models whose operations the close question looks at (<see cref="RunningWork"/>): the shell, so every tab, and the
    /// windows this one owns - closing this window closes them without asking, so a send or a save that runs in one of them is asked
    /// about here, once.
    /// </summary>
    private object?[] WorkViewModels() => [Shell, .. OwnedWindows.OfType<Window>().Select(window => window.DataContext)];

    /// <summary>
    /// The certificate windows this one owns that hold a <c>.pfx</c> they could not write: the only copy of a private key, and
    /// closing this window closes them without asking.
    /// </summary>
    private CertificatesViewModel[] UnwrittenPfxWindows() =>
        [.. OwnedWindows.OfType<Window>().Select(window => window.DataContext).OfType<CertificatesViewModel>().Where(c => c.HasUnwrittenPfx)];

    /// <summary>Asks for each unwritten <c>.pfx</c> whether to give it up; false at the first No.</summary>
    private async Task<bool> ConfirmDiscardUnwrittenPfxAsync()
    {
        foreach (var certificates in UnwrittenPfxWindows())
        {
            if (!await certificates.ConfirmDiscardUnwrittenPfxAsync().ConfigureAwait(true))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The domain this window works in, for the questions before it closes.</summary>
    private string Domain => Shell.Connection?.Identity?.DomainDnsName ?? string.Empty;

    protected override void OnClosing(CancelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnClosing(e);
        if (e.Cancel || _closeConfirmed
            || (!Shell.Activities.HasRunning && !_tools.HasUnsavedGeneratedPasswords && !Shell.HasUnsavedDocuments
                && Shell.Issuance is not { NeedsCloseConfirmation: true }
                && UnwrittenPfxWindows().Length == 0
                && !RunningWork.HasRunningWrites(WorkViewModels())))
        {
            return;
        }

        // Running batches would be cut off, a send, a save or an update that runs in a tab or in a window of this one would be
        // cut off, generated passwords that were not exported would be lost with the batch editors (owned windows close without
        // asking), the passwords and keys of issued certificates would be lost with the connection, an unwritten .pfx with the
        // Certificates window, and a tab's unsaved changes (the Watchdog configuration) would be discarded: cancel this close and
        // ask first.
        // The question (a modal dialog) and the second Close() must run after this event: WPF throws when Close() is called
        // while the window is closing.
        e.Cancel = true;
        if (!_confirmingClose)
        {
            _confirmingClose = true;
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Normal, ConfirmClose);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        _closeRequest?.TrySetResult(true);
        _closeRequest = null;
        Shell.FocusRequested -= OnFocusRequested;
        Shell.RenameRequested -= OnRenameRequested;
        Shell.PropertyChanged -= OnShellPropertyChanged;
        Shell.CommandPalette.PropertyChanged -= OnPaletteChanged;
        if (_locator is not null)
        {
            _locator.Requested -= OnObjectLocatorRequested;
        }

        Shell.Dispose();
        base.OnClosed(e);
    }

    /// <summary>
    /// <em>Show in the tree</em> from a window of this connection (docs/dev/phase3-card-lookup.md L9): the shell opens the object's
    /// container and selects it; the window is activated, so the operator sees it. A minimized window would be restored first, for
    /// a requester that is not owned by it - the lookup is, and is hidden while its owner is minimized. The DN is not kept.
    /// </summary>
    private void OnObjectLocatorRequested(object? sender, string distinguishedName)
    {
        if (_closed)
        {
            return;
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
    }

    private async void ConfirmClose()
    {
        var closing = false;
        try
        {
            // Only this connection window closes: the questions name its domain (title, dialog header and sentence).
            var title = _localizer.Format(L.Connections.CloseWindowTitle, Domain);
            // One question for everything that works in the tabs, in the windows this one owns and in the background of the
            // connection (the owner's decision D-A): closing this window ends the connection, so nothing can go on without it -
            // Stop and close waits until the objects in progress are finished.
            if (!_closed
                && await RunningWork.ConfirmCloseAsync(_localizer, _dialogs, title, RunningWork.HoldersOf(WorkViewModels()), Shell.Activities).ConfigureAwait(true)
                && (!_tools.HasUnsavedGeneratedPasswords
                    || await _dialogs.ConfirmAsync(title, _localizer[L.Batch.DiscardPasswords], destructive: true).ConfigureAwait(true))
                && !_closed
                // P2b: a server .pfx that could not be written lives in the Certificates window only. Asked after the running
                // work ended, as a run just stopped may be the one that could not write it.
                && await ConfirmDiscardUnwrittenPfxAsync().ConfigureAwait(true)
                && !_closed
                // P2a (docs/dev/p-certificate-services.md 3.4): the certificate passwords and keys of the connection - one question,
                // with "Odrzuć te żądania" for the held requests; it first waits for a run that was just stopped to hand over.
                && (Shell.Issuance is null
                    || await Shell.Issuance.ConfirmCloseAsync(IssuanceCloseReason.CloseConnectionWindow).ConfigureAwait(true))
                && !_closed
                && await Shell.CanCloseDocumentsAsync().ConfigureAwait(true)
                && !_closed)
            {
                // Only once every question allowed the close: a window that stays open keeps the rows, passwords and keys.
                Shell.Issuance?.Clear();
                _closeConfirmed = true;
                closing = true;
                Close();
            }
        }
        finally
        {
            _confirmingClose = false;
            if (!closing && !_closed)
            {
                // Kept open: "Zakończ program" stops here.
                _closeRequest?.TrySetResult(false);
                _closeRequest = null;
            }
        }
    }

    // ---- Keyboard ----------------------------------------------------------------------------------------------

    /// <summary>
    /// Key bindings from the command descriptors. Object and "Copy as" commands (Delete, F2, Alt+Enter, Ctrl+C...) act on
    /// the list selection, so they are bound to the document area only - Delete in the search box or the tree never
    /// deletes list objects, and Ctrl+C there copies the text box's selection.
    /// </summary>
    private void BuildKeyBindings()
    {
        foreach (var descriptor in Shell.CommandDescriptors)
        {
            if (ShortcutText.TryParse(descriptor.Shortcut) is not { } gesture)
            {
                continue;
            }

            var binding = new KeyBinding(descriptor.Command, gesture) { CommandParameter = descriptor.Parameter };
            if (descriptor.CategoryKey is L.CommandCategories.Object or L.Copy.Category)
            {
                DocumentHost.InputBindings.Add(binding);
            }
            else
            {
                InputBindings.Add(binding);
            }
        }

        // Tab cycling like in browsers.
        InputBindings.Add(new KeyBinding(new RelayUiCommand(() => CycleTab(1)), Key.Tab, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new RelayUiCommand(() => CycleTab(-1)), Key.Tab, ModifierKeys.Control | ModifierKeys.Shift));
    }

    private void CycleTab(int delta)
    {
        var count = Shell.Documents.Count;
        if (count < 2)
        {
            return;
        }

        var index = Shell.SelectedTab is { } current ? Shell.Documents.IndexOf(current) : 0;
        Shell.SelectedTab = Shell.Documents[(((index + delta) % count) + count) % count];
    }

    private void OnFocusRequested(object? sender, ShellFocusTarget target)
    {
        if (target == ShellFocusTarget.Search)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            return;
        }

        if (AddressBox.Template?.FindName("PART_EditableTextBox", AddressBox) is TextBox editor)
        {
            editor.Focus();
            editor.SelectAll();
        }
        else
        {
            AddressBox.Focus();
        }
    }

    // ---- Shell state -------------------------------------------------------------------------------------------

    private void OnShellPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!Dispatcher.CheckAccess())
        {
            // Settings changes (details pane) may be raised on the thread that updated the settings.
            _ = Dispatcher.BeginInvoke(() => OnShellPropertyChanged(sender, e));
            return;
        }

        switch (e.PropertyName)
        {
            case nameof(ShellViewModel.IsDetailsPaneShown):
                UpdateDetailsPane();
                break;
            case nameof(ShellViewModel.ConnectionColor) or nameof(ShellViewModel.ConnectionLabel):
                UpdateTaskbar();
                break;
            case nameof(ShellViewModel.SelectedTab):
                // Let the new tab's list take the keyboard once it is realized (unless the operator is typing).
                _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
                {
                    if (Keyboard.FocusedElement is not TextBox && IsActive)
                    {
                        SelectedListView?.FocusList();
                    }
                });
                break;
        }
    }

    /// <summary>
    /// Shows or collapses the details pane and its column (hidden by Ctrl+D and on tabs without directory objects such
    /// as the Watchdog tab); the width the operator dragged it to comes back with it.
    /// </summary>
    private void UpdateDetailsPane()
    {
        var visible = Shell.IsDetailsPaneShown;
        if (!visible && DetailsColumn.Width.Value > 0)
        {
            _detailsWidth = DetailsColumn.Width;
        }

        DetailsPane.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        DetailsSplitter.Visibility = DetailsPane.Visibility;
        DetailsColumn.MinWidth = visible ? 200 : 0;
        DetailsColumn.Width = visible ? _detailsWidth : new GridLength(0);
    }

    private void OnRenameRequested(object? sender, ObjectRowViewModel row) => SelectedListView?.BeginRename(row);

    // ---- Menu / toolbar ----------------------------------------------------------------------------------------

    private void OnConnectClick(object sender, RoutedEventArgs e) => _dialogs.ShowConnectAsync();

    /// <summary>File → "Zamknij okno" (Alt+F4): this connection window only.</summary>
    private void OnExitClick(object sender, RoutedEventArgs e) => Close();

    /// <summary>File → "Zakończ program": every connection window, each asking its own questions.</summary>
    private async void OnExitAllClick(object sender, RoutedEventArgs e)
    {
        if (_windows is null)
        {
            Close();
            return;
        }

        await _windows.ExitAllAsync(this).ConfigureAwait(true);
    }

    /// <summary>
    /// The connection badge: the open connection windows (colour dot, domain · account, DC; this one checked) and
    /// "Nowe połączenie w nowym oknie…".
    /// </summary>
    private void OnConnectionBadgeClick(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = ConnectionBadge, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        menu.Items.Add(new MenuItem { Header = _localizer[L.Connections.OpenWindows], IsEnabled = false });
        foreach (var window in Shell.OpenWindows)
        {
            var item = new MenuItem
            {
                Header = window.Server.Length > 0 ? $"{window.Label}  ({window.Server})" : window.Label,
                IsChecked = window.IsCurrent,
                Command = Shell.ActivateWindowCommand,
                CommandParameter = window.Id,
                Icon = new System.Windows.Shapes.Ellipse { Width = 10, Height = 10, Fill = ConnectionChrome.Brush(window.Color) },
            };
            AutomationProperties.SetName(item, window.Label);
            menu.Items.Add(item);
        }

        menu.Items.Add(new Separator());
        var newWindow = new MenuItem { Command = Shell.NewConnectionWindowCommand, InputGestureText = ShortcutText.Format("Ctrl+Shift+N") };
        newWindow.SetBinding(HeaderedItemsControl.HeaderProperty, new Localization.TrBinding(L.Commands.NewConnectionWindow));
        menu.Items.Add(newWindow);
        ConnectionBadge.ContextMenu = menu;
        menu.IsOpen = true;
    }

    /// <summary>The taskbar button: a dot in the connection colour and the label (best effort; the title is the reliable cue).</summary>
    private void UpdateTaskbar()
    {
        TaskbarItemInfo ??= new TaskbarItemInfo();
        TaskbarItemInfo.Description = Shell.ConnectionLabel;
        var dot = new GeometryDrawing(ConnectionChrome.Brush(Shell.ConnectionColor), new Pen(Brushes.White, 2), new EllipseGeometry(new Point(8, 8), 7, 7));
        var image = new DrawingImage(dot);
        image.Freeze();
        TaskbarItemInfo.Overlay = image;
    }

    private void OnAboutClick(object sender, RoutedEventArgs e)
    {
        _ = _dialogs.ShowInfoAsync(_localizer[L.Ui.About], AboutText.Build(_localizer, AppVersion.Display, _distribution));
    }

    /// <summary>The toolbar's "Kopiuj jako…" button opens its menu below itself (also with Enter / Space).</summary>
    private void OnCopyAsButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: { } menu } button)
        {
            menu.PlacementTarget = button;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        }
    }

    /// <summary>Tools > PowerShell history (no IDialogService entry: it is a tool window of the WPF shell).</summary>
    private void OnPowerShellHistoryClick(object sender, RoutedEventArgs e) => _tools.ShowPowerShellHistory();

    // ---- Tabs --------------------------------------------------------------------------------------------------

    private void OnCloseTabClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: IShellDocument document })
        {
            Shell.CloseTabCommand.Execute(document);
            e.Handled = true;
        }
    }

    private void OnTabMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Middle && sender is TabItem { DataContext: IShellDocument document })
        {
            Shell.CloseTabCommand.Execute(document);
            e.Handled = true;
        }
    }

    // ---- Address bar -------------------------------------------------------------------------------------------

    private void OnAddressKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !AddressBox.IsDropDownOpen)
        {
            Shell.NavigateToAddressCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && !AddressBox.IsDropDownOpen)
        {
            SelectedListView?.FocusList();
            e.Handled = true;
        }
    }

    private void OnAddressSelectionChanged(object sender, SelectionChangedEventArgs e) =>
        _addressPicked |= AddressBox.IsDropDownOpen && AddressBox.SelectedItem is string;

    private void OnAddressDropDownClosed(object? sender, EventArgs e)
    {
        // Navigate only when a recent container was picked (not when the drop-down was just closed).
        if (_addressPicked)
        {
            _addressPicked = false;
            Shell.NavigateToAddressCommand.Execute(null);

            // Clearing the selection keeps the text and lets the same entry be picked again.
            AddressBox.SelectedIndex = -1;
        }
    }

    // ---- Global search -----------------------------------------------------------------------------------------

    private void OnSearchKeyDown(object sender, KeyEventArgs e)
    {
        var suggestions = Shell.SearchSuggestions;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        switch (key)
        {
            case Key.Down or Key.Up when suggestions.Count > 0:
                if (!Shell.IsSuggestionsOpen)
                {
                    Shell.IsSuggestionsOpen = true;
                }

                var index = Shell.SelectedSuggestion is { } current ? suggestions.IndexOf(current) : -1;
                index = Math.Clamp(index + (key == Key.Down ? 1 : -1), 0, suggestions.Count - 1);
                Shell.SelectedSuggestion = suggestions[index];
                SuggestionsList.ScrollIntoView(Shell.SelectedSuggestion);
                e.Handled = true;
                break;
            case Key.Enter when Keyboard.Modifiers == ModifierKeys.Alt:
                Shell.ShowSuggestionPropertiesCommand.Execute(Shell.SelectedSuggestion);
                e.Handled = true;
                break;
            case Key.Enter:
                Shell.SubmitSearchCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Escape when Shell.IsSuggestionsOpen:
                Shell.IsSuggestionsOpen = false;
                e.Handled = true;
                break;
            case Key.Escape:
                Shell.SearchText = string.Empty;
                SelectedListView?.FocusList();
                e.Handled = true;
                break;
        }
    }

    private void OnSuggestionClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement(SuggestionsList, source) is ListBoxItem { DataContext: SearchSuggestionViewModel suggestion })
        {
            Shell.OpenSuggestionCommand.Execute(suggestion);
            e.Handled = true;
        }
    }

    // ---- Command palette ---------------------------------------------------------------------------------------

    private void OnPaletteChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(CommandPaletteViewModel.IsOpen))
        {
            return;
        }

        if (Shell.CommandPalette.IsOpen)
        {
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                PaletteInput.Focus();
                PaletteInput.SelectAll();
            });
        }
        else if (PaletteLayer.IsKeyboardFocusWithin)
        {
            SelectedListView?.FocusList();
        }
    }

    private void OnPaletteKeyDown(object sender, KeyEventArgs e)
    {
        var palette = Shell.CommandPalette;
        switch (e.Key)
        {
            case Key.Down:
                palette.MoveSelectionCommand.Execute(1);
                PaletteList.ScrollIntoView(palette.SelectedResult);
                e.Handled = true;
                break;
            case Key.Up:
                palette.MoveSelectionCommand.Execute(-1);
                PaletteList.ScrollIntoView(palette.SelectedResult);
                e.Handled = true;
                break;
            case Key.Enter:
                if (palette.ExecuteCommand.CanExecute(null))
                {
                    palette.ExecuteCommand.Execute(null);
                }

                e.Handled = true;
                break;
            case Key.Escape:
                palette.CloseCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }

    private void OnPaletteItemClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement(PaletteList, source) is ListBoxItem { DataContext: CommandPaletteItem item })
        {
            Shell.CommandPalette.ExecuteCommand.Execute(item);
            e.Handled = true;
        }
    }

    private void OnPaletteBackdropMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, PaletteLayer))
        {
            Shell.CommandPalette.CloseCommand.Execute(null);
            e.Handled = true;
        }
    }

    // ---- Navigation tree: context menu, drop target ------------------------------------------------------------

    private static TreeViewItem? ItemFrom(object source)
    {
        for (var current = source as DependencyObject; current is not null; current = current is Visual ? VisualTreeHelper.GetParent(current) : null)
        {
            if (current is TreeViewItem item)
            {
                return item;
            }
        }

        return null;
    }

    /// <summary>True when the click went to a node's expander (it toggles the node, it does not open it).</summary>
    private static bool IsOnExpander(object source)
    {
        for (var current = source as DependencyObject;
             current is not null and not TreeViewItem;
             current = current is Visual ? VisualTreeHelper.GetParent(current) : null)
        {
            if (current is System.Windows.Controls.Primitives.ToggleButton)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The keys that move through the tree select a PKI node without opening it: its page is in the Certificates window, which
    /// would take the keyboard, and the tree could not be walked past the node. Enter opens it (P2a,
    /// docs/dev/p-certificate-services.md 3.4).
    /// </summary>
    private void OnTreeKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Up or Key.Down or Key.Left or Key.Right or Key.Home or Key.End or Key.PageUp or Key.PageDown:
                Shell.Tree.IsBrowsingByKeyboard = true;
                break;
            case Key.Enter when Keyboard.Modifiers == ModifierKeys.None && Shell.Tree.SelectedNode is PkiNodeViewModel:
                Shell.Tree.ActivateSelected();
                e.Handled = true;
                break;
        }
    }

    private void OnTreeKeyUp(object sender, KeyEventArgs e) => Shell.Tree.IsBrowsingByKeyboard = false;

    /// <summary>The key up of a key that moved the focus out of the tree never comes here.</summary>
    private void OnTreeFocusWithinChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is false)
        {
            Shell.Tree.IsBrowsingByKeyboard = false;
        }
    }

    private void OnTreeLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 1 || IsOnExpander(e.OriginalSource) || ItemFrom(e.OriginalSource)?.DataContext is not TreeNodeViewModel node)
        {
            return;
        }

        if (node is PkiNodeViewModel)
        {
            // Its page is in the Certificates window. Opened while this click is on its way, the window loses the keyboard to
            // this one again: the TreeViewItem and the TreeView focus what was clicked, and the parent node takes the
            // selection over. So select here without opening, let the click finish, and open then.
            Shell.Tree.SelectSilently(node);
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (ReferenceEquals(node, Shell.Tree.SelectedNode))
                {
                    Shell.Tree.ActivateSelected();
                }
            });
        }
        else if (node.IsSelected && ReferenceEquals(node, Shell.Tree.SelectedNode))
        {
            // A click on the node that is already selected changes no selection and would open nothing - but the tab may
            // show something else by now (search results, an edited view): open it explicitly. The shell ignores a click on
            // the container the tab already shows.
            Shell.Tree.ActivateSelected();
        }
    }

    private void OnTreeRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Like ADUC: right-click selects the node (and opens it), so "New" acts on that container. A PKI node is only selected:
        // its page is in the Certificates window, which would cover the tree before the menu opens - the menu's "Open" does it.
        if (ItemFrom(e.OriginalSource) is { DataContext: TreeNodeViewModel node and not PlaceholderNodeViewModel } item)
        {
            if (node is PkiNodeViewModel)
            {
                // Before the focus, which selects the item (and would open the node).
                Shell.Tree.SelectSilently(node);
                item.Focus();
                return;
            }

            item.Focus();
            if (node.IsSelected && ReferenceEquals(node, Shell.Tree.SelectedNode))
            {
                Shell.Tree.ActivateSelected();
            }
            else
            {
                node.IsSelected = true;
            }
        }
    }

    private void OnTreeContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var menu = NavigationTree.ContextMenu;
        menu.Items.Clear();
        if (ItemFrom(e.OriginalSource)?.DataContext is TreeNodeViewModel node)
        {
            foreach (var item in TreeMenu.Create(node, Shell, _views, _dialogs))
            {
                menu.Items.Add(item);
            }
        }

        if (menu.Items.Count == 0)
        {
            e.Handled = true;
        }
    }

    /// <summary>
    /// The dragged DNs - only from a list of THIS connection window. A drag from another connection window (or another
    /// AdMng.exe, which carries no connection id) is refused: DNs of domain A dropped on B's tree would be moved in B.
    /// </summary>
    private string[]? DraggedDns(DragEventArgs e) =>
        e.Data.GetDataPresent(ObjectListView.DistinguishedNamesFormat) && IsFromThisConnection(e)
            ? e.Data.GetData(ObjectListView.DistinguishedNamesFormat) as string[]
            : null;

    private bool IsFromThisConnection(DragEventArgs e) =>
        e.Data.GetDataPresent(ObjectListView.ConnectionIdFormat)
        && e.Data.GetData(ObjectListView.ConnectionIdFormat) is string id
        && Guid.TryParse(id, out var connection)
        && ConnectionChrome.GetConnectionId(this) == connection;

    private void OnTreeDragOver(object sender, DragEventArgs e)
    {
        var item = ItemFrom(e.OriginalSource);
        var foreign = e.Data.GetDataPresent(ObjectListView.DistinguishedNamesFormat) && !IsFromThisConnection(e);
        var allowed = !foreign
            && item?.DataContext is ContainerNodeViewModel target
            && DraggedDns(e) is { Length: > 0 } dns
            && Shell.CanDrop(dns, target.Dn);
        e.Effects = allowed ? DragDropEffects.Move : DragDropEffects.None;
        SetDropTarget(allowed ? item : null);
        DropRefusedText.Visibility = foreign ? Visibility.Visible : Visibility.Collapsed;
        e.Handled = true;
    }

    private void OnTreeDragLeave(object sender, DragEventArgs e)
    {
        SetDropTarget(null);
        DropRefusedText.Visibility = Visibility.Collapsed;
    }

    private void OnTreeDrop(object sender, DragEventArgs e)
    {
        SetDropTarget(null);
        DropRefusedText.Visibility = Visibility.Collapsed;
        if (ItemFrom(e.OriginalSource)?.DataContext is ContainerNodeViewModel target && DraggedDns(e) is { Length: > 0 } dns)
        {
            e.Handled = true;

            // Confirm and move after the OLE drag loop has ended: a modal dialog inside Drop would keep the drag
            // source (DoDragDrop in the list) blocked, with the drag cursor on screen, until the dialog is closed.
            var targetDn = target.Dn;
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, () => MoveDropped(dns, targetDn));
        }
    }

    private async void MoveDropped(string[] dns, string targetDn) => await Shell.MoveAsync(dns, targetDn).ConfigureAwait(true);

    private void SetDropTarget(TreeViewItem? item)
    {
        if (ReferenceEquals(_dropTarget, item))
        {
            return;
        }

        if (_dropTarget is not null)
        {
            ViewState.SetIsDropTarget(_dropTarget, false);
        }

        _dropTarget = item;
        if (item is not null)
        {
            ViewState.SetIsDropTarget(item, true);
        }
    }

    /// <summary>A command for window-local key bindings.</summary>
    private sealed class RelayUiCommand(Action execute) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => execute();
    }
}
