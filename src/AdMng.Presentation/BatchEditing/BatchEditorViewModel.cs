using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Core.Templates;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.BulkCreate;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Permissions;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.BatchEditing;

/// <summary>Wizard step of the batch editor.</summary>
public enum BatchEditorStep
{
    /// <summary>Operations (objects mode) or file and column mapping (CSV mode).</summary>
    Edit,

    /// <summary>The plan as a diff: before → after per attribute, findings, include check boxes.</summary>
    Preview,

    /// <summary>The plan runs as a background activity (progress, cancel).</summary>
    Executing,

    /// <summary>Per-object outcome, export, retry failed, undo.</summary>
    Results,
}

/// <summary>Where the batch editor's objects come from.</summary>
public enum BatchSourceMode
{
    /// <summary>Selected objects (DNs) with operations.</summary>
    Objects,

    /// <summary>Rows of a CSV file mapped to attributes.</summary>
    Csv,

    /// <summary>
    /// The bulk creation wizard <em>Zakładanie wielu kont</em> (<see cref="BatchEditorRequest.Create"/>,
    /// docs/dev/phase3-bulk-create.md 2.6): pasted or loaded rows create new objects in one container.
    /// </summary>
    Create,

    /// <summary>
    /// <em>Assign cards…</em> (<see cref="BatchEditorRequest.Cards"/>, docs/dev/phase3-card-assignment.md D2): the first step is
    /// the card walk (<see cref="Cards.CardAssignmentViewModel"/>), and each scanned card is one value of one person.
    /// </summary>
    Cards,
}

/// <summary>
/// Batch editor (Ctrl+Shift+B) and CSV import: 1. operations (or CSV mapping), 2. preview of the plan with filters and
/// per-object include check boxes, export of the preview and the equivalent PowerShell, 3. execution as a background
/// activity with progress and cancel (typed confirmation for large or risky batches), 4. results with export (passwords
/// only after a warning), retry of failed objects and undo (rollback plan → back to the preview).
/// </summary>
/// <remarks>
/// Opened with <see cref="BatchEditorRequest"/>: an empty <see cref="BatchEditorRequest.TargetDns"/> starts the CSV
/// import mode, <see cref="BatchEditorRequest.Create"/> the create mode (the bulk creation wizard,
/// <see cref="BulkCreateViewModel"/>), <see cref="BatchEditorRequest.Cards"/> the Cards mode (<em>Assign cards…</em>, the card
/// walk <see cref="CardAssignmentViewModel"/>, docs/dev/phase3-card-assignment.md D2). With <see cref="BatchEditorRequest.OpenPreview"/>
/// the pre-filled operations are planned right after <see cref="InitializeAsync"/>.
/// <para><b>One status line</b> (<see cref="Status"/>; track V, stage V2b, design note docs/dev/v-interface-renewal.md
/// "V2b-1 as built"): the window says there what it is doing and how it ended - checking (planning) the changes with
/// the part done and Stop, executing them (<see cref="ExecutionStatus"/>: the progress of the activity, Stop cancels
/// it, the result names the domain), that the session of the window ended - and, at rest, the summary of the step
/// shown (<see cref="PreviewSummary"/>, <see cref="ResultSummary"/>). The source of the first step says its own
/// (<see cref="SourceStatus"/>: reading the selected objects, or the CSV file, or - in create mode - what the pages of the
/// bulk creation wizard say) and is the page in front of the line while that step is shown, so reading the objects and
/// checking the changes never replace one another. How a plan
/// is made, checked and executed is unchanged (CLAUDE.md rule 5).</para>
/// </remarks>
public sealed partial class BatchEditorViewModel : WindowViewModelBase, IHasPageStatus
{
    private readonly BatchEngines _engines;
    private readonly BatchEditorRequest _request;
    private readonly OperationEditorContext _editorContext;
    private readonly SerialCancellation _planning = new();
    private readonly List<PreviewObjectViewModel> _previewObjects = [];
    private readonly List<PreviewRowViewModel> _previewRows = [];
    private readonly List<ResultRowViewModel> _resultRows = [];
    private readonly HashSet<string> _sampleAttributes = new(StringComparer.OrdinalIgnoreCase);

    // Objects mode: what the list of selected objects says (reading their names and types) - a part of the first
    // step with a status of its own, in front of the window's line while that step is shown.
    private readonly PageStatusHolder? _targetsStatus;

    // The window executes a plan (the operation of the status line then belongs to that execution).
    private bool _executing;

    // Steps of the current operations that already succeeded, per object (DnKey of its current DN; see StepKeys): a
    // retry runs only the failed and not executed steps - never a second password reset, which would invalidate the
    // password already handed out. Accumulated over retries, cleared when new operations are previewed.
    private readonly Dictionary<string, HashSet<string>> _succeededSteps = new(StringComparer.Ordinal);

    private DirectoryObject? _sampleTarget;
    private ChangePlan? _plan;
    private PlanSource _planSource;
    private IReadOnlyList<BatchOperation> _plannedOperations = [];

    // Operations of the request that have no editor (ADUC's permission options, docs/dev/p5-acl.md): part of every plan.
    private readonly List<BatchOperation> _presetOperations = [];

    // While SetAllIncluded sets the boxes, the entries and counts wait for the last one.
    private bool _settingIncluded;
    private bool _passwordsExported;

    // Cards mode (D14): the rows (CardPersonRowViewModel.Number = ObjectPlan.SourceRow) whose card an execution of this window
    // wrote and no undo took back, and those of the plan being executed (neither written nor lost while it runs). Back after an
    // execution drops the scans of the written rows and the walk reads the values again.
    private readonly HashSet<int> _cardsWritten = [];
    private readonly HashSet<int> _cardsInFlight = [];
    private bool _cardsExecuted;

    // Cards mode (D14): the rows whose last card plan was a no-op - the person already holds the card in the directory - with
    // the attribute and the value that plan checked. Nothing is lost by closing while the row still has that card for that
    // attribute.
    private readonly Dictionary<int, (string Attribute, string Value)> _cardsHeld = [];

    // Whether Result came from operations that generate passwords. Captured when the results are shown: the planned
    // operations change with Undo, Back + Preview or Retry while Result still holds the generated passwords.
    private bool _resultHasGeneratedPasswords;

    /// <param name="services">The dialog services of the connection window.</param>
    /// <param name="engines">The Core engines.</param>
    /// <param name="request">Targets and operations, a CSV import (no targets) or the bulk creation wizard (<see cref="BatchEditorRequest.Create"/>).</param>
    /// <param name="connector">
    /// The connector of the wizard's read-only global-catalog session in a multi-domain forest (docs/dev/phase3-bulk-create.md
    /// 2.2); null = uniqueness checked in the domain only there.
    /// </param>
    /// <param name="cards">The tones of the card walk (Cards mode, D2); null = none.</param>
    public BatchEditorViewModel(
        DialogServices services, BatchEngines engines, BatchEditorRequest request, IDirectoryConnector? connector = null, CardServices? cards = null)
        : base(services)
    {
        _engines = engines ?? throw new ArgumentNullException(nameof(engines));
        _request = request ?? throw new ArgumentNullException(nameof(request));
        _editorContext = new OperationEditorContext(services, engines.Templates, RenderSampleAsync, () => Session);
        Status = new PageStatusHolder(Localizer, services.Dispatcher, services.Lists.StatusLog);
        Mode = request.Create is not null ? BatchSourceMode.Create
            : request.Cards is not null ? BatchSourceMode.Cards
            : request.TargetDns.Count == 0 ? BatchSourceMode.Csv
            : BatchSourceMode.Objects;
        OperationTypes = [.. Enum.GetValues<OperationType>().Select(t => new OperationTypeOption(
            t, Localizer[DisplayNames.OperationTypeKey(t)], Localizer.Format(DisplayNames.OperationDescriptionKey(t))))];
        PreviewFilters = [.. Enum.GetValues<PreviewFilter>().Select(f => new Option<PreviewFilter>(f, Localizer[DisplayNames.PreviewFilterKey(f)]))];
        ResultFilters = [.. Enum.GetValues<ResultFilter>().Select(f => new Option<ResultFilter>(f, Localizer[DisplayNames.ResultFilterKey(f)]))];
        if (Mode == BatchSourceMode.Create)
        {
            BulkCreate = new BulkCreateViewModel(services, engines, request.Create!, () => Session, connector);
            BulkCreate.Changed += OnBulkCreateChanged;
        }
        else if (Mode == BatchSourceMode.Cards)
        {
            // The walk reads and plans through the window's session only (rule 4): null once it ended.
            Cards = new CardAssignmentViewModel(services, request.Cards!, cards, () => Session);
            Cards.Changed += OnCardsChanged;
        }
        else if (Mode == BatchSourceMode.Csv)
        {
            CsvImport = new CsvImportViewModel(services, engines, () => Session);
            CsvImport.Changed += OnCsvImportChanged;
        }
        else
        {
            _targetsStatus = new PageStatusHolder(Localizer, services.Dispatcher, services.Lists.StatusLog);
            _targetsStatus.SetIdle(PageStatusText.Objects(Localizer, TargetCount));
            Targets.ReplaceAll(request.TargetDns.Select(dn => DirectoryItem.Unresolved(dn, Localizer)));
        }

        UpdateFront();
        Operations.CollectionChanged += OnOperationsChanged;

        // The wizard and the walk plan their own changes: request.Operations are ignored in create and Cards mode.
        foreach (var operation in Mode is BatchSourceMode.Create or BatchSourceMode.Cards ? [] : request.Operations)
        {
            if (operation is SetPermissionOptionOperation)
            {
                _presetOperations.Add(operation);
            }
            else
            {
                Operations.Add(OperationEditorViewModel.From(operation, _editorContext));
            }
        }
    }

    private enum PlanSource
    {
        Operations,
        Csv,
        Rollback,

        /// <summary>A create or retry plan of the bulk creation wizard (create mode; the undo is <see cref="Rollback"/>).</summary>
        Create,

        /// <summary>The cards of the walk, or the failed ones again (Cards mode; the undo is <see cref="Rollback"/>).</summary>
        Cards,
    }

    /// <summary>"Batch edit – 120 objects" / "Import from CSV" / "Assign cards – 12 people".</summary>
    public override string WindowTitle => Mode == BatchSourceMode.Create ? BulkCreate!.Title
        : Mode == BatchSourceMode.Cards ? Cards!.WindowTitle
        : Mode == BatchSourceMode.Csv ? Localizer[L.Batch.CsvWindowTitle]
        : Localizer.Format(L.Batch.WindowTitle, TargetCount);

    /// <summary>Title of the change (activity center, audit, notifications).</summary>
    public string ChangeTitle => !string.IsNullOrWhiteSpace(_request.Title) ? _request.Title
        : Mode == BatchSourceMode.Create ? BulkCreate!.ChangeTitle
        : Mode == BatchSourceMode.Cards ? Cards!.ChangeTitle
        : Mode == BatchSourceMode.Csv ? Localizer.Format(L.Batch.CsvChangeTitle, CsvImport?.FileName ?? string.Empty)
        : Localizer.Format(L.Batch.DefaultChangeTitle, TargetCount);

    public BatchSourceMode Mode { get; }

    /// <summary>
    /// What the window says in its one status line (see the remarks of the class): its own operations and results or,
    /// in the first step, what <see cref="SourceStatus"/> says.
    /// </summary>
    public PageStatusHolder Status { get; }

    /// <summary>
    /// What the source of the first step says - the list of selected objects (reading their names and types), the
    /// CSV import (reading the file) or the bulk creation wizard (the page of its step that is shown). It is the page in
    /// front of <see cref="Status"/> while the first step is shown.
    /// </summary>
    public PageStatusHolder? SourceStatus => _targetsStatus ?? CsvImport?.Status ?? BulkCreate?.Status ?? Cards?.Status;

    public bool IsCsvMode => Mode == BatchSourceMode.Csv;

    /// <summary>Selected objects with operations (the operations panel).</summary>
    public bool IsObjectsMode => Mode == BatchSourceMode.Objects;

    /// <summary>The bulk creation wizard (docs/dev/phase3-bulk-create.md 2.6).</summary>
    public bool IsCreateMode => Mode == BatchSourceMode.Create;

    /// <summary><em>Assign cards…</em>: the card walk is the first step (docs/dev/phase3-card-assignment.md D2).</summary>
    public bool IsCardsMode => Mode == BatchSourceMode.Cards;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditStep), nameof(IsPreviewStep), nameof(IsExecutingStep), nameof(IsResultsStep), nameof(IsExecuteStep))]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand), nameof(ExecuteCommand), nameof(BackToEditCommand), nameof(ExportPreviewCommand),
        nameof(CopyPowerShellCommand), nameof(ExportResultsCommand), nameof(RetryFailedCommand), nameof(UndoCommand))]
    public partial BatchEditorStep Step { get; private set; }

    public bool IsEditStep => Step == BatchEditorStep.Edit;

    public bool IsPreviewStep => Step == BatchEditorStep.Preview;

    public bool IsExecutingStep => Step == BatchEditorStep.Executing;

    public bool IsResultsStep => Step == BatchEditorStep.Results;

    /// <summary>
    /// The Execute button is shown: in the preview and while its execution runs - then it is the Cancel of that
    /// execution (one action button; "cancel where you started").
    /// </summary>
    public bool IsExecuteStep => Step is BatchEditorStep.Preview or BatchEditorStep.Executing;

    // ---- Targets ------------------------------------------------------------------------------------------

    /// <summary>Target objects (names and types resolved by <see cref="InitializeAsync"/>).</summary>
    public BulkObservableCollection<DirectoryItem> Targets { get; } = [];

    public int TargetCount => _request.TargetDns.Count;

    /// <summary>"Użytkownik: 10, Grupa: 2".</summary>
    [ObservableProperty]
    public partial string TargetSummary { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReloadTargetsCommand))]
    public partial bool IsLoadingTargets { get; private set; }

    // ---- Operations ---------------------------------------------------------------------------------------

    public ObservableCollection<OperationEditorViewModel> Operations { get; } = [];

    /// <summary>
    /// What the window was opened with and has no editor, one line each ("Protect object from accidental deletion:
    /// turn on"): it is part of every preview, besides <see cref="Operations"/>. Empty for every other request.
    /// </summary>
    public IReadOnlyList<string> PresetOperationTexts =>
    [
        .. _presetOperations.OfType<SetPermissionOptionOperation>().Select(o => Localizer.Format(
            L.PermissionOptions.PresetOperation,
            PermissionText.Option(Localizer, o.Option),
            PermissionText.Choice(Localizer, o.Enabled ? PermissionChoice.On : PermissionChoice.Off))),
    ];

    /// <summary>Entries of the "Add operation" menu.</summary>
    public IReadOnlyList<OperationTypeOption> OperationTypes { get; }

    /// <summary>Writable, non-binary attributes of the targets' classes (attribute autocomplete).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<AttributeOption> AttributeOptions { get; private set; } = [];

    /// <summary>Localized problem of the operation list as a whole (e.g. delete combined with other operations).</summary>
    [ObservableProperty]
    public partial string? OperationsError { get; private set; }

    /// <summary>The CSV import (CSV mode only).</summary>
    public CsvImportViewModel? CsvImport { get; }

    /// <summary>The bulk creation wizard (create mode only).</summary>
    public BulkCreateViewModel? BulkCreate { get; }

    /// <summary>The card walk (Cards mode only).</summary>
    public CardAssignmentViewModel? Cards { get; }

    /// <summary>The read of the first step's source that runs, or ran last (Cards mode: the walk's people, then its index).</summary>
    internal Task SourceRead { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Create mode: the created accounts of every execution of the window with their initial passwords (masked; B4,
    /// docs/dev/phase3-bulk-create.md 2.7). Empty in the other modes.
    /// </summary>
    public BulkObservableCollection<CreatedAccountViewModel> CreatedAccounts { get; } = [];

    /// <summary>
    /// Create mode: <em>Cofnięcie usunie obiekty (114) utworzone w tym oknie …</em> above the undo preview (B4); null otherwise.
    /// </summary>
    public string? UndoNote => IsCreateMode && IsRollbackPreview && BulkCreate?.UndoObjectCount is { } count
        ? Localizer.Format(L.BulkCreateCheck.UndoNote, count)
        : null;

    // ---- Planning / errors -------------------------------------------------------------------------------

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand), nameof(ExecuteCommand), nameof(RetryFailedCommand), nameof(UndoCommand), nameof(BackToEditCommand))]
    public partial bool IsBusy { get; private set; }

    /// <summary>Localized error of the last planning or execution attempt.</summary>
    [ObservableProperty]
    public partial string? Error { get; private set; }

    // ---- Preview ------------------------------------------------------------------------------------------

    /// <summary>Visible preview rows (filtered).</summary>
    public BulkObservableCollection<PreviewRowViewModel> PreviewRows { get; } = [];

    /// <summary>All objects of the preview (include check boxes).</summary>
    public IReadOnlyList<PreviewObjectViewModel> PreviewObjects => _previewObjects;

    public IReadOnlyList<Option<PreviewFilter>> PreviewFilters { get; }

    [ObservableProperty]
    public partial PreviewFilter PreviewFilter { get; set; }

    /// <summary>The preview shows an undo (rollback) plan.</summary>
    [ObservableProperty]
    public partial bool IsRollbackPreview { get; private set; }

    [ObservableProperty]
    public partial int ObjectCount { get; private set; }

    /// <summary>Objects that will change (included).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExecuteCommand))]
    public partial int ChangeCount { get; private set; }

    [ObservableProperty]
    public partial int WarningCount { get; private set; }

    [ObservableProperty]
    public partial int ErrorCount { get; private set; }

    [ObservableProperty]
    public partial int NoChangeCount { get; private set; }

    /// <summary>Objects excluded by the operator.</summary>
    [ObservableProperty]
    public partial int ExcludedCount { get; private set; }

    /// <summary>"120 objects: 100 will change, 15 without change, 5 with errors (2 warnings)".</summary>
    [ObservableProperty]
    public partial string PreviewSummary { get; private set; } = string.Empty;

    // ---- Execution and results ----------------------------------------------------------------------------

    /// <summary>The running (or last) execution: progress, current object, cancel.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CancelExecutionCommand))]
    public partial ActivityViewModel? CurrentActivity { get; private set; }

    [ObservableProperty]
    public partial BatchResult? Result { get; private set; }

    /// <summary>Visible result rows (filtered).</summary>
    public BulkObservableCollection<ResultRowViewModel> ResultRows { get; } = [];

    public IReadOnlyList<Option<ResultFilter>> ResultFilters { get; }

    [ObservableProperty]
    public partial ResultFilter ResultFilter { get; set; }

    /// <summary>"Succeeded: 118, failed: 2, skipped: 5".</summary>
    [ObservableProperty]
    public partial string ResultSummary { get; private set; } = string.Empty;

    public override async Task InitializeAsync()
    {
        try
        {
            if (Mode == BatchSourceMode.Objects)
            {
                await LoadTargetsAsync().ConfigureAwait(true);
            }
            else if (Mode == BatchSourceMode.Create)
            {
                await BulkCreate!.InitializeAsync().ConfigureAwait(true);
            }
            else if (Mode == BatchSourceMode.Cards)
            {
                await (SourceRead = Cards!.InitializeAsync()).ConfigureAwait(true);
            }

            foreach (var editor in Operations)
            {
                editor.RefreshSample();
            }

            if (_request.OpenPreview && HasOperations && CanPreview())
            {
                // Through the command, as the Preview button does: checking thousands of objects can be stopped.
                await PreviewCommand.ExecuteAsync(null).ConfigureAwait(true);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Error = Errors.Translate(ex);
            var code = ResultCode.Of(ex);
            Status.Show(PageStatus.Error(
                PageStatusText.Failure(Localizer[L.BatchStatus.OpenFailed], Error, null, code),
                new PageStatusLog(L.BatchStatus.OpenFailed).WithCode(code)));
        }
    }

    protected override async Task<bool> CanCloseCoreAsync()
    {
        // Generated passwords exist only in this window: closing without exporting them leaves the accounts with passwords
        // nobody knows. (An execution that generates them is still running only when the close question kept it in this
        // window and waited for its end: then its results - with the new passwords - are shown when this is asked.)
        if (HasUnsavedGeneratedPasswords
            && !await Services.Dialogs.ConfirmAsync(WindowTitle, Localizer[L.Batch.DiscardPasswords], destructive: true).ConfigureAwait(true))
        {
            return false;
        }

        // Cards mode (D14): the scanned cards that were not written exist only here. The export rescues them; while an execution
        // runs, the cards of its plan are not asked about (they are being written - neither written nor lost yet).
        if (IsCardsMode && CardsNotWritten() is { Count: > 0 } notWritten)
        {
            var answer = await Services.Dialogs.ConfirmWithAlternativeAsync(
                WindowTitle, CardWalkText.DiscardQuestion(Localizer, notWritten.Count), Localizer[L.Cards.ExportFirst], destructive: true).ConfigureAwait(true);
            if (answer == ConfirmAnswer.No || (answer == ConfirmAnswer.Alternative && !await ExportCardsAsync().ConfigureAwait(true)))
            {
                return false;
            }
        }

        // Planning is cancelled.
        _planning.Cancel();
        return true;
    }

    /// <summary>
    /// The results contain generated passwords that were not exported (closing or executing again asks first). Stays
    /// true while an undo plan or new operations are previewed: the results are only replaced by the next execution.
    /// </summary>
    public bool HasUnsavedGeneratedPasswords =>
        IsCreateMode
            ? !_passwordsExported && BulkCreate!.HasUnhandedPasswords
            : !_passwordsExported
        && _resultHasGeneratedPasswords
        && Result is { } result
        && result.Objects.Any(o => o.Changes.Any(c => c.Succeeded && c.Change.Action == ChangeAction.ResetPassword));

    [RelayCommand]
    private void AddOperation(OperationType type)
    {
        var editor = OperationEditorViewModel.Create(type, _editorContext);
        Operations.Add(editor);
        editor.RefreshSample();
    }

    [RelayCommand]
    private void RemoveOperation(OperationEditorViewModel? editor)
    {
        if (editor is not null)
        {
            Operations.Remove(editor);
        }
    }

    [RelayCommand]
    private void MoveOperationUp(OperationEditorViewModel? editor) => MoveOperation(editor, -1);

    [RelayCommand]
    private void MoveOperationDown(OperationEditorViewModel? editor) => MoveOperation(editor, 1);

    /// <summary>Plans the operations (or the CSV import) and shows the preview.</summary>
    [RelayCommand(CanExecute = nameof(CanPreview), IncludeCancelCommand = true)]
    private async Task PreviewAsync(CancellationToken cancellationToken)
    {
        if (Mode == BatchSourceMode.Create)
        {
            // The wizard's plan (docs/dev/phase3-bulk-create.md 2.7): computed again with the check's values frozen, the shared
            // password read last; its own reasons (wpisz hasło ponownie …) replace the generic error.
            var bulk = BulkCreate!;
            await RunPlanningAsync(
                (progress, token) => bulk.PlanAsync(progress, token), bulk.IncludedRowCount, PlanSource.Create, cancellationToken, PreviewCommand, () => bulk.LastPlanError)
                .ConfigureAwait(true);
            OnPropertyChanged(nameof(ChangeTitle));
            return;
        }

        if (Mode == BatchSourceMode.Csv)
        {
            var csv = CsvImport!;
            await RunPlanningAsync((progress, token) => csv.PlanAsync(progress, token), csv.RowCount, PlanSource.Csv, cancellationToken, PreviewCommand)
                .ConfigureAwait(true);
            return;
        }

        if (Mode == BatchSourceMode.Cards)
        {
            // The rows as they are now (D13): one assignment per card of the walk; the planner reads the values and the cards
            // already assigned again - its check is the final word (D12).
            var request = Cards!.BuildAssignmentRequest();
            await RunPlanningAsync((progress, token) => PlanCardsAsync(request, progress, token), request.Assignments.Count, PlanSource.Cards, cancellationToken, PreviewCommand)
                .ConfigureAwait(true);
            return;
        }

        var operations = Operations.Select(e => e.Build()).ToList();
        if (operations.Any(o => o is null) || ValidateOperations() is not null)
        {
            return;
        }

        IReadOnlyList<BatchOperation> built = [.. operations.OfType<BatchOperation>(), .. _presetOperations];
        await RunPlanningAsync(
            (progress, token) => PlanOperationsAsync(_request.TargetDns, built, new Dictionary<string, HashSet<string>>(), progress, token),
            TargetCount,
            PlanSource.Operations,
            cancellationToken,
            PreviewCommand).ConfigureAwait(true);
    }

    private bool CanPreview() =>
        Step == BatchEditorStep.Edit && !IsBusy && !IsSessionEnded
        && (Mode == BatchSourceMode.Create ? BulkCreate!.IsReadyToPlan
            : Mode == BatchSourceMode.Cards ? Cards!.CanPreview
            : Mode == BatchSourceMode.Csv
            ? CsvImport!.IsValid
            : TargetCount > 0 && HasOperations && Operations.All(o => o.IsValid) && OperationsError is null);

    private bool HasOperations => Operations.Count > 0 || _presetOperations.Count > 0;

    [RelayCommand(CanExecute = nameof(CanBackToEdit))]
    private void BackToEdit()
    {
        // A check that still runs (Retry failed, Undo of the wizard) ends without a message, and what the line said
        // about the step that is left - a result, a failure - goes with it.
        _planning.Cancel();
        Status.Clear();
        IsRollbackPreview = false;
        Step = BatchEditorStep.Edit;

        // Cards mode after an execution (D14): the walk drops the cards that were written and reads the values and the cards
        // already assigned again - the written ones are then Has a card. The newer read decides which cards the people hold
        // (Already holds), not the answer of an older plan. Not once the session ended: the rows stay as they are.
        if (Cards is { } walk && _cardsExecuted && !IsSessionEnded)
        {
            _cardsExecuted = false;
            walk.DropWrittenCards(_cardsWritten);
            _cardsWritten.Clear();
            _cardsHeld.Clear();
            SourceRead = walk.ReadAgainAsync();
            ExportCardListCommand.NotifyCanExecuteChanged();
        }
    }

    private bool CanBackToEdit() => Step is BatchEditorStep.Preview or BatchEditorStep.Results;

    /// <summary>Includes or excludes every object that would change.</summary>
    [RelayCommand]
    private void SetAllIncluded(bool included)
    {
        // The entries of the containers follow once, after every box is set, not after each one.
        _settingIncluded = true;
        try
        {
            foreach (var obj in _previewObjects.Where(o => o.CanToggle))
            {
                obj.IsIncluded = included;
            }
        }
        finally
        {
            _settingIncluded = false;
        }

        FollowEntries();
        UpdateCounts();
    }

    private void FollowEntries()
    {
        foreach (var entry in _previewObjects.Where(o => o.IsEntry))
        {
            entry.Follow();
        }
    }

    [RelayCommand(CanExecute = nameof(IsPreviewStep))]
    private async Task ExportPreviewAsync()
    {
        if (_plan is null)
        {
            return;
        }

        var plan = IncludedPlan(_plan);
        var schema = OpenedSessionSchema;
        await ExportAsync(
                Localizer[L.Batch.ExportPreview],
                "preview",
                (writer, delimiter) => _engines.Reports.Write(writer, plan, includePasswords: false, delimiter, schema))
            .ConfigureAwait(true);
    }

    [RelayCommand(CanExecute = nameof(IsPreviewStep))]
    private void CopyPowerShell()
    {
        if (_plan is null)
        {
            return;
        }

        var session = Session;
        var script = _engines.PowerShell.Export(IncludedPlan(_plan), session?.Info.Server ?? _plan.Server, session?.Schema);
        ClipboardCopy.Text(Services.Clipboard, Services.Notifications, script, Localizer[L.Batch.PowerShellCopied]);
    }

    /// <summary>Executes the included objects (typed confirmation for large or risky batches).</summary>
    [RelayCommand(CanExecute = nameof(CanExecute))]
    private async Task ExecuteAsync()
    {
        if (_plan is null)
        {
            return;
        }

        var plan = IncludedPlan(_plan);
        var executable = plan.ExecutableCount;
        if (executable == 0)
        {
            Services.Notifications.Show(NotificationSeverity.Info, Localizer.Format(L.Changes.NothingToDo, ChangeTitle));
            return;
        }

        if (IsCreateMode)
        {
            await ExecuteCreateModeAsync(plan, executable).ConfigureAwait(true);
            return;
        }

        // The new results replace the current ones (retry, undo, edited operations): generated passwords that were
        // not exported would be gone for good.
        if (HasUnsavedGeneratedPasswords
            && !await Services.Dialogs.ConfirmAsync(ChangeTitle, Localizer[L.Batch.ReplacePasswords], destructive: true).ConfigureAwait(true))
        {
            return;
        }

        if (ChangePlanRisk.NeedsTypedConfirmation(plan, Services.Settings.Current.ConfirmationThreshold))
        {
            var expected = executable.ToString(CultureInfo.InvariantCulture);
            var message = Localizer.Format(L.Batch.ConfirmExecute, executable, ChangeTitle, expected, ConfirmationDomain);
            if (!await Services.Dialogs.ConfirmTypedAsync(ChangeTitle, message, expected).ConfigureAwait(true))
            {
                return;
            }
        }

        // Cards mode: the cards of the objects this run executes are being written (the close question and the export leave
        // them out, D14). Export the list… is told each time the set changes: a bound button follows CanExecuteChanged only.
        if (IsCardsMode && _planSource == PlanSource.Cards)
        {
            _cardsInFlight.UnionWith(plan.Objects.Where(o => !o.HasErrors && !o.IsNoOp).Select(o => o.SourceRow).OfType<int>());
            ExportCardListCommand.NotifyCanExecuteChanged();
        }

        try
        {
            // The coordinator hands over the activity of this execution: progress and Cancel must never follow another
            // operation the operator starts meanwhile (another batch editor, a disable from the main window...).
            // Only in the session the plan was made in - never with the identity of a newer session.
            await RunExecutionAsync(ChangeTitle, plan.Objects.Count, started => Services.Coordinator.ExecutePlanAsync(plan, ChangeTitle, RequireSession(), started))
                .ConfigureAwait(true);
        }
        finally
        {
            // The cards the run did not write (failed, stopped) are cards not written again - after ShowResults, which ran
            // with them still in flight. (Dispose cleared the set already when the window was closed meanwhile.)
            if (_cardsInFlight.Count > 0)
            {
                _cardsInFlight.Clear();
                ExportCardListCommand.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>
    /// Create mode (docs/dev/phase3-bulk-create.md 2.7): every execution is merged into the wizard's accumulated results, so
    /// nothing is replaced and the <c>ReplacePasswords</c> prompt never appears; a new create plan is confirmed by typing with
    /// <c>BulkCheck.ConfirmCreate</c> and runs a canary object first, a retry or the undo is confirmed as any risky batch.
    /// </summary>
    private async Task ExecuteCreateModeAsync(ChangePlan plan, int executable)
    {
        var bulk = BulkCreate!;
        var title = string.IsNullOrWhiteSpace(plan.Title) ? ChangeTitle : plan.Title;
        var expected = executable.ToString(CultureInfo.InvariantCulture);
        var fresh = _planSource == PlanSource.Create && bulk.UsesCanary && !IsRollbackPreview;
        var message = Localizer.Format(fresh ? bulk.ConfirmationKey : L.Batch.ConfirmExecute, executable, title, expected, ConfirmationDomain);
        if (!await Services.Dialogs.ConfirmTypedAsync(title, message, expected).ConfigureAwait(true))
        {
            return;
        }

        // An export with the passwords since the last execution handed every password shown out.
        if (_passwordsExported)
        {
            MarkPasswordsHandedOut();
        }

        await RunExecutionAsync(title, plan.Objects.Count, started => bulk.ExecuteAsync(plan, title, RequireSession(), started)).ConfigureAwait(true);
    }

    /// <summary>
    /// Executes through <paramref name="execute"/> - the coordinator, as before - and says it in the status line: the
    /// execution is the operation of the window from the first moment (progress of the activity, Stop cancels it), and
    /// its end is the result - with the domain, because the directory was changed (design note 4.5).
    /// </summary>
    /// <param name="title">The title of the change.</param>
    /// <param name="total">The objects of the plan (the executor counts every one of them, also those it skips).</param>
    /// <param name="execute">Starts the execution; its argument receives every activity of it (UI thread).</param>
    private async Task RunExecutionAsync(string title, int total, Func<Action<ActivityViewModel>, Task<BatchResult>> execute)
    {
        Error = null;

        // First the operation, then the step: the line goes from the summary of the preview straight to "working".
        using var execution = ExecutionStatus.Begin(Status, Localizer, title, ConfirmationDomain, total);
        execution.StaysWithWindow(StayReason());
        _executing = true;
        Step = BatchEditorStep.Executing;
        BatchResult result;
        try
        {
            result = await execute(activity =>
            {
                execution.Follow(activity);
                if (execution.LeftWindow)
                {
                    // A part that starts after the window is gone (a forced close in the canary loop) is not this window's.
                    return;
                }

                CurrentActivity = activity;
                execution.StaysWithWindow(StayReason());
            }).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (execution.LeftWindow)
            {
                // The window let it go on without it: the connection says how it ended.
                return;
            }

            Error = Errors.Translate(ex);
            Step = BatchEditorStep.Preview;
            execution.Fail(Error, ResultCode.Of(ex));
            return;
        }
        finally
        {
            _executing = false;
        }

        // The window closed and let it go on to its end (D-A): the connection says how it ended, and no results - no passwords,
        // no Retry, no Undo - are kept here.
        if (execution.LeftWindow)
        {
            return;
        }

        ShowResults(result);

        // The window says the outcome in a notification of the main window too, for which it finished elsewhere - while it stays
        // open. A window that closes right after the run (Stop and close, a Stop pressed before the close, a result that came back
        // under the close question) takes its line with it: the connection says how the run ended then - that it was stopped and
        // how far it got, the failed objects with their reasons -, and this notification, which says neither, is left out.
        execution.NotifyWhileOpen(ResultsNotification(result));
        var (next, action) = AfterExecution(result);
        execution.Complete(result, next, action);
    }

    /// <summary>
    /// Why the running execution must stay with this window (a key of <c>L.CloseWork</c>), or null when closing may let it go on
    /// in the background: generated passwords exist only here, and the first account of the bulk wizard decides whether this
    /// window starts the others.
    /// </summary>
    private string? StayReason() =>
        GeneratesPasswords ? L.CloseWork.NoBackgroundPasswords
        : IsCreateMode && BulkCreate!.ExecutingPart == BulkExecutionPart.FirstAccount ? L.CloseWork.NoBackgroundFirstAccount
        : null;

    /// <summary>
    /// What the operator can do about the objects an execution did not change: the reasons are in the list of results
    /// and - unless it was an undo - "Retry failed" plans them again (the action of the status line).
    /// </summary>
    private (string? Next, PageStatusAction? Action) AfterExecution(BatchResult result)
    {
        var next = result.FailedCount > 0 ? Localizer[L.ChangeStatus.ReasonsNext] : null;
        if (!CanRetryFailed())
        {
            return (next, null);
        }

        var retry = Localizer[L.Batch.RetryFailed];
        var again = Localizer.Format(L.BatchStatus.RetryNext, retry);
        return (next is null ? again : $"{next} {again}", new PageStatusAction(retry, RetryFailedCommand));
    }

    private bool CanExecute() => Step == BatchEditorStep.Preview && !IsBusy && ChangeCount > 0 && !IsSessionEnded;

    [RelayCommand(CanExecute = nameof(CanCancelExecution))]
    private void CancelExecution()
    {
        if (CurrentActivity is { } activity && activity.CancelCommand.CanExecute(null))
        {
            activity.CancelCommand.Execute(null);
        }
    }

    private bool CanCancelExecution() => CurrentActivity is { IsRunning: true };

    /// <summary>
    /// Exports the results; the passwords of the resets that succeeded and the values of secret attributes only when the
    /// operator confirms the warning (masked otherwise).
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsResultsStep))]
    private async Task ExportResultsAsync()
    {
        if (Result is not { } result)
        {
            return;
        }

        var schema = OpenedSessionSchema;
        var includePasswords = false;
        if (BatchReportExporter.ContainsSecrets(result, schema))
        {
            includePasswords = await Services.Dialogs.ConfirmAsync(
                Localizer[L.Batch.ExportPasswordsTitle], Localizer[L.Batch.ExportPasswordsWarning], destructive: true).ConfigureAwait(true);
        }

        if (await ExportAsync(
                    Localizer[L.Batch.ExportResults],
                    "results",
                    (writer, delimiter) => _engines.Reports.Write(writer, result, includePasswords, delimiter, schema))
                .ConfigureAwait(true) && includePasswords)
        {
            _passwordsExported = true;
        }
    }

    /// <summary>Plans the failed (or cancelled) objects again with fresh values and shows the preview.</summary>
    [RelayCommand(CanExecute = nameof(CanRetryFailed))]
    private async Task RetryFailedAsync()
    {
        if (Result is not { } result)
        {
            return;
        }

        var failed = result.Objects.Where(IsRetryable).ToList();
        if (failed.Count == 0)
        {
            return;
        }

        if (IsCreateMode)
        {
            // Over every execution of the window (2.5): no second Create, a new password where one was refused.
            var bulk = BulkCreate!;
            await RunPlanningAsync(
                (_, token) => bulk.PlanRetryAsync(token), failed.Count, PlanSource.Create, CancellationToken.None, RetryFailedCommand, () => bulk.LastPlanError)
                .ConfigureAwait(true);
            return;
        }

        if (_planSource == PlanSource.Cards && Cards is { } walk)
        {
            // By SourceRow, the row's number in the walk (D13): the failed rows' cards as they are now, with fresh values.
            var rows = failed.Select(o => o.Plan.SourceRow).OfType<int>().ToHashSet();
            var all = walk.BuildAssignmentRequest();
            var request = all with { Assignments = [.. all.Assignments.Where(a => rows.Contains(a.SourceRow))] };
            await RunPlanningAsync(
                (progress, token) => PlanCardsAsync(request, progress, token), request.Assignments.Count, PlanSource.Cards, CancellationToken.None, RetryFailedCommand)
                .ConfigureAwait(true);
            return;
        }

        if (_planSource == PlanSource.Csv && CsvImport is { } csv)
        {
            var rows = failed.Select(o => o.Plan.SourceRow).OfType<int>().ToList();
            await RunPlanningAsync((progress, token) => csv.PlanAsync(progress, token, rows), rows.Count, PlanSource.Csv, CancellationToken.None, RetryFailedCommand)
                .ConfigureAwait(true);
            return;
        }

        // Only the failed and not executed steps run again (steps that succeeded in this or an earlier run are left
        // out): e.g. an object whose password was reset keeps it - a new reset would invalidate the one handed out.
        // A container that is in the plan for the objects below it only is not a target. Where its entry was not written,
        // those objects are planned again, and the planner derives the entry (also into a container that is a target).
        var dns = failed.Where(o => !o.Plan.ForChildrenOnly).Select(o => o.FinalDn).ToList();
        var retried = dns.Select(DnKey.For).ToHashSet(StringComparer.Ordinal);
        var entryDns = failed
            .Where(o => o.Plan.ParentProtection is not null && !o.Changes.Any(c => c.Succeeded && c.Change.IsParentEntry))
            .SelectMany(o => o.Plan.ParentProtection!.Children)
            .Where(child => retried.Add(DnKey.For(child)))
            .ToList();
        var succeeded = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var obj in failed)
        {
            var steps = new HashSet<string>(StringComparer.Ordinal);
            if (_succeededSteps.TryGetValue(DnKey.For(obj.Plan.DistinguishedName), out var earlier))
            {
                steps.UnionWith(earlier);
            }

            steps.UnionWith(obj.Changes.Where(c => c.Succeeded).SelectMany(c => StepKeys(c.Change)));
            if (steps.Count > 0)
            {
                succeeded[DnKey.For(obj.FinalDn)] = steps;
            }
        }

        var operations = _plannedOperations;
        await RunPlanningAsync(
            (progress, token) => PlanOperationsAsync(dns, operations, succeeded, progress, token, entryDns),
            dns.Count + entryDns.Count, PlanSource.Operations, CancellationToken.None, RetryFailedCommand)
            .ConfigureAwait(true);
    }

    private bool CanRetryFailed() =>
        Step == BatchEditorStep.Results && !IsBusy && !IsSessionEnded && _planSource != PlanSource.Rollback
        && Result is { } result && result.Objects.Any(IsRetryable);

    /// <summary>Creates the rollback plan of the results and shows it in the preview (execute to undo).</summary>
    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        if (IsCreateMode)
        {
            // Everything this window created, over all executions, each object checked by its objectGUID (2.5).
            var bulk = BulkCreate!;
            if (bulk.CreatedCount == 0)
            {
                Services.Notifications.Show(NotificationSeverity.Info, Localizer[L.Batch.NothingToUndo]);
                return;
            }

            UndoCreatedAsync().Forget();
            return;

            async Task UndoCreatedAsync()
            {
                await RunPlanningAsync(
                    async (_, token) => await bulk.PlanUndoAsync(token).ConfigureAwait(true) ?? throw new InvalidOperationException(Localizer[L.Batch.NothingToUndo]),
                    bulk.CreatedCount,
                    PlanSource.Rollback,
                    CancellationToken.None,
                    UndoCommand,
                    () => bulk.LastPlanError).ConfigureAwait(true);
                OnPropertyChanged(nameof(UndoNote));
            }
        }

        if (Result is not { } result)
        {
            return;
        }

        var rollback = _engines.Rollback.CreateRollbackPlan(result);
        if (rollback.Objects.Count == 0)
        {
            Services.Notifications.Show(NotificationSeverity.Info, Localizer[L.Batch.NothingToUndo]);
            return;
        }

        // The line said how the execution ended; from here on it is about the undo plan.
        Status.Clear();
        ShowPreview(rollback, PlanSource.Rollback);
    }

    private bool CanUndo() => Step == BatchEditorStep.Results && !IsBusy && Result is { SucceededCount: > 0 } or { FailedCount: > 0 };

    /// <summary>
    /// <em>Export the list…</em> (Cards mode, D14): the names, logins and values of the scanned cards that were not written, as
    /// an operator export (rule 1) - the rescue of a walk whose session ended, or before the window closes.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanExportCardList))]
    private Task ExportCardListAsync() => ExportCardsAsync();

    private bool CanExportCardList() => IsCardsMode && !IsDisposed && CardsNotWritten().Count > 0;

    [RelayCommand]
    private async Task CloseAsync()
    {
        if (await CanCloseAsync().ConfigureAwait(true))
        {
            RequestClose(Result is not null);
        }
    }

    partial void OnPreviewFilterChanged(PreviewFilter value) => ApplyPreviewFilter();

    partial void OnResultFilterChanged(ResultFilter value) => ApplyResultFilter();

    partial void OnOperationsErrorChanged(string? value) => PreviewCommand.NotifyCanExecuteChanged();

    partial void OnStepChanged(BatchEditorStep value)
    {
        UpdateFront();
        UpdateSummary();

        // The walk scans on its own step only; on the others a line from the reader is reported, never used (D4).
        if (Cards is { } walk)
        {
            walk.IsShown = value == BatchEditorStep.Edit;
        }
    }

    partial void OnPreviewSummaryChanged(string value) => UpdateSummary();

    partial void OnResultSummaryChanged(string value) => UpdateSummary();

    /// <summary>
    /// The source of the first step is the page in front of the status line while that step is shown: what it says -
    /// its summary, its read, a read that failed - is said in the one line of the window.
    /// </summary>
    private void UpdateFront() => Status.Front = IsEditStep ? SourceStatus : null;

    /// <summary>
    /// The summary of the window: what the preview holds, or how the execution went. The first step has none of its
    /// own - its source says "3 objects · User: 2, Group: 1" or names the file.
    /// </summary>
    private void UpdateSummary() => Status.SetIdle(Step switch
    {
        BatchEditorStep.Preview => PreviewSummary,
        BatchEditorStep.Results => ResultSummary,
        _ => null,
    });

    /// <remarks>
    /// Results and previews stay readable (export, PowerShell, the undo plan), but nothing is planned or executed any
    /// more; a running execution was cancelled by the disconnect and reports its outcome as usual.
    /// </remarks>
    protected override void OnSessionEnded()
    {
        // A running check or read ends without a message; the line says for good that the session of this window
        // ended (an execution still says how it ended - the state is back when that result is closed).
        _planning.Cancel();
        if (!_executing)
        {
            Status.Operation?.Dispose();
        }

        _targetsStatus?.Operation?.Dispose();
        Error = SessionEndedMessage;
        Status.SetLasting(SessionEndedStatus);

        // After the state of the window: a check of the wizard that is still running ends without a message, and the line
        // goes from "working" straight to the end of the session (V2b-2 Dialogs 22).
        BulkCreate?.OnSessionEnded();

        // The walk keeps its rows and stops scanning; Export the list… rescues the cards (D14).
        Cards?.EndSession();
        PreviewCommand.NotifyCanExecuteChanged();
        ExportCardListCommand.NotifyCanExecuteChanged();
        ExecuteCommand.NotifyCanExecuteChanged();
        RetryFailedCommand.NotifyCanExecuteChanged();
        ReloadTargetsCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The state of the window in the new language (the other sentences are said again with their next operation).</summary>
    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        Status.SetLasting(SessionEndedStatus);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // What still runs here ends without a message. An execution is not cancelled by that: the base class let it leave
            // the window, and the connection says how it ended.
            _planning.Cancel();
            Status.Operation?.Dispose();
            Status.Front = null;
            _targetsStatus?.Operation?.Dispose();
            CsvImport?.EndOperations();
            Operations.CollectionChanged -= OnOperationsChanged;
            foreach (var editor in Operations)
            {
                editor.Changed -= OnOperationChanged;
            }

            if (CsvImport is not null)
            {
                CsvImport.Changed -= OnCsvImportChanged;
            }

            if (BulkCreate is not null)
            {
                BulkCreate.Changed -= OnBulkCreateChanged;
                BulkCreate.Dispose();
            }

            if (Cards is not null)
            {
                // The rows, their cards, the index and the photos go with the window (rule 1).
                Cards.Changed -= OnCardsChanged;
                Cards.Dispose();
            }

            _cardsWritten.Clear();
            _cardsInFlight.Clear();
            _cardsHeld.Clear();

            foreach (var obj in _previewObjects)
            {
                obj.PropertyChanged -= OnPreviewObjectChanged;
            }

            CurrentActivity = null;

            // Drop plan, operations and results (they may hold the fixed or generated passwords) as soon as the
            // window is gone.
            _plan = null;
            _plannedOperations = [];
            Result = null;
            _previewObjects.Clear();
            _previewRows.Clear();
            _resultRows.Clear();
            CreatedAccounts.Clear();
            _sampleTarget = null;
        }
    }

    private bool GeneratesPasswords =>
        IsCreateMode ? BulkCreate!.PasswordModeAtPlan == Core.Batch.Creation.InitialPasswordMode.Generate
        : _planSource == PlanSource.Operations && _plannedOperations.OfType<ResetPasswordOperation>().Any(o => o.Mode == PasswordMode.GenerateUnique);

    private static bool IsRetryable(ObjectResult result) =>
        result.Status is ObjectResultStatus.Failed or ObjectResultStatus.PartiallySucceeded or ObjectResultStatus.Cancelled;

    /// <summary>
    /// Plans <paramref name="operations"/> for <paramref name="targets"/> with fresh values, leaving out the steps listed
    /// in <paramref name="succeeded"/> (per DnKey, see <see cref="StepKeys"/>) - they already ran. The objects of
    /// <paramref name="entryDns"/> are not changed: only the entry their parent container needs for them is planned.
    /// </summary>
    private async Task<ChangePlan> PlanOperationsAsync(
        IReadOnlyList<string> targets,
        IReadOnlyList<BatchOperation> operations,
        Dictionary<string, HashSet<string>> succeeded,
        IProgress<int> progress,
        CancellationToken cancellationToken,
        IReadOnlyList<string>? entryDns = null)
    {
        var session = RequireSession();
        var request = new BatchRequest(targets, operations) { Title = ChangeTitle, ParentEntryDns = entryDns ?? [] };
        var options = new PlanningOptions { MaxDegreeOfParallelism = Services.Settings.Current.BatchMaxParallelism };
        var planner = _engines.Planner;
        var plan = await Task.Run(() => planner.PlanAsync(session, request, options, progress, cancellationToken), cancellationToken)
            .ConfigureAwait(true);
        if (succeeded.Count > 0)
        {
            plan = plan with
            {
                Objects = [.. plan.Objects.Select(o => succeeded.TryGetValue(DnKey.For(o.DistinguishedName), out var done) ? WithoutSteps(o, done) : o)],
            };
        }

        _succeededSteps.Clear();
        foreach (var (key, steps) in succeeded)
        {
            _succeededSteps[key] = steps;
        }

        _plannedOperations = operations;
        return plan;
    }

    /// <summary>
    /// Identifies what a step did, so that a retry can leave it out: one key per attribute of a modify step, the group
    /// of a membership step, the action otherwise (an object has at most one reset, rename, move and security step of its
    /// own). The entry of a container has no key: it is planned only while its DACL lacks it, so it is never left out, and it
    /// says nothing about the container's own security step.
    /// </summary>
    private static IEnumerable<string> StepKeys(PlannedChange change) => change.Action switch
    {
        ChangeAction.ModifySecurity when change.IsParentEntry => [],
        ChangeAction.Modify => change.Attributes.Select(a => AttributeStepKey(a.Attribute)),
        ChangeAction.AddMember or ChangeAction.RemoveMember => [$"{change.Action}:{DnKey.For(change.TargetDn ?? string.Empty)}"],
        _ => [change.Action.ToString()],
    };

    private static string AttributeStepKey(string attribute) => "Modify:" + attribute.ToUpperInvariant();

    /// <summary>The object's plan without the steps (and attribute changes) in <paramref name="done"/>.</summary>
    private static ObjectPlan WithoutSteps(ObjectPlan plan, HashSet<string> done)
    {
        var changes = new List<PlannedChange>(plan.Changes.Count);
        foreach (var change in plan.Changes)
        {
            if (change.Action != ChangeAction.Modify)
            {
                if (change.IsParentEntry || !StepKeys(change).All(done.Contains))
                {
                    changes.Add(change);
                }

                continue;
            }

            var remaining = change.Attributes.Where(a => !done.Contains(AttributeStepKey(a.Attribute))).ToList();
            if (remaining.Count == change.Attributes.Count)
            {
                changes.Add(change);
            }
            else if (remaining.Count > 0)
            {
                changes.Add(change with
                {
                    Attributes = remaining,
                    Issues = [.. change.Issues.Where(i => i.Attribute is null || remaining.Any(a => string.Equals(a.Attribute, i.Attribute, StringComparison.OrdinalIgnoreCase)))],
                });
            }
        }

        return plan with { Changes = changes };
    }

    /// <summary>
    /// Plans through <paramref name="plan"/> and shows the preview. Checking the changes is the operation of the
    /// window: the status line says how far it is, Stop - in the line, on the Preview button, or the command's own
    /// cancel - ends it as "stopped", and a failure is said there with <paramref name="again"/> as Retry. The result of
    /// a check is the preview itself: the line then shows its summary.
    /// </summary>
    /// <param name="plan">Builds the plan (progress = objects planned so far).</param>
    /// <param name="total">The objects to plan.</param>
    /// <param name="source">Where the plan comes from.</param>
    /// <param name="cancellationToken">The cancellation of the command that started the check.</param>
    /// <param name="again">The command that starts this check again.</param>
    /// <param name="ownReason">The planner's own localized reason for a failure, when it has one (the wizard).</param>
    private async Task RunPlanningAsync(
        Func<IProgress<int>, CancellationToken, Task<ChangePlan>> plan,
        int total,
        PlanSource source,
        CancellationToken cancellationToken,
        IRelayCommand again,
        Func<string?>? ownReason = null)
    {
        // "The latest check wins", and Back, closing the window or the end of its session cancel it without a word.
        var latest = _planning.Next();
        using var checking = Status.Begin(Localizer[L.BatchStatus.CheckingStart], new PageStatusLog(L.BatchStatus.Checking, 0, total));

        // The cancel of the command (PreviewCancelCommand) is the operator's Stop as well: the line says "Stopping…".
        using var stop = cancellationToken.Register(checking.Cancel);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(latest, checking.Token);
        IsBusy = true;
        Error = null;
        try
        {
            var progress = Services.Dispatcher.CreateProgress<int>(n =>
            {
                if (_planning.IsCurrent(latest))
                {
                    checking.Report(
                        Localizer.Format(L.BatchStatus.Checking, PageStatusText.Progress(Localizer, n, total)),
                        n > 0 ? PageProgress.Of(n, total) : PageProgress.Indeterminate,
                        new PageStatusLog(L.BatchStatus.Checking, n, total));
                }
            });
            var result = await plan(progress, linked.Token).ConfigureAwait(true);
            if (!IsDisposed)
            {
                ShowPreview(result, source);
            }
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            // Cancelled by Back or by closing the window: nothing to say. Stopped by the operator: what was stopped,
            // that nothing was changed, and the command that checks again.
            if (checking.IsCancelling)
            {
                checking.CompleteAttention(
                    PageStatusText.Failure(
                        Localizer[L.BatchStatus.CheckStopped], Localizer[L.BatchStatus.CheckStoppedReason], Localizer[L.Feedback.RetryNext]),
                    new PageStatusLog(L.BatchStatus.CheckStopped),
                    new PageStatusAction(Localizer[L.Common.Retry], again));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The planner's own reason ("type the password again") instead of the translation of its exception.
            var own = ownReason?.Invoke();
            var code = own is null ? ResultCode.Of(ex) : ResultCode.None;
            Error = own ?? Errors.Translate(ex);
            checking.CompleteError(
                PageStatusText.Failure(Localizer[L.BatchStatus.CheckFailed], Error, Localizer[L.Feedback.RetryNext], code),
                new PageStatusLog(L.BatchStatus.CheckFailed).WithCode(code),
                new PageStatusAction(Localizer[L.Common.Retry], again));
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ShowPreview(ChangePlan plan, PlanSource source)
    {
        foreach (var obj in _previewObjects)
        {
            obj.PropertyChanged -= OnPreviewObjectChanged;
        }

        var session = Session;
        var builder = new PreviewBuilder(Localizer, Errors, Services.Sessions.Formatter, session?.Schema ?? Core.Schema.SchemaCatalog.Empty, Services.Time);
        _plan = plan;
        _planSource = source;
        _previewObjects.Clear();
        _previewObjects.AddRange(builder.Build(plan));
        _previewRows.Clear();
        _previewRows.AddRange(_previewObjects.SelectMany(o => o.Rows));
        foreach (var obj in _previewObjects)
        {
            obj.PropertyChanged += OnPreviewObjectChanged;
        }

        IsRollbackPreview = source == PlanSource.Rollback;
        OnPropertyChanged(nameof(PreviewObjects));
        PreviewFilter = PreviewFilter.All;
        ApplyPreviewFilter();
        UpdateCounts();
        Step = BatchEditorStep.Preview;
    }

    private void ShowResults(BatchResult result)
    {
        var session = Session;
        var builder = new PreviewBuilder(Localizer, Errors, Services.Sessions.Formatter, session?.Schema ?? Core.Schema.SchemaCatalog.Empty, Services.Time);
        var shown = result;
        if (IsCreateMode)
        {
            // Create mode (2.7): the results are those of every execution of the window (built once – 5 000 objects are a lot
            // of rows); the undo clears the created marks and shows its own result.
            var bulk = BulkCreate!;
            if (_planSource == PlanSource.Rollback)
            {
                bulk.OnUndone(result);
            }
            else
            {
                bulk.OnExecuted(result);
                shown = bulk.Accumulated ?? result;
            }

            CreatedAccounts.ReplaceAll(bulk.Accounts);
        }

        if (IsCardsMode)
        {
            // The cards written by this run, or taken back by its undo (by SourceRow, D13/D14).
            var done = result.Objects
                .Where(o => o.Status is ObjectResultStatus.Succeeded or ObjectResultStatus.PartiallySucceeded)
                .Select(o => o.Plan.SourceRow)
                .OfType<int>()
                .Distinct();
            if (_planSource == PlanSource.Rollback)
            {
                // An undo inverts what the previous result changed - only its rows are in the plan: an undo of a write takes
                // the card back, an undo of that undo writes it again (RollbackPlanner keeps SourceRow).
                foreach (var row in done)
                {
                    if (!_cardsWritten.Remove(row))
                    {
                        _cardsWritten.Add(row);
                    }
                }
            }
            else
            {
                _cardsWritten.UnionWith(done);
            }

            _cardsExecuted = true;
            ExportCardListCommand.NotifyCanExecuteChanged();
        }

        Result = shown;
        _resultHasGeneratedPasswords = GeneratesPasswords;
        _passwordsExported = false;
        _resultRows.Clear();
        _resultRows.AddRange(shown.Objects.Select(builder.BuildResult));
        ResultFilter = shown.FailedCount > 0 ? ResultFilter.Failed : ResultFilter.All;
        ApplyResultFilter();
        ResultSummary = Localizer.Format(L.Batch.ResultSummary, shown.SucceededCount, shown.FailedCount, shown.SkippedCount);
        Step = BatchEditorStep.Results;
    }

    /// <summary>The notification of the results of an execution (texts only - it may be held until a close is decided).</summary>
    private Action ResultsNotification(BatchResult result)
    {
        var severity = result.FailedCount > 0 || result.WasCutShort ? NotificationSeverity.Warning : NotificationSeverity.Success;
        var message = Localizer.Format(L.Batch.ExecutedNotification, ChangeTitle, ResultSummary);
        var notifications = Services.Notifications;
        return () => notifications.Show(severity, message);
    }

    private ChangePlan IncludedPlan(ChangePlan plan) =>
        plan with { Objects = [.. PreviewObjectViewModel.ByObject(_previewObjects).Select(o => PreviewObjectViewModel.Included(o.Own, o.Entry)).OfType<ObjectPlan>()] };

    private void ApplyPreviewFilter()
    {
        PreviewRows.ReplaceAll(_previewRows.Where(r => PreviewFilter switch
        {
            PreviewFilter.Changes => r.IsChange && !r.Object.HasErrors,
            PreviewFilter.Warnings => r.Object.HasWarnings,
            PreviewFilter.Errors => r.Object.HasErrors,
            PreviewFilter.NoChange => r.Object.IsNoOp,
            _ => true,
        }));
    }

    private void ApplyResultFilter()
    {
        ResultRows.ReplaceAll(_resultRows.Where(r => ResultFilter switch
        {
            ResultFilter.Succeeded => r.Status == ObjectResultStatus.Succeeded,
            ResultFilter.Failed => r.IsFailure,
            ResultFilter.Skipped => r.Status == ObjectResultStatus.Skipped,
            _ => true,
        }));
    }

    private void UpdateCounts()
    {
        // Counted by object: a container with its own changes and an entry has two blocks and counts once.
        int objects = 0, changes = 0, excluded = 0, warnings = 0, errors = 0, noChange = 0;
        foreach (var (own, entry) in PreviewObjectViewModel.ByObject(_previewObjects))
        {
            var source = (own ?? entry)!.Source;
            objects++;
            errors += source.HasErrors ? 1 : 0;
            warnings += !source.HasErrors && source.HasWarnings ? 1 : 0;
            noChange += !source.HasErrors && source.IsNoOp ? 1 : 0;
            if (own is { HasChanges: true, IsIncluded: true } || entry is { HasChanges: true, IsIncluded: true })
            {
                changes++;
            }
            else if (own is { HasChanges: true } || entry is { HasChanges: true })
            {
                excluded++;
            }
        }

        (ObjectCount, ChangeCount, ExcludedCount, WarningCount, ErrorCount, NoChangeCount) = (objects, changes, excluded, warnings, errors, noChange);
        PreviewSummary = Localizer.Format(L.Batch.PreviewSummary, ObjectCount, ChangeCount, NoChangeCount, ErrorCount, WarningCount, ExcludedCount);
    }

    private void OnPreviewObjectChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PreviewObjectViewModel.IsIncluded) && !_settingIncluded)
        {
            if (sender is PreviewObjectViewModel { IsEntry: false })
            {
                FollowEntries();
            }

            UpdateCounts();
        }
    }

    partial void OnCurrentActivityChanged(ActivityViewModel? oldValue, ActivityViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.PropertyChanged -= OnActivityChanged;
        }

        if (newValue is not null)
        {
            newValue.PropertyChanged += OnActivityChanged;
        }
    }

    private void OnActivityChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ActivityViewModel.IsRunning) or nameof(ActivityViewModel.IsCancelling))
        {
            CancelExecutionCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>
    /// Asks for a file and writes it with the separator (the second argument of <paramref name="write"/>) and the encoding of
    /// the settings; true when the file was written. The notification names the file, and adds <paramref name="note"/> when
    /// given (what the file holds).
    /// </summary>
    private async Task<bool> ExportAsync(string title, string kind, Action<TextWriter, char> write, string? note = null)
    {
        var name = $"{kind}-{Services.Time.GetLocalNow():yyyyMMdd-HHmm}.csv";
        var path = await Services.Files.SaveFileAsync(title, name, [new FileFilter(Localizer[L.Files.CsvFilter], "*.csv")]).ConfigureAwait(true);
        if (path is null)
        {
            return false;
        }

        try
        {
            var format = Services.CsvExport;
            await CsvFiles.WriteAsync(path, format.Encoding, writer => write(writer, format.Delimiter)).ConfigureAwait(true);
            var saved = Localizer.Format(L.Batch.Exported, Path.GetFileName(path));
            Services.Notifications.Show(NotificationSeverity.Success, note is null ? saved : $"{saved} {note}");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await Services.Dialogs.ShowErrorAsync(title, Errors.Translate(ex)).ConfigureAwait(true);
            return false;
        }
    }

    private void MoveOperation(OperationEditorViewModel? editor, int delta)
    {
        if (editor is null)
        {
            return;
        }

        var index = Operations.IndexOf(editor);
        var target = index + delta;
        if (index >= 0 && target >= 0 && target < Operations.Count)
        {
            Operations.Move(index, target);
        }
    }

    private void OnOperationsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
        {
            foreach (OperationEditorViewModel editor in e.OldItems)
            {
                editor.Changed -= OnOperationChanged;
            }
        }

        if (e.NewItems is not null)
        {
            foreach (OperationEditorViewModel editor in e.NewItems)
            {
                editor.Changed += OnOperationChanged;
                if (editor is AttributeOperationEditorViewModel attributeEditor)
                {
                    attributeEditor.AttributeOptions = AttributeOptions;
                }
            }
        }

        OperationsError = ValidateOperations();
        PreviewCommand.NotifyCanExecuteChanged();
    }

    private void OnOperationChanged(object? sender, EventArgs e)
    {
        OperationsError = ValidateOperations();
        PreviewCommand.NotifyCanExecuteChanged();
    }

    private void OnCsvImportChanged(object? sender, EventArgs e)
    {
        PreviewCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(ChangeTitle));
    }

    private void OnCardsChanged(object? sender, EventArgs e)
    {
        PreviewCommand.NotifyCanExecuteChanged();
        ExportCardListCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(ChangeTitle));
    }

    /// <summary>
    /// Cards mode: the scanned cards the window has not written and is not writing (D14) – the walk's cards to write
    /// (<see cref="CardAssignmentViewModel.CardsToWrite"/>) without the rows an execution wrote (and no undo took back), those
    /// of the plan being executed, and those whose last plan found the card in the directory already (a no-op).
    /// </summary>
    private IReadOnlyList<CardPersonRowViewModel> CardsNotWritten() =>
        Cards is { } walk
            ? [.. walk.CardsToWrite.Where(r => !_cardsWritten.Contains(r.Number) && !_cardsInFlight.Contains(r.Number) && !IsHeld(r, walk.Attribute))]
            : [];

    /// <summary>
    /// Writes the cards not written (<see cref="CardsNotWritten"/>) to a CSV file the operator chooses: name, login and the card
    /// value as the walk would write it, under the attribute it would write it to (D14). True when the file was written.
    /// </summary>
    private async Task<bool> ExportCardsAsync()
    {
        if (Cards is not { } walk || CardsNotWritten() is not { Count: > 0 } rows)
        {
            return false;
        }

        // The texts are taken here, on the UI thread: the file is written on another one.
        IReadOnlyList<string> headers =
        [
            Localizer[L.Cards.ColumnName],
            Localizer[L.Cards.ColumnLogin],
            Localizer.Format(L.Cards.ExportColumnCard, walk.Attribute),
        ];
        List<IReadOnlyList<string>> lines = [.. rows.Select(r => (IReadOnlyList<string>)[r.Name, r.Login, r.Scan?.Value ?? string.Empty])];
        var csv = _engines.Csv;
        return await ExportAsync(
                Localizer[L.Cards.ExportTitle],
                "cards",
                (writer, separator) => csv.Write(writer, headers, lines, separator, protectFormulas: true),
                Localizer[L.Cards.ExportHoldsValues])
            .ConfigureAwait(true);
    }

    /// <summary>
    /// Plans the cards of the walk (Cards mode, D13) in the window's session, with the uniqueness check of the cards, and notes
    /// which of its rows the directory already holds (<see cref="NoteHeldCards"/>).
    /// </summary>
    private async Task<ChangePlan> PlanCardsAsync(ValueAssignmentRequest request, IProgress<int> progress, CancellationToken cancellationToken)
    {
        var session = RequireSession();
        var options = new PlanningOptions { MaxDegreeOfParallelism = Services.Settings.Current.BatchMaxParallelism };
        var planner = _engines.ValueAssignment;
        var plan = await Task.Run(() => planner.PlanAsync(session, request, options, progress, cancellationToken), cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        NoteHeldCards(request, plan);
        return plan;
    }

    /// <summary>
    /// The rows of a card plan that are a no-op (D13: the person already holds the card, in any format) are not cards the window
    /// has yet to write (D14), as long as the row keeps that card for that attribute (the row's choices, <em>Keep the old card
    /// too</em> and <em>Store in the chosen format</em>, are not compared); any other outcome of a later plan of the row counts it
    /// again. Nothing once the window is closed (<see cref="Dispose(bool)"/> cleared them).
    /// </summary>
    private void NoteHeldCards(ValueAssignmentRequest request, ChangePlan plan)
    {
        if (IsDisposed)
        {
            return;
        }

        var objects = plan.Objects.Where(o => o.SourceRow is not null).GroupBy(o => o.SourceRow!.Value).ToDictionary(g => g.Key, g => g.First());
        foreach (var assignment in request.Assignments)
        {
            if (objects.TryGetValue(assignment.SourceRow, out var obj) && !obj.HasErrors && obj.IsNoOp)
            {
                _cardsHeld[assignment.SourceRow] = (request.Attribute, assignment.Value);
            }
            else
            {
                _cardsHeld.Remove(assignment.SourceRow);
            }
        }

        ExportCardListCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The directory holds the row's card for the walk's attribute, as the row's last card plan found (D14).</summary>
    private bool IsHeld(CardPersonRowViewModel row, string attribute) =>
        _cardsHeld.TryGetValue(row.Number, out var held)
        && row.Scan is { } scan
        && string.Equals(held.Value, scan.Value, StringComparison.Ordinal)
        && string.Equals(held.Attribute, attribute, StringComparison.OrdinalIgnoreCase);

    private void OnBulkCreateChanged(object? sender, EventArgs e)
    {
        PreviewCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(ChangeTitle));
    }

    /// <summary>
    /// Create mode: marks every created account as handed out (<em>Kopiuj tabelę z hasłami</em>, <em>Kopiuj bez haseł</em>,
    /// the export with passwords), which clears the close guard (B4, docs/dev/phase3-bulk-create.md 2.7).
    /// </summary>
    internal void MarkPasswordsHandedOut()
    {
        foreach (var account in CreatedAccounts.Where(a => a.HasPassword))
        {
            account.WasHandedOut = true;
        }
    }

    private string? ValidateOperations()
    {
        if (Operations.Count > 1 && Operations.Any(o => o.Type == OperationType.Delete))
        {
            return Localizer[L.Batch.DeleteAlone];
        }

        foreach (var type in new[] { OperationType.Move, OperationType.Rename, OperationType.ResetPassword })
        {
            if (Operations.Count(o => o.Type == type) > 1)
            {
                return Localizer.Format(L.Batch.OnlyOnce, Localizer[DisplayNames.OperationTypeKey(type)]);
            }
        }

        return null;
    }

    /// <summary>
    /// Reads the names and types of the selected objects again: the Retry of the status line after a read that failed
    /// or was stopped.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanReloadTargets))]
    private Task ReloadTargetsAsync() => LoadTargetsAsync();

    private bool CanReloadTargets() => _targetsStatus is not null && !IsLoadingTargets && !IsSessionEnded;

    /// <summary>
    /// Objects mode: reads the names and types of the selected objects. It is the operation of the list of objects -
    /// the part of the first step in front of the window's status line - with Stop; a read that failed or was stopped
    /// is the state of that list for as long as it lasts, with Retry. Never throws.
    /// </summary>
    private async Task LoadTargetsAsync()
    {
        if (_targetsStatus is not { } status)
        {
            return;
        }

        var session = Session;
        if (session is null)
        {
            Error = NoSessionMessage;
            status.SetLasting(TargetsFailed(Error, ResultCode.None, retry: false));
            return;
        }

        using var reading = status.Begin(
            Localizer.Format(L.BatchStatus.ReadingTargets, TargetCount), new PageStatusLog(L.BatchStatus.ReadingTargets, TargetCount));
        var token = reading.Token;
        status.SetLasting(null);
        IsLoadingTargets = true;
        try
        {
            var dns = _request.TargetDns;
            var found = await Task.Run(() => DirectoryLookup.ReadManyAsync(session, dns, DirectoryItem.Attributes, token), token)
                .ConfigureAwait(true);
            if (reading.IsEnded)
            {
                // The window was closed, or its session ended.
                return;
            }

            var items = dns.Select(dn => found.TryGetValue(DnKey.For(dn), out var obj) ? DirectoryItem.From(obj, Localizer) : DirectoryItem.Unresolved(dn, Localizer)).ToList();
            Targets.ReplaceAll(items);
            TargetSummary = string.Join(", ", items
                .GroupBy(i => i.Kind)
                .OrderByDescending(g => g.Count())
                .Select(g => $"{Localizer.ObjectKindName(g.Key)}: {g.Count().ToString(Localizer.Culture)}"));

            // "3 objects · User: 2, Group: 1": the summary of the list, said in the status line.
            var count = PageStatusText.Objects(Localizer, items.Count);
            status.SetIdle(TargetSummary.Length == 0 ? count : $"{count} · {TargetSummary}");
            var kinds = items.Select(i => i.Kind).Where(k => k != ObjectKind.Unknown).Distinct().ToList();
            AttributeOptions = AttributeOption.ForKinds(session.Schema, Localizer, kinds.Count > 0 ? kinds : [ObjectKind.User]);
            foreach (var editor in Operations.OfType<AttributeOperationEditorViewModel>())
            {
                editor.AttributeOptions = AttributeOptions;
                editor.Revalidate();
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Stopped by the operator: the list says so until it is read again. Ended with the window or its session:
            // nothing to say.
            if (reading.IsCancelling)
            {
                status.SetLasting(PageStatus.Attention(
                    Localizer[L.BatchStatus.TargetsStopped],
                    new PageStatusLog(L.BatchStatus.TargetsStopped),
                    new PageStatusAction(Localizer[L.Common.Retry], ReloadTargetsCommand)));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Whatever the read failed with: the list keeps the objects without their names, and says why (the Retry
            // of the line runs this again - a command must not throw).
            Error = Errors.Translate(ex);
            status.SetLasting(TargetsFailed(Error, ResultCode.Of(ex), retry: true));
        }
        finally
        {
            IsLoadingTargets = false;
        }
    }

    /// <summary>"Could not read the selected objects: why. Press Retry to try again. (code)" - the state of the list.</summary>
    private PageStatus TargetsFailed(string reason, ResultCode code, bool retry) => PageStatus.Error(
        PageStatusText.Failure(Localizer[L.BatchStatus.TargetsFailed], reason, retry ? Localizer[L.Feedback.RetryNext] : null, code),
        new PageStatusLog(L.BatchStatus.TargetsFailed).WithCode(code),
        retry ? new PageStatusAction(Localizer[L.Common.Retry], ReloadTargetsCommand) : null);

    /// <summary>Renders a template for the first target (attributes are read on demand, once per new attribute).</summary>
    private async Task<string?> RenderSampleAsync(string template, CancellationToken cancellationToken)
    {
        var session = Session;
        if (session is null || _request.TargetDns.Count == 0)
        {
            return null;
        }

        var parsed = _engines.Templates.Parse(template);
        if (!parsed.IsValid)
        {
            return null;
        }

        try
        {
            var needed = parsed.ReferencedAttributes.Append(Attr.ObjectClass).Append(Attr.DisplayName).ToList();
            if (_sampleTarget is null || !needed.All(_sampleAttributes.Contains))
            {
                // The cache only claims the attributes once a read with them completed (a superseded read must
                // not leave attributes marked as read that the cached object does not have).
                var wanted = new HashSet<string>(_sampleAttributes, StringComparer.OrdinalIgnoreCase);
                wanted.UnionWith(needed);
                var dn = _request.TargetDns[0];
                string[] attributes = [.. wanted];
                var read = await Task.Run(() => session.GetAsync(dn, attributes, cancellationToken), cancellationToken).ConfigureAwait(true);
                if (read is null)
                {
                    return null;
                }

                _sampleTarget = read;
                _sampleAttributes.Clear();
                _sampleAttributes.UnionWith(wanted);
            }

            if (_sampleTarget is not { } target)
            {
                return null;
            }

            return _engines.Templates.Render(template, new TemplateContext
            {
                Attribute = target.GetStrings,
                DistinguishedName = target.DistinguishedName,
                Domain = session.Info.DomainDnsName,
                Counter = 1,
                Now = Services.Time.GetLocalNow(),
            });
        }
        catch (Exception ex) when (ex is FormatException or DirectoryException)
        {
            return null;
        }
    }
}
