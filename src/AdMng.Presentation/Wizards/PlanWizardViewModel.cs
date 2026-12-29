using System.ComponentModel;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Wizards;

/// <summary>The steps of a wizard window.</summary>
public enum PlanWizardStep
{
    /// <summary>What is read and what the operator chooses.</summary>
    Details,

    /// <summary>The change plan: preview, execution, results and undo.</summary>
    Preview,
}

/// <summary>What <em>Next</em> planned: the plan, its title and the notes of the preview.</summary>
internal sealed record WizardPlan(ChangePlan Plan, string Title, IReadOnlyList<string> Notes)
{
    /// <summary>When set, <em>Execute</em> asks the operator to type this text first (a large or risky plan).</summary>
    public string? ConfirmationText { get; init; }

    /// <summary>The message of the typed confirmation (names the domain).</summary>
    public string? ConfirmationMessage { get; init; }

    /// <summary><see cref="ChangePlanPreviewRequest.OfferUndo"/>.</summary>
    public bool OfferUndo { get; init; } = true;

    /// <summary><see cref="ChangePlanPreviewRequest.BeforeExecute"/>.</summary>
    public Func<Task<bool>>? BeforeExecute { get; init; }

    /// <summary>The typed confirmation of the undo plan (<see cref="ChangePlanPreviewRequest.UndoConfirmation"/>).</summary>
    public Func<ChangePlan, PlanConfirmation?>? UndoConfirmation { get; init; }

    public override string ToString() => $"Wizard plan ({Plan.Objects.Count} objects, {Notes.Count} notes)";
}

/// <summary>
/// The common part of the guided operations (docs/dev/p3-wizards.md 9): reading the window's data, <em>Next</em> that
/// builds a change plan and shows it in a <see cref="ChangePlanPreviewViewModel"/> (rule 5: preview, execution, results and
/// undo), <em>Back</em> and closing.
/// </summary>
/// <remarks>
/// <para><b>One status line</b> (<see cref="Status"/>): reading (with Stop), checking the changes (with Stop), why something
/// could not be read or changed, at rest the summary. While the plan is shown the line is the preview's
/// (<see cref="PageStatusHolder.Front"/>), so closing during the execution asks like every window.</para>
/// <para>A read that was stopped or failed leaves no data: nothing is planned from half of it.</para>
/// <para>Names, addresses and DNs stay in memory with the window (rule 1); only message keys and counts reach the log.</para>
/// </remarks>
public abstract partial class PlanWizardViewModel : WindowViewModelBase, IHasPageStatus
{
    private readonly BatchEngines _engines;
    private readonly CancellationTokenSource _lifetime = new();

    // The objects whose written values are not the original ones again, by their DN after the last change (empty: nothing to
    // lose by going back).
    private readonly HashSet<string> _changed = new(StringComparer.OrdinalIgnoreCase);
    private bool _changedDirectory;
    private bool _initialized;
    private ReadProblem _readProblem;
    private Exception? _readError;

    private protected PlanWizardViewModel(DialogServices services, BatchEngines engines)
        : base(services)
    {
        _engines = engines ?? throw new ArgumentNullException(nameof(engines));
        Status = new PageStatusHolder(Localizer, services.Dispatcher, services.Lists.StatusLog);
    }

    private enum ReadProblem
    {
        None,
        Stopped,
        Failed,
    }

    /// <summary>What the window says in its one status line.</summary>
    public PageStatusHolder Status { get; }

    /// <summary>The planner, the preview's engines.</summary>
    private protected BatchEngines Engines => _engines;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetailsStep), nameof(IsPreviewStep), nameof(CanEdit))]
    public partial PlanWizardStep Step { get; private set; }

    public bool IsDetailsStep => Step == PlanWizardStep.Details;

    public bool IsPreviewStep => Step == PlanWizardStep.Preview;

    /// <summary>The data of the window is being read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    public partial bool IsLoading { get; private protected set; }

    /// <summary><em>Next</em> is checking the changes.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    public partial bool IsBusy { get; private set; }

    /// <summary>What was read is complete enough to choose from.</summary>
    public abstract bool IsReady { get; }

    /// <summary>The fields of the Details step can be changed.</summary>
    public bool CanEdit => IsReady && !IsBusy && !IsOccupied && !IsSessionEnded && Session is not null && Step == PlanWizardStep.Details;

    /// <summary>What is missing or wrong in the fields; cleared when they change.</summary>
    [ObservableProperty]
    public partial string? Error { get; private protected set; }

    /// <summary>The change plan of the last <em>Next</em>, or null on the Details step.</summary>
    [ObservableProperty]
    public partial ChangePlanPreviewViewModel? Preview { get; private set; }

    /// <summary>Something was written to the directory (the dialog's caller refreshes what it shows).</summary>
    public bool ChangedDirectory => _changedDirectory || Preview?.ChangedDirectory == true;

    /// <summary>The resource key of the text of the read.</summary>
    private protected abstract string ReadingKey { get; }

    /// <summary>Why nothing can be done with what was read (the state that lasts), or null.</summary>
    private protected virtual PageStatus? UnusableStatus => null;

    /// <summary>Reads what the window shows. Never throws; a stopped or failed read can be run again from the status line.</summary>
    public override Task InitializeAsync()
    {
        if (_initialized || Session is not { } session)
        {
            UpdateLasting();
            return Task.CompletedTask;
        }

        _initialized = true;
        return Task.WhenAll(ReadContextAsync(session), ReadAsync());
    }

    /// <summary><em>Read again</em>: the data from scratch.</summary>
    [RelayCommand(CanExecute = nameof(CanRead))]
    private async Task ReadAgainAsync()
    {
        if (await PrepareReadAsync().ConfigureAwait(true))
        {
            await ReadAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Before <em>Read again</em>: false = nothing is read (the derived window said why in <see cref="Error"/>).</summary>
    private protected virtual Task<bool> PrepareReadAsync() => Task.FromResult(true);

    private bool CanRead() =>
        !IsLoading && !IsBusy && !IsOccupied && !IsSessionEnded && Session is not null && Step == PlanWizardStep.Details;

    /// <summary>
    /// The derived window runs an operation of its own that nothing may start beside; it calls <see cref="NotifyCommands"/>
    /// when that changes.
    /// </summary>
    private protected virtual bool IsOccupied => false;

    /// <summary>Checks the changes and shows the plan. What is missing or wrong is said in <see cref="Error"/> or the status line.</summary>
    [RelayCommand(CanExecute = nameof(CanNext))]
    private async Task NextAsync()
    {
        var session = Session;
        if (session is null || !CanNext())
        {
            return;
        }

        if (InputProblem() is { } problem)
        {
            Error = problem;
            return;
        }

        Error = null;
        IsBusy = true;
        try
        {
            await CheckAsync(session).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var code = ResultCode.Of(ex);
            Status.Show(PageStatus.Error(
                PageStatusText.Failure(Localizer[L.Wizards.CheckFailed], Errors.Translate(ex), null, code),
                new PageStatusLog(L.Wizards.CheckFailed).WithCode(code)));
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanNext() => CanEdit && !IsLoading && HasSomethingToPlan;

    /// <summary>The choices are enough for a plan.</summary>
    private protected abstract bool HasSomethingToPlan { get; }

    private protected virtual string? InputProblem() => null;

    /// <summary>
    /// Builds the plan of the choices. Null: nothing to show, and <paramref name="checking"/> was completed with the reason.
    /// Cancellation and errors are thrown: the base says them.
    /// </summary>
    private protected abstract Task<WizardPlan?> BuildPlanAsync(IDirectorySession session, OperationScope checking, CancellationToken cancellationToken);

    /// <summary>
    /// Reads the data of the window. After each await it returns when <see cref="IsStale"/> and throws when cancelled, so that
    /// a stopped read leaves nothing. Cancellation and errors are thrown: the base says them.
    /// </summary>
    private protected abstract Task LoadAsync(IDirectorySession session, OperationScope reading, CancellationToken cancellationToken);

    /// <summary>Drops what was read (before a read, after a stopped or failed one, and when the window closes).</summary>
    private protected abstract void ResetData();

    /// <summary>What is read beside the data (the forest). Never throws.</summary>
    private protected virtual Task ReadContextAsync(IDirectorySession session) => Task.CompletedTask;

    /// <summary>Closes what the window holds open (the global catalog), when the session ends or the window closes.</summary>
    private protected virtual void Release()
    {
    }

    /// <summary>The commands of the derived window changed their state.</summary>
    private protected virtual void NotifyDerivedCommands()
    {
    }

    /// <summary>The texts of the derived window follow the language.</summary>
    private protected virtual void RefreshTexts()
    {
    }

    /// <summary>The window's session ended or it closed: what runs is to stop.</summary>
    private protected CancellationToken Lifetime => _lifetime.Token;

    /// <summary>The operation the answer of a read or check belongs to is over (rule 4: never another session's).</summary>
    private protected bool IsStale(IDirectorySession session, OperationScope scope) =>
        IsDisposed || scope.IsEnded || !ReferenceEquals(Session, session);

    private protected void NotifyCommands()
    {
        OnPropertyChanged(nameof(CanEdit));
        ReadAgainCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
        BackCommand.NotifyCanExecuteChanged();
        NotifyDerivedCommands();
    }

    partial void OnIsLoadingChanged(bool value) => NotifyCommands();

    partial void OnIsBusyChanged(bool value) => NotifyCommands();

    partial void OnStepChanged(PlanWizardStep value) => NotifyCommands();

    protected override void OnSessionEnded()
    {
        _lifetime.Cancel();

        // A read or a check that still runs says nothing any more; the line says for good that the session ended.
        Status.Operation?.Dispose();
        Release();
        UpdateLasting();
        NotifyCommands();
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        Error = null;
        RefreshTexts();
        UpdateLasting();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _lifetime.Cancel();
            Status.Operation?.Dispose();
            Status.Front = null;
            ClosePreview();
            Release();

            // The directory data lives only as long as the window.
            ResetData();
        }

        base.Dispose(disposing);
    }

    // ---- Reading ---------------------------------------------------------------------------------------------

    private async Task ReadAsync()
    {
        var session = Session;
        if (session is null || IsLoading || IsSessionEnded || IsDisposed)
        {
            return;
        }

        ResetData();
        _readProblem = ReadProblem.None;
        _readError = null;
        UpdateLasting();

        using var reading = Status.Begin(Localizer[ReadingKey], new PageStatusLog(ReadingKey));
        var token = reading.Token;
        IsLoading = true;
        try
        {
            await LoadAsync(session, reading, token).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || IsSessionEnded))
        {
            // Stopped by the operator: nothing is kept. Closed or the session ended: nothing to say (also for the error a
            // closed connection raises while a search runs).
            if (!IsSessionEnded && !IsDisposed && reading.IsCancelling)
            {
                ResetData();
                _readProblem = ReadProblem.Stopped;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ResetData();
            _readProblem = ReadProblem.Failed;
            _readError = ex;
        }
        finally
        {
            IsLoading = false;
            UpdateLasting();
        }
    }

    /// <summary>
    /// The state of the window that lasts: its session ended, there is none, or nothing can be done with what was read. None
    /// while the plan is shown: the line is the preview's then, which says itself that its session ended.
    /// </summary>
    private protected void UpdateLasting() => Status.SetLasting(Preview is not null
        ? null
        : SessionEndedStatus
            ?? (Session is null ? PageStatus.Error(NoSessionMessage, new PageStatusLog(L.Errors.NotConnected), canClose: false) : null)
            ?? UnusableStatus
            ?? ReadProblemStatus());

    private PageStatus? ReadProblemStatus()
    {
        var again = new PageStatusAction(Localizer[L.Wizards.ReadAgain], ReadAgainCommand);
        if (_readProblem == ReadProblem.Stopped)
        {
            return PageStatus.Attention(
                Localizer[L.Wizards.ReadStopped], new PageStatusLog(L.Wizards.ReadStopped), again, canClose: false);
        }

        if (_readProblem == ReadProblem.Failed && _readError is { } error)
        {
            var code = ResultCode.Of(error);
            return PageStatus.Error(
                PageStatusText.Failure(Localizer[L.Wizards.ReadFailed], Errors.Translate(error), Localizer[L.Feedback.RetryNext], code),
                new PageStatusLog(L.Wizards.ReadFailed).WithCode(code),
                again,
                canClose: false);
        }

        return null;
    }

    // ---- Next, the preview, Back and closing -----------------------------------------------------------------

    private async Task CheckAsync(IDirectorySession session)
    {
        using var checking = Status.Begin(Localizer[L.Wizards.Checking], new PageStatusLog(L.Wizards.Checking));
        var token = checking.Token;
        WizardPlan? built;
        try
        {
            built = await BuildPlanAsync(session, checking, token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (checking.IsCancelling)
            {
                CheckStopped(checking);
            }

            return;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var code = ResultCode.Of(ex);
            checking.CompleteError(
                PageStatusText.Failure(Localizer[L.Wizards.CheckFailed], Errors.Translate(ex), null, code),
                new PageStatusLog(L.Wizards.CheckFailed).WithCode(code));
            return;
        }

        // Only the session the check was made in gets the plan (rule 4), never one that took its place meanwhile.
        if (IsStale(session, checking))
        {
            return;
        }

        if (checking.IsCancelling)
        {
            // Stop came while the check finished all the same: nothing is planned.
            CheckStopped(checking);
            return;
        }

        if (built is null)
        {
            return;
        }

        if (!HasSomethingToShow(built.Plan))
        {
            checking.CompleteAttention(Localizer[L.Wizards.NothingToChange], new PageStatusLog(L.Wizards.NothingToChange));
            return;
        }

        checking.Dispose();
        ShowPreview(built);
    }

    private void CheckStopped(OperationScope checking) =>
        checking.CompleteAttention(Localizer[L.Wizards.CheckStopped], new PageStatusLog(L.Wizards.CheckStopped));

    /// <summary>
    /// A change, or a warning or error (a skipped object says why in the preview); "the value is already set" alone is
    /// nothing to show.
    /// </summary>
    private static bool HasSomethingToShow(ChangePlan plan) => plan.Objects.Any(o =>
        !o.IsNoOp || o.Issues.Concat(o.Changes.SelectMany(c => c.Issues)).Any(i => i.Severity != IssueSeverity.Info));

    private void ShowPreview(WizardPlan built)
    {
        ClosePreview();
        var notes = built.Notes.ToList();
        if (built.Plan.ErrorCount > 0)
        {
            notes.Add(Localizer.Format(L.Wizards.ErrorsNote, built.Plan.ErrorCount));
        }

        // Execute is pressed with the mouse or after Tab: Enter was just used to check the changes.
        var preview = new ChangePlanPreviewViewModel(Services, _engines, new ChangePlanPreviewRequest(built.Plan, built.Title)
        {
            Notes = notes,
            ExecuteByEnter = false,
            ConfirmationText = built.ConfirmationText,
            ConfirmationMessage = built.ConfirmationMessage,
            OfferUndo = built.OfferUndo,
            BeforeExecute = built.BeforeExecute,
            UndoConfirmation = built.UndoConfirmation,
        });
        preview.PropertyChanged += OnPreviewPropertyChanged;
        preview.CloseRequested += OnPreviewCloseRequested;
        Preview = preview;
        Step = PlanWizardStep.Preview;
        UpdateLasting();

        // The line is the preview's: its execution is what the close question looks at.
        Status.Front = preview.Status;
    }

    private void ClosePreview()
    {
        if (Preview is not { } preview)
        {
            return;
        }

        _changedDirectory |= preview.ChangedDirectory;
        preview.PropertyChanged -= OnPreviewPropertyChanged;
        preview.CloseRequested -= OnPreviewCloseRequested;
        Preview = null;
        preview.Dispose();
    }

    private void OnPreviewPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not ChangePlanPreviewViewModel preview || !ReferenceEquals(preview, Preview))
        {
            return;
        }

        if (e.PropertyName == nameof(ChangePlanPreviewViewModel.Result) && preview.Result is { } result)
        {
            RecordOutcome(preview, result);
        }

        if (e.PropertyName is nameof(ChangePlanPreviewViewModel.Result) or nameof(ChangePlanPreviewViewModel.Step))
        {
            BackCommand.NotifyCanExecuteChanged();
        }
    }

    // What is still different from before this window: an execution adds the objects it wrote, an undo that put all of an
    // object back takes it out. A renamed object is known by its new DN, which is what its undo names.
    private void RecordOutcome(ChangePlanPreviewViewModel preview, BatchResult result)
    {
        foreach (var obj in result.Objects.Where(o => o.Changes.Any(c => c.Succeeded)))
        {
            _changedDirectory = true;
            var wasChanged = _changed.Remove(obj.Plan.DistinguishedName);
            if (preview.IsRollbackPreview && wasChanged && obj.Status == ObjectResultStatus.Succeeded)
            {
                continue;
            }

            _changed.Add(obj.FinalDn);
        }
    }

    // The preview's own Close.
    private void OnPreviewCloseRequested(object? sender, bool? e) => _ = CloseAfterAskingAsync();

    /// <summary>Back to the fields: not while the plan runs, nor while something it wrote is not undone.</summary>
    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back()
    {
        ClosePreview();
        Status.Front = null;
        Step = PlanWizardStep.Details;
        UpdateLasting();
    }

    private bool CanGoBack() => Preview is { IsExecutingStep: false } && _changed.Count == 0 && !IsSessionEnded;

    /// <summary>Cancel (also Esc): the same close as the title bar's.</summary>
    [RelayCommand]
    private Task CancelAsync() => CloseAfterAskingAsync();

    // The dialog result says whether something was written. It is read after the close question: that waits for a run that
    // is still writing.
    private async Task CloseAfterAskingAsync()
    {
        if (!IsDisposed && await CanCloseAsync().ConfigureAwait(true) && !IsDisposed)
        {
            RequestClose(ChangedDirectory);
        }
    }
}
