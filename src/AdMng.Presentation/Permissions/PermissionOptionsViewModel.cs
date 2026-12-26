using System.ComponentModel;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Security;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Permissions;

/// <summary>
/// ADUC's permission-based options for many objects (docs/dev/p5-acl.md section 5): a streaming read of the DACLs with
/// progress and Stop, the number of objects per option and state, a choice per option (leave, turn on, turn off) and
/// Apply through <see cref="IChangeCoordinator.ApplyAsync"/> - for more than one object with the preview of the batch
/// editor. Nothing is written here and nothing is stored; the window is pinned to the session it was opened in.
/// </summary>
public sealed partial class PermissionOptionsViewModel : WindowViewModelBase, IHasPageStatus
{
    private const int FlushSize = 50;
    private static readonly TimeSpan FlushInterval = TimeSpan.FromMilliseconds(200);

    private readonly SerialCancellation _loads = new();
    private readonly IReadOnlyList<string> _targets;

    // Whether the last read covered every object (not stopped, not failed).
    private bool _complete;

    public PermissionOptionsViewModel(DialogServices services, IReadOnlyList<string> distinguishedNames)
        : base(services)
    {
        ArgumentNullException.ThrowIfNull(distinguishedNames);
        ArgumentOutOfRangeException.ThrowIfZero(distinguishedNames.Count);
        _targets = [.. distinguishedNames];
        Status = new PageStatusHolder(Localizer, services.Dispatcher, services.Lists.StatusLog);
        Options = [.. Enum.GetValues<PermissionOption>().Select(o => new PermissionOptionChoiceViewModel(Localizer, o))];
        foreach (var option in Options)
        {
            option.PropertyChanged += OnOptionChanged;
        }

        if (Session is null)
        {
            Status.SetLasting(PageStatus.Error(NoSessionMessage, new PageStatusLog(L.Errors.NotConnected), canClose: false));
        }
    }

    /// <summary>"Permission options – 12 objects" (also the title of the change).</summary>
    public override string WindowTitle => Localizer.Format(L.PermissionOptions.Title, PageStatusText.Objects(Localizer, _targets.Count));

    public PageStatusHolder Status { get; }

    /// <summary>Protect from deletion, cannot change password, manager can update - in this order.</summary>
    public IReadOnlyList<PermissionOptionChoiceViewModel> Options { get; }

    public int ObjectCount => _targets.Count;

    /// <summary>The objects read so far.</summary>
    [ObservableProperty]
    public partial int ReadCount { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(RefreshCommand))]
    public partial bool IsLoading { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(RefreshCommand))]
    public partial bool IsApplying { get; private set; }

    public override Task InitializeAsync() => LoadAsync();

    /// <summary>Reads the objects again.</summary>
    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private Task RefreshAsync() => LoadAsync();

    private bool CanRefresh() => Session is not null && !IsSessionEnded && !IsLoading && !IsApplying;

    /// <summary>
    /// Changes the chosen options of all objects. One object is written at once, several open the preview of the batch
    /// editor, which then takes over: the window closes.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    private async Task ApplyAsync()
    {
        // Only in the session the window was opened (and read) in - the coordinator writes in the current one.
        if (!CanApply())
        {
            return;
        }

        IReadOnlyList<BatchOperation> operations =
        [
            .. Options.Where(o => o.Choice != PermissionChoice.Leave)
                .Select(o => new SetPermissionOptionOperation(o.Option, o.Choice == PermissionChoice.On)),
        ];
        IsApplying = true;
        try
        {
            var request = new ChangeRequest(_targets, operations, WindowTitle) { ForcePreview = _targets.Count > 1 };
            var outcome = await Services.Coordinator.ApplyAsync(request).ConfigureAwait(true);
            if (outcome == ChangeOutcome.OpenedInEditor)
            {
                RequestClose(true);
                return;
            }

            if (outcome is ChangeOutcome.Executed or ChangeOutcome.PartiallyFailed or ChangeOutcome.Failed && !IsDisposed)
            {
                foreach (var option in Options)
                {
                    option.Choice = PermissionChoice.Leave;
                }

                await LoadAsync().ConfigureAwait(true);
            }
        }
        finally
        {
            IsApplying = false;
        }
    }

    private bool CanApply() => Session is not null && !IsSessionEnded && !IsLoading && !IsApplying
        && Options.Any(o => o.Choice != PermissionChoice.Leave);

    [RelayCommand]
    private Task CloseAsync() => CloseByOperatorAsync(false);

    protected override void OnSessionEnded()
    {
        _loads.Cancel();
        Status.Operation?.Dispose();
        IsLoading = false;
        Status.SetLasting(SessionEndedStatus);
        ApplyCommand.NotifyCanExecuteChanged();
        RefreshCommand.NotifyCanExecuteChanged();
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        foreach (var option in Options)
        {
            option.Relocalize();
        }

        if (_complete)
        {
            UpdateSummary();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _loads.Cancel();
            Status.Operation?.Dispose();
            foreach (var option in Options)
            {
                option.PropertyChanged -= OnOptionChanged;
            }
        }
    }

    private void OnOptionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PermissionOptionChoiceViewModel.Choice))
        {
            ApplyCommand.NotifyCanExecuteChanged();
        }
    }

    private async Task LoadAsync()
    {
        if (Session is not { } session)
        {
            return;
        }

        var latest = _loads.Next();
        using var scope = Status.Begin(
            ReadingText(0), new PageStatusLog(L.PermissionOptions.Reading, 0, _targets.Count), PageProgress.Of(0, _targets.Count));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(latest, scope.Token);
        var token = linked.Token;
        IsLoading = true;
        _complete = false;
        ReadCount = 0;
        foreach (var option in Options)
        {
            option.Reset();
        }

        try
        {
            await ReadAsync(session, scope, latest, token).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            _complete = true;
            UpdateSummary();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Superseded, the window closed or the session ended - or the operator stopped it: then what is counted is
            // incomplete, and the window says so.
            if (_loads.IsCurrent(latest) && scope.IsCancelling)
            {
                var again = Localizer[L.Commands.Refresh];
                scope.CompleteAttention(
                    Localizer.Format(L.PermissionOptions.Stopped, PageStatusText.Progress(Localizer, ReadCount, _targets.Count), again),
                    new PageStatusLog(L.PermissionOptions.Stopped, ReadCount, _targets.Count),
                    new PageStatusAction(again, RefreshCommand));
            }
        }
        catch (Exception ex) when (ex is DirectoryException or InvalidOperationException or ObjectDisposedException)
        {
            var code = ResultCode.Of(ex);
            scope.CompleteError(
                PageStatusText.Failure(
                    Localizer[L.PermissionOptions.ReadFailedStatus], Errors.Translate(ex), Localizer[L.Feedback.RetryNext], code),
                new PageStatusLog(L.PermissionOptions.ReadFailedStatus).WithCode(code),
                new PageStatusAction(Localizer[L.Common.Retry], RefreshCommand));
        }
        finally
        {
            if (_loads.IsCurrent(latest))
            {
                IsLoading = false;
                foreach (var option in Options)
                {
                    option.Complete(_complete);
                }

                ApplyCommand.NotifyCanExecuteChanged();
            }
        }
    }

    private Task ReadAsync(IDirectorySession session, OperationScope scope, CancellationToken latest, CancellationToken token)
    {
        var time = Services.Time;
        return Task.Run(
            async () =>
            {
                var buffer = new List<PermissionOptionReading>(FlushSize);
                var read = 0;
                var flushed = time.GetTimestamp();
                try
                {
                    await foreach (var reading in new PermissionOptionReader(session).ReadAsync(_targets, token).ConfigureAwait(false))
                    {
                        read++;
                        buffer.Add(reading);
                        if (buffer.Count >= FlushSize || time.GetElapsedTime(flushed) >= FlushInterval)
                        {
                            await FlushAsync(buffer, read, scope, latest).ConfigureAwait(false);
                            buffer = new List<PermissionOptionReading>(FlushSize);
                            flushed = time.GetTimestamp();
                        }
                    }
                }
                finally
                {
                    // Also when stopped: what was read is counted.
                    await FlushAsync(buffer, read, scope, latest).ConfigureAwait(false);
                }
            },
            token);
    }

    private Task FlushAsync(List<PermissionOptionReading> batch, int read, OperationScope scope, CancellationToken latest) =>
        Services.Dispatcher.InvokeAsync(() =>
        {
            if (!_loads.IsCurrent(latest) || IsDisposed)
            {
                return;
            }

            foreach (var option in Options)
            {
                foreach (var reading in batch)
                {
                    option.Add(reading[option.Option]);
                }

                option.Refresh();
            }

            ReadCount = read;
            scope.Report(ReadingText(read), PageProgress.Of(read, _targets.Count), new PageStatusLog(L.PermissionOptions.Reading, read, _targets.Count));
        });

    private string ReadingText(int read) =>
        Localizer.Format(L.PermissionOptions.Reading, PageStatusText.Progress(Localizer, read, _targets.Count));

    private void UpdateSummary() =>
        Status.SetIdle(Localizer.Format(L.PermissionOptions.ReadSummary, PageStatusText.Objects(Localizer, ReadCount)));
}
