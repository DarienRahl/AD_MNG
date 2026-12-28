using System.ComponentModel;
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

namespace AdMng.Presentation.DnsZones;

/// <summary>
/// Base of the DNS document tabs (docs/dev/n-dns-dhcp.md 5.2), a smaller sibling of <c>PkiDocumentBase</c>: loads on the
/// window's current session through <see cref="LoadCoreAsync"/>, keeps what it read in memory only (rule 1), and drops it
/// before every new read - F5, another search, a session change - and when the window is not connected. Nothing is cached.
/// <see cref="ISearchableDocument.SearchText"/> narrows what is shown, not what is read. A language switch rewrites the
/// texts from what is held, without reading again.
/// </summary>
/// <remarks>
/// The status line says the summary (<see cref="LoadedText"/> and the selection) and, as the state that lasts, the most
/// important of: not connected, the read failed (with Retry), the read was stopped, or what the document adds
/// (<see cref="DocumentLastingState"/>). A log copy is a resource key and counts, never a zone, a name or an address.
/// </remarks>
public abstract partial class DnsDocumentBase : ObservableObject, IShellDocument, IHasPageStatus, ISearchableDocument
{
    private readonly SerialCancellation _loads = new();

    /// <summary>Why the document cannot show its content (the last read failed), null when it can.</summary>
    private Exception? _failure;

    private bool _notConnected;

    /// <summary>The last read was stopped: the document may not show everything until it is read again.</summary>
    private bool _stopped;

    private OperationScope? _loadOperation;
    private bool _disposed;

    protected DnsDocumentBase(DnsZonesServices services)
    {
        Services = services ?? throw new ArgumentNullException(nameof(services));
        Status = new PageStatusHolder(services.Localizer, services.Dispatcher, services.Ui.Lists.StatusLog);
        Services.Sessions.SessionChanged += OnSessionChanged;
        Services.Localizer.CultureChanged += OnLocalizerCultureChanged;
    }

    public event EventHandler? SearchFocusRequested;

    /// <summary>The window's DNS services.</summary>
    public DnsZonesServices Services { get; }

    public PageStatusHolder Status { get; }

    public abstract string Title { get; }

    public ObjectIcon Icon => ObjectIcon.Domain;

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

    /// <summary>Why the last read shows nothing (localized, never a value), null when it succeeded or is running.</summary>
    public string? Error => _notConnected ? Localizer[L.Errors.NotConnected] : _failure is { } failure ? Services.Errors.Translate(failure) : null;

    public bool HasError => Error is not null;

    /// <summary>The window is connected.</summary>
    public bool HasSession => Services.Sessions.Current is not null;

    /// <summary>The status bar text after a read (counts only).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial string LoadedText { get; protected set; } = string.Empty;

    /// <summary>A read ended without being stopped or failing: an empty list then means there is nothing.</summary>
    public bool IsComplete { get; private set; }

    /// <summary>What the search box holds (narrows what is shown; an empty text shows everything).</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>The documents only show what they read: nothing to save.</summary>
    public bool HasUnsavedChanges => false;

    public Task<bool> CanCloseAsync() => Task.FromResult(true);

    protected ILocalizer Localizer => Services.Localizer;

    protected bool IsDisposed => _disposed;

    /// <summary>The number of the running (or last) read: a batch of an older one is ignored.</summary>
    protected int Generation { get; private set; }

    /// <summary>The operation of the running read, or null.</summary>
    protected OperationScope? LoadOperation => _loadOperation is { IsEnded: false } operation ? operation : null;

    /// <summary>"Reading “…”" - what the read is called on the line and in the sentences about it.</summary>
    protected string OperationTitle => Localizer.Format(ReadingKey, Title);

    /// <summary>The title of the run ({0} = the tab title) and its value-free log key; a check says so instead.</summary>
    protected virtual string ReadingKey => L.DnsZones.Reading;

    /// <summary>What was tried when the run failed ({0} = the tab title).</summary>
    protected virtual string FailedKey => L.DnsZones.ReadFailed;

    /// <summary>The sentence of a stopped run; {0} = <see cref="OperationTitle"/>, {1} = <see cref="RefreshLabel"/>.</summary>
    protected virtual string StoppedKey => L.DnsZones.Stopped;

    /// <summary>The text of the action that runs it again.</summary>
    protected virtual string RefreshLabel => Localizer[L.DnsZones.RefreshCommand];

    /// <summary>A state that lasts for this kind of document, behind the ones every document has; null: none.</summary>
    protected virtual PageStatus? DocumentLastingState => null;

    public void FocusSearch() => SearchFocusRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>F5, the Refresh of a stopped read and the Retry of a failed one: reads everything again.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    public Task RefreshAsync() => LoadAsync();

    /// <summary>Reads the document on the current session, dropping what it showed; never throws.</summary>
    public async Task LoadAsync()
    {
        if (_disposed)
        {
            return;
        }

        var token = _loads.Next();
        var generation = ++Generation;

        // What was read before goes first: nothing of it stays on screen or in memory while (or if) the new read fails.
        _failure = null;
        _notConnected = false;
        _stopped = false;
        IsComplete = false;
        DropData();
        LoadedText = string.Empty;

        var session = Services.Sessions.Current;
        if (session is null)
        {
            _notConnected = true;
            RaiseErrorChanged();
            UpdateLasting();
            EndLoadOperation(_loadOperation);
            IsLoading = false;
            ProgressText = string.Empty;
            OnPropertyChanged(nameof(HasSession));
            RefreshCommands();
            return;
        }

        var operation = Status.Begin(Localizer.Format(L.DnsZones.Working, OperationTitle), new PageStatusLog(ReadingKey));
        _loadOperation = operation;
        IsLoading = true;
        ProgressText = Localizer.Format(L.DnsZones.Working, OperationTitle);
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
                _failure = ex;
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
        _loads.Cancel();
        Status.Operation?.Dispose();
        Services.Sessions.SessionChanged -= OnSessionChanged;
        Services.Localizer.CultureChanged -= OnLocalizerCultureChanged;
        DropData();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Reads what the document shows on <paramref name="session"/>. Runs on the UI thread between awaits; the batches of a
    /// stream are dropped when <paramref name="generation"/> is no longer <see cref="Generation"/>.
    /// </summary>
    protected abstract Task LoadCoreAsync(IDirectorySession session, int generation, CancellationToken cancellationToken);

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

    /// <summary>Says which stage the read is at ("records: 1 204"), one message of the operation per stage.</summary>
    protected void ReportStage(int generation, string stageKey, params long[] counts)
    {
        if (generation != Generation || LoadOperation is not { } operation)
        {
            return;
        }

        var stage = Localizer.Format(stageKey, [.. counts.Select(c => (object)c.ToString("N0", Localizer.Culture))]);
        var text = Localizer.Format(L.DnsZones.Stage, OperationTitle, stage);
        ProgressText = text;
        operation.Report(text, default, new PageStatusLog(ReadingKey, counts));
    }

    /// <summary>Says the state that lasts, the most important first.</summary>
    protected void UpdateLasting() => Status.SetLasting(LastingState());

    protected static bool IsExpected(Exception exception) => exception is DirectoryException or SessionEndedException
        or InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException or TimeoutException
        or FormatException;

    partial void OnSearchTextChanged(string value) => ApplyFilters();

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(LoadedText) or nameof(SelectionText))
        {
            UpdateIdle();
        }
    }

    private PageStatus? LastingState()
    {
        if (_notConnected)
        {
            return PageStatus.Error(Localizer[L.Errors.NotConnected], new PageStatusLog(L.Errors.NotConnected));
        }

        if (_failure is { } failure)
        {
            var code = ResultCode.Of(failure);
            return PageStatus.Error(
                PageStatusText.Failure(Localizer.Format(FailedKey, Title), Services.Errors.Translate(failure), Localizer[L.Feedback.RetryNext], code),
                new PageStatusLog(FailedKey).WithCode(code),
                new PageStatusAction(Localizer[L.Common.Retry], RefreshCommand));
        }

        if (_stopped)
        {
            var label = RefreshLabel;
            return PageStatus.Attention(
                Localizer.Format(StoppedKey, OperationTitle, label),
                new PageStatusLog(StoppedKey),
                new PageStatusAction(label, RefreshCommand));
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

    private void OnSessionChanged(object? sender, EventArgs e) => _ = Services.Dispatcher.RunAsync(() => LoadAsync().Forget());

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
