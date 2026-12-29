using System.ComponentModel;
using System.Windows.Input;
using AdMng.Core.Computers.Remote;
using AdMng.Core.Directory;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Session;
using AdMng.Presentation.Shell;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Dhcp;

/// <summary>
/// Base of the DHCP document tabs (docs/dev/n4-dhcp-read.md 5), a sibling of <c>DnsDocumentBase</c>: loads on the window's
/// current session through <see cref="LoadCoreAsync"/>, keeps what it read in memory only (rule 1) and drops it before every
/// new read (F5, another search, a session change) and when the window is not connected. Nothing is cached.
/// </summary>
/// <remarks>
/// <para>A session change drops everything. A tab that reads AD only (<see cref="ReloadsOnSessionChange"/>) reads again at
/// once; a tab that reads a server does not connect by itself: it says that the connection changed and waits for Refresh. Such
/// a tab (<see cref="ContactsServer"/>) is also tied to the forest of its first read: connected to another one it contacts
/// nothing and says that the server has to be opened again from that forest's list (<see cref="ReopenAsync"/>).</para>
/// <para>The status line says the summary (<see cref="LoadedText"/> and the selection) and, as the state that lasts, the most
/// important of: not connected, another forest, the connection changed, the read failed (with Retry), the read was stopped, or
/// what the document adds (<see cref="DocumentLastingState"/>). A log copy is a resource key, counts and an error kind, never a
/// server, a scope, an address or a name.</para>
/// </remarks>
public abstract partial class DhcpDocumentBase : ObservableObject, IShellDocument, IHasPageStatus, ISearchableDocument
{
    private readonly SerialCancellation _loads = new();

    /// <summary>Why the document cannot show its content (the last read failed), null when it can.</summary>
    private Exception? _failure;

    private bool _notConnected;

    /// <summary>The last read was stopped: the document may not show everything until it is read again.</summary>
    private bool _stopped;

    /// <summary>The session of the last read (or of the last drop): another one means a session change.</summary>
    private IDirectorySession? _session;

    /// <summary>
    /// The configuration naming context of the forest the tab's server was listed in (a server tab only), from its first read
    /// or <see cref="ReopenAsync"/>.
    /// </summary>
    private string? _forest;

    private OperationScope? _loadOperation;
    private bool _disposed;

    protected DhcpDocumentBase(DhcpServices services)
    {
        Services = services ?? throw new ArgumentNullException(nameof(services));
        Status = new PageStatusHolder(services.Localizer, services.Dispatcher, services.Ui.Lists.StatusLog);
        Services.Sessions.SessionChanged += OnSessionChanged;
        Services.Localizer.CultureChanged += OnLocalizerCultureChanged;
    }

    public event EventHandler? SearchFocusRequested;

    /// <summary>The window's DHCP services.</summary>
    public DhcpServices Services { get; }

    public PageStatusHolder Status { get; }

    public abstract string Title { get; }

    public virtual ObjectIcon Icon => ObjectIcon.Server;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    public partial bool IsLoading { get; private set; }

    /// <summary>The stage the running read is at, as the status line says it; empty when nothing runs.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial string ProgressText { get; private set; } = string.Empty;

    public string StatusText => Error ?? (IsLoading ? (ProgressText.Length > 0 ? ProgressText : Localizer[L.Common.Loading]) : LoadedText);

    public virtual string SelectionText => string.Empty;

    /// <summary>Why the last read shows nothing (localized), null when it succeeded or is running.</summary>
    public string? Error => _notConnected ? Localizer[L.Errors.NotConnected]
        : IsOtherForest ? OtherForestText
        : _failure is { } failure ? Translate(failure)
        : null;

    public bool HasError => Error is not null;

    /// <summary>The window is connected.</summary>
    public bool HasSession => Services.Sessions.Current is not null;

    /// <summary>The connection of the window changed and the tab has not been read since (Refresh reads it).</summary>
    [ObservableProperty]
    public partial bool IsConnectionChanged { get; private set; }

    /// <summary>The window is connected to another forest than the one the tab's server was listed in: no server is contacted.</summary>
    [ObservableProperty]
    public partial bool IsOtherForest { get; private set; }

    /// <summary>The status bar text after a read (counts only).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial string LoadedText { get; protected set; } = string.Empty;

    /// <summary>A read ended without being stopped or failing: an empty list then means there is nothing.</summary>
    public bool IsComplete { get; private set; }

    /// <summary>What the search box holds (narrows what is shown; an empty text shows everything).</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>Stops what is running on the page (the read, or a check of servers).</summary>
    public ICommand StopCommand => Status.CancelCommand;

    /// <summary>The documents only show what they read: nothing to save.</summary>
    public bool HasUnsavedChanges => false;

    public Task<bool> CanCloseAsync() => Task.FromResult(true);

    protected ILocalizer Localizer => Services.Localizer;

    protected bool IsDisposed => _disposed;

    /// <summary>The number of the running (or last) read: a result of an older one is ignored.</summary>
    protected int Generation { get; private set; }

    /// <summary>Cancelled when what the document shows is dropped (a new read, a session change, closing).</summary>
    protected CancellationToken ContentToken { get; private set; }

    /// <summary>The operation of the running read, or null.</summary>
    protected OperationScope? LoadOperation => _loadOperation is { IsEnded: false } operation ? operation : null;

    /// <summary>A tab that reads AD only reads again on a session change; a server tab waits for Refresh.</summary>
    protected virtual bool ReloadsOnSessionChange => false;

    /// <summary>The tab connects to a server, so it reads only in the forest that listed it (the server list reads AD only).</summary>
    protected virtual bool ContactsServer => false;

    private string OtherForestText => Localizer.Format(L.Dhcp.OtherForest, Localizer[L.Dhcp.ServersTitle]);

    /// <summary>"Reading “…”" - what the read is called on the line and in the sentences about it.</summary>
    protected string OperationTitle => Localizer.Format(L.Dhcp.Reading, Title);

    /// <summary>The text of the action that reads it again.</summary>
    protected string RefreshLabel => Localizer[L.Dhcp.RefreshCommand];

    /// <summary>A state that lasts for this kind of document, behind the ones every document has; null: none.</summary>
    protected virtual PageStatus? DocumentLastingState => null;

    public void FocusSearch() => SearchFocusRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>F5, the Refresh of a stopped read and the Retry of a failed one: reads everything again.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    public Task RefreshAsync() => LoadAsync();

    /// <summary>
    /// The operator asked for this server again, from the forest the window is connected to: the tab belongs to that forest
    /// now and is read.
    /// </summary>
    public Task ReopenAsync()
    {
        _forest = null;
        return LoadAsync();
    }

    /// <summary>Reads the document on the current session, dropping what it showed; never throws.</summary>
    public async Task LoadAsync()
    {
        if (_disposed)
        {
            return;
        }

        var token = Drop();
        var generation = Generation;
        var session = Services.Sessions.Current;
        _session = session;
        if (session is null)
        {
            _notConnected = true;
            Settle();
            return;
        }

        if (IsOfOtherForest(session))
        {
            IsOtherForest = true;
            Settle();
            return;
        }

        if (ContactsServer)
        {
            _forest ??= session.Info.ConfigurationNamingContext;
        }

        var operation = Status.Begin(Localizer.Format(L.Dhcp.Working, OperationTitle), new PageStatusLog(L.Dhcp.Reading));
        _loadOperation = operation;
        IsLoading = true;
        ProgressText = Localizer.Format(L.Dhcp.Working, OperationTitle);
        RaiseErrorChanged();
        UpdateLasting();
        RefreshCommands();
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, Services.Lifetime, operation.Token);
            await LoadCoreAsync(session, generation, linked.Token).ConfigureAwait(true);
            linked.Token.ThrowIfCancellationRequested();
            if (!token.IsCancellationRequested)
            {
                IsComplete = true;
            }
        }
        catch (OperationCanceledException)
        {
            // Replaced by a newer read or the window closed: nothing to say. Stopped by the operator: what is shown is partial.
            if (!token.IsCancellationRequested && !Services.Lifetime.IsCancellationRequested)
            {
                _stopped = true;
            }
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            if (!token.IsCancellationRequested)
            {
                if (ex is RemoteActionException { Kind: RemoteErrorKind.Cancelled })
                {
                    _stopped = true;
                }
                else
                {
                    _failure = ex;
                }
            }
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                OnLoadEnded();
                RaiseErrorChanged();
                UpdateLasting();
                EndLoadOperation(operation);
                IsLoading = false;
                ProgressText = string.Empty;
                OnPropertyChanged(nameof(HasSession));
                RefreshCommands();
            }
            else
            {
                EndLoadOperation(operation);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        OnDropping();
        _loads.Cancel();
        Status.Operation?.Dispose();
        Services.Sessions.SessionChanged -= OnSessionChanged;
        Services.Localizer.CultureChanged -= OnLocalizerCultureChanged;
        DropData();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Reads what the document shows on <paramref name="session"/>. Runs on the UI thread between awaits; results are dropped
    /// when <paramref name="generation"/> is no longer <see cref="Generation"/>.
    /// </summary>
    protected abstract Task LoadCoreAsync(IDirectorySession session, int generation, CancellationToken cancellationToken);

    /// <summary>
    /// What was read is about to be dropped and <see cref="ContentToken"/> cancelled: a document with work of its own marks it
    /// as out of date first, so that nothing it says in answer to the cancellation is taken.
    /// </summary>
    protected virtual void OnDropping()
    {
    }

    /// <summary>Forgets everything that was read (rule 1).</summary>
    protected abstract void DropData();

    /// <summary>The read ended (finished, stopped or failed): the summary and the lists are brought up to date.</summary>
    protected abstract void OnLoadEnded();

    /// <summary>Re-evaluates the commands.</summary>
    protected virtual void RefreshCommands()
    {
    }

    /// <summary>The search text (or another filter) changed: the shown rows are narrowed again.</summary>
    protected abstract void ApplyFilters();

    /// <summary>The UI language changed: the texts built from what is held are rewritten.</summary>
    protected abstract void OnCultureChanged();

    /// <summary>Says which stage the read is at ("scope 2 of 4"), one message of the operation per stage.</summary>
    protected void ReportStage(int generation, string stageKey, params long[] counts)
    {
        if (generation != Generation || LoadOperation is not { } operation)
        {
            return;
        }

        var stage = Localizer.Format(stageKey, [.. counts.Select(c => (object)c.ToString("N0", Localizer.Culture))]);
        var text = Localizer.Format(L.Dhcp.Stage, OperationTitle, stage);
        ProgressText = text;
        operation.Report(text, default, new PageStatusLog(L.Dhcp.Reading, counts));
    }

    /// <summary>Says the state that lasts, the most important first.</summary>
    protected void UpdateLasting() => Status.SetLasting(LastingState());

    /// <summary>The message of an exception as the documents show it.</summary>
    protected string Translate(Exception exception) => exception is RemoteActionException remote
        ? DhcpDisplay.ErrorWithHint(Localizer, remote.Kind)
        : Services.Errors.Translate(exception);

    protected static bool IsExpected(Exception exception) => exception is DirectoryException or SessionEndedException
        or RemoteActionException or InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException
        or TimeoutException or FormatException;

    protected string Number(long value) => value.ToString("N0", Localizer.Culture);

    partial void OnSearchTextChanged(string value) => ApplyFilters();

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(LoadedText) or nameof(SelectionText))
        {
            UpdateIdle();
        }
    }

    /// <summary>Forgets what was read and cancels what runs; returns the token of the new content.</summary>
    private CancellationToken Drop()
    {
        OnDropping();
        var token = _loads.Next();
        ContentToken = token;
        Generation++;
        _failure = null;
        _notConnected = false;
        _stopped = false;
        IsConnectionChanged = false;
        IsOtherForest = false;
        IsComplete = false;
        DropData();
        LoadedText = string.Empty;
        return token;
    }

    /// <summary>Nothing runs and nothing is shown: the state says why.</summary>
    private void Settle()
    {
        RaiseErrorChanged();
        UpdateLasting();
        EndLoadOperation(_loadOperation);
        IsLoading = false;
        ProgressText = string.Empty;
        OnPropertyChanged(nameof(HasSession));
        RefreshCommands();
    }

    private PageStatus? LastingState()
    {
        if (_notConnected)
        {
            return PageStatus.Error(Localizer[L.Errors.NotConnected], new PageStatusLog(L.Errors.NotConnected));
        }

        if (IsOtherForest)
        {
            return PageStatus.Attention(OtherForestText, new PageStatusLog(L.Dhcp.OtherForest));
        }

        if (IsConnectionChanged)
        {
            return PageStatus.Attention(
                Localizer.Format(L.Dhcp.ConnectionChanged, RefreshLabel),
                new PageStatusLog(L.Dhcp.ConnectionChanged),
                new PageStatusAction(RefreshLabel, RefreshCommand));
        }

        if (_failure is { } failure)
        {
            var code = failure is RemoteActionException remote ? ResultCode.Remote(remote.Kind) : ResultCode.Of(failure);
            return PageStatus.Error(
                PageStatusText.Failure(Localizer.Format(L.Dhcp.ReadFailed, Title), Translate(failure), Localizer[L.Feedback.RetryNext], code),
                new PageStatusLog(L.Dhcp.ReadFailed).WithCode(code),
                new PageStatusAction(Localizer[L.Common.Retry], RefreshCommand));
        }

        if (_stopped)
        {
            return PageStatus.Attention(
                Localizer.Format(L.Dhcp.Stopped, OperationTitle, RefreshLabel),
                new PageStatusLog(L.Dhcp.Stopped),
                new PageStatusAction(RefreshLabel, RefreshCommand));
        }

        return DocumentLastingState;
    }

    private void RaiseErrorChanged()
    {
        OnPropertyChanged(nameof(Error));
        OnPropertyChanged(nameof(HasError));
        OnPropertyChanged(nameof(StatusText));
    }

    private void EndLoadOperation(OperationScope? operation)
    {
        if (operation is null)
        {
            return;
        }

        if (ReferenceEquals(_loadOperation, operation))
        {
            _loadOperation = null;
        }

        operation.Dispose();
    }

    private void UpdateIdle()
    {
        var parts = new[] { LoadedText, SelectionText }.Where(part => !string.IsNullOrEmpty(part)).Distinct(StringComparer.Ordinal);
        Status.SetIdle(string.Join(" · ", parts));
    }

    private void OnSessionChanged(object? sender, EventArgs e) => _ = Services.Dispatcher.RunAsync(() =>
    {
        if (_disposed || ReferenceEquals(Services.Sessions.Current, _session))
        {
            return;
        }

        if (ReloadsOnSessionChange)
        {
            LoadAsync().Forget();
            return;
        }

        // A server is never contacted by itself after the connection changed.
        Drop();
        _session = Services.Sessions.Current;
        _notConnected = _session is null;
        IsOtherForest = _session is not null && IsOfOtherForest(_session);
        IsConnectionChanged = _session is not null && !IsOtherForest;
        Settle();
    });

    private bool IsOfOtherForest(IDirectorySession session) =>
        _forest is { } forest && !string.Equals(forest, session.Info.ConfigurationNamingContext, StringComparison.OrdinalIgnoreCase);

    private void OnLocalizerCultureChanged(object? sender, EventArgs e) => _ = Services.Dispatcher.RunAsync(() =>
    {
        if (_disposed)
        {
            return;
        }

        OnPropertyChanged(nameof(Title));
        RaiseErrorChanged();
        OnCultureChanged();
        UpdateLasting();
        UpdateIdle();
    });
}
