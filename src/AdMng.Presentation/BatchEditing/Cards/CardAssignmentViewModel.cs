using System.Collections.ObjectModel;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Cards;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.BatchEditing.Cards;

/// <summary>
/// The card walk (design note docs/dev/phase3-card-assignment.md D3–D15): the first step of the batch editor in Cards mode.
/// The operator scans one card after another; each scan assigns the card's serial number, in the chosen format, to the
/// current person, and the walk moves on. The window's plan is built from the rows (<see cref="BuildAssignmentRequest"/>)
/// by <see cref="IValueAssignmentPlanner"/> and goes through the change-plan pipeline unchanged (rule 5).
/// </summary>
/// <remarks>
/// <para><b>Reading.</b> The people are read first (their names, kind, objectGUID and the current values of the attribute),
/// then the cards already assigned in the domain (<see cref="CardHolderIndex"/>, D12) in the background: scanning waits for
/// the people, never for the index. Both reads are the operation of <see cref="Status"/> with Stop; a failure or a stop is
/// the state of the line with Retry. Every read uses the window's session (rule 4).</para>
/// <para><b>Lines.</b> The view hands each finished line of the scan box to <see cref="SubmitLine"/>; it goes through the
/// window's <see cref="KeyboardCardSource"/> and comes back to the walk as a <see cref="CardRead"/> (D17). The typed entry
/// hands its lines to <see cref="SubmitTypedLine"/>, the process-wide guard reports stray scans with
/// <see cref="ReportStrayScan"/> (D5).</para>
/// <para><b>Memory only.</b> Card values, rows, the index, the photos and the notes live in this view model while the window
/// is open and are dropped by <see cref="Dispose"/> (rule 1), the index already by <see cref="EndSession"/> (D12). The
/// settings keep choices and the scan gap only (D16); the status line logs keys and counts only (D15);
/// <see cref="ToString"/> names counts.</para>
/// </remarks>
public sealed partial class CardAssignmentViewModel : ObservableObject, IHasPageStatus, IDisposable, ICardScanTarget
{
    /// <summary>The card the settings pane shows its example with (D8): <c>04 A1 B2 C3</c>.</summary>
    private static readonly CardUid ExampleCard = new([0x04, 0xA1, 0xB2, 0xC3]);

    private readonly DialogServices _services;
    private readonly ILocalizer _localizer;
    private readonly Func<IDirectorySession?> _session;
    private readonly IScanFeedback _feedback;
    private readonly KeyboardCardSource _source;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly List<CardUndoEntry> _undo = [];
    private readonly List<CardParseResult> _lines = [];
    private readonly Dictionary<CardPersonRowViewModel, byte[]?> _photos = [];
    private readonly HashSet<CardPersonRowViewModel> _lateCandidates = [];

    // The cards already assigned (D12); null until read.
    private CardHolderIndex? _index;

    // The last card assigned, for repeated reads (D3); cleared by any other line (a check scan's read of another card too)
    // and by Undo last scan.
    private CardScan? _lastAccepted;

    // "Move it here": the row that has the card, the row it goes to and the scan; it lives with its note (OnNoteChanged).
    private PendingMove? _pendingMove;

    // The Replace question: the row and the held scan.
    private PendingReplace? _pendingReplace;

    // The digits-only question is pending (D6).
    private bool _digitsQuestion;

    // Hex was confirmed in this window: by a check scan with reads, or by "It sends hex" (D6).
    private bool _hexConfirmed;

    // The attribute whose values the rows hold (the last read of the people that ended); null until then. Another attribute's
    // Apply changes Attribute before its values are read (D8), so the two differ until that read ends (D14: CardsToWrite).
    private string? _valuesAttribute;

    // allowedAttributesEffective of the first person found (one read, D9) with that person's DN and objectClass values; null
    // until read, Writable empty when unknown. A DC computes the list from the object's own classes, so it says nothing about
    // rights on an attribute those classes do not allow (docs/dev/phase3-card-lookup.md T5).
    private FirstPersonRights? _firstRights;

    // A newer read of the people makes an older one's results void.
    private int _generation;

    // The last line of the reader (the live preview of the settings pane, D8).
    private LastLine? _lastLine;

    private CancellationTokenSource? _photoCancel;
    private bool _disposed;

    // What the status line says that lasts (a stopped or failed read), built again in a new UI language (D15); null for none.
    private Func<PageStatus>? _lasting;

    // Builds AttributeWarning (docs/dev/phase3-card-lookup.md T6), again in a new UI language; null while the remembered
    // attribute is used.
    private Func<string>? _attributeWarning;

    // The window's own copy of the settings (D16): the choices it opened with or applied. The settings are shared by every
    // window, and another card window's Apply must not change the format of this walk's cards under the operator's hands.
    private CardAssignmentSettings _settings;

    /// <param name="services">The dialog services of the connection window.</param>
    /// <param name="request">The people in list order and the count of the other selected objects.</param>
    /// <param name="cards">The tones (D2); null = none.</param>
    /// <param name="session">The window's session (null once it ended); default: the current session.</param>
    public CardAssignmentViewModel(DialogServices services, CardAssignmentRequest request, CardServices? cards = null, Func<IDirectorySession?>? session = null)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        Request = request ?? throw new ArgumentNullException(nameof(request));
        _localizer = services.Localizer;
        _session = session ?? (() => services.Sessions.Current);
        _feedback = cards?.Feedback ?? SilentScanFeedback.Instance;
        _settings = Snapshot(services.Settings.Current.CardAssignment);

        // Assign a new card… of Find card owner (docs/dev/phase3-card-lookup.md L9): the person already has a card, which the new
        // one replaces (D10) – for this window only; the setting itself stays as it is.
        if (request.Reissue)
        {
            _settings.IncludePeopleWithCard = true;
        }

        Status = new PageStatusHolder(_localizer, services.Dispatcher, services.Lists.StatusLog);
        Rows = [.. request.DistinguishedNames.Select((dn, i) => new CardPersonRowViewModel(_localizer, i, dn))];
        AttributeChoices = BuildChoices(CardSettings.Attribute);
        Attribute = DefaultAttribute(CardSettings.Attribute);

        // A stored output the attribute's kind does not take (hex for a Numeric String) is read as the nearest one it takes
        // (docs/dev/phase3-card-lookup.md T4); the window's copy then differs from the confirmed one, so a check scan confirms it.
        if (CardFormatRules.Fit(AttributeKind, CardSettings.Format.ToOutputFormat()) is { } fit
            && fit.Encoding != CardSettings.Format.OutputEncoding)
        {
            _settings.Format.OutputEncoding = fit.Encoding;
        }

        TypedEncoding = CardSettings.TypedEncoding;
        TypedByteOrder = CardSettings.TypedByteOrder;
        (TypedEncodingOptions, TypedByteOrderOptions) = TypedOptions(_localizer);
        _source = new KeyboardCardSource(CardSettings.Classifier(), services.Time);
        if (CardSettings.NeedsCheck())
        {
            CheckScan = NewCheck();
        }

        UpdateSummary();
        _localizer.CultureChanged += OnCultureChanged;
        _ = RunSourceAsync(_lifetime.Token);
    }

    /// <summary>Raised when the rows changed in a way the batch editor cares for (Preview, the close question).</summary>
    public event EventHandler? Changed;

    /// <summary>Raised with every tone, also with Sounds off: the view flashes the scan box and the current person (D4).</summary>
    public event EventHandler<ScanTone>? FeedbackGiven;

    /// <summary>What the walk says in the window's status line while its step is shown (D15).</summary>
    public PageStatusHolder Status { get; }

    public CardAssignmentRequest Request { get; }

    /// <summary>The people in list order (D3).</summary>
    public BulkObservableCollection<CardPersonRowViewModel> Rows { get; }

    /// <summary>The attributes a card can go to (D9).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<CardAttributeChoice> AttributeChoices { get; private set; }

    /// <summary>The LDAP name of the card attribute.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChangeTitle), nameof(AttributeNotes))]
    public partial string Attribute { get; private set; }

    /// <summary>"Assign cards – 12 people" (D2).</summary>
    public string WindowTitle => CardWalkText.WindowTitle(_localizer, Rows.Count);

    /// <summary>"Assign cards (serialNumber)" – the title of the change, the audit and the rollback (D2, D13).</summary>
    public string ChangeTitle => _localizer.Format(L.Cards.ChangeTitle, Attribute);

    /// <summary>The notes under the picker for the attribute (D9).</summary>
    public IReadOnlyList<string> AttributeNotes => NotesFor(Attribute);

    /// <summary>
    /// Why the remembered attribute is not used, and which one is (docs/dev/phase3-card-lookup.md T6: never a silent fallback):
    /// <em>uLLegPracCSN cannot be used here: it is not in the schema of contoso.test. serialNumber is used instead – choose
    /// another attribute in Settings</em>. An attention note of the step until the next <em>Apply</em>; null otherwise.
    /// </summary>
    [ObservableProperty]
    public partial string? AttributeWarning { get; private set; }

    /// <summary>The person the next scan is for; null when nobody waits (D3).</summary>
    [ObservableProperty]
    public partial CardPersonRowViewModel? CurrentRow { get; private set; }

    /// <summary>The row inspected (a click selects, it does not make current, D3).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Details))]
    [NotifyCanExecuteChangedFor(nameof(OpenHolderCommand))]
    public partial CardPersonRowViewModel? SelectedRow { get; set; }

    /// <summary>The details of <see cref="SelectedRow"/>.</summary>
    public CardRowDetails? Details => SelectedRow is { } row ? DetailsOf(row) : null;

    /// <summary>The people were read: scanning can assign.</summary>
    [ObservableProperty]
    public partial bool ArePeopleRead { get; private set; }

    /// <summary>The people (or their values, after another attribute) are being read: scans are rejected.</summary>
    [ObservableProperty]
    public partial bool IsReadingPeople { get; private set; }

    /// <summary>How the read of the cards already assigned stands (D12).</summary>
    [ObservableProperty]
    public partial CardIndexState IndexState { get; private set; }

    /// <summary>The read of the cards already assigned that runs, or ran last (tests and the batch editor wait for it).</summary>
    internal Task IndexRead { get; private set; } = Task.CompletedTask;

    /// <summary>The cards already assigned are held in memory (tests: they are dropped when the session ends, D12).</summary>
    internal bool HasIndex => _index is not null;

    /// <summary>The reads of the photos: completed when the last one and every read it superseded have ended.</summary>
    internal Task PhotoRead { get; private set; } = Task.CompletedTask;

    /// <summary>The tones of the walk: those of the window's <see cref="CardServices"/>, else <see cref="SilentScanFeedback"/> (tests).</summary>
    internal IScanFeedback Feedback => _feedback;

    /// <summary>The thumbnailPhoto of the current person, or null (D3: read for the current and the next person only).</summary>
    [ObservableProperty]
    public partial byte[]? CurrentPhoto { get; private set; }

    /// <summary>
    /// "Last: 04A1B2C3 → Jan Kowalski (3 of 50)" – the last card assigned, until the next scan (D3). When that person holds no
    /// card any more (<em>Remove card</em>, <em>It sends decimal</em>, <em>Undo last scan</em> of a card that no longer fits), the
    /// line names the person and that the card was removed, never the removed card.
    /// </summary>
    public string? LastText
    {
        get
        {
            if (_undo.Count == 0)
            {
                return null;
            }

            var target = _undo[^1].Target;
            return target.Scan is { } scan
                ? _localizer.Format(L.Cards.LastLine, scan.Value, target.Name, target.Number, Rows.Count)
                : _localizer.Format(L.Cards.LastLineRemoved, target.Name, target.Number, Rows.Count);
        }
    }

    /// <summary>The row the Last line names.</summary>
    public CardPersonRowViewModel? LastRow => _undo.Count > 0 ? _undo[^1].Target : null;

    /// <summary>The note under the scan box: a rejection, a conflict, a stray scan, a repeated read (D15).</summary>
    [ObservableProperty]
    public partial CardWalkNote? Note { get; private set; }

    /// <summary>The question that holds the walk: Replace (D3) or digits only (D6); scans are rejected until it is answered.</summary>
    [ObservableProperty]
    public partial CardWalkNote? Question { get; private set; }

    /// <summary>Rows that turned out to be In use when the index arrived; each note stays until dismissed (D3).</summary>
    public ObservableCollection<CardLateConflict> LateConflicts { get; } = [];

    /// <summary>The Edit step is shown (the batch editor sets it): on the other steps the walk is paused (D4).</summary>
    [ObservableProperty]
    public partial bool IsShown { get; set; } = true;

    /// <summary>The window has the keyboard (the view sets it, D4).</summary>
    [ObservableProperty]
    public partial bool HasKeyboard { get; set; } = true;

    /// <summary>The session of the window ended: the rows stay, scanning stops (D14).</summary>
    [ObservableProperty]
    public partial bool IsSessionEnded { get; private set; }

    /// <summary>The check scan (D6), or null.</summary>
    [ObservableProperty]
    public partial CardCheckScanViewModel? CheckScan { get; private set; }

    /// <summary>The settings pane (D8), or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSettingsOpen))]
    public partial CardSettingsDraftViewModel? SettingsPane { get; private set; }

    public bool IsSettingsOpen => SettingsPane is not null;

    /// <summary><em>Type a number…</em> is open (D4).</summary>
    [ObservableProperty]
    public partial bool IsTypedEntryOpen { get; private set; }

    /// <summary>The number typed into the entry.</summary>
    [ObservableProperty]
    public partial string TypedText { get; set; } = string.Empty;

    /// <summary>The input of the typed entry (decimal by default, D4).</summary>
    [ObservableProperty]
    public partial CardInputEncoding TypedEncoding { get; set; }

    /// <summary>The byte order of a typed number.</summary>
    [ObservableProperty]
    public partial CardByteOrder TypedByteOrder { get; set; }

    /// <summary>The encodings the typed entry offers (D4), worded as in the settings pane and in the window's language.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<Option<CardInputEncoding>> TypedEncodingOptions { get; private set; }

    /// <summary>The byte orders the typed entry offers (D4: decimal in either byte order).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<Option<CardByteOrder>> TypedByteOrderOptions { get; private set; }

    /// <summary><em>End lines after a pause</em> (the behaviour ends a line after 300 ms of silence, D4).</summary>
    public bool EndLinesAfterPause => CardSettings.Format.EndLinesAfterPause;

    /// <summary>
    /// The walk takes lines from the scan box (docs/dev/phase3-card-lookup.md L3): its Edit step is shown and the settings pane and
    /// the typed entry are closed. It rejects a line itself while it cannot use one (people being read, a question, the end of
    /// the session).
    /// </summary>
    public bool TakesLines => !_disposed && IsShown && !IsSettingsOpen && !IsTypedEntryOpen;

    /// <summary>Ctrl+Z is <em>Undo last scan</em> (D4 e).</summary>
    IRelayCommand? ICardScanTarget.UndoCommand => UndoLastScanCommand;

    /// <summary>
    /// Scan or typed by timing, with the window's scan gap (the settings' one, or the gap a check scan learned): the window's
    /// keyboard behaviour and the process-wide guard of stray scans tell a scan by it (D4, D5).
    /// </summary>
    public KeyboardLineClassifier Classifier => _source.Classifier;

    /// <summary>The scanning state (D4): the behaviour keeps the focus on the scan box and moves stray text there.</summary>
    public bool IsScanning =>
        !_disposed && !IsSessionEnded && IsShown && !IsSettingsOpen && !IsTypedEntryOpen && Question is null && HasKeyboard
        && (CheckScan is not null || (ArePeopleRead && !IsReadingPeople));

    /// <summary>
    /// A note belongs to the step it was given on (D4): the card step shows it on Edit, the batch editor on the other steps, so
    /// another step starts without one. The question and the late conflicts are the walk's state and stay.
    /// </summary>
    partial void OnIsShownChanged(bool value)
    {
        Note = null;
        Refresh();
    }

    partial void OnHasKeyboardChanged(bool value) => Refresh();

    /// <summary>The ready note (D4, D15): "Ready – scan the card of Jan Kowalski", or why the walk is paused.</summary>
    public string ReadyText
    {
        get
        {
            if (IsSessionEnded)
            {
                return _localizer[L.Cards.PausedSessionEnded];
            }

            if (!IsShown)
            {
                return _localizer[L.Cards.PausedNotEdit];
            }

            if (IsSettingsOpen)
            {
                return _localizer[L.Cards.PausedSettings];
            }

            if (IsTypedEntryOpen)
            {
                return _localizer[L.Cards.PausedTypedEntry];
            }

            if (Question is not null)
            {
                return _localizer[L.Cards.PausedQuestion];
            }

            if (!HasKeyboard)
            {
                return _localizer[L.Cards.PausedNoKeyboard];
            }

            if (CheckScan is { } check)
            {
                return check.Instruction;
            }

            if (!ArePeopleRead || IsReadingPeople)
            {
                return _localizer[L.Cards.PausedReading];
            }

            return CurrentRow is { } row ? _localizer.Format(L.Cards.Ready, row.Name) : _localizer[L.Cards.RejectNobodyWaiting];
        }
    }

    /// <summary>Preview has something to plan: a row Scanned, Checking…, Not checked or In use (D3).</summary>
    public bool CanPreview => Rows.Any(r => r.State is CardRowState.Scanned or CardRowState.Checking or CardRowState.NotChecked or CardRowState.InUse);

    /// <summary>The rows with a card of this walk that takes part (the summary counts them, D15; the close question counts <see cref="CardsToWrite"/>).</summary>
    public int ScannedCount => Rows.Count(r => r.HasScan && !r.Skipped && !r.IsLeftOut);

    /// <summary>
    /// The rows whose card the window has yet to write (D14: the close question counts them, <em>Export the list…</em> writes
    /// them; the batch editor leaves out the rows it wrote or is writing): a card of this walk on a person found and not
    /// skipped, unless the person already holds it. <em>Already holds</em> is known only for the attribute whose values the rows
    /// hold: while the values of another attribute are read – or when that read failed, or the session ended during it – the
    /// rows were judged against the old attribute, and every such card counts.
    /// </summary>
    public IReadOnlyList<CardPersonRowViewModel> CardsToWrite =>
    [
        .. Rows.Where(r => r.HasScan && !r.Skipped && !r.IsLeftOut
            && !(r.State == CardRowState.AlreadyHolds && string.Equals(_valuesAttribute, Attribute, StringComparison.OrdinalIgnoreCase))),
    ];

    /// <summary>
    /// The cards of these rows (<see cref="CardPersonRowViewModel.Number"/>) were written by the window (D14, Back from the
    /// results, before <see cref="ReadAgainAsync"/>): their scans go – the values read again show the cards as <em>Has a card</em> –
    /// and so do the steps of <em>Undo last scan</em> that touched them (a written card is undone by the batch's Undo, never by
    /// the walk), the Replace question and the <em>Move it here</em> offer about them, and their late-conflict notes.
    /// </summary>
    public void DropWrittenCards(IEnumerable<int> rowNumbers)
    {
        ArgumentNullException.ThrowIfNull(rowNumbers);
        if (_disposed)
        {
            return;
        }

        var numbers = rowNumbers.ToHashSet();
        var dropped = Rows.Where(r => r.HasScan && numbers.Contains(r.Number)).ToHashSet();
        if (dropped.Count == 0)
        {
            return;
        }

        var last = LastRow;
        _undo.RemoveAll(entry => dropped.Contains(entry.Target) || entry.Rows.Any(step => dropped.Contains(step.Row)));
        if (_pendingReplace is { } replace && dropped.Contains(replace.Row))
        {
            CloseReplaceQuestion();
        }

        if (_pendingMove is { } move && (dropped.Contains(move.From) || dropped.Contains(move.To)))
        {
            DropMoveOffer();
        }

        foreach (var conflict in LateConflicts.Where(c => dropped.Contains(c.Row)).ToList())
        {
            LateConflicts.Remove(conflict);
        }

        foreach (var row in dropped)
        {
            row.RemoveCard();
            row.IsHighlighted = false;
            _lateCandidates.Remove(row);
        }

        // The Last line names the newest step that is left (D3).
        if (LastRow is { } newest && !ReferenceEquals(newest, last))
        {
            Highlight(newest);
        }

        Refresh();
    }

    private CardAssignmentSettings CardSettings => _settings;

    private ISchemaCatalog Schema => _session()?.Schema ?? SchemaCatalog.Empty;

    private AttributeDefinition? AttributeDefinition => Schema.FindAttribute(Attribute);

    /// <summary>The kind of the card attribute (T1); text while the schema does not know it.</summary>
    private CardAttributeKind AttributeKind =>
        AttributeDefinition is { } definition ? CardAttributeKinds.Of(definition) : CardAttributeKind.Text;

    private bool IncludePeopleWithCard => CardSettings.IncludePeopleWithCard;

    /// <summary>Reads the people, then (in the background) the cards already assigned. Never throws.</summary>
    public Task InitializeAsync() => ReadAllAsync();

    /// <summary>
    /// Reads the people's values and the cards already assigned again (after Back from the results, D14): executed cards are
    /// then <em>Has a card</em>.
    /// </summary>
    public Task ReadAgainAsync() => ReadAllAsync();

    /// <summary>The window's request to the planner (D13): one assignment per row with a card of this walk.</summary>
    public ValueAssignmentRequest BuildAssignmentRequest() =>
        new(Attribute, [.. Rows.Select(r => r.ToAssignment()).OfType<ValueAssignment>()])
        {
            Title = ChangeTitle,
            Uniqueness = CardUidKeyer.Instance,
        };

    /// <summary>
    /// The session of the window ended (D14): the rows stay readable, scanning stops, reads end (a failed read's state with
    /// its Retry, which can no longer run, leaves the status line, and a read that fails or is stopped later writes nothing),
    /// and the cards already assigned are dropped (D12). Rows already checked keep their check (an In use holder is row
    /// data), also when a settings save awaited meanwhile ends; a row still <em>Checking…</em> is <em>Not checked</em>.
    /// </summary>
    public void EndSession()
    {
        if (_disposed || IsSessionEnded)
        {
            return;
        }

        IsSessionEnded = true;
        Status.Operation?.Dispose();
        SetLasting(null);
        _photoCancel?.Cancel();
        _index = null;
        _lateCandidates.Clear();
        if (IndexState != CardIndexState.Ready)
        {
            IndexState = CardIndexState.Failed;
            RecheckAll();
        }

        CloseQuestion();
        CloseSettingsPane();
        IsTypedEntryOpen = false;
        CheckScan = null;
        Note = KeyNote(CardNoteKind.Attention, L.Cards.SessionEndedNote);
        Refresh();
    }

    /// <summary>Drops the rows, their values, the index, the photos and the queued lines (rule 1).</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _localizer.CultureChanged -= OnCultureChanged;
        _lifetime.Cancel();
        _photoCancel?.Cancel();
        Status.Operation?.Dispose();
        _ = _source.DisposeAsync();
        CloseSettingsPane();
        _undo.Clear();
        _lines.Clear();
        lock (_photos)
        {
            _photos.Clear();
        }

        _lateCandidates.Clear();
        _index = null;
        _lastAccepted = null;
        _lastLine = null;
        _pendingMove = null;
        _pendingReplace = null;
        _digitsQuestion = false;
        Question = null;
        Note = null;
        CheckScan = null;
        CurrentRow = null;
        SelectedRow = null;
        CurrentPhoto = null;
        LateConflicts.Clear();
        Rows.Clear();
        OnPropertyChanged(nameof(LastText));
        OnPropertyChanged(nameof(LastRow));
    }

    /// <summary>Counts only (rule 1).</summary>
    public override string ToString() => $"CardAssignmentViewModel {{ People = {Rows.Count}, Scanned = {ScannedCount} }}";

    // ---- Reading ------------------------------------------------------------------------------------------

    /// <summary>
    /// The people, then the index in the background. Nothing once the window closed or its session ended (D14): the rows stay
    /// as they are – none <em>Checking…</em> – and no index is held again (D12).
    /// </summary>
    private async Task ReadAllAsync()
    {
        if (_disposed || IsSessionEnded)
        {
            return;
        }

        if (await ReadPeopleAsync().ConfigureAwait(true))
        {
            IndexRead = ReadIndexAsync();
        }
    }

    /// <summary>
    /// Reads every person's names, kind, objectGUID and the values of the attribute (D3) with the batched DN lookup, in
    /// chunks that report the part done. The operation of the status line with Stop; a failure or a stop is its state with
    /// Retry. Returns true when the people were read.
    /// </summary>
    private async Task<bool> ReadPeopleAsync()
    {
        var generation = ++_generation;
        var session = _session();
        if (session is null)
        {
            SetLasting(() => PageStatus.Error(_localizer[L.Errors.NotConnected], new PageStatusLog(L.Errors.NotConnected), canClose: false));
            return false;
        }

        var attribute = Attribute;
        var total = Rows.Count;
        using var reading = Status.Begin(ReadingPeopleText(0, total), new PageStatusLog(L.Cards.ReadingPeople, 0, total), PageProgress.Of(0, total));
        var token = reading.Token;
        SetLasting(null);
        IsReadingPeople = true;

        // The values of the attribute are unknown until this read ends (after another attribute too): no scan, and a
        // failure is retried with the people. The scanned cards are Checking… again: their check was made against the cards
        // of the values read before, perhaps of another attribute (D12).
        ArePeopleRead = false;
        IndexState = CardIndexState.NotRead;
        _index = null;
        RecheckAll();
        Refresh();
        try
        {
            var dns = Rows.Select(r => r.DistinguishedName).ToList();
            string[] attributes = [.. CardPersonInfo.Attributes, attribute];
            var found = new Dictionary<string, DirectoryObject>(StringComparer.Ordinal);
            var done = 0;
            foreach (var chunk in dns.Chunk(DirectoryLookup.BatchSize))
            {
                var part = await Task.Run(() => DirectoryLookup.ReadManyAsync(session, chunk, attributes, token), token)
                    .WaitAsync(token).ConfigureAwait(true);
                foreach (var (key, value) in part)
                {
                    found[key] = value;
                }

                done += chunk.Length;
                reading.Report(ReadingPeopleText(done, total), PageProgress.Of(done, total), new PageStatusLog(L.Cards.ReadingPeople, done, total));
            }

            if (_firstRights is null && dns.Select(dn => found.GetValueOrDefault(DnKey.For(dn))).FirstOrDefault(o => o is not null) is { } first)
            {
                _firstRights = new FirstPersonRights(
                    DnKey.For(first.DistinguishedName),
                    first.GetStrings(Attr.ObjectClass),
                    await ReadWritableAsync(session, first.DistinguishedName, token).ConfigureAwait(true));
            }

            if (reading.IsEnded || generation != _generation)
            {
                return false;
            }

            ApplyPeople(found, attribute, session.Schema);
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Stopped by the operator: the line says so until Retry. Replaced by a newer read, closed or the session ended:
            // nothing to say.
            if (reading.IsCancelling && generation == _generation && !_disposed && !IsSessionEnded)
            {
                PeopleNotRead();
                SetLasting(() => PageStatus.Attention(_localizer[L.Cards.ReadPeopleStopped], new PageStatusLog(L.Cards.ReadPeopleStopped), RetryAction()));
            }

            return false;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A failure that resumes after the end of the session (it failed while the end waited on the UI thread) writes
            // nothing: EndSession already took the rows out of Checking…, and its Retry could not run (D14).
            if (generation == _generation && !_disposed && !IsSessionEnded)
            {
                PeopleNotRead();
                var code = ResultCode.Of(ex);
                SetLasting(() => PageStatus.Error(
                    PageStatusText.Failure(_localizer[L.Cards.ReadPeopleFailed], _services.Errors.Translate(ex), _localizer[L.Feedback.RetryNext], code),
                    new PageStatusLog(L.Cards.ReadPeopleFailed).WithCode(code),
                    RetryAction()));
            }

            return false;
        }
        finally
        {
            if (generation == _generation)
            {
                IsReadingPeople = false;
                Refresh();
            }
        }
    }

    /// <summary>
    /// The people (their values) could not be read: neither could the cards already assigned, so the scanned cards are
    /// <em>Not checked</em> (D12) until the Retry of the status line reads the people again.
    /// </summary>
    private void PeopleNotRead()
    {
        IndexState = CardIndexState.Failed;
        _lateCandidates.Clear();
        RecheckAll();
    }

    /// <summary>allowedAttributesEffective of the first person (one read, D9); empty when it cannot be read.</summary>
    private static async Task<HashSet<string>> ReadWritableAsync(IDirectorySession session, string dn, CancellationToken token)
    {
        try
        {
            var read = await Task.Run(() => session.GetAsync(dn, [Attr.AllowedAttributesEffective], token), token).WaitAsync(token).ConfigureAwait(true);
            return new HashSet<string>(read?.GetStrings(Attr.AllowedAttributesEffective) ?? [], StringComparer.OrdinalIgnoreCase);
        }
        catch (DirectoryException)
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// The people as read. An attribute the static class chains of users and inetOrgPersons do not allow was kept
    /// provisionally (docs/dev/phase3-card-lookup.md T5): each person's classes decide, and one whose classes do not allow it
    /// is left out (<em>Skipped</em>, <see cref="CardPersonRowViewModel.IsNotAllowed"/>).
    /// </summary>
    private void ApplyPeople(Dictionary<string, DirectoryObject> found, string attribute, ISchemaCatalog schema)
    {
        var definition = schema.FindAttribute(attribute);
        var singleValued = definition?.IsSingleValued ?? false;
        var perPerson = definition is not null && !CardAttributeChoices.InClassChains(schema, attribute, CardAttributePurpose.Assign);
        foreach (var row in Rows)
        {
            if (found.TryGetValue(DnKey.For(row.DistinguishedName), out var obj)
                && CardAssignmentRequest.IsCardKind(obj.Kind)
                && CardPersonInfo.From(obj) is { } person)
            {
                row.SetPerson(person);
                row.SetAllowed(!perPerson
                    || schema.GetAllowedAttributes(obj.GetStrings(Attr.ObjectClass)).Contains(attribute, StringComparer.OrdinalIgnoreCase));
                row.SetCurrentValues(obj.GetStrings(attribute), singleValued);
            }
            else
            {
                row.MarkNotFound();
            }
        }

        _valuesAttribute = attribute;
        ArePeopleRead = true;

        // Nobody is current only while nobody waits (D3): values read again can make a person wait after the end of the walk.
        if (CurrentRow is null)
        {
            SetCurrent(NextAwaiting(null));
        }
        else if (CurrentRow is { IsLeftOut: true } leftOut)
        {
            SetCurrent(NextAwaiting(leftOut));
        }
        else if (!MoveOnFromCurrentWithCard())
        {
            LoadPhotos();
        }
    }

    /// <summary>
    /// Reads the cards already assigned in the domain (D12) – a status operation with Stop – then checks every scanned card
    /// against them in memory; a row scanned while they were read that turns out to be In use is a late conflict (D3).
    /// </summary>
    private async Task ReadIndexAsync()
    {
        var generation = _generation;
        var session = _session();
        if (session is null)
        {
            return;
        }

        var attribute = Attribute;
        using var reading = Status.Begin(ReadingCardsText(attribute, 0), new PageStatusLog(L.Cards.ReadingCards, 0));
        var token = reading.Token;
        SetLasting(null);
        _index = null;
        IndexState = CardIndexState.Reading;
        RecheckAll();
        Refresh();
        try
        {
            var progress = new CountProgress(count => reading.Report(ReadingCardsText(attribute, count), log: new PageStatusLog(L.Cards.ReadingCards, count)));
            var index = await Task.Run(() => CardHolderIndex.ReadAsync(session, attribute, progress, token), token)
                .WaitAsync(token).ConfigureAwait(true);
            if (reading.IsEnded || generation != _generation || _disposed)
            {
                return;
            }

            _index = index;
            IndexState = CardIndexState.Ready;
            RecheckAll();
            AnnounceLateConflicts();
            Refresh();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (reading.IsCancelling && generation == _generation && !_disposed && !IsSessionEnded)
            {
                IndexFailed(() => PageStatus.Attention(_localizer[L.Cards.ReadCardsStopped], new PageStatusLog(L.Cards.ReadCardsStopped), RetryAction()));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (generation == _generation && !_disposed && !IsSessionEnded)
            {
                var code = ResultCode.Of(ex);
                IndexFailed(() => PageStatus.Error(
                    PageStatusText.Failure(_localizer[L.Cards.ReadCardsFailed], _services.Errors.Translate(ex), _localizer[L.Feedback.RetryNext], code),
                    new PageStatusLog(L.Cards.ReadCardsFailed).WithCode(code),
                    RetryAction()));
            }
        }
    }

    private void IndexFailed(Func<PageStatus> state)
    {
        IndexState = CardIndexState.Failed;
        _lateCandidates.Clear();
        RecheckAll();
        SetLasting(state);
        Refresh();
    }

    /// <summary>What lasts in the status line (a stopped or failed read with Retry), kept to be built again in a new language.</summary>
    private void SetLasting(Func<PageStatus>? state)
    {
        _lasting = state;
        Status.SetLasting(state?.Invoke());
    }

    /// <summary>
    /// The UI language changed (D15, like the bulk creation wizard): the rows' texts, the notes and questions the walk builds
    /// itself, the late conflicts, the attribute choices, the settings pane's own texts, what lasts in the status line and the
    /// summary are said again in it. A rejection whose reason was built for the line keeps its language until the next note.
    /// </summary>
    private void OnCultureChanged(object? sender, EventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        foreach (var row in Rows)
        {
            row.RefreshTexts();
        }

        if (Note?.Rebuild is { } note)
        {
            Note = Rebuildable(note);
        }

        if (Question?.Rebuild is { } question)
        {
            Question = Rebuildable(question);
        }

        for (var i = 0; i < LateConflicts.Count; i++)
        {
            if (LateConflicts[i] is { Row.Check.Holder: { } holder } conflict)
            {
                LateConflicts[i] = conflict with { Text = LateConflictText(conflict.Row, holder) };
            }
        }

        // Without a session the schema is empty: the attributes offered stay as they were.
        if (_session() is not null)
        {
            AttributeChoices = BuildChoices(Attribute);
        }

        if (_attributeWarning is { } warning)
        {
            AttributeWarning = warning();
        }

        if (_lasting is { } lasting && Status.Lasting is not null)
        {
            Status.SetLasting(lasting());
        }

        (TypedEncodingOptions, TypedByteOrderOptions) = TypedOptions(_localizer);
        UpdatePane();
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(ChangeTitle));
        Refresh();
    }

    /// <summary>The Retry of the status line: the people when they were not read, else the cards already assigned.</summary>
    [RelayCommand(CanExecute = nameof(CanRetryRead))]
    private async Task RetryReadAsync()
    {
        if (!ArePeopleRead)
        {
            await ReadAllAsync().ConfigureAwait(true);
        }
        else
        {
            IndexRead = ReadIndexAsync();
        }
    }

    private bool CanRetryRead() => !_disposed && !IsSessionEnded && !IsReadingPeople;

    private PageStatusAction RetryAction() => new(_localizer[L.Common.Retry], RetryReadCommand);

    private string ReadingPeopleText(int done, int total) =>
        _localizer.Format(L.Cards.ReadingPeople, PageStatusText.Progress(_localizer, done, total));

    private string ReadingCardsText(string attribute, int count) => _localizer.Format(L.Cards.ReadingCards, attribute, count);

    /// <summary>The duplicate check of a value for a row: a lookup of the index, holders other than the person (D12).</summary>
    private CardCheck CheckOf(CardPersonRowViewModel row, string value) => IndexState switch
    {
        CardIndexState.Ready when _index is { } index =>
            index.FindValue(value).FirstOrDefault(m => m.Holder.ObjectGuid != row.ObjectGuid) is { } match ? CardCheck.InUse(match) : CardCheck.Free,
        CardIndexState.Ready when IsSessionEnded => row.Check,
        CardIndexState.Failed => CardCheck.Failed,
        _ => CardCheck.Pending,
    };

    /// <summary>Checks every scanned card again (in memory: the index arrived, failed, or the values changed).</summary>
    private void RecheckAll()
    {
        foreach (var row in Rows)
        {
            if (row.Scan is { } scan)
            {
                row.SetCheck(CheckOf(row, scan.Value));
            }
        }
    }

    private void AnnounceLateConflicts()
    {
        var conflicts = _lateCandidates
            .Where(r => r.HasScan && r.State == CardRowState.InUse && r.Check.Holder is not null)
            .OrderBy(r => r.Index)
            .ToList();
        _lateCandidates.Clear();
        foreach (var row in conflicts)
        {
            LateConflicts.Add(new CardLateConflict(row, LateConflictText(row, row.Check.Holder!)));
        }

        if (conflicts.Count > 0)
        {
            Play(ScanTone.Attention);
        }
    }

    private string LateConflictText(CardPersonRowViewModel row, CardHolderMatch holder) =>
        _localizer.Format(L.Cards.LateConflict, row.Name, row.Number, holder.Holder.Name);

    /// <summary>"Go to row" of a late conflict: the row is selected (shown with its details).</summary>
    [RelayCommand]
    private void GoToRow(CardLateConflict? conflict)
    {
        if (conflict is not null && Rows.Contains(conflict.Row))
        {
            SelectedRow = conflict.Row;
        }
    }

    /// <summary>"Dismiss" of a late conflict.</summary>
    [RelayCommand]
    private void DismissConflict(CardLateConflict? conflict)
    {
        if (conflict is not null)
        {
            LateConflicts.Remove(conflict);
        }
    }

    // ---- The photo (D3) -----------------------------------------------------------------------------------

    /// <summary>Shows the current person's photo and reads the photos of the current and the next person that are not read yet.</summary>
    private void LoadPhotos()
    {
        if (_disposed)
        {
            return;
        }

        var current = CurrentRow;
        var next = current is null ? null : NextAwaiting(current, exclude: current);
        var keep = new[] { current, next }.OfType<CardPersonRowViewModel>().Distinct().ToList();
        List<CardPersonRowViewModel> missing;

        // The cache is the UI thread's; the lock only keeps a read that ends on another thread (tests) from racing it.
        lock (_photos)
        {
            foreach (var stale in _photos.Keys.Where(r => !keep.Contains(r)).ToList())
            {
                _photos.Remove(stale);
            }

            CurrentPhoto = current is not null && _photos.TryGetValue(current, out var photo) ? photo : null;
            missing = [.. keep.Where(r => r.IsRead && !r.IsLeftOut && !_photos.ContainsKey(r))];
        }

        if (missing.Count == 0 || _session() is not { } session || IsSessionEnded)
        {
            return;
        }

        _photoCancel?.Cancel();
        _photoCancel = new CancellationTokenSource();

        // A superseded read still ends on its own: the awaitable covers it too, so that nothing of it runs after.
        PhotoRead = Task.WhenAll(PhotoRead, ReadPhotosAsync(session, missing, _photoCancel.Token));
    }

    private async Task ReadPhotosAsync(IDirectorySession session, IReadOnlyList<CardPersonRowViewModel> rows, CancellationToken token)
    {
        foreach (var row in rows)
        {
            byte[]? photo;
            try
            {
                var dn = row.DistinguishedName;
                var read = await Task.Run(() => session.GetAsync(dn, [Attr.ThumbnailPhoto], token), token).ConfigureAwait(false);
                photo = read?.GetBytes(Attr.ThumbnailPhoto);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (DirectoryException)
            {
                photo = null;
            }

            await _services.Dispatcher.RunAsync(() =>
            {
                if (token.IsCancellationRequested || _disposed)
                {
                    return;
                }

                lock (_photos)
                {
                    _photos[row] = photo;
                }

                if (ReferenceEquals(row, CurrentRow))
                {
                    CurrentPhoto = photo;
                }
            }).ConfigureAwait(false);
        }
    }

    // ---- State -------------------------------------------------------------------------------------------

    private void SetCurrent(CardPersonRowViewModel? row)
    {
        // The Move it here offer is for the person current when it was made.
        if (!ReferenceEquals(CurrentRow, row))
        {
            DropMoveOffer();
        }

        if (CurrentRow is { } previous && !ReferenceEquals(previous, row))
        {
            previous.IsCurrent = false;
        }

        if (row is not null)
        {
            row.IsCurrent = true;
        }

        CurrentRow = row;
        LoadPhotos();
    }

    /// <summary>
    /// The current person has no card of this walk and no longer waits – their values were read again and hold a card, or
    /// people with a card are left out again – so the walk moves on to the next person waiting (D3). True when it moved.
    /// </summary>
    private bool MoveOnFromCurrentWithCard()
    {
        if (CurrentRow is not { HasScan: false } current || current.AwaitsCard(IncludePeopleWithCard))
        {
            return false;
        }

        SetCurrent(NextAwaiting(current));
        return true;
    }

    /// <summary>
    /// The next row waiting for a card after <paramref name="after"/> in list order, else the first one from the top; null when
    /// nobody waits (D3). <paramref name="exclude"/> is never chosen.
    /// </summary>
    private CardPersonRowViewModel? NextAwaiting(CardPersonRowViewModel? after, CardPersonRowViewModel? exclude = null)
    {
        var include = IncludePeopleWithCard;
        bool Waits(CardPersonRowViewModel r) => !ReferenceEquals(r, exclude) && r.IsRead && r.AwaitsCard(include);
        var start = after?.Index ?? -1;
        return Rows.FirstOrDefault(r => r.Index > start && Waits(r)) ?? Rows.FirstOrDefault(Waits);
    }

    /// <summary>The summary, the computed properties, the commands and <see cref="Changed"/> after a change.</summary>
    private void Refresh()
    {
        if (_disposed)
        {
            return;
        }

        UpdateSummary();
        OnPropertyChanged(nameof(ReadyText));
        OnPropertyChanged(nameof(IsScanning));
        OnPropertyChanged(nameof(CanPreview));
        OnPropertyChanged(nameof(ScannedCount));
        OnPropertyChanged(nameof(LastText));
        OnPropertyChanged(nameof(LastRow));
        OnPropertyChanged(nameof(Details));
        OnPropertyChanged(nameof(AttributeNotes));
        OnPropertyChanged(nameof(EndLinesAfterPause));
        UndoLastScanCommand.NotifyCanExecuteChanged();
        MakeCurrentCommand.NotifyCanExecuteChanged();
        PreviousCommand.NotifyCanExecuteChanged();
        SkipCommand.NotifyCanExecuteChanged();
        RemoveCardCommand.NotifyCanExecuteChanged();
        MoveItHereCommand.NotifyCanExecuteChanged();
        ReplaceCommand.NotifyCanExecuteChanged();
        KeepCommand.NotifyCanExecuteChanged();
        SendsDecimalCommand.NotifyCanExecuteChanged();
        SendsHexCommand.NotifyCanExecuteChanged();
        KeepOldCardCommand.NotifyCanExecuteChanged();
        StoreInChosenFormatCommand.NotifyCanExecuteChanged();
        OpenHolderCommand.NotifyCanExecuteChanged();
        RetryReadCommand.NotifyCanExecuteChanged();
        OpenSettingsCommand.NotifyCanExecuteChanged();
        ApplySettingsCommand.NotifyCanExecuteChanged();
        OpenTypedEntryCommand.NotifyCanExecuteChanged();
        CheckReaderCommand.NotifyCanExecuteChanged();
        CompareStoredCommand.NotifyCanExecuteChanged();
        ConfirmCheckCommand.NotifyCanExecuteChanged();
        ReadAsDecimalCommand.NotifyCanExecuteChanged();
        ReadAsHexCommand.NotifyCanExecuteChanged();
        RemovePrefixCommand.NotifyCanExecuteChanged();
        RemoveSuffixCommand.NotifyCanExecuteChanged();
        EndLinesAfterPauseCommand.NotifyCanExecuteChanged();
        CheckScan?.CandidatesChanged();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The summary at rest (D15): "12 people: 7 cards scanned, 1 needs attention, 4 left".</summary>
    private void UpdateSummary()
    {
        var include = IncludePeopleWithCard;
        var counts = new CardWalkCounts(
            Rows.Count,
            ScannedCount,
            Rows.Count(r => r.NeedsAttention),
            Rows.Count(r => r.IsRead && r.AwaitsCard(include)))
        {
            Skipped = Rows.Count(r => r.State == CardRowState.Skipped),
            Replaced = Rows.Count(r => r.Replaced && r.HasScan && !r.Skipped),
            LeftOut = Request.LeftOut,
        };
        Status.SetIdle(CardWalkText.Summary(_localizer, counts));
    }

    private CardRowDetails DetailsOf(CardPersonRowViewModel row)
    {
        var values = row.CurrentValues.Count > 0 ? string.Join(", ", row.CurrentValues) : _localizer[L.Cards.DetailsNoValues];
        var holder = row.State == CardRowState.InUse ? row.Check.Holder : null;
        var text = row.State switch
        {
            CardRowState.AlreadyHolds => _localizer.Format(L.Cards.AlreadyHoldsDetail, row.Name, row.StoredAs),
            CardRowState.Skipped when row.IsMissing => _localizer[L.Cards.NotFoundDetail],
            CardRowState.Skipped when row.IsNotAllowed => _localizer.Format(L.Cards.ClassesDoNotAllow, Attribute),
            CardRowState.Checking => _localizer[L.Cards.CheckingDetail],
            CardRowState.NotChecked => _localizer[L.Cards.NotCheckedDetail],
            CardRowState.InUse when holder is not null => InUseText(holder),
            _ => null,
        };
        var details = new CardRowDetails(values, text);
        return holder is null
            ? details
            : details with
            {
                Holder = holder.Holder.Name,
                HolderDn = holder.Holder.DistinguishedName,
                StoredValue = holder.StoredValue,
                Reading = CardWalkText.ReadingName(_localizer, holder.Reading),
            };
    }

    /// <summary>
    /// The In use note (D12), and – when the holder is a person of this walk whose card is being replaced – that the batch
    /// must be written first (a card moved within one batch is In use).
    /// </summary>
    private string InUseText(CardHolderMatch match)
    {
        var text = CardWalkText.InUse(_localizer, Attribute, match);
        var holderRow = Rows.FirstOrDefault(r => r.ObjectGuid == match.Holder.ObjectGuid);
        return holderRow is { HasScan: true, KeepOldCard: false, StoredAs: null }
            ? $"{text} · {_localizer.Format(L.Cards.InUseInWalk, holderRow.Name)}"
            : text;
    }

    /// <summary>"Open holder": the holder's property sheet (the guard keeps scans out of it, D5).</summary>
    [RelayCommand(CanExecute = nameof(CanOpenHolder))]
    private Task OpenHolderAsync() =>
        Details?.HolderDn is { } dn ? _services.Dialogs.ShowPropertiesAsync(dn) : Task.CompletedTask;

    private bool CanOpenHolder() => !_disposed && Details?.HolderDn is not null;

    private IReadOnlyList<string> NotesFor(string attribute)
    {
        var notes = new List<string>();
        if (string.Equals(attribute, Attr.EmployeeId, StringComparison.OrdinalIgnoreCase)
            || string.Equals(attribute, Attr.EmployeeNumber, StringComparison.OrdinalIgnoreCase))
        {
            notes.Add(_localizer[L.Cards.HrNumberNote]);
        }

        // The rights of the first person found say something only about an attribute their classes allow (T5): for another
        // one each person's classes decide, and the preview checks the rights.
        if (_firstRights is { Writable.Count: > 0 } rights && !rights.Writable.Contains(attribute)
            && ClassesAllow(Schema, rights.Classes, attribute)
            && Rows.FirstOrDefault(r => r.IsRead && !r.IsMissing && DnKey.For(r.DistinguishedName) == rights.Key) is { } first)
        {
            notes.Add(_localizer.Format(L.Cards.MayNotWrite, first.Name));
        }

        return notes;
    }

    /// <summary>
    /// The classes allow <paramref name="attribute"/> on a person: through the static class chains of users and inetOrgPersons,
    /// or through the person's own <c>objectClass</c> values (a dynamic auxiliary class, T5).
    /// </summary>
    private static bool ClassesAllow(ISchemaCatalog schema, IReadOnlyList<string> classes, string attribute) =>
        CardAttributeChoices.InClassChains(schema, attribute, CardAttributePurpose.Assign)
        || schema.GetAllowedAttributes(classes).Contains(attribute, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// allowedAttributesEffective of the first person found (D9), with that person's DN key and classes – kept in memory
    /// while the window is open, never shown or written (rule 1).
    /// </summary>
    private sealed record FirstPersonRights(string Key, IReadOnlyList<string> Classes, HashSet<string> Writable)
    {
        public override string ToString() => $"FirstPersonRights {{ Writable = {Writable.Count} }}";
    }

    /// <summary>The two lists of the typed entry in the language of <paramref name="localizer"/>.</summary>
    private static (IReadOnlyList<Option<CardInputEncoding>> Encodings, IReadOnlyList<Option<CardByteOrder>> ByteOrders) TypedOptions(ILocalizer localizer) =>
    (
        [.. Enum.GetValues<CardInputEncoding>().Select(e => new Option<CardInputEncoding>(e, localizer[CardWalkText.InputKey(e)]))],
        [.. Enum.GetValues<CardByteOrder>().Select(e => new Option<CardByteOrder>(e, localizer[CardWalkText.ByteOrderKey(e)]))]
    );

    /// <summary>
    /// The attributes a card can go to (T5, purpose <em>Assign</em>), with <paramref name="kept"/> listed when it exists and fits
    /// although outside the class chains and the card words: the walk keeps it provisionally.
    /// </summary>
    private IReadOnlyList<CardAttributeChoice> BuildChoices(string kept) =>
        CardAttributeChoices.Build(Schema, _localizer, CardAttributePurpose.Assign, [kept]);

    /// <summary>
    /// The remembered attribute when it is listed (a remembered attribute that exists and fits always is, T5), else
    /// <c>serialNumber</c>, else <c>employeeNumber</c>, else the first one – and then <see cref="AttributeWarning"/> says why
    /// (T6). Without a schema (no session) nothing can be judged: the remembered attribute stays, with no note.
    /// </summary>
    private string DefaultAttribute(string remembered)
    {
        SetAttributeWarning(null);
        if (AttributeChoices.Count == 0)
        {
            return remembered;
        }

        if (AttributeChoices.FirstOrDefault(c => string.Equals(c.LdapName, remembered, StringComparison.OrdinalIgnoreCase)) is { } listed)
        {
            return listed.LdapName;
        }

        var used = AttributeChoices.FirstOrDefault(c => c.LdapName == Attr.SerialNumber)?.LdapName
            ?? AttributeChoices.FirstOrDefault(c => c.LdapName == Attr.EmployeeNumber)?.LdapName
            ?? AttributeChoices[0].LdapName;
        var problem = CardAttributeChoices.AssignProblem(Schema, remembered);
        var domain = _session()?.Info.DomainDnsName ?? string.Empty;
        SetAttributeWarning(() => _localizer.Format(L.Cards.AttributeFallback, remembered, FallbackReason(problem, domain), used));
        return used;
    }

    /// <summary>The reason of <see cref="AttributeWarning"/> (T6).</summary>
    private string FallbackReason(CardAttributeProblem problem, string domain) => problem switch
    {
        CardAttributeProblem.NotInSchema => _localizer.Format(L.Cards.FallbackNotInSchema, domain),
        CardAttributeProblem.Secret => _localizer[L.Cards.FallbackSecret],
        CardAttributeProblem.Binary => _localizer[L.Cards.FallbackBinary],
        _ => _localizer[L.Cards.FallbackNotWritable],
    };

    private void SetAttributeWarning(Func<string>? build)
    {
        _attributeWarning = build;
        AttributeWarning = build?.Invoke();
    }

    /// <summary>
    /// A copy of the card settings: the window keeps its own (see <c>_settings</c>). Every property of
    /// <see cref="CardAssignmentSettings"/> is copied; a property added there must be added here (CardAssignmentSettingsTests
    /// lists them).
    /// </summary>
    private static CardAssignmentSettings Snapshot(CardAssignmentSettings source) => new()
    {
        Attribute = source.Attribute,
        IncludePeopleWithCard = source.IncludePeopleWithCard,
        Format = (source.Format ?? new CardFormatSettings()).Clone(),
        Confirmed = source.Confirmed?.Clone(),
        TypedEncoding = source.TypedEncoding,
        TypedByteOrder = source.TypedByteOrder,
        Sounds = source.Sounds,
        ScanGap = source.ScanGap,
        LookupAttributes = [.. source.LookupAttributes ?? []],
        ShowPhotos = source.ShowPhotos,
    };

    /// <summary>
    /// Applies a change to the window's copy of the settings and saves the same change to the shared settings (the change must
    /// not hand both the same <see cref="CardFormatSettings"/>: it clones what it assigns).
    /// </summary>
    private Task SaveSettingsAsync(Action<CardAssignmentSettings> change)
    {
        change(_settings);
        _settings.Normalize();
        return _services.Settings.UpdateAsync(s => change(s.CardAssignment));
    }

    /// <summary>An <see cref="IProgress{T}"/> that reports on the thread that reports (the scope posts to the UI thread itself).</summary>
    private sealed class CountProgress(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }

    /// <summary>
    /// One step of <em>Undo last scan</em>: the rows it touched as they were before and the row it assigned (whose card the Last
    /// line names while the row holds it).
    /// </summary>
    private sealed record CardUndoEntry(IReadOnlyList<(CardPersonRowViewModel Row, CardRowSnapshot Before)> Rows, CardPersonRowViewModel Target)
    {
        /// <summary>Counts only (rule 1).</summary>
        public override string ToString() => $"CardUndoEntry {{ Rows = {Rows.Count} }}";
    }

    private sealed record PendingMove(CardPersonRowViewModel From, CardPersonRowViewModel To, CardScan Scan)
    {
        /// <summary>The row numbers only (rule 1).</summary>
        public override string ToString() => $"PendingMove {{ From = {From.Number}, To = {To.Number} }}";
    }

    private sealed record PendingReplace(CardPersonRowViewModel Row, CardScan Scan)
    {
        /// <summary>The row number only (rule 1).</summary>
        public override string ToString() => $"PendingReplace {{ Row = {Row.Number} }}";
    }
}
