using System.Collections.Frozen;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.GroupPolicy.Management;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Errors;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Changes;

/// <summary>What <see cref="ChangePlanPreviewViewModel"/> shows.</summary>
/// <param name="Plan">A ready plan (GPO operations: sequential, with semantic PowerShell).</param>
/// <param name="Title">Localized title of the change (activity center, audit, PowerShell history).</param>
public sealed record ChangePlanPreviewRequest(ChangePlan Plan, string Title)
{
    /// <summary>Localized notes shown above the rows (e.g. "changes are made on DC X, the PDC emulator is Y").</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    /// <summary>When set, Execute asks the operator to type this text first (destructive operations: deleting a GPO).</summary>
    public string? ConfirmationText { get; init; }

    /// <summary>The message of the typed confirmation (names the domain).</summary>
    public string? ConfirmationMessage { get; init; }

    /// <summary>
    /// The typed confirmation of the undo plan shown by <i>Undo</i> (given that plan; null: none). <see cref="ConfirmationText"/>
    /// is asked for the plan given here only: an undo that deletes something (undoing an added DNS record) asks through this.
    /// </summary>
    public Func<ChangePlan, PlanConfirmation?>? UndoConfirmation { get; init; }

    /// <summary>
    /// Enter presses Execute (the dialog's default button). False for a preview that a command can open while the operator is
    /// typing (the pending plan of the PowerShell window): then Execute is pressed with the mouse or after Tab.
    /// </summary>
    public bool ExecuteByEnter { get; init; } = true;

    /// <summary>
    /// The objects (<see cref="ObjectPlan.ObjectGuid"/>) whose new password the plan generates (the pending plan of the
    /// PowerShell window, docs/dev/r2b-powershell-create.md 5): after the execution the window hands those passwords out,
    /// and closing before they were shown, copied or exported asks first. A password the operator typed is never listed.
    /// Empty for every other plan.
    /// </summary>
    public IReadOnlySet<Guid> GeneratedPasswordObjects { get; init; } = FrozenSet<Guid>.Empty;

    /// <summary>
    /// "Zmiany ustawień" (K6, docs/dev/k-computers-and-gpo.md 20.3): what an editor's save changes, in the operator's
    /// language (setting, before, after), shown above the rows. Empty for every other plan.
    /// </summary>
    public IReadOnlyList<GroupPolicySettingChange> SettingChanges { get; init; } = [];

    /// <summary>
    /// False when the change cannot be undone by the program (deleting quarantined accounts): no <i>Undo</i> is offered
    /// after the execution. The AD Recycle Bin is then the only way back.
    /// </summary>
    public bool OfferUndo { get; init; } = true;

    /// <summary>
    /// Asked after the typed confirmation of the plan given here and before it runs: false = nothing runs. It can ask the
    /// operator again and read the directory once more; the preview then checks that it is still open and on its preview
    /// step (and that <see cref="ChangePlanPreviewViewModel.Invalidate"/> was not called). Not asked for an undo plan. It
    /// must not throw.
    /// </summary>
    public Func<Task<bool>>? BeforeExecute { get; init; }

    /// <summary>
    /// The names of object types in the entries of permission steps (the delegation review read them from the directory);
    /// null: the ones <see cref="Computers.AceText"/> knows.
    /// </summary>
    public Func<Guid, Computers.AceObjectTypeUse, string?>? ObjectTypeName { get; init; }
}

/// <summary>A typed confirmation before a plan runs.</summary>
/// <param name="Text">What the operator has to type (directory data: never logged).</param>
/// <param name="Message">The localized question.</param>
public sealed record PlanConfirmation(string Text, string Message)
{
    /// <summary>No directory data.</summary>
    public override string ToString() => nameof(PlanConfirmation);
}

/// <summary>One setting an editor's save changes ("Zmiany ustawień" of the change plan preview).</summary>
/// <param name="Setting">The setting as the editor names it ("Debugowanie programów", "Konfiguruj aktualizacje automatyczne").</param>
/// <param name="Before">The value as read ("Nie zdefiniowano", "Wyłączone"; null: none).</param>
/// <param name="After">The value saved (null: none).</param>
/// <param name="Group">Where it is ("Konfiguracja komputera / Składniki systemu Windows", "Prawa użytkownika"; null: none).</param>
public sealed record GroupPolicySettingChange(string Setting, string? Before, string? After, string? Group);

/// <summary>Step of the preview window.</summary>
public enum PlanPreviewStep
{
    Preview,
    Executing,
    Results,
}

/// <summary>
/// The change plan preview window (design note docs/dev/k-computers-and-gpo.md 3.3): every GPO operation opens it - no
/// threshold-based direct execution. Rows of the batch editor's preview (SYSVOL rows with the path and sizes, the version
/// row "komputer 3 → 4"), "Pokaż różnice" for a selected file row (settings of the shared parsers with secrets masked, text
/// lines, or "binary"), the PowerShell tab, Execute (typed confirmation when requested) as a background activity in the
/// window's own session, then the results with Undo (the rollback plan is shown here again, executed the same way).
/// Contents of files stay in memory with the plan (rule 1).
/// </summary>
/// <remarks>
/// <b>One status line</b> (<see cref="Status"/>; track V, stage V2b, design note docs/dev/v-interface-renewal.md "V2b-1 as
/// built"): at rest the summary of the plan shown (<see cref="Summary"/>); the execution as the operation of the window
/// (<see cref="ExecutionStatus"/>: progress, Stop cancels the activity, the result names the domain and offers Undo
/// where something was made); that the session of the window ended. How the plan is executed is unchanged (CLAUDE.md
/// rule 5).
/// </remarks>
public sealed partial class ChangePlanPreviewViewModel : WindowViewModelBase, IHasPageStatus
{
    private readonly BatchEngines _engines;
    private readonly ChangePlanPreviewRequest _request;
    private readonly SerialCancellation _diff = new();

    // The AD Recycle Bin of the session is off: every plan that deletes says so (docs/dev/p3-inactive-delete.md 6).
    private readonly bool _recycleBinOff;
    private ChangePlan _plan;
    private bool _executedAny;
    private bool _outdated;

    public ChangePlanPreviewViewModel(DialogServices services, BatchEngines engines, ChangePlanPreviewRequest request)
        : base(services)
    {
        _engines = engines ?? throw new ArgumentNullException(nameof(engines));
        _request = request ?? throw new ArgumentNullException(nameof(request));
        _plan = request.Plan ?? throw new ArgumentException("The request has no plan.", nameof(request));
        Status = new PageStatusHolder(Localizer, services.Dispatcher, services.Lists.StatusLog);
        _recycleBinOff = RecycleBinWarning.Applies(Session?.Info);
        SettingChanges = request.SettingChanges;
        Rebuild();
    }

    public override string WindowTitle => Localizer.Format(L.PlanPreview.Title, _request.Title);

    /// <summary>What the window says in its one status line (see the remarks of the class).</summary>
    public PageStatusHolder Status { get; }

    /// <summary>Title of the change.</summary>
    public string ChangeTitle => IsRollbackPreview ? _plan.Title : _request.Title;

    /// <summary>The plan shown (after Undo: the rollback plan).</summary>
    public ChangePlan Plan => _plan;

    /// <summary>
    /// The notes of the request; when the plan shown deletes (an undo plan too) and the AD Recycle Bin is off, the warning
    /// of that comes first.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotes))]
    public partial IReadOnlyList<string> Notes { get; private set; } = [];

    public bool HasNotes => Notes.Count > 0;

    /// <summary>Execute is the window's default button (<see cref="ChangePlanPreviewRequest.ExecuteByEnter"/>).</summary>
    public bool IsExecuteDefault => _request.ExecuteByEnter;

    /// <summary>"Zmiany ustawień": what the editor's save changes, in its language (K6).</summary>
    public IReadOnlyList<GroupPolicySettingChange> SettingChanges { get; }

    /// <summary>The summary is shown: the editor gave one and the plan shown is the save (not its undo).</summary>
    public bool HasSettingChanges => SettingChanges.Count > 0 && !IsRollbackPreview;

    /// <summary>"Zmiany ustawień (3)".</summary>
    public string SettingChangesTitle => Localizer.Format(L.GroupPolicyEditing.SettingChanges, SettingChanges.Count.ToString(Localizer.Culture));

    /// <summary>A short summary is open at first; a long one starts collapsed so the plan's rows stay in view.</summary>
    public bool AreSettingChangesExpanded => SettingChanges.Count <= MaxExpandedSettingChanges;

    /// <summary>The longest summary shown expanded.</summary>
    public const int MaxExpandedSettingChanges = 8;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPreviewStep), nameof(IsExecutingStep), nameof(IsResultsStep), nameof(IsExecuteStep), nameof(IsRollbackNoteShown))]
    [NotifyCanExecuteChangedFor(nameof(ExecuteCommand), nameof(UndoCommand))]
    public partial PlanPreviewStep Step { get; private set; }

    public bool IsPreviewStep => Step == PlanPreviewStep.Preview;

    public bool IsExecutingStep => Step == PlanPreviewStep.Executing;

    public bool IsResultsStep => Step == PlanPreviewStep.Results;

    /// <summary>
    /// The Execute button is shown: in the preview and while its execution runs - then it is the Cancel of that
    /// execution (one action button; "cancel where you started").
    /// </summary>
    public bool IsExecuteStep => Step is PlanPreviewStep.Preview or PlanPreviewStep.Executing;

    /// <summary>The rows of the plan (one per attribute, file, version or folder step).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PreviewRowViewModel> Rows { get; private set; } = [];

    [ObservableProperty]
    public partial PreviewRowViewModel? SelectedRow { get; set; }

    /// <summary>"3 objects, 9 steps on dc01.contoso.test." - the summary of the status line.</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    /// <summary>The equivalent PowerShell (semantic cmdlets; SYSVOL steps without one as comments, never file content).</summary>
    [ObservableProperty]
    public partial string PowerShellScript { get; private set; } = string.Empty;

    /// <summary>Header of the differences of the selected file row (or the hint to select one).</summary>
    [ObservableProperty]
    public partial string DiffHeader { get; private set; } = string.Empty;

    /// <summary>The lines of the differences of the selected file row (settings in the operator's language, K6).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PreviewDiffLineViewModel> DiffLines { get; private set; } = [];

    /// <summary>The undo plan is shown (Execute reverts the change).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChangeTitle), nameof(HasSettingChanges), nameof(IsRollbackNoteShown))]
    public partial bool IsRollbackPreview { get; private set; }

    /// <summary>
    /// The note "The undo plan is shown. Execute it to revert the change." belongs to the plan while it waits to be
    /// executed - not to its results.
    /// </summary>
    public bool IsRollbackNoteShown => IsRollbackPreview && IsPreviewStep;

    /// <summary>The last execution's result.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UndoCommand))]
    public partial BatchResult? Result { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<ResultRowViewModel> ResultRows { get; private set; } = [];

    /// <summary>The activity of the running execution (progress, cancel).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CancelExecutionCommand))]
    public partial ActivityViewModel? CurrentActivity { get; private set; }

    /// <summary>Something was written to the directory or SYSVOL (the caller refreshes what it shows).</summary>
    public bool ChangedDirectory => _executedAny;

    /// <summary>
    /// The objectGUIDs of the objects whose changes all succeeded when the plan given to this window was executed - not when its
    /// undo was: what a caller that keeps a plan (the pending plan of the PowerShell window) takes out of it. Empty until it ran,
    /// and when it failed as a whole. It holds no value.
    /// </summary>
    public IReadOnlySet<Guid> AppliedObjects { get; private set; } = new HashSet<Guid>();

    /// <summary>
    /// The ids of the objects whose <c>Create</c> step succeeded when the given plan was executed, also when a later step of
    /// theirs failed: such an object exists, so a caller that keeps a plan takes it out. Empty until it ran.
    /// </summary>
    public IReadOnlySet<Guid> CreatedObjects { get; private set; } = new HashSet<Guid>();

    /// <summary>
    /// The localized text of a failed step: SYSVOL failures say whether the file changes were reverted or the GPO was left
    /// inconsistent; others go through <see cref="ErrorTranslator.TranslateFailure"/>.
    /// </summary>
    public static string TranslateFailure(ILocalizer localizer, ErrorTranslator errors, DirectoryErrorKind? kind, string? message)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(errors);
        if (string.Equals(message, BatchExecutor.FolderChangedMessage, StringComparison.Ordinal))
        {
            return localizer[L.PlanPreview.FolderChanged];
        }

        if (string.Equals(message, BatchExecutor.SysvolUnavailableMessage, StringComparison.Ordinal))
        {
            return localizer.Format(L.PlanPreview.SysvolUnavailable, localizer.ErrorKindName(kind ?? DirectoryErrorKind.Unknown));
        }

        var known = kind is null or DirectoryErrorKind.Unknown ? localizer.ErrorKindName(DirectoryErrorKind.Unknown) : errors.TranslateFailure(kind, message);
        if (message?.StartsWith(GpoTransaction.InconsistentMessage, StringComparison.Ordinal) == true)
        {
            return localizer.Format(L.PlanPreview.Inconsistent, known);
        }

        if (message?.StartsWith(GpoTransaction.RevertedMessage, StringComparison.Ordinal) == true)
        {
            return localizer.Format(L.PlanPreview.Reverted, known);
        }

        return errors.TranslateFailure(kind, message);
    }

    [RelayCommand(CanExecute = nameof(CanExecute))]
    private async Task ExecuteAsync()
    {
        var plan = _plan;
        if (plan.ExecutableCount == 0)
        {
            Services.Notifications.Show(NotificationSeverity.Info, Localizer.Format(L.Changes.NothingToDo, ChangeTitle));
            return;
        }

        var confirmation = IsRollbackPreview
            ? _request.UndoConfirmation?.Invoke(plan)
            : _request.ConfirmationText is { Length: > 0 } expected ? new PlanConfirmation(expected, _request.ConfirmationMessage ?? ChangeTitle) : null;
        if (confirmation is not null && _recycleBinOff && RecycleBinWarning.Deletes(plan))
        {
            confirmation = confirmation with { Message = RecycleBinWarning.Before(Localizer, Session?.Info, confirmation.Message) };
        }

        if (confirmation is not null
            && !await Services.Dialogs.ConfirmTypedAsync(ChangeTitle, confirmation.Message, confirmation.Text).ConfigureAwait(true))
        {
            return;
        }

        // The caller's last check. It may take long and ask again: the window can be closed or gone back from meanwhile.
        if (!IsRollbackPreview && _request.BeforeExecute is { } before)
        {
            if (!await before().ConfigureAwait(true) || IsDisposed || _outdated || Step != PlanPreviewStep.Preview
                || !ReferenceEquals(_plan, plan))
            {
                return;
            }
        }

        // Executing is the operation of the window: the status line says how far the activity is, Stop - in the line
        // or on the Execute button - cancels it, and the end is the result, with the domain (design note 4.5).
        // The window this one was opened from acts on its result the moment it closes (a GPO editor reloads or marks itself
        // saved, the GPO views refresh): closing it during the execution cannot let the execution go on without it (D-A).
        using var execution = ExecutionStatus.Begin(Status, Localizer, ChangeTitle, ConfirmationDomain, plan.Objects.Count);

        // Generated passwords exist only in this window: that is the reason it stays, where it has some to hand out.
        execution.StaysWithWindow(
            !IsRollbackPreview && _request.GeneratedPasswordObjects.Count > 0 ? L.CloseWork.NoBackgroundPasswords : L.CloseWork.NoBackgroundCaller);
        Step = PlanPreviewStep.Executing;
        BatchResult result;
        try
        {
            // Only in the session the plan was made in (its DC: CLAUDE.md rule 4) - never with a newer session's identity.
            result = await Services.Coordinator.ExecutePlanAsync(
                plan,
                ChangeTitle,
                RequireSession(),
                activity =>
                {
                    CurrentActivity = activity;
                    execution.Follow(activity);
                }).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!execution.LeftWindow)
            {
                Step = PlanPreviewStep.Preview;
                execution.Fail(Errors.Translate(ex), ResultCode.Of(ex));
            }

            return;
        }
        finally
        {
            CurrentActivity = null;
        }

        _executedAny |= result.Objects.Any(o => o.Changes.Any(c => c.Succeeded));
        if (!IsRollbackPreview)
        {
            // Also when the window is gone by now: what was applied is applied.
            AppliedObjects = result.Objects
                .Where(o => o.Status == ObjectResultStatus.Succeeded)
                .Select(o => o.Plan.ObjectGuid)
                .OfType<Guid>()
                .ToHashSet();
            CreatedObjects = result.Objects
                .Where(o => o.Changes.Any(c => c.Succeeded && c.Change.Action == ChangeAction.Create))
                .Select(o => o.Plan.ObjectGuid)
                .OfType<Guid>()
                .ToHashSet();
        }

        if (execution.LeftWindow)
        {
            // Closed by force (its owner closed): the connection says how it ended.
            return;
        }

        // A window that is gone has forgotten its passwords and does not take them again.
        if (!IsRollbackPreview && !IsDisposed)
        {
            HandOutPasswords(result);
        }

        ShowResults(result);

        // What can be done about what was not made: the reasons are in the results, and Undo reverts what was made.
        var next = result.FailedCount > 0 ? Localizer[L.ChangeStatus.ReasonsNext] : null;
        PageStatusAction? undo = null;
        if (CanUndo())
        {
            next = next is null ? Localizer[L.PlanPreviewStatus.UndoNext] : $"{next} {Localizer[L.PlanPreviewStatus.UndoNext]}";
            undo = new PageStatusAction(Localizer[L.PlanPreview.Undo], UndoCommand);
        }

        execution.Complete(result, next, undo);
    }

    private bool CanExecute() => Step == PlanPreviewStep.Preview && !IsSessionEnded && !_outdated && _plan.ExecutableCount > 0;

    /// <summary>
    /// What the plan was made from changed (a check of <see cref="ChangePlanPreviewRequest.BeforeExecute"/> found it):
    /// Execute is off, the operator goes back and makes the plan again.
    /// </summary>
    internal void Invalidate()
    {
        _outdated = true;
        ExecuteCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanCancelExecution))]
    private void CancelExecution()
    {
        if (CurrentActivity is { } activity && activity.CancelCommand.CanExecute(null))
        {
            activity.CancelCommand.Execute(null);
        }
    }

    private bool CanCancelExecution() => CurrentActivity is { IsRunning: true };

    /// <summary>Shows the rollback plan of the last result in the preview (Execute reverts the change).</summary>
    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        if (Result is not { } result)
        {
            return;
        }

        var rollback = _engines.Rollback.CreateRollbackPlan(result);
        if (rollback.ExecutableCount == 0)
        {
            Services.Notifications.Show(NotificationSeverity.Info, Localizer[L.PlanPreview.NothingToUndo]);
            return;
        }

        // The line said how the execution ended; from here on it is about the undo plan (that it is the undo plan is the
        // note above the tabs, IsRollbackNoteShown).
        Status.Clear();
        _plan = rollback;
        IsRollbackPreview = true;
        Result = null;
        ResultRows = [];
        Rebuild();
        Step = PlanPreviewStep.Preview;
        ExecuteCommand.NotifyCanExecuteChanged();
    }

    private bool CanUndo() => _request.OfferUndo && Step == PlanPreviewStep.Results && !IsSessionEnded
        && Result is { } result && result.Objects.Any(o => o.Changes.Any(c => c.Succeeded));

    [RelayCommand]
    private void CopyPowerShell() =>
        ClipboardCopy.Text(Services.Clipboard, Services.Notifications, PowerShellScript, Localizer[L.Batch.PowerShellCopied]);

    /// <summary>
    /// Close (also Esc): the same close as the title bar's - during the execution the close question (Stop and close, Don't
    /// close). The caller reads <see cref="ChangedDirectory"/> when the window closed.
    /// </summary>
    [RelayCommand]
    private Task CloseAsync() => CloseByOperatorAsync(_executedAny);

    protected override void OnSessionEnded()
    {
        // The line says for good that the session of this window ended; a running execution still says how it ended.
        Status.SetLasting(SessionEndedStatus);
        ExecuteCommand.NotifyCanExecuteChanged();
        UndoCommand.NotifyCanExecuteChanged();
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        Status.SetLasting(SessionEndedStatus);
        OnPropertyChanged(nameof(SettingChangesTitle));
        RefreshPasswords();
        Rebuild();
        if (Result is { } result)
        {
            ShowResults(result);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _diff.Cancel();

            // An execution is not cancelled by that: it keeps running as a background activity.
            Status.Operation?.Dispose();

            // Generated passwords live only as long as the window.
            ForgetPasswords();
        }

        base.Dispose(disposing);
    }

    partial void OnSelectedRowChanged(PreviewRowViewModel? value) => UpdateDiffAsync(value).Forget();

    partial void OnSummaryChanged(string value) => Status.SetIdle(value);

    private void Rebuild()
    {
        Notes = _recycleBinOff && RecycleBinWarning.Deletes(_plan) ? [RecycleBinWarning.Text(Localizer), .. _request.Notes] : _request.Notes;
        var session = Session;
        var builder = new PreviewBuilder(Localizer, Errors, Services.Sessions.Formatter, session?.Schema ?? OpenedSessionSchema ?? Core.Schema.SchemaCatalog.Empty, Services.Time)
        {
            ObjectTypeName = _request.ObjectTypeName,
        };
        Rows = [.. builder.Build(_plan).SelectMany(o => o.Rows)];
        var steps = _plan.Objects.Sum(o => o.Changes.Count);
        Summary = Localizer.Format(L.PlanPreview.Summary, _plan.Objects.Count, steps, _plan.Server ?? session?.Info.Server ?? string.Empty);
        PowerShellScript = _engines.PowerShell.Export(_plan, _plan.Server ?? session?.Info.Server, session?.Schema ?? OpenedSessionSchema);
        SelectedRow = Rows.FirstOrDefault(r => r.Sysvol is not null);
        if (SelectedRow is null)
        {
            DiffHeader = Localizer[L.PlanPreview.DiffNone];
            DiffLines = [];
        }
    }

    private void ShowResults(BatchResult result)
    {
        Result = result;
        var session = Session;
        var builder = new PreviewBuilder(Localizer, Errors, Services.Sessions.Formatter, session?.Schema ?? OpenedSessionSchema ?? Core.Schema.SchemaCatalog.Empty, Services.Time)
        {
            ObjectTypeName = _request.ObjectTypeName,
        };
        ResultRows = [.. result.Objects.Select(o =>
        {
            var row = builder.BuildResult(o);
            var failed = o.Changes.FirstOrDefault(c => !c.Succeeded);
            // A CA step keeps the row's message (what the CA or the issuance did), not the directory's text of its error kind.
            return failed is null || failed.CertificateAuthority is not null || failed.Change.CertificateAuthority is not null
                ? row
                : new ResultRowViewModel(o, row.StatusText, TranslateFailure(Localizer, Errors, failed.ErrorKind, failed.ErrorMessage));
        })];

        // How it ended, in numbers, is the line's (ExecutionStatus): the window does not say it a second time.
        Step = PlanPreviewStep.Results;
        UndoCommand.NotifyCanExecuteChanged();
    }

    private async Task UpdateDiffAsync(PreviewRowViewModel? row)
    {
        var token = _diff.Next();
        if (row?.Sysvol is not { RelativePath: { } path } sysvol)
        {
            DiffHeader = Localizer[L.PlanPreview.DiffNone];
            DiffLines = [];
            return;
        }

        var newContent = row.Object.Plan.Changes.FirstOrDefault(c => ReferenceEquals(c.Sysvol, sysvol))?.Action == ChangeAction.DeleteGpoFile ? null : sysvol.NewContent;
        GpoFileDiffResult diff;
        try
        {
            diff = await Task.Run(() => GpoFileDiff.Compare(path, sysvol.OldContent, newContent), token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (token.IsCancellationRequested)
        {
            return;
        }

        var header = diff.Kind switch
        {
            GpoFileDiffKind.Binary => Localizer.Format(L.PlanPreview.DiffBinary, Size(sysvol.OldContent), Size(newContent)),
            GpoFileDiffKind.Settings => Localizer.Format(L.PlanPreview.DiffSettings, diff.Added, diff.Removed),
            _ => Localizer.Format(L.PlanPreview.DiffText, diff.Added, diff.Removed),
        };
        IReadOnlyList<PreviewDiffLineViewModel> lines;
        try
        {
            lines = await DiffLinesAsync(diff.Lines, Localizer, Session, token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (token.IsCancellationRequested)
        {
            return;
        }

        DiffHeader = diff.Truncated ? header + " " + Localizer[L.PlanPreview.DiffTruncated] : header;
        DiffLines = lines;
    }

    private string Size(byte[]? content) => content is null
        ? Localizer[L.PlanPreview.Absent]
        : Localizer.Format(L.PlanPreview.Bytes, content.Length.ToString("N0", Localizer.Culture));
}
