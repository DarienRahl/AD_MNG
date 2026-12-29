using System.ComponentModel;
using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.MailAddresses;
using AdMng.Core.Sheets;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Sheets;

// Next, the preview, Back and closing (docs/dev/p3-sheet-editor.md 6, 7). Every write goes through the change plan preview
// (rule 5).
public sealed partial class SheetEditorViewModel
{
    // What the preview's executions wrote and did not undo, so closing does not ask about it: the object and the attribute
    // with the written value. A reload makes it the value read and forgets it.
    private readonly Dictionary<(Guid Object, string Attribute), string?> _written = [];

    // An execution ran since the last reload: Back reads the sheet again first.
    private bool _executed;
    private bool _changedDirectory;

    /// <summary>The change plan of the last <em>Next</em> (preview, execution, results, undo), or null on the sheet.</summary>
    [ObservableProperty]
    public partial ChangePlanPreviewViewModel? Preview { get; private set; }

    /// <summary>Something was written to the directory (the dialog's caller refreshes what it shows).</summary>
    public bool ChangedDirectory => _changedDirectory || Preview?.ChangedDirectory == true;

    /// <summary>Plans the changed cells and shows the preview. Off while nothing changed or a conflict is left.</summary>
    [RelayCommand(CanExecute = nameof(CanPlan))]
    private async Task NextAsync()
    {
        var session = Session;
        if (session is null || Document is not { } document || !CanPlan() || Counts.ChangedCells == 0)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await PlanAsync(session, document).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var code = ResultCode.Of(ex);
            Status.Show(PageStatus.Error(
                PageStatusText.Failure(Localizer[L.Sheet.CheckFailed], Errors.Translate(ex), null, code),
                new PageStatusLog(L.Sheet.CheckFailed).WithCode(code)));
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanPlan() => CanEdit && Counts.ConflictCells == 0 && (Counts.ChangedCells > 0 || IsCellBeingEdited);

    private async Task PlanAsync(IDirectorySession session, SheetDocument document)
    {
        using var checking = Status.Begin(Localizer[L.Sheet.Checking], new PageStatusLog(L.Sheet.Checking));
        var token = checking.Token;
        var title = Localizer.Format(L.Sheet.PlanTitle, document.Counts().ChangedObjects);
        var request = document.ToPlanRequest(title);
        var options = new PlanningOptions { MaxDegreeOfParallelism = Services.Settings.Current.BatchMaxParallelism };
        var total = request.Objects.Count;
        var progress = Services.Dispatcher.CreateProgress<int>(done => Report(checking, L.Sheet.CheckingProgress, done, total));
        ChangePlan plan;
        try
        {
            var checkedOptions = await _addressChecks.ApplyAsync(
                options,
                session,
                MailAddressRules.NeedsChecks(request.Objects.SelectMany(o => o.Cells).Select(c => c.Attribute)),
                token).ConfigureAwait(true);
            plan = await Task.Run(() => _engines.Sheet.PlanAsync(session, request, checkedOptions, progress, token), token).ConfigureAwait(true);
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
                PageStatusText.Failure(Localizer[L.Sheet.CheckFailed], Errors.Translate(ex), null, code),
                new PageStatusLog(L.Sheet.CheckFailed).WithCode(code));
            return;
        }

        // Only the session the check was made in gets the plan (rule 4), never one that took its place meanwhile.
        if (checking.IsEnded || IsDisposed || !ReferenceEquals(Session, session))
        {
            return;
        }

        if (checking.IsCancelling)
        {
            // Stop came while the check finished all the same: nothing is planned.
            CheckStopped(checking);
            return;
        }

        if (!HasSomethingToShow(plan))
        {
            checking.CompleteAttention(Localizer[L.Sheet.NothingToChange], new PageStatusLog(L.Sheet.NothingToChange), ReadAgainAction());
            return;
        }

        checking.Dispose();
        ShowPreview(plan, title);
    }

    private void CheckStopped(OperationScope checking) =>
        checking.CompleteAttention(Localizer[L.Sheet.CheckStopped], new PageStatusLog(L.Sheet.CheckStopped));

    /// <summary>A change, or a warning or error; "the value is already set" alone is nothing to show.</summary>
    private static bool HasSomethingToShow(ChangePlan plan) => plan.Objects.Any(o =>
        !o.IsNoOp || Issues(o).Any(i => i.Severity != IssueSeverity.Info));

    private static IEnumerable<ValidationIssue> Issues(ObjectPlan plan) => plan.Issues.Concat(plan.Changes.SelectMany(c => c.Issues));

    private void ShowPreview(ChangePlan plan, string title)
    {
        ClosePreview();
        var notes = new List<string>();
        if (plan.ErrorCount > 0)
        {
            notes.Add(Localizer.Format(L.Sheet.ErrorsNote, plan.ErrorCount));
        }

        if (plan.Objects.Any(o => Issues(o).Any(i => i.Code == IssueCodes.Changed)))
        {
            notes.Add(Localizer[L.Sheet.ChangedNote]);
        }

        if (plan.Objects.Any(o => !o.HasErrors && o.Changes.SelectMany(c => c.Attributes)
                .Any(a => string.Equals(a.Attribute, Attr.Mail, StringComparison.OrdinalIgnoreCase))))
        {
            notes.Add(Localizer[L.Sheet.MailNote]);
        }

        // Execute is pressed with the mouse or after Tab: Enter was just used to edit cells.
        var request = new ChangePlanPreviewRequest(plan, title) { Notes = notes, ExecuteByEnter = false };
        if (ChangePlanRisk.NeedsTypedConfirmation(plan, Services.Settings.Current.ConfirmationThreshold))
        {
            var executable = plan.ExecutableCount;
            var expected = executable.ToString(CultureInfo.InvariantCulture);
            request = request with
            {
                ConfirmationText = expected,
                ConfirmationMessage = Localizer.Format(L.Batch.ConfirmExecute, executable, title, expected, ConfirmationDomain),
            };
        }

        var preview = new ChangePlanPreviewViewModel(Services, _engines, request);
        preview.PropertyChanged += OnPreviewPropertyChanged;
        preview.CloseRequested += OnPreviewCloseRequested;
        Preview = preview;
        Step = SheetStep.Preview;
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

    // An execution adds what it wrote; an undo takes out what it put back (and the undo of an undo adds it again). The plan
    // rows are the sheet's rows, which do not change while the preview is shown.
    private void RecordOutcome(ChangePlanPreviewViewModel preview, BatchResult result)
    {
        _executed = true;
        if (Document is not { } document)
        {
            return;
        }

        foreach (var obj in result.Objects)
        {
            if (obj.Plan.SourceRow is not { } row || row < 1 || row > document.RowCount)
            {
                continue;
            }

            var id = document.Object(row - 1).ObjectGuid;
            foreach (var attribute in obj.Changes.Where(c => c.Succeeded).SelectMany(c => c.Change.Attributes))
            {
                _changedDirectory = true;
                var key = (id, attribute.Attribute);
                if (!preview.IsRollbackPreview || !_written.Remove(key))
                {
                    _written[key] = attribute.ResultValues is [var value] ? value : null;
                }
            }
        }
    }

    // The preview's own Close.
    private void OnPreviewCloseRequested(object? sender, bool? e) => _ = CloseAfterAskingAsync();

    /// <summary>
    /// Back to the sheet: not while the plan runs. After an execution or an undo the sheet is read again first - written
    /// cells become clean, failed ones stay changed.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private async Task BackAsync()
    {
        if (!CanGoBack())
        {
            return;
        }

        var reload = _executed;
        ClosePreview();
        Status.Front = null;
        Step = SheetStep.Sheet;
        Status.Clear();
        UpdateCounts();
        UpdateLasting();
        if (reload)
        {
            await ReadAgainAsync().ConfigureAwait(true);
        }
    }

    private bool CanGoBack() => Preview is { IsExecutingStep: false } && !IsSessionEnded;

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

    /// <summary>Changes of the sheet that were not written are asked about.</summary>
    protected override async Task<bool> CanCloseCoreAsync()
    {
        var lost = UnwrittenCells();
        return lost == 0 || await Services.Dialogs.ConfirmAsync(
            WindowTitle, Localizer.Format(L.Sheet.CloseQuestion, lost), destructive: true).ConfigureAwait(true);
    }

    private int UnwrittenCells()
    {
        if (Document is not { } document)
        {
            return 0;
        }

        var count = 0;
        for (var row = 0; row < document.RowCount; row++)
        {
            var id = document.Object(row).ObjectGuid;
            for (var column = 0; column < document.ColumnCount; column++)
            {
                var at = new SheetCellRef(row, column);
                if (document.State(at).HasFlag(SheetCellState.Changed)
                    && !(_written.TryGetValue((id, document.Columns[column]), out var written)
                        && string.Equals(written, document.Value(at), StringComparison.Ordinal)))
                {
                    count++;
                }
            }
        }

        return count;
    }
}
