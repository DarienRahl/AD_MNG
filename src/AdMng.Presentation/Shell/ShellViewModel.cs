using System.Collections.ObjectModel;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Csv;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Connections;
using AdMng.Presentation.Errors;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Services;
using AdMng.Presentation.Session;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Views;
using AdMng.Presentation.Watchdog;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Shell;

/// <summary>
/// Main window: header (DC, identity, channel security), navigation tree, document tabs with object lists,
/// address bar, global quick search, details pane, command palette, status bar and all object commands.
/// </summary>
public sealed partial class ShellViewModel : ObservableObject, IDisposable, IHasPageStatusParts, IHasFrontStatus
{
    private static readonly TimeSpan DetailsDelay = TimeSpan.FromMilliseconds(150);

    private readonly ObjectListServices _lists;
    private readonly ActivityCenterViewModel _activities;
    private readonly IChangeCoordinator _changes;
    private readonly ViewLibrary _views;
    private readonly IDialogService _dialogs;
    private readonly IFileDialogService _files;
    private readonly IClipboardService _clipboard;
    private readonly INotificationService _notifications;
    private readonly ICsvCodec _csv;
    private readonly IRegionalSettings _regional;
    private readonly Debouncer _detailsDebouncer;
    private readonly Func<WatchdogDocumentViewModel>? _watchdogFactory;
    private readonly WatchdogObjectHistoryLauncher? _historyLauncher;
    private readonly AccountReview.IUserMessageLauncher? _messages;
    private readonly IConnectionWindows? _windows;
    private readonly ConnectionContext? _connection;
    private readonly Comparison.IObjectComparisonLauncher? _comparison;
    private readonly Correspondence.ICorrespondenceLauncher? _correspondence;
    private readonly PasteList.BasketService? _basket;
    private readonly EventLogs.EventLogServices? _eventLogs;
    private readonly Func<Readiness.ReadinessDocumentViewModel>? _readinessFactory;
    private ObjectListViewModel? _observedDocument;
    private IShellDocument? _observedTab;
    private IDirectorySession? _initializedFor;
    private Task? _initialization;
    private bool _detailsPaneVisible;
    private int _advancedFeaturesApplied;
    private Task _advancedFeaturesReload = Task.CompletedTask;
    private bool _disposed;

    public ShellViewModel(
        ObjectListServices lists,
        NavigationTreeViewModel tree,
        ActivityCenterViewModel activities,
        IChangeCoordinator changes,
        ViewLibrary views,
        IDialogService dialogs,
        IFileDialogService files,
        IClipboardService clipboard,
        INotificationService notifications,
        ICsvCodec csv,
        IRegionalSettings regional,
        Func<WatchdogDocumentViewModel>? watchdogFactory = null,
        WatchdogObjectHistoryLauncher? historyLauncher = null,
        AccountReview.IUserMessageLauncher? messages = null,
        IConnectionWindows? windows = null,
        ConnectionContext? connection = null,
        Comparison.IObjectComparisonLauncher? comparison = null,
        Correspondence.ICorrespondenceLauncher? correspondence = null,
        EventLogs.EventLogServices? eventLogs = null,
        Func<Readiness.ReadinessDocumentViewModel>? readinessFactory = null,
        IObjectLocator? locator = null,
        Pki.Certificates.IPkiNavigator? pkiNavigator = null,
        Pki.Certificates.IIssuanceSession? issuance = null,
        Pki.Certificates.CertificateFeatures? certificateFeatures = null,
        DnsZones.DnsViewModelFactory? dns = null,
        PasteList.BasketService? basket = null)
    {
        _lists = lists ?? throw new ArgumentNullException(nameof(lists));
        Tree = tree ?? throw new ArgumentNullException(nameof(tree));
        _activities = activities ?? throw new ArgumentNullException(nameof(activities));
        _changes = changes ?? throw new ArgumentNullException(nameof(changes));
        _views = views ?? throw new ArgumentNullException(nameof(views));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _clipboard = clipboard ?? throw new ArgumentNullException(nameof(clipboard));
        _notifications = notifications ?? throw new ArgumentNullException(nameof(notifications));
        _csv = csv ?? throw new ArgumentNullException(nameof(csv));
        _regional = regional ?? throw new ArgumentNullException(nameof(regional));
        _watchdogFactory = watchdogFactory;
        _historyLauncher = historyLauncher;
        _messages = messages;
        _windows = windows;
        _connection = connection;
        _comparison = comparison;
        _correspondence = correspondence;
        _basket = basket;
        _eventLogs = eventLogs;
        _readinessFactory = readinessFactory;
        _dns = dns;

        // P2a + P4a (docs/dev/p-certificate-services.md 3.4, 3.12): the connection's Certyfikaty window and issuance state.
        _pkiNavigator = pkiNavigator;
        _issuance = issuance;
        _certificateFeatures = certificateFeatures ?? Pki.Certificates.CertificateFeatures.Default;
        _searchDebouncer = new Debouncer(lists.Time, SearchDelay);
        _detailsDebouncer = new Debouncer(lists.Time, DetailsDelay);
        CommandPalette = new CommandPaletteViewModel(lists.Localizer);
        CommandPalette.Register(CreateCommandDescriptors());
        RebuildWindowCommands();

        _detailsPaneVisible = Settings.Current.ShowDetailsPane;
        _advancedFeaturesApplied = Settings.Current.ShowAdvancedFeatures ? 1 : 0;
        Tree.NodeActivated += OnNodeActivated;
        Tree.PropertyChanged += OnTreePropertyChanged;
        AttachGroupPolicy();
        AttachEventLogs();
        AttachPki();
        AttachDns();
        AttachObjectLocator(locator);
        Sessions.SessionChanged += OnSessionChanged;
        Settings.Changed += OnSettingsChanged;
        Localizer.CultureChanged += OnCultureChanged;
        _activities.PropertyChanged += OnActivitiesChanged;
        _views.Changed += OnViewsChanged;
        if (_historyLauncher is not null)
        {
            _historyLauncher.Requested += OnWatchdogHistoryRequested;
            _historyLauncher.AvailabilityChanged += OnWatchdogAvailabilityChanged;
        }

        if (_connection is not null)
        {
            _connection.Changed += OnConnectionChanged;
        }

        if (_windows is not null)
        {
            _windows.WindowsChanged += OnWindowsChanged;
        }
    }

    public NavigationTreeViewModel Tree { get; }

    public CommandPaletteViewModel CommandPalette { get; }

    public ActivityCenterViewModel Activities => _activities;

    /// <summary>Open documents (tabs): object lists and the Watchdog tab.</summary>
    public ObservableCollection<IShellDocument> Documents { get; } = [];

    /// <summary>The selected tab (bound to the tab strip).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedDocument), nameof(IsDetailsPaneShown), nameof(FrontStatus))]
    public partial IShellDocument? SelectedTab { get; set; }

    /// <summary>
    /// The holder of the selected tab - what the status line of the window shows, and what its taskbar button follows
    /// (<see cref="IHasFrontStatus"/>); null for a tab without a status line of its own.
    /// </summary>
    public PageStatusHolder? FrontStatus => (SelectedTab as IHasPageStatus)?.Status;

    /// <summary>
    /// The holders of every open tab (and of the pages they hold), whichever is selected: a write that runs in a tab that is
    /// not in front is asked about when the window is closed (<see cref="RunningWork"/>).
    /// </summary>
    public IEnumerable<PageStatusHolder> StatusParts => RunningWork.HoldersOf([.. Documents]);

    /// <summary>
    /// The selected object list, or null when no list tab is selected (the list commands disable themselves on the
    /// Watchdog tab). Setting it selects that tab.
    /// </summary>
    public ObjectListViewModel? SelectedDocument
    {
        get => SelectedTab as ObjectListViewModel;
        set => SelectedTab = value;
    }

    /// <summary>The object list tabs (without the Watchdog tab).</summary>
    public IEnumerable<ObjectListViewModel> ListDocuments => Documents.OfType<ObjectListViewModel>();

    /// <summary>A watchdog service address is configured: "Historia zmian (Watchdog)" is offered for objects.</summary>
    public bool IsWatchdogHistoryAvailable => _historyLauncher?.IsAvailable == true;

    // ---- Header -------------------------------------------------------------------------------------------

    /// <summary>
    /// "contoso.test – CONTOSO\jan.kowalski – Sternik AD": the domain first, so Alt+Tab and the taskbar show it even when
    /// the title is truncated; the account carries the ordinal of a second identical window. The title ends with the
    /// product's name, not the name of Microsoft's snap-in (ADR-0011, RN-D5).
    /// </summary>
    public string WindowTitle => _connection?.Identity is { } identity
        ? Localizer.Format(L.Shell.WindowTitleConnection, identity.DomainDnsName, identity.Account, Localizer[L.App.Title])
        : Sessions.Current is { } s
            ? Localizer.Format(L.Shell.WindowTitleConnection, s.Info.DomainDnsName, s.Info.BoundIdentity, Localizer[L.App.Title])
            : Localizer[L.App.Title];

    public bool IsConnected => Sessions.Current is not null;

    /// <summary>DC all operations go to.</summary>
    public string ServerText => Sessions.Current?.Info.Server ?? string.Empty;

    public string IdentityText => Sessions.Current?.Info.BoundIdentity ?? string.Empty;

    public string SecurityText => Sessions.Current is { } s ? Localizer[DisplayNames.SecurityKey(s.Info.Security)] : string.Empty;

    /// <summary>
    /// True when the bound identity is a member of Domain/Enterprise/Schema Admins or Administrators (best effort,
    /// via tokenGroups) - the view shows a coloured identity banner as a "you are Tier 0" reminder.
    /// </summary>
    [ObservableProperty]
    public partial bool IsPrivilegedIdentity { get; private set; }

    // ---- Address bar --------------------------------------------------------------------------------------

    /// <summary>Editable address: canonical path (contoso.test/Firma/IT) or DN.</summary>
    [ObservableProperty]
    public partial string AddressText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? AddressError { get; private set; }

    // ---- Details pane -------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial ObjectSummaryViewModel? SelectedObject { get; private set; }

    /// <summary>The operator's choice (Ctrl+D, View → Details pane), kept in the settings.</summary>
    public bool IsDetailsPaneVisible => Settings.Current.ShowDetailsPane;

    /// <summary>
    /// The window shows the object details pane: the operator's choice while an object list (or no tab) is selected;
    /// never on a tab that shows no directory objects (the Watchdog tab has its own details pane) – the choice is
    /// kept for the lists.
    /// </summary>
    public bool IsDetailsPaneShown => IsDetailsPaneVisible && (SelectedTab is null or ObjectListViewModel);

    public bool ShowAdvancedFeatures => Settings.Current.ShowAdvancedFeatures;

    /// <summary>
    /// The row of quick filters above object lists (settings renewal N6): the toolbar toggle, View → Show filters and the
    /// settings window write it, and every connection window follows, as the details pane does. Settable because the toolbar
    /// toggle binds it two ways: a screen reader's Toggle flips the button without a click, so a command would never run;
    /// setting the value it already has saves nothing.
    /// </summary>
    public bool ShowFilterChips
    {
        get => Settings.Current.ShowFilterChips;
        set
        {
            if (value != Settings.Current.ShowFilterChips)
            {
                Settings.UpdateAsync(s => s.ShowFilterChips = value).Forget();
            }
        }
    }

    // ---- Status bar ---------------------------------------------------------------------------------------

    public string StatusText => SelectedTab?.StatusText ?? string.Empty;

    public string SelectionText => SelectedTab?.SelectionText ?? string.Empty;

    /// <summary>
    /// What the status bar of the window says about the selected tab: nothing for a tab whose page has a status line of
    /// its own (<see cref="IHasPageStatus"/>: the object list) - one window never says the same sentence twice (design
    /// note docs/dev/v-interface-renewal.md 6.1) - and <see cref="StatusText"/> for the tabs that have none yet.
    /// </summary>
    public string StatusBarText => SelectedTab is IHasPageStatus ? string.Empty : StatusText;

    /// <summary>The selection of the selected tab for the status bar; see <see cref="StatusBarText"/>.</summary>
    public string StatusBarSelectionText => SelectedTab is IHasPageStatus ? string.Empty : SelectionText;

    /// <summary>A tab is loading or a background operation runs.</summary>
    public bool IsBusy => SelectedTab?.IsLoading == true || _activities.HasRunning;

    /// <summary>
    /// Recent containers (MRU) for the address bar drop-down: the newest <see cref="RecentContainersShown"/> under this
    /// window's naming context (the list is shared by all connection windows).
    /// </summary>
    public IReadOnlyList<string> RecentContainers =>
        [.. FilterByNamingContext(Settings.Current.RecentContainers, dn => dn).Take(RecentContainersShown).Select(AddressResolver.ToDisplayPath)];

    private ISessionManager Sessions => _lists.Sessions;

    private ILocalizer Localizer => _lists.Localizer;

    private ISettingsStore Settings => _lists.Settings;

    private ErrorTranslator Errors => _lists.Errors;

    /// <summary>
    /// Builds the UI for the current session: tree, first tab (the domain, or the place the settings choose - N7), privileged
    /// identity check.
    /// Call once after the first successful connect; later reconnects (Disconnect → connect window) re-initialize
    /// automatically. Idempotent for the same session.
    /// </summary>
    public Task InitializeAsync()
    {
        // The app calls this after the first connect while SessionChanged may already have started the same
        // initialization (shell created before connecting): join it instead of building a second tree and tab.
        if (Sessions.Current is { } current && ReferenceEquals(current, _initializedFor) && _initialization is { } running
            && (!running.IsCompleted || ListDocuments.Any()))
        {
            return running;
        }

        _initialization = InitializeCoreAsync();
        return _initialization;
    }

    private async Task InitializeCoreAsync()
    {
        _initializedFor = Sessions.Current;
        RaiseHeaderChanged();
        RemoveListDocuments();
        SelectedObject = null;
        IsPrivilegedIdentity = false;
        var session = Sessions.Current;
        await Tree.InitializeAsync().ConfigureAwait(true);
        if (session is null || !ReferenceEquals(session, _initializedFor))
        {
            // Disconnected, or a newer session started its own initialization meanwhile.
            return;
        }

        CheckPrivilegedIdentityAsync(session).Forget();

        // The start read (N7) runs before the tab exists, like the tree's read above: a slow DC shows no empty tab without a
        // working indicator, and a session that changed meanwhile adds no tab of the old one.
        ListLocation? start;
        string? notOpened;
        try
        {
            (start, notOpened) = await StartLocationAsync(session).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is ObjectDisposedException
            || (ex is OperationCanceledException && _connection?.Lifetime.IsCancellationRequested == true))
        {
            // The session the read ran on was closed while the DC answered - Disconnect, or Change domain controller (the
            // pool fails the read with ObjectDisposedException) - or the window started closing: this start has nothing left
            // to show. A new session of the window starts its own (after a switch, the reload of the new DC opens the domain).
            return;
        }

        if (!ReferenceEquals(session, _initializedFor) || ListDocuments.Any())
        {
            // A newer session started its own initialization meanwhile, or the operator opened a place in a list tab during
            // the read (a container of the tree on a slow DC): that tab keeps the selection, the start adds no list tab.
            // Only list tabs count: the other tabs (Watchdog, Group Policy, event logs ...) stay open over a reconnect, and a
            // new session still needs its list tab next to them (WatchdogTab_WorksWithoutAnAdSession_AndSurvivesReconnecting).
            return;
        }

        var document = AddDocument();
        await document.NavigateAsync(start ?? ListLocation.ForContainer(session.Info.DefaultNamingContext, session.Info.DomainDnsName, ObjectIcon.Domain))
            .ConfigureAwait(true);
        if (notOpened is not null)
        {
            document.Status.Show(PageStatus.Attention(
                Localizer.Format(L.Shell.StartLocationNotOpened, AddressResolver.ToDisplayPath(notOpened)),
                new PageStatusLog(L.Shell.StartLocationNotOpened)));
        }
    }

    /// <summary>
    /// The container the first tab shows after connecting (N7 of the settings renewal), when it is not the domain: the newest
    /// recent container under this session's naming context, or the chosen pinned container. A container outside the naming
    /// context or one that no longer exists (one base read of its own, before the tab's read) gives null and its DN: the
    /// domain is shown and the tab says why. A read error that says nothing about the container (a slow or busy DC, a lost
    /// connection) opens it all the same: the tab's own read then reports the problem in its status line. No recent container
    /// of this domain gives the domain without a word.
    /// </summary>
    private async Task<(ListLocation? Location, string? NotOpened)> StartLocationAsync(IDirectorySession session)
    {
        var settings = Settings.Current;
        var namingContext = session.Info.DefaultNamingContext;
        var dn = settings.StartLocation switch
        {
            StartLocationChoice.LastContainer => settings.RecentContainers.FirstOrDefault(d => NamingContextFilter.Contains(namingContext, d)),
            StartLocationChoice.Pinned => settings.StartPinnedDn,
            _ => null,
        };
        if (dn is null || DistinguishedName.AreEqual(dn, namingContext))
        {
            return (null, null);
        }

        if (!NamingContextFilter.Contains(namingContext, dn))
        {
            return (null, dn);
        }

        try
        {
            var entry = await session.GetAsync(dn, [Attr.ObjectClass], _connection?.Lifetime ?? CancellationToken.None).ConfigureAwait(true);
            return entry is null ? (null, dn) : (ListLocation.ForContainer(dn), null);
        }
        catch (DirectoryException ex) when (ex.Kind == DirectoryErrorKind.NoSuchObject)
        {
            return (null, dn);
        }
        catch (DirectoryException)
        {
            // No answer about the container: never "not in this domain or no longer exists".
            return (ListLocation.ForContainer(dn), null);
        }
    }

    /// <summary>Opens a location in the current tab (creates a tab when none is open).</summary>
    public Task NavigateAsync(ListLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        return ListForNavigation().NavigateAsync(location);
    }

    /// <summary>Opens a location in a new tab.</summary>
    public Task OpenLocationInNewTabAsync(ListLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        return AddDocument().NavigateAsync(location);
    }

    /// <summary>Opens the parent container of an object and selects the object ("locate").</summary>
    public async Task LocateAsync(string distinguishedName)
    {
        ArgumentNullException.ThrowIfNull(distinguishedName);
        if (!Core.Ldap.DistinguishedName.TryParse(distinguishedName, out var dn) || dn.Parent is not { IsRoot: false } parent)
        {
            return;
        }

        var location = Sessions.Current is { } s && Core.Ldap.DistinguishedName.AreEqual(parent.ToString(), s.Info.DefaultNamingContext)
            ? ListLocation.ForContainer(s.Info.DefaultNamingContext, s.Info.DomainDnsName, ObjectIcon.Domain)
            : ListLocation.ForContainer(parent.ToString());
        var document = ListForNavigation();
        if (document.Location is { Kind: ListLocationKind.Container } current
            && Core.Ldap.DistinguishedName.AreEqual(current.BaseDn, location.BaseDn)
            && !document.IsLoading)
        {
            document.SelectAfterLoad(distinguishedName);
            return;
        }

        await document.NavigateAsync(location, distinguishedName).ConfigureAwait(true);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task NewTabAsync()
    {
        var session = Sessions.Current;
        var location = SelectedDocument?.Location
            ?? (session is null ? null : ListLocation.ForContainer(session.Info.DefaultNamingContext, session.Info.DomainDnsName, ObjectIcon.Domain));
        return location is null ? Task.CompletedTask : OpenLocationInNewTabAsync(location);
    }

    /// <summary>
    /// Ctrl+W, the tab's close button: a tab with unsaved changes asks first (<see cref="IShellDocument.CanCloseAsync"/>),
    /// then the tab is removed and disposed.
    /// </summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task CloseTabAsync(IShellDocument? document)
    {
        document ??= SelectedTab;
        if (document is null || !Documents.Contains(document))
        {
            return;
        }

        // A tab that writes - the Watchdog tab saving its configuration - is asked about first; a tab that only reads is closed and
        // its read is cancelled, as before.
        if (!await RunningWork.ConfirmCloseAsync(Localizer, _dialogs, document.Title, RunningWork.HoldersOf(document)).ConfigureAwait(true)
            || !Documents.Contains(document))
        {
            return;
        }

        if (document.HasUnsavedChanges && (!await document.CanCloseAsync().ConfigureAwait(true) || !Documents.Contains(document)))
        {
            return;
        }

        var index = Documents.IndexOf(document);
        Documents.Remove(document);
        if (document is WatchdogDocumentViewModel watchdog)
        {
            watchdog.LocateRequested -= OnWatchdogLocateRequested;
        }

        document.Dispose();
        if (ReferenceEquals(SelectedTab, document) || SelectedTab is null)
        {
            SelectedTab = Documents.Count == 0 ? null : Documents[Math.Clamp(index, 0, Documents.Count - 1)];
        }
    }

    /// <summary>An open tab holds unsaved changes (the main window asks before it closes).</summary>
    public bool HasUnsavedDocuments => Documents.Any(d => d.HasUnsavedChanges);

    /// <summary>
    /// The main window is closing: every tab with unsaved changes is selected and asked in turn. False when one of them
    /// keeps its changes (the window stays open); nothing is disposed here.
    /// </summary>
    public async Task<bool> CanCloseDocumentsAsync()
    {
        foreach (var document in Documents.Where(d => d.HasUnsavedChanges).ToList())
        {
            if (!Documents.Contains(document))
            {
                continue;
            }

            SelectedTab = document;
            if (!await document.CanCloseAsync().ConfigureAwait(true))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Opens the Watchdog tab (one per window) or selects it when it is open. Available without an AD session. Returns
    /// null when the application has no watchdog client.
    /// </summary>
    public WatchdogDocumentViewModel? OpenWatchdog()
    {
        if (_watchdogFactory is null || _disposed)
        {
            return null;
        }

        var watchdog = Documents.OfType<WatchdogDocumentViewModel>().FirstOrDefault();
        if (watchdog is null)
        {
            watchdog = _watchdogFactory();
            watchdog.LocateRequested += OnWatchdogLocateRequested;
            Documents.Add(watchdog);
            watchdog.InitializeAsync().Forget();
        }

        SelectedTab = watchdog;
        return watchdog;
    }

    [RelayCommand(CanExecute = nameof(CanOpenWatchdog))]
    private void ShowWatchdog() => OpenWatchdog();

    private bool CanOpenWatchdog() => _watchdogFactory is not null;

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task NavigateToAddressAsync()
    {
        var session = Sessions.Current;
        AddressError = null;
        if (session is null || string.IsNullOrWhiteSpace(AddressText))
        {
            return;
        }

        try
        {
            var address = AddressText;
            var obj = await Task.Run(async () =>
            {
                var dn = await AddressResolver.ResolveAsync(session, address, CancellationToken.None).ConfigureAwait(false);
                return dn is null ? null : await session.GetAsync(dn, [Attr.ObjectClass, Attr.Name], CancellationToken.None).ConfigureAwait(false);
            }).ConfigureAwait(true);
            if (obj is null)
            {
                AddressError = Localizer[L.Shell.AddressNotFound];
                return;
            }

            if (obj.Kind.IsContainer())
            {
                var location = Core.Ldap.DistinguishedName.AreEqual(obj.DistinguishedName, session.Info.DefaultNamingContext)
                    ? ListLocation.ForContainer(obj.DistinguishedName, session.Info.DomainDnsName, ObjectIcon.Domain)
                    : ListLocation.ForContainer(obj.DistinguishedName, obj.Name, ObjectIcons.For(obj));
                await NavigateAsync(location).ConfigureAwait(true);
            }
            else
            {
                await LocateAsync(obj.DistinguishedName).ConfigureAwait(true);
            }
        }
        catch (Exception ex) when (ex is DirectoryException or OperationCanceledException)
        {
            AddressError = Errors.Translate(ex);
        }
    }

    /// <summary>
    /// Double click / Enter on a row: containers open in the current tab, other objects show properties. A virtual list's
    /// "Loading…" placeholder has no object behind it and is never opened.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanOpenItem), AllowConcurrentExecutions = true)]
    private async Task OpenItemAsync(ObjectRowViewModel? row)
    {
        row ??= SelectedDocument?.SelectedItem;
        if (row is null or { IsPlaceholder: true })
        {
            return;
        }

        if (row.IsContainer)
        {
            await NavigateAsync(ListLocation.ForContainer(row.Dn, row.Name, row.Icon)).ConfigureAwait(true);
        }
        else
        {
            await _dialogs.ShowPropertiesAsync(row.Dn).ConfigureAwait(true);
        }
    }

    private static bool CanOpenItem(ObjectRowViewModel? row) => row is not { IsPlaceholder: true };

    [RelayCommand(CanExecute = nameof(CanGoBack), AllowConcurrentExecutions = true)]
    private Task GoBackAsync() => SelectedDocument?.GoBackCommand.ExecuteAsync(null) ?? Task.CompletedTask;

    private bool CanGoBack() => SelectedDocument?.GoBackCommand.CanExecute(null) == true;

    [RelayCommand(CanExecute = nameof(CanGoForward), AllowConcurrentExecutions = true)]
    private Task GoForwardAsync() => SelectedDocument?.GoForwardCommand.ExecuteAsync(null) ?? Task.CompletedTask;

    private bool CanGoForward() => SelectedDocument?.GoForwardCommand.CanExecute(null) == true;

    [RelayCommand(CanExecute = nameof(CanGoUp), AllowConcurrentExecutions = true)]
    private Task GoUpAsync() => SelectedDocument?.GoUpCommand.ExecuteAsync(null) ?? Task.CompletedTask;

    private bool CanGoUp() => SelectedDocument?.GoUpCommand.CanExecute(null) == true;

    /// <summary>
    /// Releases the subscriptions and documents. Idempotent: the window disposes the shell when it closes, and a DI
    /// container that created it disposes it again at exit (possibly on another thread - a second pass must not touch
    /// the bound collections).
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_connection is not null)
        {
            _connection.Changed -= OnConnectionChanged;
        }

        if (_windows is not null)
        {
            _windows.WindowsChanged -= OnWindowsChanged;
        }

        Tree.NodeActivated -= OnNodeActivated;
        Tree.PropertyChanged -= OnTreePropertyChanged;
        DetachGroupPolicy();
        DetachEventLogs();
        DetachPki();
        DetachDns();
        DetachObjectLocator();
        _activities.PropertyChanged -= OnActivitiesChanged;
        _views.Changed -= OnViewsChanged;
        Sessions.SessionChanged -= OnSessionChanged;
        Settings.Changed -= OnSettingsChanged;
        Localizer.CultureChanged -= OnCultureChanged;
        if (_historyLauncher is not null)
        {
            _historyLauncher.Requested -= OnWatchdogHistoryRequested;
            _historyLauncher.AvailabilityChanged -= OnWatchdogAvailabilityChanged;
        }

        _searchDebouncer.Cancel();
        _detailsDebouncer.Cancel();
        CopyAsCommand.Cancel();
        AddToBasketCommand.Cancel();
        ObserveDocument(null);
        ObserveTab(null);
        foreach (var document in Documents)
        {
            if (document is WatchdogDocumentViewModel watchdog)
            {
                watchdog.LocateRequested -= OnWatchdogLocateRequested;
            }

            document.Dispose();
        }

        Documents.Clear();
        Tree.Dispose();
    }

    /// <summary>The status bar texts follow the texts of the selected tab.</summary>
    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        switch (e.PropertyName)
        {
            case nameof(StatusText):
                base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(StatusBarText)));
                break;
            case nameof(SelectionText):
                base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(StatusBarSelectionText)));
                break;
        }
    }

    partial void OnSelectedTabChanged(IShellDocument? value)
    {
        ObserveTab(value);
        ObserveDocument(value as ObjectListViewModel);
        foreach (var watchdog in Documents.OfType<WatchdogDocumentViewModel>())
        {
            // Live polling only for the visible tab; in the background the tab refreshes just its badge.
            watchdog.IsVisible = ReferenceEquals(watchdog, value);
        }

        UpdateAddress();
        RefreshCommandStates();
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(SelectionText));
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(IsVirtualListShown));
        UpdateDetailsAsync().Forget();

        // The tree highlights what the active tab shows: with another tab's container still selected, a click on that
        // node would change nothing (no navigation) and the tree's "New" would act on the wrong container.
        if ((value as ObjectListViewModel)?.Location is { } location)
        {
            SyncTreeAsync(location).Forget();
        }
    }

    private ObjectListViewModel AddDocument()
    {
        var document = _lists.CreateList();
        document.Navigated += OnDocumentNavigated;
        Documents.Add(document);
        SelectedDocument = document;
        return document;
    }

    /// <summary>
    /// The list a navigation (tree click, address, locate) goes to: the selected list, else the last list tab (selected),
    /// else a new one – navigating from the Watchdog tab never replaces it.
    /// </summary>
    private ObjectListViewModel ListForNavigation()
    {
        if (SelectedDocument is { } selected)
        {
            return selected;
        }

        if (ListDocuments.LastOrDefault() is { } existing)
        {
            SelectedDocument = existing;
            return existing;
        }

        return AddDocument();
    }

    /// <summary>Disposes and removes the object lists (a new session); the Watchdog tab stays.</summary>
    private void RemoveListDocuments()
    {
        foreach (var list in ListDocuments.ToList())
        {
            Documents.Remove(list);
            list.Dispose();
        }

        if (SelectedTab is not null && !Documents.Contains(SelectedTab))
        {
            SelectedTab = null;
        }

        SelectedTab ??= Documents.FirstOrDefault();
    }

    /// <summary>Watches the status texts of a selected tab that is not a list (lists are watched by ObserveDocument).</summary>
    private void ObserveTab(IShellDocument? tab)
    {
        if (_observedTab is not null and not ObjectListViewModel)
        {
            _observedTab.PropertyChanged -= OnTabPropertyChanged;
        }

        _observedTab = tab;
        if (tab is not null and not ObjectListViewModel)
        {
            tab.PropertyChanged += OnTabPropertyChanged;
        }
    }

    private void OnTabPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(IShellDocument.StatusText):
                OnPropertyChanged(nameof(StatusText));
                break;
            case nameof(IShellDocument.SelectionText):
                OnPropertyChanged(nameof(SelectionText));
                break;
            case nameof(IShellDocument.IsLoading):
                OnPropertyChanged(nameof(IsBusy));
                break;
        }
    }

    /// <summary>"Pokaż obiekt" in the Watchdog tab: the object's current DN, located in a list tab.</summary>
    private void OnWatchdogLocateRequested(object? sender, string distinguishedName) => LocateAsync(distinguishedName).Forget();

    /// <summary>"Historia zmian (Watchdog)" from an object (list, details pane, property sheet).</summary>
    private void OnWatchdogHistoryRequested(object? sender, WatchdogHistoryRequest request) => _ = _lists.Dispatcher.RunAsync(() =>
    {
        if (OpenWatchdog() is { } watchdog)
        {
            watchdog.ShowObjectHistoryAsync(request.ObjectGuid, request.Name).Forget();
        }
    });

    private void OnWatchdogAvailabilityChanged(object? sender, EventArgs e) => _ = _lists.Dispatcher.RunAsync(() =>
    {
        ShowWatchdogHistoryCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(IsWatchdogHistoryAvailable));
    });

    private void ObserveDocument(ObjectListViewModel? document)
    {
        if (_observedDocument is not null)
        {
            _observedDocument.SelectionChanged -= OnDocumentSelectionChanged;
            _observedDocument.PropertyChanged -= OnDocumentPropertyChanged;
            _observedDocument.Items.CollectionChanged -= OnDocumentItemsChanged;
        }

        _observedDocument = document;
        if (document is not null)
        {
            document.SelectionChanged += OnDocumentSelectionChanged;
            document.PropertyChanged += OnDocumentPropertyChanged;
            document.Items.CollectionChanged += OnDocumentItemsChanged;
        }
    }

    /// <summary>Rows arrived, were filtered or removed: "Export list" depends on the shown rows.</summary>
    private void OnDocumentItemsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) =>
        ExportListCommand.NotifyCanExecuteChanged();

    /// <summary>Views or pins changed (also from another window): "Pin" depends on the pinned containers.</summary>
    private void OnViewsChanged(object? sender, EventArgs e) =>
        _ = _lists.Dispatcher.RunAsync(PinContainerCommand.NotifyCanExecuteChanged);

    private void OnDocumentPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ObjectListViewModel.StatusText):
                OnPropertyChanged(nameof(StatusText));
                break;
            case nameof(ObjectListViewModel.SelectionText):
                // Also raised on a language switch ("3 selected" -> "Zaznaczono: 3").
                OnPropertyChanged(nameof(SelectionText));
                break;
            case nameof(ObjectListViewModel.IsLoading):
                OnPropertyChanged(nameof(IsBusy));
                break;
            case nameof(ObjectListViewModel.Title):
                // Relocalized after a language switch, or the shown container was moved/renamed: the address follows.
                UpdateAddress();
                break;
            case nameof(ObjectListViewModel.Location):
                RefreshCommandStates();
                break;
            case nameof(ObjectListViewModel.IsVirtual):
                OnPropertyChanged(nameof(IsVirtualListShown));
                break;
        }
    }

    private void OnDocumentSelectionChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(SelectionText));
        RefreshCommandStates();
        UpdateDetailsAsync().Forget();
    }

    private void OnDocumentNavigated(object? sender, EventArgs e)
    {
        if (sender is not ObjectListViewModel document || document.Location is not { } location)
        {
            return;
        }

        if (ReferenceEquals(document, SelectedDocument))
        {
            UpdateAddress();
            RefreshCommandStates();
            SyncTreeAsync(location).Forget();
        }

        if (location.Kind == ListLocationKind.Container)
        {
            Settings.UpdateAsync(s => s.AddRecentContainer(location.BaseDn)).Forget();
            OnPropertyChanged(nameof(RecentContainers));
        }
    }

    private async Task SyncTreeAsync(ListLocation location)
    {
        try
        {
            if (location.Kind == ListLocationKind.Container)
            {
                // Expanding may read levels from the DC: select only if the active tab still shows this location
                // (fast tab switching must not end on the node of a tab that is no longer active).
                var node = await Tree.ExpandToAsync(location.BaseDn, select: false).ConfigureAwait(true);
                if (node is not null && ReferenceEquals(SelectedDocument?.Location, location))
                {
                    Tree.SelectSilently(node);
                }
            }
            else if (location.ViewId is { } id)
            {
                var node = Tree.ViewsNode.Children
                    .SelectMany(n => n is FolderNodeViewModel f ? f.Children : [n])
                    .OfType<ViewNodeViewModel>()
                    .FirstOrDefault(v => string.Equals(v.ViewId, id, StringComparison.Ordinal));
                if (node is not null)
                {
                    Tree.SelectSilently(node);
                }
            }
        }
        catch (Exception ex) when (ex is DirectoryException or OperationCanceledException)
        {
            // Tree sync is cosmetic.
        }
    }

    private void UpdateAddress()
    {
        AddressError = null;
        var location = SelectedDocument?.Location;
        AddressText = location switch
        {
            null => string.Empty,
            { Kind: ListLocationKind.Container } => AddressResolver.ToDisplayPath(location.BaseDn),
            _ => location.Title,
        };
    }

    private void OnNodeActivated(object? sender, TreeNodeViewModel node)
    {
        var session = Sessions.Current;
        if (session is null)
        {
            return;
        }

        if (TryActivateGroupPolicyNode(node))
        {
            return;
        }

        if (TryActivatePkiNode(node))
        {
            return;
        }

        if (node is ContainerNodeViewModel container
            && SelectedDocument?.Location is { Kind: ListLocationKind.Container } shown
            && Core.Ldap.DistinguishedName.AreEqual(shown.BaseDn, container.Dn))
        {
            // A click on the node of the container the tab already shows (F5 reloads).
            return;
        }

        ListLocation? location = node switch
        {
            ContainerNodeViewModel { Kind: ObjectKind.Domain } c => ListLocation.ForContainer(c.Dn, c.Name, ObjectIcon.Domain),
            ContainerNodeViewModel c => ListLocation.ForContainer(c.Dn, c.Name, c.IsPinnedEntry ? ObjectIcons.For(c.Kind, false, false) : c.Icon),
            ViewNodeViewModel { BuiltIn: { } builtIn } => builtIn.ToLocation(Localizer, session.Info.DefaultNamingContext, _lists.Time.GetUtcNow(), QuickFilterDays.From(Settings.Current)),
            ViewNodeViewModel { SavedView: { } view } => view.ToLocation(session.Info.DefaultNamingContext),
            _ => null,
        };
        if (location is not null)
        {
            NavigateAsync(location).Forget();
        }
    }

    private void OnActivitiesChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ActivityCenterViewModel.HasRunning))
        {
            OnPropertyChanged(nameof(IsBusy));
        }
    }

    private void OnSessionChanged(object? sender, EventArgs e) => _ = _lists.Dispatcher.RunAsync(() =>
    {
        // A "Copy as" or "Add to basket" read of the previous session's objects is abandoned (its list goes away).
        CopyAsCommand.Cancel();
        AddToBasketCommand.Cancel();
        RaiseHeaderChanged();
        if (Sessions.Current is { } session && !ReferenceEquals(session, _initializedFor))
        {
            if (!TryReloadAfterDomainControllerChange(session))
            {
                InitializeAsync().Forget();
            }

            return;
        }

        if (Sessions.Current is null)
        {
            _initializedFor = null;
            _initialization = null;
            RemoveListDocuments();
            SelectedObject = null;
            IsPrivilegedIdentity = false;

            // Drop the domain tree of the closed session (only the Views section stays).
            Tree.InitializeAsync().Forget();
        }
    });

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(IsDetailsPaneVisible));
        OnPropertyChanged(nameof(IsDetailsPaneShown));
        OnPropertyChanged(nameof(ShowAdvancedFeatures));
        OnPropertyChanged(nameof(ShowFilterChips));
        OnPropertyChanged(nameof(RecentContainers));
        if (_detailsPaneVisible != IsDetailsPaneVisible)
        {
            // Toggled (also from the settings dialog): fill or clear the pane for the current selection.
            _detailsPaneVisible = IsDetailsPaneVisible;
            _ = _lists.Dispatcher.RunAsync(() => UpdateDetailsAsync().Forget());
        }

        // Advanced Features is shared by all windows: whichever window (or the settings dialog) toggled it, every shell
        // reloads its tree and container tabs - once, and only on a real change (this event fires for every settings
        // update, e.g. a column width, on the updating thread).
        var advanced = ShowAdvancedFeatures ? 1 : 0;
        if (Interlocked.Exchange(ref _advancedFeaturesApplied, advanced) != advanced)
        {
            _ = _lists.Dispatcher.RunAsync(() =>
            {
                _advancedFeaturesReload = ReloadForAdvancedFeaturesAsync();
                _advancedFeaturesReload.Forget();
            });
        }
    }

    private async Task ReloadForAdvancedFeaturesAsync()
    {
        if (_disposed)
        {
            return;
        }

        await Tree.ReloadAsync().ConfigureAwait(true);
        if (_disposed)
        {
            return;
        }

        foreach (var document in ListDocuments.Where(d => d.Location is { Kind: ListLocationKind.Container }).ToList())
        {
            document.LoadAsync().Forget();
        }
    }

    private void OnCultureChanged(object? sender, EventArgs e)
    {
        RaiseHeaderChanged();
        RebuildWindowCommands();
        UpdateAddress();
        UpdateDetailsAsync().Forget();
    }

    private void RaiseHeaderChanged()
    {
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(RecentContainers));
        RaiseConnectionChanged();
        OnPropertyChanged(nameof(IsConnected));
        OnPropertyChanged(nameof(ServerText));
        OnPropertyChanged(nameof(IdentityText));
        OnPropertyChanged(nameof(SecurityText));
        RefreshCommandStates();
    }

    /// <summary>Best effort: tokenGroups of the bound account contain a privileged well-known group.</summary>
    private async Task CheckPrivilegedIdentityAsync(IDirectorySession session)
    {
        var userDn = session.Info.BoundUserDn;
        if (string.IsNullOrEmpty(userDn))
        {
            return;
        }

        try
        {
            var privileged = await Task.Run(() => PrivilegeCheck.IsPrivilegedAsync(session, userDn, CancellationToken.None)).ConfigureAwait(true);
            if (ReferenceEquals(Sessions.Current, session))
            {
                IsPrivilegedIdentity = privileged;
            }
        }
        catch (Exception ex) when (ex is DirectoryException or OperationCanceledException or FormatException)
        {
            // Unknown - no banner.
        }
    }

    private async Task UpdateDetailsAsync()
    {
        var document = SelectedDocument;
        var selection = document?.Selection ?? [];
        if (!IsDetailsPaneVisible || selection.Count == 0)
        {
            _detailsDebouncer.Cancel();
            SelectedObject = null;
            return;
        }

        if (selection.Count > 1)
        {
            _detailsDebouncer.Cancel();
            SelectedObject = ObjectSummaryViewModel.ForMany([.. selection.Select(r => (r.Kind, r.IsDisabled))], Localizer);
            return;
        }

        var row = selection[0];
        await _detailsDebouncer.RunAsync(async token =>
        {
            var session = Sessions.Current;
            if (session is null)
            {
                return;
            }

            try
            {
                var obj = await Task.Run(() => session.GetAsync(row.Dn, ObjectSummaryViewModel.Attributes, token), token).ConfigureAwait(true);
                var policy = await Sessions.GetDomainPolicyAsync(token).ConfigureAwait(true);
                if (!token.IsCancellationRequested)
                {
                    SelectedObject = obj is null
                        ? null
                        : ObjectSummaryViewModel.Create(obj, Localizer, Sessions.Formatter, session.Schema, policy, _lists.Time.GetUtcNow(), session.Info.DomainNetBiosName);
                }
            }
            catch (DirectoryException) when (!token.IsCancellationRequested)
            {
                SelectedObject = null;
            }
        }).ConfigureAwait(true);
    }
}
