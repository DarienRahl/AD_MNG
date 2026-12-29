using System.ComponentModel;
using AdMng.Core.Batch;
using AdMng.Core.GroupSync;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.GroupSync;

// Next, the preview, Back and closing (docs/dev/p3-group-sync.md 9 and 11). Every write goes through the change plan preview
// (rule 5).
public sealed partial class GroupSyncViewModel
{
    private bool _changedDirectory;

    /// <summary>The change plan of the last <em>Next</em> (preview, execution, results, undo), or null.</summary>
    [ObservableProperty]
    public partial ChangePlanPreviewViewModel? Preview { get; private set; }

    /// <summary>Something was written to the directory (the dialog's caller refreshes what it shows).</summary>
    public bool ChangedDirectory => _changedDirectory || Preview?.ChangedDirectory == true;

    /// <summary>
    /// Plans the difference: the adds and, when <see cref="RemoveMissing"/> is chosen, the removals. The preview asks for the
    /// group's name for a privileged group, the removal of every member of the chosen types, or more changes than the
    /// confirmation threshold.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanPlan))]
    private async Task NextAsync()
    {
        if (!CanPlan() || Session is not { } session || _comparison is not { } comparison)
        {
            return;
        }

        var removeMissing = RemoveMissing;
        var acknowledged = AcknowledgeGaps;
        var version = _version;
        var title = Localizer.Format(L.GroupSync.PlanTitle, comparison.Target.Name);
        var total = comparison.Add.Count + (removeMissing ? comparison.Remove.Count : 0);
        using var checking = Status.Begin(Localizer[L.GroupSync.Checking], new PageStatusLog(L.GroupSync.Checking));
        var token = checking.Token;
        IsPlanning = true;
        ChangePlan plan;
        try
        {
            var options = new PlanningOptions { MaxDegreeOfParallelism = Services.Settings.Current.BatchMaxParallelism };
            var progress = Services.Dispatcher.CreateProgress<int>(done => checking.Report(
                Localizer.Format(L.GroupSync.CheckingProgress, PageStatusText.Progress(Localizer, done, total)),
                PageProgress.Of(done, total),
                new PageStatusLog(L.GroupSync.CheckingProgress, done, total)));
            plan = await Task.Run(
                () => GroupSyncPlanBuilder.BuildAsync(
                    session, _engines.Planner, comparison, removeMissing, acknowledged, options, title, progress, token),
                token).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || IsSessionEnded))
        {
            if (!IsSessionEnded && !IsDisposed && checking.IsCancelling)
            {
                checking.CompleteAttention(Localizer[L.GroupSync.CheckStopped], new PageStatusLog(L.GroupSync.CheckStopped));
            }

            return;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var code = ResultCode.Of(ex);
            checking.CompleteError(
                PageStatusText.Failure(Localizer[L.GroupSync.CheckFailed], Errors.Translate(ex), null, code),
                new PageStatusLog(L.GroupSync.CheckFailed).WithCode(code));
            return;
        }
        finally
        {
            IsPlanning = false;
        }

        // Only the session the check was made in gets the plan (rule 4).
        if (checking.IsEnded || IsDisposed || !ReferenceEquals(Session, session))
        {
            return;
        }

        // And only for the comparison it was made from: a choice that changed meanwhile has dropped it.
        if (version != _version)
        {
            checking.CompleteAttention(Localizer[L.GroupSync.ChangedWhileChecking], new PageStatusLog(L.GroupSync.ChangedWhileChecking));
            return;
        }

        if (!HasSomethingToShow(plan))
        {
            checking.CompleteAttention(Localizer[L.GroupSync.NothingToChange], new PageStatusLog(L.GroupSync.NothingToChange));
            return;
        }

        checking.Dispose();
        ShowPreview(plan, title, comparison, removeMissing);
    }

    private bool CanPlan() => CanEdit
        && IsComparisonStep
        && _comparison is { } comparison
        && (comparison.Add.Count > 0 || (RemoveMissing && comparison.Remove.Count > 0))
        && (!NeedsAcknowledgement || AcknowledgeGaps);

    /// <summary>A change, or a warning or error; "the value is already set" alone is nothing to show.</summary>
    private static bool HasSomethingToShow(ChangePlan plan) => plan.Objects.Any(o =>
        !o.IsNoOp || o.Issues.Concat(o.Changes.SelectMany(c => c.Issues)).Any(i => i.Severity != IssueSeverity.Info));

    private void ShowPreview(ChangePlan plan, string title, GroupSyncComparison comparison, bool removeMissing)
    {
        ClosePreview();
        var steps = plan.Objects.Where(o => !o.HasErrors && !o.IsNoOp).SelectMany(o => o.Changes).ToList();
        var added = steps.Count(c => c.Action == ChangeAction.AddMember);
        var removed = steps.Count(c => c.Action == ChangeAction.RemoveMember);
        var name = comparison.Target.Name;
        var confirm = comparison.Target.Privilege.Level == GroupSyncPrivilegeLevel.Privileged
            || (removeMissing && comparison.RemovesAllOfChosenTypes)
            || plan.ExecutableCount > Services.Settings.Current.ConfirmationThreshold;

        var notes = new List<string>();
        if (PrivilegeWarning is { } warning)
        {
            notes.Add(warning);
        }

        if (!removeMissing && comparison.Remove.Count > 0)
        {
            notes.Add(Localizer.Format(L.GroupSync.NoteRemovalsOff, comparison.Remove.Count));
        }
        else if (removeMissing && comparison.Gaps.Any)
        {
            notes.Add(Localizer.Format(L.GroupSync.NoteGaps, comparison.Gaps.Unresolved, comparison.Gaps.LeftOut));
        }

        // Execute is pressed with the mouse or after Tab: Enter was just used to check the changes.
        var preview = new ChangePlanPreviewViewModel(Services, _engines, new ChangePlanPreviewRequest(plan, title)
        {
            Notes = notes,
            ExecuteByEnter = false,
            ConfirmationText = confirm ? name : null,
            ConfirmationMessage = confirm
                ? Localizer.Format(L.GroupSync.Confirm, name, added, removed, ConfirmationDomain)
                : null,
        });
        preview.PropertyChanged += OnPreviewPropertyChanged;
        preview.CloseRequested += OnPreviewCloseRequested;
        Preview = preview;
        Step = GroupSyncStep.Preview;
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
        Status.Front = null;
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
            _changedDirectory |= result.Objects.Any(o => o.Changes.Any(c => c.Succeeded));

            // After an execution the comparison is old: going on needs a new one.
            DropComparison();
        }

        if (e.PropertyName is nameof(ChangePlanPreviewViewModel.Result) or nameof(ChangePlanPreviewViewModel.Step))
        {
            BackCommand.NotifyCanExecuteChanged();
        }
    }

    // The preview's own Close.
    private void OnPreviewCloseRequested(object? sender, bool? e) => _ = CloseAfterAskingAsync();

    /// <summary>
    /// From the plan back to the comparison (to the Setup step after an execution), from the comparison back to the Setup step.
    /// Not while the plan runs.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back()
    {
        if (!CanGoBack())
        {
            return;
        }

        if (IsPreviewStep)
        {
            ClosePreview();
            Step = _comparison is null ? GroupSyncStep.Setup : GroupSyncStep.Comparison;
        }
        else
        {
            Step = GroupSyncStep.Setup;
        }
    }

    private bool CanGoBack() => !IsSessionEnded && Step switch
    {
        GroupSyncStep.Comparison => !IsBusy,
        GroupSyncStep.Preview => Preview is { IsExecutingStep: false },
        _ => false,
    };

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
