using AdMng.Core.Directory;
using AdMng.Core.Sheets;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.MailAddresses;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Sheets;

/// <summary>The steps of the sheet editor.</summary>
public enum SheetStep
{
    /// <summary>The grid.</summary>
    Sheet,

    /// <summary>The change plan: preview, execution, results and undo.</summary>
    Preview,
}

/// <summary>
/// "Edit in a sheet" (docs/dev/p3-sheet-editor.md): the selected objects as rows, chosen attributes as columns, edited like a
/// sheet - typing, pasting from Excel, filling down, clearing, reverting, undo and redo. <em>Next</em> builds the change plan
/// from the changed cells and shows it in a <see cref="Changes.ChangePlanPreviewViewModel"/> (rule 5): the only way to write.
/// </summary>
/// <remarks>
/// <para><b>The sheet</b> (<see cref="SheetDocument"/> of Core) is the truth: the cell view models hold positions and read
/// from it, and every change goes through it, so the grid cannot show what would not be written. A value changed in the
/// directory since it was read is never overwritten without a decision: <em>Reload</em> marks the cell as a conflict, and
/// <em>Next</em> is off while one is left.</para>
/// <para><b>One status line</b> (<see cref="Status"/>): reading with Stop, what a paste did, why a read failed, at rest the
/// counts. While the plan is shown the line is the preview's (<see cref="PageStatusHolder.Front"/>), so closing during the
/// execution asks like every window.</para>
/// <para><b>Memory only</b> (rule 1): no value, name or DN is saved in the settings or reaches the diagnostic log, and the
/// chosen columns are not remembered.</para>
/// </remarks>
public sealed partial class SheetEditorViewModel : WindowViewModelBase, IHasPageStatus
{
    /// <summary>Objects between two reports of a read.</summary>
    internal const int ProgressStep = 100;

    private readonly BatchEngines _engines;
    private readonly SheetStart _start;
    private readonly AddressChecks _addressChecks;

    private bool _initialized;

    // What the first read left out: objects of another kind or gone, and names over the row limit.
    private int _leftOut;
    private int _overLimit;

    // Why there is no sheet.
    private ReadProblem _readProblem;
    private Exception? _readError;

    /// <param name="services">The dialog services of the connection window.</param>
    /// <param name="engines">The Core engines.</param>
    /// <param name="start">The objects of the sheet.</param>
    /// <param name="connector">
    /// The connector of the read-only global-catalog session in a multi-domain forest, for the address checks of the plan
    /// (docs/dev/p3-exchange-attributes.md 4); null = checked in this domain only there.
    /// </param>
    public SheetEditorViewModel(DialogServices services, BatchEngines engines, SheetStart start, IDirectoryConnector? connector = null)
        : base(services)
    {
        _engines = engines ?? throw new ArgumentNullException(nameof(engines));
        _start = start ?? throw new ArgumentNullException(nameof(start));
        _addressChecks = new AddressChecks(connector, services.Time);
        Status = new PageStatusHolder(Localizer, services.Dispatcher, services.Lists.StatusLog);
        UpdateLasting();
    }

    private enum ReadProblem
    {
        None,
        Stopped,
        Failed,
    }

    /// <summary>What the window says in its one status line.</summary>
    public PageStatusHolder Status { get; }

    public override string WindowTitle => Localizer[L.Sheet.Title];

    /// <summary>The header of the frozen name column.</summary>
    public string NameHeader => Localizer[L.Sheet.NameColumn];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSheetStep), nameof(IsPreviewStep), nameof(CanEdit))]
    public partial SheetStep Step { get; private set; }

    public bool IsSheetStep => Step == SheetStep.Sheet;

    public bool IsPreviewStep => Step == SheetStep.Preview;

    // ---- The sheet -------------------------------------------------------------------------------------------

    /// <summary>The sheet behind the grid; null until it was read whole.</summary>
    internal SheetDocument? Document { get; private set; }

    /// <summary>The sheet was read (it may hold no row, see <see cref="EmptyText"/>).</summary>
    public bool HasSheet => Document is not null;

    public BulkObservableCollection<SheetRowViewModel> Rows { get; } = [];

    /// <summary>The attribute columns; a new list when they change (the view rebuilds its columns).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<SheetColumnViewModel> Columns { get; private set; } = [];

    /// <summary>The attributes that can be added: those the rows' classes allow that are not columns yet, by friendly name.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<AttributeOption> AttributeChoices { get; private set; } = [];

    /// <summary>The LDAP name picked in <see cref="AttributeChoices"/>, or null.</summary>
    [ObservableProperty]
    public partial string? SelectedAttribute { get; set; }

    /// <summary>The objects are being read (the first time, again, or one column).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    public partial bool IsLoading { get; private set; }

    /// <summary><em>Next</em> is checking the changes.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    public partial bool IsBusy { get; private set; }

    /// <summary>The cells can be edited (the grid is read-only otherwise).</summary>
    public bool CanEdit => Document is not null && !IsLoading && !IsBusy && !IsSessionEnded && Session is not null && Step == SheetStep.Sheet;

    /// <summary>What the grid says when the sheet holds no row; empty otherwise.</summary>
    [ObservableProperty]
    public partial string EmptyText { get; private set; } = string.Empty;

    /// <summary>The marks of the whole sheet.</summary>
    [ObservableProperty]
    public partial SheetCounts Counts { get; private set; }

    /// <summary>
    /// A cell editor is open (the view says). <em>Next</em> stays on meanwhile: the typed value is not in the sheet until it
    /// is committed, and the view commits it before <em>Next</em> runs.
    /// </summary>
    [ObservableProperty]
    public partial bool IsCellBeingEdited { get; set; }

    /// <summary>Stops the running read or check (the status line's Stop).</summary>
    public IRelayCommand StopCommand => Status.CancelCommand;

    /// <summary>Reads the sheet. Never throws; a stopped or failed read shows no sheet and can be run again.</summary>
    public override Task InitializeAsync()
    {
        if (_initialized || Session is null)
        {
            UpdateLasting();
            return Task.CompletedTask;
        }

        _initialized = true;
        return ReadAsync();
    }

    /// <summary>
    /// <em>Reload</em> (F5): every column again by <c>objectGUID</c>; edits stay, a value changed in the directory becomes a
    /// conflict. Without a sheet (the first read stopped or failed) it reads it.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanReload))]
    private Task ReloadAsync() => Document is null ? ReadAsync() : ReadAgainAsync();

    private bool CanReload() =>
        _initialized && !IsLoading && !IsBusy && !IsSessionEnded && Session is not null && Step == SheetStep.Sheet;

    [RelayCommand(CanExecute = nameof(CanAddColumn))]
    private async Task AddColumnAsync()
    {
        if (!CanAddColumn() || Document is not { } document || Session is not { } session || SelectedAttribute is not { } attribute)
        {
            return;
        }

        var name = Localizer.AttributeName(attribute, session.Schema);
        using var reading = Status.Begin(Localizer.Format(L.Sheet.ReadingColumn, name), new PageStatusLog(L.Sheet.ReadingColumn));
        var token = reading.Token;
        IsLoading = true;
        try
        {
            var read = SheetReader.ReadAgainAsync(session, document.ObjectGuids, [attribute], token);
            var objects = await CollectAsync(read, null, token).ConfigureAwait(true);
            if (!IsStillWanted(reading, session, token))
            {
                return;
            }

            var found = objects.Select(o => o.ObjectGuid).ToHashSet();
            var missing = document.ObjectGuids.Count(id => !found.Contains(id));
            document.AddColumn(attribute, objects);
            foreach (var row in Rows)
            {
                row.SetColumns(document.ColumnCount);
            }

            RebuildColumns();
            UpdateCounts();
            var added = Localizer.Format(L.Sheet.ColumnAdded, name);
            if (missing > 0)
            {
                reading.CompleteAttention(
                    added + " " + Localizer.Format(L.Sheet.ColumnNotRead, missing), new PageStatusLog(L.Sheet.ColumnNotRead, missing));
            }
            else
            {
                reading.CompleteDone(added, new PageStatusLog(L.Sheet.ColumnAdded));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || IsSessionEnded))
        {
            if (!IsSessionEnded && !IsDisposed && reading.IsCancelling)
            {
                reading.CompleteAttention(Localizer[L.Sheet.ColumnStopped], new PageStatusLog(L.Sheet.ColumnStopped));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var code = ResultCode.Of(ex);
            reading.CompleteError(
                PageStatusText.Failure(Localizer.Format(L.Sheet.ColumnFailed, name), Errors.Translate(ex), null, code),
                new PageStatusLog(L.Sheet.ColumnFailed).WithCode(code));
        }
        finally
        {
            IsLoading = false;
        }
    }

    private bool CanAddColumn() => CanEdit && Columns.Count < SheetAttributes.MaxColumns && SelectedAttribute is { } attribute
        && AttributeChoices.Any(c => c.LdapName == attribute);

    /// <summary>Removes a column with its changes (asked first when it has some). The undo history is cleared.</summary>
    [RelayCommand(CanExecute = nameof(CanRemoveColumn))]
    private async Task RemoveColumnAsync(SheetColumnViewModel? column)
    {
        if (!CanRemoveColumn(column) || Document is not { } document || column is null)
        {
            return;
        }

        var changes = ChangedCellsIn(column.Index);
        if (changes > 0 && !await Services.Dialogs.ConfirmAsync(
                WindowTitle, Localizer.Format(L.Sheet.RemoveColumnQuestion, column.Header, changes), destructive: true).ConfigureAwait(true))
        {
            return;
        }

        // The window stays usable under the question.
        if (!CanRemoveColumn(column) || !ReferenceEquals(Document, document))
        {
            return;
        }

        document.RemoveColumn(column.Index);
        foreach (var key in _written.Keys.Where(k => k.Attribute == column.Attribute).ToList())
        {
            _written.Remove(key);
        }

        // The columns first: the view drops the last grid column before the rows lose its cell.
        RebuildColumns();
        foreach (var row in Rows)
        {
            row.SetColumns(document.ColumnCount);
        }

        UpdateCounts();
        Status.Clear();
        NotifyCommands();
    }

    private bool CanRemoveColumn(SheetColumnViewModel? column) => CanEdit && column is not null && Columns.Contains(column);

    protected override void OnSessionEnded()
    {
        // A read or a check that still runs says nothing any more; the line says for good that the session ended.
        Status.Operation?.Dispose();
        _addressChecks.Dispose();
        UpdateLasting();
        OnPropertyChanged(nameof(CanEdit));
        NotifyCommands();
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        OnPropertyChanged(nameof(NameHeader));
        var schema = Session?.Schema ?? OpenedSessionSchema;
        foreach (var column in Columns)
        {
            column.Header = Localizer.AttributeName(column.Attribute, schema);
        }

        UpdateAttributeChoices();
        foreach (var cell in Rows.SelectMany(r => r.Cells))
        {
            cell.Refresh();
        }

        UpdateEmptyText();
        UpdateCounts();
        UpdateLasting();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Status.Operation?.Dispose();
            _addressChecks.Dispose();
            Status.Front = null;
            ClosePreview();

            // The values live only as long as the window.
            Document = null;
            _written.Clear();
            Rows.ReplaceAll([]);
            Columns = [];
            AttributeChoices = [];
        }

        base.Dispose(disposing);
    }

    /// <summary>Counts only: no name, DN or value.</summary>
    public override string ToString() => $"Sheet editor ({Step}, {Rows.Count} rows, {Columns.Count} columns)";

    // ---- Reading ---------------------------------------------------------------------------------------------

    /// <summary>The first read: the rows of the selection with the default columns their classes allow.</summary>
    private async Task ReadAsync()
    {
        if (Session is not { } session || IsLoading || IsSessionEnded || IsDisposed || Document is not null)
        {
            return;
        }

        _readProblem = ReadProblem.None;
        _readError = null;
        UpdateLasting();

        var names = _start.DistinguishedNames;
        var total = Math.Min(names.Count, SheetAttributes.MaxRows);
        using var reading = Status.Begin(Localizer[L.Sheet.Reading], new PageStatusLog(L.Sheet.Reading));
        var token = reading.Token;
        IsLoading = true;
        try
        {
            var schema = session.Schema;
            var read = SheetReader.ReadAsync(session, names, SheetAttributes.DefaultReadAttributes(schema), token);
            var objects = await CollectAsync(read, count => Report(reading, L.Sheet.ReadingProgress, count, total), token)
                .ConfigureAwait(true);
            var document = await Task.Run(
                () => new SheetDocument(objects, SheetAttributes.DefaultColumns(objects.Select(o => o.ObjectClasses), schema), schema),
                token).ConfigureAwait(true);
            if (!IsStillWanted(reading, session, token))
            {
                return;
            }

            _leftOut = total - document.RowCount;
            _overLimit = names.Count - total;
            Show(document);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || IsSessionEnded))
        {
            // Stopped by the operator: no sheet is shown. Closed or the session ended: nothing to say (also for the error a
            // closed connection raises while a search runs).
            if (!IsSessionEnded && !IsDisposed && reading.IsCancelling)
            {
                _readProblem = ReadProblem.Stopped;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _readProblem = ReadProblem.Failed;
            _readError = ex;
        }
        finally
        {
            IsLoading = false;
            UpdateLasting();
        }
    }

    /// <summary><em>Reload</em>: every column again. A stopped or failed one changes nothing.</summary>
    private async Task ReadAgainAsync()
    {
        if (Session is not { } session || Document is not { } document || IsLoading || IsSessionEnded || IsDisposed)
        {
            return;
        }

        var ids = document.ObjectGuids;
        string[] columns = [.. document.Columns];
        using var reading = Status.Begin(Localizer[L.Sheet.ReadingAgain], new PageStatusLog(L.Sheet.ReadingAgain));
        var token = reading.Token;
        IsLoading = true;
        try
        {
            var read = SheetReader.ReadAgainAsync(session, ids, columns, token);
            var objects = await CollectAsync(read, count => Report(reading, L.Sheet.ReadingAgainProgress, count, ids.Count), token)
                .ConfigureAwait(true);
            if (!IsStillWanted(reading, session, token))
            {
                return;
            }

            var gone = document.Rebase(objects);

            // What was written is the value read now: nothing is left to remember of it.
            _written.Clear();
            _executed = false;
            if (gone > 0)
            {
                Rows.ReplaceAll(CreateRows(document));
                UpdateEmptyText();
            }
            else
            {
                foreach (var row in Rows)
                {
                    row.Refresh();
                }
            }

            UpdateAttributeChoices();
            UpdateCounts();
            CompleteReload(reading, gone, Counts.ConflictCells);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || IsSessionEnded))
        {
            if (!IsSessionEnded && !IsDisposed && reading.IsCancelling)
            {
                reading.CompleteAttention(Localizer[L.Sheet.ReloadStopped], new PageStatusLog(L.Sheet.ReloadStopped), ReadAgainAction());
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var code = ResultCode.Of(ex);
            reading.CompleteError(
                PageStatusText.Failure(Localizer[L.Sheet.ReloadFailed], Errors.Translate(ex), Localizer[L.Feedback.RetryNext], code),
                new PageStatusLog(L.Sheet.ReloadFailed).WithCode(code),
                ReadAgainAction());
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void CompleteReload(OperationScope reading, int gone, int conflicts)
    {
        var parts = new List<string> { Localizer[L.Sheet.Reloaded] };
        if (gone > 0)
        {
            parts.Add(Localizer.Format(L.Sheet.RowsGone, gone));
        }

        if (conflicts > 0)
        {
            parts.Add(Localizer.Format(L.Sheet.ConflictsFound, conflicts));
        }

        var log = new PageStatusLog(L.Sheet.Reloaded, gone, conflicts);
        if (gone > 0 || conflicts > 0)
        {
            reading.CompleteAttention(string.Join(" ", parts), log);
        }
        else
        {
            reading.CompleteDone(string.Join(" ", parts), log);
        }
    }

    /// <summary>The objects of a read, enumerated on a worker thread; <paramref name="progress"/> hears every 100 of them.</summary>
    private static Task<List<SheetObject>> CollectAsync(IAsyncEnumerable<SheetObject> read, Action<int>? progress, CancellationToken token) =>
        Task.Run(
            async () =>
            {
                var objects = new List<SheetObject>();
                await foreach (var obj in read.ConfigureAwait(false))
                {
                    objects.Add(obj);
                    if (objects.Count % ProgressStep == 0)
                    {
                        progress?.Invoke(objects.Count);
                    }
                }

                token.ThrowIfCancellationRequested();
                return objects;
            },
            token);

    private void Report(OperationScope reading, string key, int done, int total) => reading.Report(
        Localizer.Format(key, PageStatusText.Progress(Localizer, done, total)),
        PageProgress.Of(done, total),
        new PageStatusLog(key, done, total));

    /// <summary>
    /// True when a finished read may still be shown: the window is open, its session is the one that read it and the operator
    /// did not stop it while its last objects arrived (that stop counts - the caller's catch says so).
    /// </summary>
    private bool IsStillWanted(OperationScope reading, IDirectorySession session, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return !IsDisposed && !reading.IsEnded && ReferenceEquals(Session, session);
    }

    // ---- What is shown ---------------------------------------------------------------------------------------

    private void Show(SheetDocument document)
    {
        Document = document;
        RebuildColumns();
        Rows.ReplaceAll(CreateRows(document));
        UpdateEmptyText();
        UpdateCounts();
        OnPropertyChanged(nameof(HasSheet));
        OnPropertyChanged(nameof(CanEdit));
        NotifyCommands();
    }

    private IEnumerable<SheetRowViewModel> CreateRows(SheetDocument document) =>
        [.. Enumerable.Range(0, document.RowCount).Select(i => new SheetRowViewModel(this, i, document.ColumnCount))];

    private void RebuildColumns()
    {
        if (Document is not { } document)
        {
            Columns = [];
            return;
        }

        var schema = Session?.Schema ?? OpenedSessionSchema;
        Columns = [.. document.Columns.Select((attribute, i) => new SheetColumnViewModel(i, attribute, Localizer.AttributeName(attribute, schema)))];
        UpdateAttributeChoices();
    }

    private void UpdateAttributeChoices()
    {
        var chosen = SelectedAttribute;
        if (Document is not { } document || (Session?.Schema ?? OpenedSessionSchema) is not { } schema)
        {
            AttributeChoices = [];
        }
        else
        {
            var classes = Enumerable.Range(0, document.RowCount).Select(i => document.Object(i).ObjectClasses);
            var comparer = StringComparer.Create(Localizer.Culture, ignoreCase: true);
            AttributeChoices =
            [
                .. SheetAttributes.Offered(classes, schema)
                    .Where(a => !document.Columns.Contains(a, StringComparer.OrdinalIgnoreCase))
                    .Select(a => new AttributeOption(a, Localizer.AttributeName(a, schema)))
                    .OrderBy(o => o.DisplayName, comparer),
            ];
        }

        SelectedAttribute = AttributeChoices.Any(c => c.LdapName == chosen) ? chosen : null;

        // A combo box loses its selection when its items are replaced: it reads the value again.
        OnPropertyChanged(nameof(SelectedAttribute));
        AddColumnCommand.NotifyCanExecuteChanged();
    }

    private void UpdateEmptyText() =>
        EmptyText = Document is { RowCount: 0 } ? Localizer[L.Sheet.NoRows] : string.Empty;

    /// <summary>
    /// The state of the window that lasts: its session ended, there is none, or the sheet could not be read. None while the
    /// plan is shown: the line is the preview's then, which says itself that its session ended.
    /// </summary>
    private void UpdateLasting() => Status.SetLasting(Preview is not null
        ? null
        : SessionEndedStatus
            ?? (Session is null ? PageStatus.Error(NoSessionMessage, new PageStatusLog(L.Errors.NotConnected), canClose: false) : null)
            ?? ReadProblemStatus());

    private PageStatus? ReadProblemStatus()
    {
        if (_readProblem == ReadProblem.Stopped)
        {
            return PageStatus.Attention(
                Localizer[L.Sheet.ReadStopped], new PageStatusLog(L.Sheet.ReadStopped), ReadAgainAction(), canClose: false);
        }

        if (_readProblem == ReadProblem.Failed && _readError is { } error)
        {
            var code = ResultCode.Of(error);
            return PageStatus.Error(
                PageStatusText.Failure(Localizer[L.Sheet.ReadFailed], Errors.Translate(error), Localizer[L.Feedback.RetryNext], code),
                new PageStatusLog(L.Sheet.ReadFailed).WithCode(code),
                ReadAgainAction(),
                canClose: false);
        }

        return null;
    }

    private PageStatusAction ReadAgainAction() => new(Localizer[L.Sheet.ReadAgain], ReloadCommand);

    private void NotifyCommands()
    {
        ReloadCommand.NotifyCanExecuteChanged();
        AddColumnCommand.NotifyCanExecuteChanged();
        RemoveColumnCommand.NotifyCanExecuteChanged();
        NotifyCellCommands();
        NextCommand.NotifyCanExecuteChanged();
        BackCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsLoadingChanged(bool value) => NotifyCommands();

    partial void OnIsBusyChanged(bool value) => NotifyCommands();

    partial void OnStepChanged(SheetStep value) => NotifyCommands();

    partial void OnSelectedAttributeChanged(string? value) => AddColumnCommand.NotifyCanExecuteChanged();

    partial void OnIsCellBeingEditedChanged(bool value) => NextCommand.NotifyCanExecuteChanged();
}
