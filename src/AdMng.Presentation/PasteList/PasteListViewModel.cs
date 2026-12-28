using AdMng.Core.Batch.Creation;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.PasteList;
using AdMng.Presentation.BulkCreate;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.PasteList;

/// <summary>Whether a lookup of the rows shown ran (a window that hosts the list compares only what was looked up).</summary>
internal enum PasteListLookupState
{
    /// <summary>No lookup of these rows: a new list, other options, or none yet.</summary>
    NotRun,

    /// <summary>A lookup was stopped or failed: some rows may have no result.</summary>
    Incomplete,

    /// <summary>A lookup ran to the end.</summary>
    Completed,
}

/// <summary>
/// "Paste a list" (docs/dev/p3-paste-list.md 8): a text or a file of logon names, UPNs, e-mail addresses, employee IDs,
/// names or DNs; for a table the column (or every cell); what the list holds and the object types; <em>Find</em> looks the
/// entries up on the window's domain controller and shows every one as found, ambiguous (the operator chooses), not found,
/// not valid, of another domain or not checked; the chosen objects go to the basket.
/// </summary>
/// <remarks>
/// <para>The text, the rows and their objects are in memory only (rule 1): nothing is written, no name or value reaches the
/// diagnostic log. A change of the list, of the column or of the options drops the results (the rows are
/// <em>not checked</em> again), and they go with the window or its session.</para>
/// <para>Members are UI-thread members; the text is read and the lookup runs off the UI thread.</para>
/// </remarks>
public sealed partial class PasteListViewModel : WindowViewModelBase, IHasPageStatus
{
    /// <summary><see cref="SelectedColumn"/> of a table read cell by cell (and of a list, which has no columns).</summary>
    public const int EveryCell = -1;

    private readonly BasketService _basket;
    private readonly SerialCancellation _reading = new();

    // Which row found each object first ("same object as row n").
    private readonly Dictionary<Guid, int> _firstRowById = [];
    private readonly IReadOnlyList<string> _confidential;

    private ListInput? _input;
    private ListEntries? _entries;

    // Set while the window fills its own controls: their change handlers do nothing then.
    private bool _syncing;

    // Changes with every new set of rows or results: a lookup that started before it leaves them alone.
    private int _generation;

    // Changes with every new list being read: a file that was still loading then does not replace it.
    private int _inputVersion;

    // The loads of a file so far, and the list the latest one will replace while it reads (null: none reads).
    private int _fileLoads;
    private int? _fileReplaces;

    public PasteListViewModel(DialogServices services, BasketService basket)
        : base(services)
    {
        _basket = basket ?? throw new ArgumentNullException(nameof(basket));
        _confidential = Session is { } session ? ListLookup.ConfidentialAttributes(session.Schema) : [];
        Status = new PageStatusHolder(Localizer, services.Dispatcher, services.Lists.StatusLog);

        _syncing = true;
        IncludeUsers = IncludeComputers = IncludeGroups = IncludeContacts = true;
        RefreshOptions();
        _syncing = false;

        _basket.Changed += OnBasketChanged;
        UpdateNotes();
        UpdateLasting();
    }

    // ---- For a window that hosts the list (group synchronisation) ------------------------------------------------

    /// <summary>Raised on the UI thread when the rows, their results or the chosen candidates changed.</summary>
    internal event EventHandler? ResultsChanged;

    /// <summary>The list as it was read last, with what was left out of it; null before the first read.</summary>
    internal ListEntries? ReadEntries => _entries;

    /// <summary>Whether a lookup of the rows shown ran, and whether it ran to the end.</summary>
    internal PasteListLookupState LookupState { get; private set; }

    public override string WindowTitle => Localizer[L.PasteList.Title];

    /// <inheritdoc/>
    public PageStatusHolder Status { get; }

    // ---- The list --------------------------------------------------------------------------------------------

    /// <summary>The typed or pasted text; a change replaces a loaded file.</summary>
    [ObservableProperty]
    public partial string Text { get; set; } = string.Empty;

    /// <summary>The loaded file (the name only); null while the text is the list.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FileNote))]
    public partial string? FileName { get; private set; }

    public string FileNote => FileName is { } name ? Localizer.Format(L.PasteList.FromFile, name) : string.Empty;

    /// <summary>The list is being read (its column and header choices are not current yet).</summary>
    [ObservableProperty]
    public partial bool IsReading { get; private set; }

    /// <summary>At least two columns and two lines: the operator picks a column or every cell.</summary>
    [ObservableProperty]
    public partial bool IsTable { get; private set; }

    /// <summary><see cref="EveryCell"/> and the columns of a table that may be read (never a password column).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<Option<int>> ColumnChoices { get; private set; } = [];

    [ObservableProperty]
    public partial int SelectedColumn { get; set; } = EveryCell;

    /// <summary>The first line of a table is its header (detected; the operator can change it).</summary>
    [ObservableProperty]
    public partial bool UseHeader { get; set; }

    /// <summary>What was left out of the list, and what is not searched.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> Notes { get; private set; } = [];

    // ---- What to look up ----------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial IReadOnlyList<Option<ListContent>> Contents { get; private set; } = [];

    /// <summary>What the list holds; <em>Automatic</em> decides per entry by its shape.</summary>
    [ObservableProperty]
    public partial ListContent Content { get; set; }

    [ObservableProperty]
    public partial bool IncludeUsers { get; set; }

    [ObservableProperty]
    public partial bool IncludeComputers { get; set; }

    [ObservableProperty]
    public partial bool IncludeGroups { get; set; }

    [ObservableProperty]
    public partial bool IncludeContacts { get; set; }

    /// <summary>The chosen object types.</summary>
    public ExtractionObjectTypes Types =>
        (IncludeUsers ? ExtractionObjectTypes.Users : 0)
        | (IncludeComputers ? ExtractionObjectTypes.Computers : 0)
        | (IncludeGroups ? ExtractionObjectTypes.Groups : 0)
        | (IncludeContacts ? ExtractionObjectTypes.Contacts : 0);

    // ---- The rows ------------------------------------------------------------------------------------------------

    public BulkObservableCollection<PasteListRowViewModel> Rows { get; } = [];

    /// <summary>The entries are being looked up.</summary>
    [ObservableProperty]
    public partial bool IsFinding { get; private set; }

    /// <summary>The list and the options can be changed.</summary>
    public bool CanEdit => !IsFinding && !IsSessionEnded;

    /// <summary>The counts of the rows (also the status line at rest).</summary>
    [ObservableProperty]
    public partial string Totals { get; private set; } = string.Empty;

    /// <summary>The number of objects in the basket of this connection window.</summary>
    public int BasketCount => _basket.Count;

    /// <summary>"Basket (3)…": the button that opens the basket window.</summary>
    public string BasketText => Localizer.Format(L.PasteList.OpenBasket, BasketCount);

    /// <summary>The sentence of an empty list of rows; empty while there are rows or the list is being read.</summary>
    public string EmptyMessage => Rows.Count == 0 && !IsReading && !IsDisposed ? Localizer[L.PasteList.EmptyHint] : string.Empty;

    /// <summary>The background read of the list (tests await it).</summary>
    internal Task PendingRead { get; private set; } = Task.CompletedTask;

    /// <summary>Tests hold the read of a file here.</summary>
    internal Func<Task>? BeforeFileRead { get; set; }

    /// <summary>A file is being read that will replace the list: <em>Find</em> waits for it.</summary>
    private bool IsFileComing => _fileReplaces == _inputVersion;

    /// <summary>
    /// The list shown is about to be replaced (it is being read, or a file is being loaded), so what was looked up must not be
    /// acted on. A window that hosts the list hears of a change through <c>PropertyChanged</c>.
    /// </summary>
    internal bool IsBeingReplaced => IsReading || IsFileComing;

    /// <summary>Counts only: no entry, name, DN or file name.</summary>
    public override string ToString() => $"Paste a list ({Rows.Count} rows, {(IsFinding ? "finding" : "idle")})";

    // ---- Paste and load ------------------------------------------------------------------------------------------

    /// <summary><em>Paste</em>: the clipboard's table formats (a pasted Excel range keeps its columns).</summary>
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task PasteAsync()
    {
        var content = Services.Clipboard.ReadTable();
        if (content is null
            || (string.IsNullOrWhiteSpace(content.Text) && content.CfHtml is not { Length: > 0 } && string.IsNullOrWhiteSpace(content.CfHtmlText)))
        {
            Status.Show(PageStatus.Attention(Localizer[L.PasteList.ClipboardEmpty], new PageStatusLog(L.PasteList.ClipboardEmpty)));
            return;
        }

        SetText(content.Text ?? string.Empty);
        FileName = null;
        PendingRead = ReadInputAsync(() => ListInput.FromClipboard(content.Text, content.CfHtml, content.CfHtmlText), column: null);
        await PendingRead.ConfigureAwait(true);
    }

    /// <summary><em>Load file…</em>: <c>.txt</c>, <c>.csv</c> or <c>.xlsx</c> up to 50 MiB, read off the UI thread.</summary>
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task LoadFileAsync()
    {
        var path = await Services.Files.OpenFileAsync(
            Localizer[L.PasteList.OpenFileTitle],
            [new FileFilter(Localizer[L.PasteList.FileFilter], "*.txt;*.csv;*.xlsx")]).ConfigureAwait(true);
        if (path is null || IsDisposed || !CanEdit)
        {
            return;
        }

        var name = Path.GetFileName(path);
        using var reading = Status.Begin(Localizer.Format(L.PasteList.ReadingFile, name), new PageStatusLog(L.PasteList.ReadingFile));
        var token = reading.Token;
        var version = _inputVersion;
        var load = ++_fileLoads;
        _fileReplaces = version;
        OnPropertyChanged(nameof(IsBeingReplaced));
        NotifyCommands();
        try
        {
            var ansiCodePage = Services.Regional.AnsiCodePage;
            var hold = BeforeFileRead;

            // The read cannot be interrupted: Stop gives control back at once and the thread finishes it.
            var input = await Task.Run(
                async () =>
                {
                    if (hold is not null)
                    {
                        await hold().ConfigureAwait(false);
                    }

                    return await ReadFileAsync(path, ansiCodePage).ConfigureAwait(false);
                },
                token).WaitOrAbandonAsync(token).ConfigureAwait(true);
            // Typed or pasted while the file was read: that list is the newer one.
            if (IsDisposed || reading.IsEnded || version != _inputVersion)
            {
                return;
            }

            if (input is null)
            {
                CompleteFileError(reading, L.PasteList.FileTooLarge, Localizer.Format(L.PasteList.FileTooLarge, BulkSourceViewModel.MaxFileBytes / (1024 * 1024)));
                return;
            }

            SetText(string.Empty);
            FileName = name;
            PendingRead = ReadInputAsync(() => input, column: null);
            await PendingRead.ConfigureAwait(true);
            reading.Complete(null);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Stopped by the operator: the list that was there stays.
        }
        catch (InvalidDataException)
        {
            CompleteFileError(reading, L.PasteList.NotAWorkbook, Localizer[L.PasteList.NotAWorkbook]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            CompleteFileError(reading, L.PasteList.ReadFileFailed, Errors.Translate(ex));
        }
        finally
        {
            if (load == _fileLoads)
            {
                _fileReplaces = null;
                OnPropertyChanged(nameof(IsBeingReplaced));
                NotifyCommands();
            }
        }
    }

    private void CompleteFileError(OperationScope reading, string key, string reason) =>
        reading.CompleteError(PageStatusText.Failure(Localizer[L.PasteList.ReadFileFailed], reason), new PageStatusLog(key));

    private static async Task<ListInput?> ReadFileAsync(string path, int ansiCodePage)
    {
        var info = new FileInfo(path);
        if (info.Length > BulkSourceViewModel.MaxFileBytes)
        {
            return null;
        }

        if (string.Equals(info.Extension, ".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            return ListInput.FromXlsx(await File.ReadAllBytesAsync(path).ConfigureAwait(false));
        }

        var text = await CsvFiles.ReadTextAsync(path, ansiCodePage).ConfigureAwait(false);
        return string.Equals(info.Extension, ".csv", StringComparison.OrdinalIgnoreCase)
            ? ListInput.FromCsv(text)
            : ListInput.FromClipboard(text);
    }

    // ---- Reading the list ----------------------------------------------------------------------------------------

    partial void OnTextChanged(string value)
    {
        if (_syncing || IsDisposed)
        {
            return;
        }

        FileName = null;
        PendingRead = ReadInputAsync(() => ListInput.FromClipboard(value), column: null);
    }

    partial void OnSelectedColumnChanged(int value)
    {
        if (!_syncing && !IsDisposed && _input is { IsTable: true } input)
        {
            PendingRead = ReadInputAsync(() => input, value);
        }
    }

    partial void OnUseHeaderChanged(bool value)
    {
        if (!_syncing && !IsDisposed && _input is { IsTable: true } input)
        {
            var column = SelectedColumn;
            PendingRead = ReadInputAsync(() => input.With(value ? HeaderMode.FirstRowIsHeader : HeaderMode.NoHeader), column);
        }
    }

    private void SetText(string text)
    {
        _syncing = true;
        Text = text;
        _syncing = false;
    }

    /// <summary>Reads the cells and the entries off the UI thread; the latest request wins.</summary>
    /// <param name="read">Gives the input.</param>
    /// <param name="column">The column, <see cref="EveryCell"/>, or null for the default one of the table.</param>
    private async Task ReadInputAsync(Func<ListInput> read, int? column)
    {
        _inputVersion++;
        var token = _reading.Next();
        IsReading = true;
        try
        {
            var (input, chosen, entries) = await Task.Run(
                () =>
                {
                    var input = read();
                    var chosen = !input.IsTable ? EveryCell
                        : column is { } c && c < input.Table.Columns.Count ? c
                        : input.IsPasswordColumn(input.DefaultColumn) ? EveryCell
                        : input.DefaultColumn;
                    return (input, chosen, input.Read(chosen == EveryCell ? null : chosen));
                },
                token).ConfigureAwait(true);
            if (_reading.IsCurrent(token) && !IsDisposed)
            {
                ShowInput(input, chosen, entries);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // A newer text replaced this read.
        }
        finally
        {
            if (_reading.IsCurrent(token))
            {
                IsReading = false;
            }
        }
    }

    private void ShowInput(ListInput input, int column, ListEntries entries)
    {
        _input = input;
        _entries = entries;
        _syncing = true;
        try
        {
            IsTable = input.IsTable;
            ColumnChoices = BuildColumnChoices(input);
            SelectedColumn = column;
            UseHeader = input.HasHeader;
        }
        finally
        {
            _syncing = false;
        }

        // A combo box loses its selection when its items are replaced: it reads the value again.
        OnPropertyChanged(nameof(SelectedColumn));

        // A lookup of the former list says nothing about this one; an earlier message neither.
        if (IsFinding)
        {
            Status.Operation?.Cancel();
        }
        else if (!Status.IsWorking)
        {
            Status.Clear();
        }

        ReplaceRows(entries.Entries);
        UpdateNotes();
    }

    private IReadOnlyList<Option<int>> BuildColumnChoices(ListInput input)
    {
        if (!input.IsTable)
        {
            return [];
        }

        var choices = new List<Option<int>> { new(EveryCell, Localizer[L.PasteList.EveryCell]) };
        foreach (var column in input.Table.Columns)
        {
            if (!input.IsPasswordColumn(column.Index))
            {
                choices.Add(new(column.Index, column.Header.Length > 0 ? column.Header : Localizer.Format(L.PasteList.ColumnLetter, column.Letter)));
            }
        }

        return choices;
    }

    private void RefreshOptions()
    {
        var content = Content;
        Contents = [.. Enum.GetValues<ListContent>().Select(c => new Option<ListContent>(c, Localizer[ContentKey(c)]))];
        Content = content;
        OnPropertyChanged(nameof(Content));
        if (_input is { } input)
        {
            ColumnChoices = BuildColumnChoices(input);
            OnPropertyChanged(nameof(SelectedColumn));
        }
    }

    private static string ContentKey(ListContent content) => content switch
    {
        ListContent.LogonName => L.PasteList.ContentLogonName,
        ListContent.Upn => L.PasteList.ContentUpn,
        ListContent.Mail => L.PasteList.ContentMail,
        ListContent.EmployeeId => L.PasteList.ContentEmployeeId,
        ListContent.Name => L.PasteList.ContentName,
        ListContent.DistinguishedName => L.PasteList.ContentDistinguishedName,
        _ => L.PasteList.ContentAutomatic,
    };

    private void UpdateNotes()
    {
        var notes = new List<string>();
        if (_entries is { } read)
        {
            Add(L.PasteList.NoteRepeats, read.Entries.Sum(e => e.Count - 1));
            if (read.HeaderWordDropped)
            {
                notes.Add(Localizer[L.PasteList.NoteHeaderWord]);
            }

            if (read.DroppedEntries > 0)
            {
                notes.Add(Localizer.Format(L.PasteList.NoteDroppedEntries, ListInput.MaxEntries, read.DroppedEntries));
            }

            Add(L.PasteList.NoteDroppedRows, read.DroppedRows);
            Add(L.PasteList.NoteDroppedColumns, read.DroppedColumns);
            Add(L.PasteList.NoteCutCells, read.CutCells);
            Add(L.PasteList.NotePasswordColumns, read.PasswordColumns);
            Add(L.PasteList.NoteErrorCells, read.ErrorCells);
            Add(L.PasteList.NoteHiddenRows, read.HiddenRows);
            Add(L.PasteList.NoteOtherSheets, read.OtherSheets);
        }

        if (_confidential.Count > 0)
        {
            var schema = OpenedSessionSchema;
            notes.Add(Localizer.Format(
                L.PasteList.NoteConfidential, string.Join(", ", _confidential.Select(a => Localizer.AttributeName(a, schema)))));
        }

        Notes = notes;

        void Add(string key, int count)
        {
            if (count > 0)
            {
                notes.Add(Localizer.Format(key, count));
            }
        }
    }

    // ---- Rows and results ----------------------------------------------------------------------------------------

    private void ReplaceRows(IReadOnlyList<ListEntry> entries)
    {
        _generation++;
        LookupState = PasteListLookupState.NotRun;
        _firstRowById.Clear();
        Rows.ReplaceAll(entries.Select((e, i) => new PasteListRowViewModel(i + 1, e, Localizer, OnChoiceChanged)).ToList());
        OnPropertyChanged(nameof(EmptyMessage));
        UpdateTotals();
        NotifyCommands();
        ResultsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Every row is <em>not checked</em> again.</summary>
    private void ResetResults()
    {
        _generation++;
        LookupState = PasteListLookupState.NotRun;
        _firstRowById.Clear();
        foreach (var row in Rows)
        {
            row.Reset();
        }

        UpdateTotals();
        NotifyCommands();
        ResultsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateTotals()
    {
        if (Rows.Count == 0)
        {
            Totals = string.Empty;
            Status.SetIdle(null);
            return;
        }

        var counts = Rows.GroupBy(r => r.State).ToDictionary(g => g.Key, g => g.Count());
        var parts = new List<string> { Localizer.Format(L.PasteList.TotalEntries, Rows.Count) };
        Add(PasteListRowState.Found, L.PasteList.TotalFound);
        Add(PasteListRowState.Ambiguous, L.PasteList.TotalAmbiguous);
        Add(PasteListRowState.NotFound, L.PasteList.TotalNotFound);
        Add(PasteListRowState.NotValid, L.PasteList.TotalNotValid);
        Add(PasteListRowState.OtherDomain, L.PasteList.TotalOtherDomain);

        // Before a lookup every row is not checked: saying so would only repeat the number of entries.
        if (counts.Keys.Any(s => s != PasteListRowState.NotChecked))
        {
            Add(PasteListRowState.NotChecked, L.PasteList.TotalNotChecked);
        }

        Totals = string.Join(" ", parts);
        Status.SetIdle(Totals);

        void Add(PasteListRowState state, string key)
        {
            if (counts.GetValueOrDefault(state) is > 0 and var count)
            {
                parts.Add(Localizer.Format(key, count));
            }
        }
    }

    partial void OnContentChanged(ListContent value) => OnOptionsChanged();

    partial void OnIncludeUsersChanged(bool value) => OnOptionsChanged();

    partial void OnIncludeComputersChanged(bool value) => OnOptionsChanged();

    partial void OnIncludeGroupsChanged(bool value) => OnOptionsChanged();

    partial void OnIncludeContactsChanged(bool value) => OnOptionsChanged();

    private void OnOptionsChanged()
    {
        if (!_syncing && !IsDisposed)
        {
            ResetResults();
        }
    }

    private void OnChoiceChanged()
    {
        AddToBasketCommand.NotifyCanExecuteChanged();
        ResultsChanged?.Invoke(this, EventArgs.Empty);
    }

    // ---- Find -----------------------------------------------------------------------------------------------------

    private bool CanFind() =>
        CanEdit && Session is not null && !IsReading && !IsFileComing && Rows.Count > 0 && Types != ExtractionObjectTypes.None;

    [RelayCommand(CanExecute = nameof(CanFind))]
    private async Task FindAsync()
    {
        if (!CanFind() || Session is not { } session)
        {
            return;
        }

        var rows = Rows.ToArray();
        ResetResults();
        var generation = _generation;
        var options = new ListLookupOptions
        {
            Types = Types,
            Content = Content,
            PageSize = Math.Clamp(Services.Settings.Current.PageSize, 1, 5000),
        };
        var entries = rows.Select(r => r.Entry).ToArray();
        var byEntry = new Dictionary<ListEntry, PasteListRowViewModel>(ReferenceEqualityComparer.Instance);
        foreach (var row in rows)
        {
            byEntry.Add(row.Entry, row);
        }

        using var finding = Status.Begin(
            Localizer.Format(L.PasteList.Finding, entries.Length), new PageStatusLog(L.PasteList.Finding, entries.Length));
        var token = finding.Token;
        var completed = false;
        IsFinding = true;
        try
        {
            await Task.Run(() => StreamAsync(session, entries, options, byEntry, generation, finding, token), token).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            completed = true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || IsSessionEnded))
        {
            // Stopped by the operator: the finished rows stay. Closed or the session ended: nothing to say.
            var left = Rows.Count(r => r.State == PasteListRowState.NotChecked);
            if (!IsDisposed && !IsSessionEnded && finding.IsCancelling && left > 0)
            {
                finding.CompleteAttention(
                    Localizer.Format(L.PasteList.FindStopped, left),
                    new PageStatusLog(L.PasteList.FindStopped, left),
                    new PageStatusAction(Localizer[L.PasteList.Find], FindCommand));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var code = ResultCode.Of(ex);
            finding.CompleteError(
                PageStatusText.Failure(Localizer[L.PasteList.FindFailed], Errors.Translate(ex), Localizer[L.Feedback.RetryNext], code),
                new PageStatusLog(L.PasteList.FindFailed).WithCode(code),
                new PageStatusAction(Localizer[L.Common.Retry], FindCommand));
        }
        finally
        {
            // Not for a lookup whose rows are gone: a new list or other options have reset the state.
            var current = generation == _generation && !IsDisposed;
            if (current)
            {
                LookupState = completed ? PasteListLookupState.Completed : PasteListLookupState.Incomplete;
            }

            IsFinding = false;
            UpdateTotals();
            if (current)
            {
                ResultsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>The lookup on a worker thread; each batch is handed to the window.</summary>
    private async Task StreamAsync(
        IDirectorySession session,
        ListEntry[] entries,
        ListLookupOptions options,
        Dictionary<ListEntry, PasteListRowViewModel> byEntry,
        int generation,
        OperationScope finding,
        CancellationToken token)
    {
        var batches = 0;
        await foreach (var batch in ListLookup.ReadAsync(session, entries, options, token).ConfigureAwait(false))
        {
            var processed = Math.Min(++batches * ListLookup.BatchSize, entries.Length);
            await Services.Dispatcher.InvokeAsync(
                () => Apply(session, batch, byEntry, generation, finding, processed, entries.Length), UiDispatchPriority.Background).ConfigureAwait(false);
        }
    }

    private void Apply(
        IDirectorySession session,
        IReadOnlyList<ListLookupResult> batch,
        Dictionary<ListEntry, PasteListRowViewModel> byEntry,
        int generation,
        OperationScope finding,
        int processed,
        int total)
    {
        if (IsDisposed || generation != _generation || finding.IsEnded)
        {
            return;
        }

        foreach (var result in batch)
        {
            if (byEntry.TryGetValue(result.Entry, out var row))
            {
                row.Apply(result, session.Schema);
                MarkSameObject(row);
            }
        }

        finding.Report(
            Localizer.Format(L.PasteList.FindingProgress, PageStatusText.Progress(Localizer, processed, total)),
            PageProgress.Of(processed, total),
            new PageStatusLog(L.PasteList.FindingProgress, processed, total));
        NotifyCommands();
    }

    /// <summary>"Same object as row n": rows arrive in the order of the list, the first found row names the object.</summary>
    private void MarkSameObject(PasteListRowViewModel row)
    {
        foreach (var candidate in row.Candidates)
        {
            candidate.SameAsRow = _firstRowById.TryGetValue(candidate.Item.Id, out var number) ? number : null;
        }

        if (row.Match is { } match)
        {
            row.SameAsRow = match.SameAsRow;
            _firstRowById.TryAdd(match.Item.Id, row.Number);
        }
    }

    // ---- Basket and clipboard ------------------------------------------------------------------------------------

    private bool CanAddToBasket() => CanEdit && Session is not null && Rows.Any(r => r.HasChosen);

    /// <summary>Every found object and every checked candidate goes to the basket (one object once).</summary>
    [RelayCommand(CanExecute = nameof(CanAddToBasket))]
    private void AddToBasket()
    {
        if (!CanAddToBasket())
        {
            return;
        }

        var items = Rows.SelectMany(r => r.ChosenItems).DistinctBy(i => i.Id).ToList();
        var result = _basket.Add(items);
        var undecided = Rows.Count(r => r.IsAmbiguous && !r.HasChosen);
        var parts = new List<string> { Localizer.Format(L.PasteList.Added, result.Added) };
        if (result.AlreadyThere > 0)
        {
            parts.Add(Localizer.Format(L.PasteList.AlreadyThere, result.AlreadyThere));
        }

        if (result.Full > 0)
        {
            parts.Add(Localizer.Format(L.PasteList.BasketFull, ObjectBasket.MaxItems, result.Full));
        }

        if (undecided > 0)
        {
            parts.Add(Localizer.Format(L.PasteList.Undecided, undecided));
        }

        var message = string.Join(" ", parts);
        var log = new PageStatusLog(L.PasteList.Added, result.Added, result.AlreadyThere, result.Full, undecided);
        Status.Show(result.Full > 0 || undecided > 0 ? PageStatus.Attention(message, log) : PageStatus.Done(message, log));
    }

    private bool CanCopyNotFound() => Rows.Any(r => r.State == PasteListRowState.NotFound);

    /// <summary>The entries that were not found, one per line.</summary>
    [RelayCommand(CanExecute = nameof(CanCopyNotFound))]
    private void CopyNotFound()
    {
        // A pasted list can come from anywhere: a spreadsheet must not run an entry as a formula.
        var values = Rows.Where(r => r.State == PasteListRowState.NotFound).Select(r => ListClipboardText.Cell(r.EntryText)).ToList();
        ClipboardCopy.Values(
            Services.Clipboard, Services.Notifications, Localizer, values, 0, Environment.NewLine, Localizer[L.PasteList.NotFoundLabel]);
    }

    // ---- The window ------------------------------------------------------------------------------------------------

    /// <summary><em>Basket</em>: the basket window of this connection (an open one is activated).</summary>
    [RelayCommand]
    private Task ShowBasketAsync() => Services.Dialogs.ShowBasketAsync();

    /// <summary>The window's Close button and Esc.</summary>
    [RelayCommand]
    private Task CloseAsync() => CloseByOperatorAsync(false);

    // ---- State ----------------------------------------------------------------------------------------------------

    protected override void OnSessionEnded()
    {
        _reading.Cancel();

        // A read or a lookup that still runs says nothing any more; the results go with the session.
        Status.Operation?.Dispose();
        IsReading = false;
        ResetResults();
        UpdateLasting();
        OnPropertyChanged(nameof(CanEdit));
        NotifyCommands();
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        _syncing = true;
        RefreshOptions();
        _syncing = false;
        foreach (var row in Rows)
        {
            row.RefreshTexts();
        }

        OnPropertyChanged(nameof(FileNote));
        OnPropertyChanged(nameof(BasketText));
        OnPropertyChanged(nameof(EmptyMessage));
        UpdateNotes();
        UpdateTotals();
        UpdateLasting();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _reading.Cancel();
            Status.Operation?.Dispose();
            _basket.Changed -= OnBasketChanged;
            ResultsChanged = null;

            // The entries and what was found live only as long as the window.
            _generation++;
            _firstRowById.Clear();
            Rows.ReplaceAll([]);
            _input = null;
            _entries = null;
            ColumnChoices = [];
            Notes = [];
            SetText(string.Empty);
            FileName = null;
        }

        base.Dispose(disposing);
    }

    private void OnBasketChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(BasketCount));
        OnPropertyChanged(nameof(BasketText));
    }

    /// <summary>The state of the window that lasts: its session ended, or there is none.</summary>
    private void UpdateLasting() => Status.SetLasting(
        SessionEndedStatus ?? (Session is null ? PageStatus.Error(NoSessionMessage, new PageStatusLog(L.Errors.NotConnected), canClose: false) : null));

    private void NotifyCommands()
    {
        PasteCommand.NotifyCanExecuteChanged();
        LoadFileCommand.NotifyCanExecuteChanged();
        FindCommand.NotifyCanExecuteChanged();
        AddToBasketCommand.NotifyCanExecuteChanged();
        CopyNotFoundCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsFindingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanEdit));
        NotifyCommands();
    }

    partial void OnIsReadingChanged(bool value)
    {
        OnPropertyChanged(nameof(EmptyMessage));
        OnPropertyChanged(nameof(IsBeingReplaced));
        NotifyCommands();
    }
}
