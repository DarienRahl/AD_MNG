using System.Security.Cryptography;
using AdMng.Core.Directory;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Session;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// A page of the <i>Certyfikaty</i> window that the window adds to the P1 documents (docs/dev/p-certificate-services.md 3.4): its
/// header (<see cref="Title"/>, <see cref="Description"/>), its status line (<see cref="Status"/>, the V2 rules of
/// docs/dev/v2-status-controls.md), its read (<see cref="LoadAsync()"/>, F5 <see cref="RefreshCommand"/> – which also reads the PKI
/// snapshot and the CRL lists again, <see cref="RefreshSourcesAsync"/>) and what it was asked to show
/// (<see cref="ActivateAsync"/>). A page follows the window's current session – what another session read is cleared, then it
/// is read again after a change of DC or a reconnect, and it says <i>not connected</i> after a disconnect –, rebuilds its texts
/// after a language switch and reads again when the expiry threshold changed. Everything it shows lives in memory only (rule 1).
/// </summary>
/// <remarks>
/// <para><b>What the view binds</b> (the fixed part names of v-interface-renewal.md 6.1): <c>PageHeader</c> – <see cref="Title"/> and
/// <see cref="Description"/>; <c>PageStatus</c> – a <c>c:StatusLine</c> over <see cref="Status"/> (<c>Status.Current</c>);
/// <c>PageToolbar</c> – <see cref="RefreshCommand"/> and the page's own commands; <c>PageContent</c> – the page's content.</para>
/// <para><b>What the page says.</b> The summary is the page's (<see cref="SetSummary"/>). The read is the operation of the page –
/// "Wczytywanie „…”…" with Stop – and reports its stages (<see cref="ReportStage"/>). What lasts, the most important first: not
/// connected; the read failed (Retry); the read was stopped (the page's refresh); then what a page adds
/// (<see cref="PageLastingState"/>). A log copy is a resource key and counts – never a name, a serial, a path or a template.</para>
/// </remarks>
public abstract partial class CertificatesPageBase : ObservableObject, IHasPageStatus, IDisposable
{
    private readonly SerialCancellation _load = new();
    private readonly Action<PkiPageRequest>? _navigate;
    private OperationScope? _operation;
    private Problem? _problem;
    private IDirectorySession? _shownSession;
    private int _warningDays;
    private bool _stopped;
    private bool _activated;
    private bool _disposed;

    /// <param name="services">The window's services.</param>
    /// <param name="kind">The page.</param>
    /// <param name="navigate">Shows another page of the window (null: the connection's navigator, when it can open the window).</param>
    protected CertificatesPageBase(CertificatesServices services, PkiPageKind kind, Action<PkiPageRequest>? navigate = null)
    {
        Services = services ?? throw new ArgumentNullException(nameof(services));
        Kind = kind;
        _navigate = navigate;
        _warningDays = services.WarningDays;
        Status = new PageStatusHolder(services.Localizer, services.Dispatcher, services.Ui.Lists.StatusLog);
        Services.Sessions.SessionChanged += OnSessionChanged;
        Services.Localizer.CultureChanged += OnCultureChangedEvent;
        Services.Settings.Changed += OnSettingsChangedEvent;
    }

    /// <summary>The window's services.</summary>
    public CertificatesServices Services { get; }

    /// <summary>The page.</summary>
    public PkiPageKind Kind { get; }

    /// <summary>The page's id (the window's page list selects by it; <see cref="PkiPageIds.Of"/>).</summary>
    public string PageId => PkiPageIds.Of(Kind);

    /// <summary>The page's name (<c>PageHeader</c>).</summary>
    public string Title => Localizer[L.CertificatesWindow.PageKey(Kind)];

    /// <summary>The one sentence of the page's header.</summary>
    public string Description => Localizer[L.CertificatesWindow.DescriptionKey(Kind)];

    /// <summary>What the page says in its status line (see the remarks of the class).</summary>
    public PageStatusHolder Status { get; }

    /// <summary>The window is connected.</summary>
    public bool HasSession => Services.Sessions.Current is not null;

    /// <summary>A read runs.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    public partial bool IsLoading { get; private set; }

    /// <summary>A read ran to its end at least once (the page shows what it read).</summary>
    [ObservableProperty]
    public partial bool HasLoaded { get; private set; }

    /// <summary>The page was shown at least once (it reads when it is first shown).</summary>
    public bool IsActivated => _activated;

    /// <summary>A failure of the last read (localized, never a value), null when it succeeded.</summary>
    public string? Error => _problem?.Text;

    /// <summary>The running read was started by F5 (a page that asks the CA for its roles asks again).</summary>
    protected bool IsRefresh { get; private set; }

    /// <summary>The label of the page's refresh (the action of a stopped read).</summary>
    public virtual string RefreshLabel => Localizer[L.Pki.RefreshCommand];

    protected ILocalizer Localizer => Services.Localizer;

    protected bool IsDisposed => _disposed;

    /// <summary>"Wczytywanie „W katalogu”" – what the read is called on the line.</summary>
    protected string OperationTitle => Localizer.Format(L.PkiDocumentStatus.Reading, Title);

    /// <summary>The operation of the running read, or null.</summary>
    protected OperationScope? LoadOperation => _operation is { IsEnded: false } operation ? operation : null;

    /// <summary>What the page shows is out of date and is read again when the page is shown next (the base: never).</summary>
    protected virtual bool NeedsReload => false;

    /// <summary>
    /// A state that lasts for this page, behind the ones every page has (not connected, failed, stopped): an attention or an
    /// error with at most one action. Computed anew at every <see cref="UpdateLasting"/>, so it follows the language.
    /// </summary>
    protected virtual PageStatus? PageLastingState => null;

    /// <summary>F5, the Retry of a failed read and the refresh of a stopped one: reads what the page shows again.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    public Task RefreshAsync() => LoadAsync(refresh: true);

    /// <summary>
    /// The window shows the page for <paramref name="request"/> (null: the operator picked it in the page list): the page applies
    /// what the request names (<see cref="Apply"/>) and reads when it is shown for the first time or when the request changed what
    /// it reads. Never throws.
    /// </summary>
    public Task ActivateAsync(PkiPageRequest? request)
    {
        if (_disposed)
        {
            return Task.CompletedTask;
        }

        var reload = request is not null && request.Kind == Kind && Apply(request);
        if (_activated && !reload && !NeedsReload)
        {
            return Task.CompletedTask;
        }

        _activated = true;
        return LoadAsync(refresh: false);
    }

    /// <summary>Reads what the page shows on the window's current session; never throws (failures become the status).</summary>
    public Task LoadAsync() => LoadAsync(refresh: false);

    private async Task LoadAsync(bool refresh)
    {
        if (_disposed)
        {
            return;
        }

        var token = _load.Next();
        var session = Services.Sessions.Current;
        if (session is null || (_shownSession is not null && !ReferenceEquals(_shownSession, session)))
        {
            // What is on screen was read on another session (a reconnect, another DC or domain) or on none: it goes before
            // anything else is read, so that a read that fails never leaves another session's data on screen.
            HasLoaded = false;
            OnClear();
        }

        _shownSession = session;
        if (session is null)
        {
            _stopped = false;
            _problem = null;
            UpdateLasting();
            EndOperation(_operation);
            IsLoading = false;
            OnPropertyChanged(nameof(HasSession));
            OnPropertyChanged(nameof(Error));
            RefreshCommands();
            return;
        }

        var operation = Status.Begin(Localizer.Format(L.PkiDocumentStatus.Working, OperationTitle), new PageStatusLog(L.PkiDocumentStatus.Reading));
        _operation = operation;
        IsLoading = true;
        IsRefresh = refresh;
        _stopped = false;
        _problem = null;
        UpdateLasting();
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, operation.Token, Services.Lifetime);
            if (refresh)
            {
                await RefreshSourcesAsync(linked.Token).ConfigureAwait(true);
            }

            await LoadCoreAsync(session, linked.Token).ConfigureAwait(true);
            if (!token.IsCancellationRequested)
            {
                HasLoaded = true;
            }
        }
        catch (OperationCanceledException)
        {
            // Replaced by a newer read, or the window closed: nothing to say. Stopped by the operator: the page may not show
            // everything and says so until it is read again.
            if (!token.IsCancellationRequested && !Services.Lifetime.IsCancellationRequested)
            {
                _stopped = true;
            }
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            if (!token.IsCancellationRequested)
            {
                _problem = new Problem(Services.Errors.Translate(ex), ResultCode.Of(ex));
            }
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                UpdateLasting();
                EndOperation(operation);
                IsLoading = false;
                if (_stopped || _problem is not null)
                {
                    OnLoadInterrupted();
                }

                OnPropertyChanged(nameof(HasSession));
                OnPropertyChanged(nameof(Error));
                RefreshCommands();
            }
            else
            {
                EndOperation(operation);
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
        _load.Cancel();
        Status.Operation?.Dispose();
        Services.Sessions.SessionChanged -= OnSessionChanged;
        Services.Localizer.CultureChanged -= OnCultureChangedEvent;
        Services.Settings.Changed -= OnSettingsChangedEvent;
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>The page and its state only (never what it shows).</summary>
    public override string ToString() => $"{GetType().Name}({Kind}, loaded {HasLoaded})";

    /// <summary>
    /// Applies what <paramref name="request"/> names (a folder, a scope, a row to select); true when the page must be read again
    /// for it. Called before the first read too. The base applies nothing.
    /// </summary>
    protected virtual bool Apply(PkiPageRequest request) => false;

    /// <summary>
    /// Reads what the page shows on <paramref name="session"/>; runs on the UI thread between awaits and streams long lists in
    /// batches. Throws what the base turns into the status (directory, CA and key-file failures); the operator's Stop cancels
    /// <paramref name="cancellationToken"/>.
    /// </summary>
    protected abstract Task LoadCoreAsync(IDirectorySession session, CancellationToken cancellationToken);

    /// <summary>
    /// F5 (before <see cref="LoadCoreAsync"/>): reads the PKI snapshot and the CRL lists of AD again; the CA database and the folder
    /// are read live on every load anyway.
    /// </summary>
    protected virtual Task RefreshSourcesAsync(CancellationToken cancellationToken) =>
        Services.Inventory.GetRevocationIndexAsync(refresh: true, cancellationToken);

    /// <summary>
    /// Clears what the page shows: the window is not connected, or what is shown was read on another session (a reconnect, another
    /// DC or domain). Called before the next read.
    /// </summary>
    protected virtual void OnClear()
    {
    }

    /// <summary>A read ended without its result (stopped or failed): a page that shows what it had read says what is missing.</summary>
    protected virtual void OnLoadInterrupted()
    {
    }

    /// <summary>Re-evaluates the page's commands after a read.</summary>
    protected virtual void RefreshCommands()
    {
    }

    /// <summary>The UI language changed: the page rebuilds the texts it built (the base: the header).</summary>
    protected virtual void OnCultureChanged()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(RefreshLabel));
    }

    /// <summary>
    /// The settings changed (on the UI thread; the base reads the page again when the expiry threshold changed, after this).
    /// </summary>
    protected virtual void OnSettingsChanged()
    {
    }

    /// <summary>Releases what the page holds.</summary>
    protected virtual void Dispose(bool disposing)
    {
    }

    /// <summary>Shows another page of the window for <paramref name="request"/> (the row's page, <i>Wystaw ponownie…</i>, <i>Odwołaj…</i>).</summary>
    protected void NavigateTo(PkiPageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_disposed)
        {
            return;
        }

        if (_navigate is { } navigate)
        {
            navigate(request);
        }
        else if (Services.Navigator.CanOpen)
        {
            Services.Navigator.Open(request);
        }
    }

    /// <summary>The summary of the page's status line.</summary>
    protected void SetSummary(string? summary) => Status.SetIdle(summary);

    /// <summary>
    /// Says which stage the read is at ("Wczytywanie „W katalogu” – certyfikaty: 120…") as one message of the operation; a new count
    /// is not a new message. The log copy is the stage's key and the count.
    /// </summary>
    protected void ReportStage(string stageKey, long? count = null)
    {
        var stage = count is { } n ? Localizer.Format(stageKey, PkiDisplay.Count(Localizer, n)) : Localizer[stageKey];
        var text = Localizer.Format(L.PkiDocumentStatus.Stage, OperationTitle, stage);
        LoadOperation?.Report(text, null, count is { } c ? new PageStatusLog(stageKey, c) : new PageStatusLog(stageKey));
    }

    /// <summary>Says the state of the page that lasts, the most important first (see the remarks of the class).</summary>
    protected void UpdateLasting() => Status.SetLasting(LastingState());

    /// <summary>The failures a read turns into the status; anything else is a bug and escapes.</summary>
    protected static bool IsExpected(Exception exception) => exception is DirectoryException or SessionEndedException
        or CertificateAuthorityException or KeyFileException or InvalidOperationException or ArgumentException or IOException
        or UnauthorizedAccessException or TimeoutException or CryptographicException or FormatException;

    private PageStatus? LastingState()
    {
        if (!HasSession)
        {
            return PageStatus.Error(Localizer[L.Errors.NotConnected], new PageStatusLog(L.Errors.NotConnected));
        }

        if (_problem is { } problem)
        {
            return PageStatus.Error(
                PageStatusText.Failure(Localizer.Format(L.PkiDocumentStatus.ReadFailed, Title), problem.Text, Localizer[L.Feedback.RetryNext], problem.Code),
                new PageStatusLog(L.PkiDocumentStatus.ReadFailed).WithCode(problem.Code),
                new PageStatusAction(Localizer[L.Common.Retry], RefreshCommand));
        }

        if (_stopped)
        {
            var label = RefreshLabel;
            return PageStatus.Attention(
                Localizer.Format(L.CertificatesWindow.PageStopped, OperationTitle, label),
                new PageStatusLog(L.CertificatesWindow.PageStopped),
                new PageStatusAction(label, RefreshCommand));
        }

        return PageLastingState;
    }

    private void EndOperation(OperationScope? operation)
    {
        if (operation is null)
        {
            return;
        }

        if (ReferenceEquals(_operation, operation))
        {
            _operation = null;
        }

        operation.Dispose();
    }

    private void OnSessionChanged(object? sender, EventArgs e) => _ = Services.Dispatcher.RunAsync(() =>
    {
        if (_disposed)
        {
            return;
        }

        if (_activated)
        {
            LoadAsync().Forget();
        }
        else
        {
            UpdateLasting();
            OnPropertyChanged(nameof(HasSession));
        }
    });

    private void OnCultureChangedEvent(object? sender, EventArgs e) => _ = Services.Dispatcher.RunAsync(() =>
    {
        if (_disposed)
        {
            return;
        }

        UpdateLasting();
        OnCultureChanged();
    });

    private void OnSettingsChangedEvent(object? sender, EventArgs e) => _ = Services.Dispatcher.RunAsync(() =>
    {
        if (_disposed)
        {
            return;
        }

        // The settings are saved for many reasons (column widths among them): only a new threshold makes what is shown wrong.
        var days = Services.WarningDays;
        var thresholdChanged = days != _warningDays;
        _warningDays = days;
        OnSettingsChanged();
        if (thresholdChanged && _activated)
        {
            LoadAsync().Forget();
        }
    });

    /// <summary>Why the page cannot show its content: the sentence on screen and the result code of the failed read.</summary>
    private sealed record Problem(string Text, ResultCode Code)
    {
        /// <summary>The code only - never the text.</summary>
        public override string ToString() => $"{nameof(Problem)}({Code})";
    }
}
