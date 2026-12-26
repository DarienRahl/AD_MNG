using System.Globalization;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Pending;
using AdMng.Core.Directory;
using AdMng.Core.PowerShell;
using AdMng.Presentation.Connections;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Changes;

/// <summary>
/// The pending change plan of one PowerShell window (track R, stage R2; docs/dev/r2-powershell-writes.md 3 and 6): the set the
/// window's commands fill, planning some of it for them (<see cref="IPowerShellPlanHost"/>), its count for the panel of the
/// window, and Preview, which plans the whole set with fresh values and shows it in the change plan preview. A large set takes a
/// while: the panel shows how far it is and can stop it (<see cref="PlanningText"/>, <see cref="CancelPreviewCommand"/>).
/// Nothing is written before the operator presses Execute there; the execution is the preview's (CLAUDE.md rule 5).
/// </summary>
/// <remarks>
/// <para>Pinned to the session of its window: after that session ended, nothing is planned and Preview is disabled (rule 4).
/// Memory only: the set lives as long as the window and is never saved (rule 1).</para>
/// <para>Threads: <see cref="Changes"/>, <see cref="PlanAsync"/>, <see cref="Describe"/> and <see cref="RequestPreview"/> are
/// called on the pipeline thread of the window's PowerShell and never wait for the UI thread; everything else is UI-thread. A
/// change of the set reaches the properties through <see cref="IUiDispatcher"/>.</para>
/// </remarks>
public sealed partial class PendingPlanViewModel : ObservableObject, IPowerShellPlanHost, IDisposable
{
    private readonly DialogServices _services;
    private readonly PendingPlanServices? _plan;
    private readonly Func<IDirectorySession?> _session;
    private readonly CancellationTokenSource _lifetime = new();
    private volatile bool _disposed;

    /// <summary>Stops the plan of the preview that is being made; null while none is.</summary>
    private CancellationTokenSource? _planning;
    private int _planningTotal;

    /// <param name="services">The services of the window.</param>
    /// <param name="plan">The services of the plan; null when the host has no preview window.</param>
    /// <param name="session">The session of the window while it is current, else null (<c>WindowViewModelBase.Session</c>).</param>
    public PendingPlanViewModel(DialogServices services, PendingPlanServices? plan, Func<IDirectorySession?> session)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _plan = plan;
        _session = session ?? throw new ArgumentNullException(nameof(session));
        Changes.Changed += OnSetChanged;
    }

    /// <inheritdoc />
    public PendingChangeSet Changes { get; } = new();

    /// <summary>The window's commands can fill this plan: the host can show its preview.</summary>
    public bool CanHost => _plan is not null;

    /// <summary>The area of the plan is shown: there is something in it.</summary>
    public bool IsVisible => OperationCount > 0;

    /// <summary>The changes waiting in the plan (the operations of all its objects).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible))]
    public partial int OperationCount { get; private set; }

    /// <summary>The objects the plan changes.</summary>
    [ObservableProperty]
    public partial int ObjectCount { get; private set; }

    /// <summary>"Pending plan: 3 changes, 2 objects." - empty while there is nothing.</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    /// <summary>The preview is being prepared or shown.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand))]
    public partial bool IsPreviewing { get; private set; }

    /// <summary>The plan of a preview is being made, before the preview window opens: it can be stopped.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlanningText))]
    [NotifyCanExecuteChangedFor(nameof(CancelPreviewCommand))]
    public partial bool IsPlanning { get; private set; }

    /// <summary>The objects of the set that the preview being made has planned so far.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlanningText))]
    public partial int PlannedCount { get; private set; }

    /// <summary>"Checking the changes: 120 of 300…" while the plan of a preview is made, else empty.</summary>
    public string PlanningText => !IsPlanning
        ? string.Empty
        : PlannedCount == 0
            ? _services.Localizer[L.BatchStatus.CheckingStart]
            : _services.Localizer.Format(L.BatchStatus.Checking, PageStatusText.Progress(_services.Localizer, PlannedCount, _planningTotal));

    /// <inheritdoc />
    public Task<ChangePlan> PlanAsync(IReadOnlyList<PendingChange> changes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changes);
        return ComposeForCommandAsync(changes, cancellationToken);
    }

    /// <inheritdoc />
    public string Describe(ValidationIssue issue) => _services.Errors.TranslateIssue(issue, _session()?.Schema);

    /// <inheritdoc />
    public bool RequestPreview()
    {
        if (_plan is null || _disposed || Changes.Count == 0 || _session() is null)
        {
            return false;
        }

        // Posted, not awaited: the engine calls this on the pipeline thread. The preview plans the set it finds when it opens.
        _services.Dispatcher.InvokeAsync(() =>
        {
            if (PreviewCommand.CanExecute(null))
            {
                PreviewCommand.Execute(null);
            }
        }).Forget();
        return true;
    }

    /// <summary>
    /// Takes the newest state of the set and of the session into the properties and the commands (also after a change of the
    /// language or the end of the session, which the window reports). UI thread.
    /// </summary>
    internal void Refresh()
    {
        if (_disposed)
        {
            return;
        }

        var changes = Changes.Snapshot();
        var operations = changes.Sum(c => c.Operations.Count);
        ObjectCount = changes.Count;
        OperationCount = operations;
        Summary = changes.Count == 0 ? string.Empty : SummaryText(operations, changes.Count);
        OnPropertyChanged(nameof(PlanningText));
        PreviewCommand.NotifyCanExecuteChanged();
        ClearCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// The close question of the window: with something in the plan it asks before it is thrown away, else it is true at once.
    /// </summary>
    internal Task<bool> ConfirmDiscardAsync()
    {
        var changes = Changes.Snapshot();
        if (changes.Count == 0)
        {
            return Task.FromResult(true);
        }

        var summary = SummaryText(changes.Sum(c => c.Operations.Count), changes.Count);
        return _services.Dialogs.ConfirmAsync(
            _services.Localizer[L.PendingPlan.Title], _services.Localizer.Format(L.PendingPlan.Discard, summary), destructive: true);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Changes.Changed -= OnSetChanged;
        _lifetime.Cancel();
    }

    /// <summary>
    /// Plans the whole set with fresh values on the window's session and shows it; after the preview closed, what the execution
    /// applied leaves the set. Failed, cancelled and refused changes stay.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanPreview))]
    private async Task PreviewAsync()
    {
        if (!CanPreview() || _plan is not { } plan || _session() is not { } session)
        {
            return;
        }

        var changes = Changes.Snapshot();
        var title = _services.Localizer[L.PendingPlan.Title];
        ChangePlanPreviewViewModel? preview = null;
        IsPreviewing = true;
        try
        {
            var composed = await PlanPreviewAsync(plan, session, changes).ConfigureAwait(true);
            if (composed is null || _disposed || !ReferenceEquals(_session(), session))
            {
                // Stopped by the operator, or the window closed or its session ended while the plan was made: nothing opens.
                return;
            }

            preview = new ChangePlanPreviewViewModel(_services, plan.Engines, Request(composed with { Title = title }, title, session));
            await plan.Dialogs.ShowPlanPreviewAsync(preview).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The window closed.
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!_disposed)
            {
                await _services.Dialogs.ShowErrorAsync(title, _services.Errors.Translate(ex)).ConfigureAwait(true);
            }
        }
        finally
        {
            if (preview is not null)
            {
                Changes.RemoveApplied([.. changes.Where(c => preview.AppliedObjects.Contains(c.Target.ObjectGuid))]);
                preview.Dispose();
            }

            IsPreviewing = false;
        }
    }

    private bool CanPreview() => _plan is not null && !_disposed && !IsPreviewing && Changes.Count > 0 && _session() is not null;

    /// <summary>Stops the plan of the preview that is being made: no preview opens, the plan stays. Nothing was written.</summary>
    [RelayCommand(CanExecute = nameof(IsPlanning))]
    private void CancelPreview() => _planning?.Cancel();

    /// <summary>
    /// The plan of the whole set for the preview, made off the UI thread with its progress; null when the operator stopped it.
    /// </summary>
    private async Task<ChangePlan?> PlanPreviewAsync(PendingPlanServices plan, IDirectorySession session, IReadOnlyList<PendingChange> changes)
    {
        using var planning = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var progress = _services.Dispatcher.CreateProgress<int>(count =>
        {
            // A report that arrives late belongs to a plan that is over.
            if (ReferenceEquals(_planning, planning))
            {
                PlannedCount = count;
            }
        });
        _planning = planning;
        _planningTotal = changes.Count;
        PlannedCount = 0;
        IsPlanning = true;
        try
        {
            var token = planning.Token;
            var composed = await Task.Run(() => ComposeAsync(plan, session, changes, progress, token), token).ConfigureAwait(true);
            return token.IsCancellationRequested ? null : composed;
        }
        catch (OperationCanceledException) when (planning.IsCancellationRequested)
        {
            return null;
        }
        finally
        {
            _planning = null;
            IsPlanning = false;
        }
    }

    /// <summary>Empties the plan. Nothing is written.</summary>
    [RelayCommand(CanExecute = nameof(CanClear))]
    private void Clear() => Changes.Clear();

    private bool CanClear() => !_disposed && Changes.Count > 0;

    private void OnSetChanged(object? sender, EventArgs e) => _services.Dispatcher.RunAsync(Refresh).Forget();

    private async Task<ChangePlan> ComposeForCommandAsync(IReadOnlyList<PendingChange> changes, CancellationToken cancellationToken)
    {
        var plan = _plan ?? throw new InvalidOperationException("This window has no pending change plan.");
        var session = _session() ?? throw SessionEnded();
        try
        {
            return await ComposeAsync(plan, session, changes, progress: null, cancellationToken).ConfigureAwait(false);
        }
        catch (ObjectDisposedException) when (_session() is null)
        {
            throw SessionEnded();
        }
    }

    private Task<ChangePlan> ComposeAsync(
        PendingPlanServices plan,
        IDirectorySession session,
        IReadOnlyList<PendingChange> changes,
        IProgress<int>? progress,
        CancellationToken token)
    {
        var options = new PlanningOptions { MaxDegreeOfParallelism = _services.Settings.Current.BatchMaxParallelism };
        return plan.Composer.ComposeAsync(session, changes, options, progress, token);
    }

    /// <summary>The engine says a directory error to the operator: the text is in the window's language.</summary>
    private DirectoryException SessionEnded() => new(DirectoryErrorKind.Unknown, _services.Localizer[L.WindowSession.Ended]);

    /// <summary>The request of the preview: a large or risky plan is confirmed by typing, like a batch of the batch editor.</summary>
    private ChangePlanPreviewRequest Request(ChangePlan plan, string title, IDirectorySession session)
    {
        var request = new ChangePlanPreviewRequest(plan, title);
        if (!ChangePlanRisk.NeedsTypedConfirmation(plan, _services.Settings.Current.ConfirmationThreshold))
        {
            return request;
        }

        var executable = plan.ExecutableCount;
        var expected = executable.ToString(CultureInfo.InvariantCulture);
        return request with
        {
            ConfirmationText = expected,
            ConfirmationMessage = _services.Localizer.Format(L.Batch.ConfirmExecute, executable, title, expected, ConfirmationText.Domain(session)),
        };
    }

    private string SummaryText(int operations, int objects) => _services.Localizer.Format(
        L.PendingPlan.Summary,
        PageStatusText.Count(_services.Localizer, operations, L.PendingPlan.ChangesOne, L.PendingPlan.ChangesFew, L.PendingPlan.ChangesMany),
        PageStatusText.Objects(_services.Localizer, objects));
}
