using System.Collections.ObjectModel;
using AdMng.Core.Cards;
using AdMng.Core.Directory;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.BatchEditing.Cards;

/// <summary>
/// <em>Find card owner</em> (design note docs/dev/phase3-card-lookup.md L1–L14): a card is scanned (a reader in keyboard
/// emulation) or its printed number typed, and the window shows the person it belongs to – one search of persons on the
/// connection's current session, the photo, the account state, the actions, the history. A modeless window, one per
/// connection window, created by <see cref="IDialogViewModelFactory.CreateCardOwnerLookup"/>.
/// </summary>
/// <remarks>
/// <para><b>Lines.</b> The window is a card window of the keyboard (<see cref="ICardScanTarget"/>, L3): the view hands every
/// finished line of the scan box to <see cref="SubmitLine"/>. The card settings are read at the start of every lookup – never a
/// snapshot taken at opening – so a desk window open for hours follows another window's <em>Apply</em> (L4). The latest line
/// wins: a new line stops the lookup that runs; the same line again while its lookup runs, or within 1.5 s of its line end,
/// is dropped quietly (a reader resends while the card stays in the field).</para>
/// <para><b>Session.</b> Unlike the walk the window follows its connection's current session: each lookup takes it at its
/// start and keeps it for its search, its photos and its thorough read (rule 4). Without a session the results stay
/// readable, the actions that read are off and a new line is answered with <em>Paused – the session of this window
/// ended</em> (L13). The lookup only reads: every read goes through a <see cref="ReadOnlyDirectoryReader"/>, and
/// <em>Assign a new card…</em> opens the walk, whose plan goes through the change pipeline (rule 5).</para>
/// <para><b>Memory only.</b> Results, photos, the history and the last line live in this view model and are dropped by
/// <see cref="WindowViewModelBase.Dispose()"/> (rule 1); the settings get choices only (<em>Use this format</em>, the pane),
/// the status line logs keys and counts, and <see cref="ToString"/> names counts.</para>
/// </remarks>
public sealed partial class CardOwnerLookupViewModel : WindowViewModelBase, IHasPageStatus, ICardScanTarget
{
    /// <summary>The history keeps the newest 20 lines (L11).</summary>
    public const int HistoryLimit = 20;

    /// <summary>Photos are read for the first 5 owners (L8).</summary>
    public const int PhotoLimit = 5;

    /// <summary>The same line again within this time of its line end is a reader resending the card (L3).</summary>
    public static readonly TimeSpan RepeatWindow = TimeSpan.FromMilliseconds(1_500);

    private readonly IScanFeedback _feedback;
    private readonly IObjectLocator? _locator;
    private readonly CancellationTokenSource _lifetime = new();

    // The read-only view of the session the lookups run on: one per session, detached when another session takes its place
    // or the window closes (a desk window open all day keeps no reader – and so no session – of an earlier connection).
    private ReadOnlyDirectoryReader? _reader;
    private IDirectorySession? _readerSession;

    // The latest line of the scan box and when it ended (the repeated-read rule); the line of the lookup that runs.
    private RecentLine? _recent;
    private string? _running;

    // The last line: what Look up again without a history entry looks up again.
    private (string RawLine, bool Typed)? _lastLine;

    // The last line read, for the live preview of the settings pane (section 5).
    private PreviewLine? _previewLine;

    // The answer shown, the request and the context it was found with, and its history entry (the thorough read follows it).
    private CardOwnerResult? _result;
    private CardOwnerSearchRequest? _request;
    private CardOwnerLookupContext? _context;
    private CardOwnerLookupQuerySummary? _query;
    private CardOwnerHistoryEntryViewModel? _entry;

    // A newer lookup makes an older one's answer void.
    private int _generation;
    private CancellationTokenSource? _photoCancel;
    private KeyboardLineClassifier _classifier;

    // Rebuilds Note in a new UI language; null when there is none.
    private Func<CardWalkNote>? _note;

    // Use this format saved the output without the confirmed copy (T7): why the next walk checks the reader, else null.
    private string? _formatNote;

    /// <param name="services">The dialog services of the connection window.</param>
    /// <param name="cards">The tones (D2); null = none.</param>
    /// <param name="locator"><em>Show in the tree</em> of the connection (L9); null = not offered.</param>
    public CardOwnerLookupViewModel(DialogServices services, CardServices? cards = null, IObjectLocator? locator = null)
        : base(services)
    {
        _feedback = cards?.Feedback ?? SilentScanFeedback.Instance;
        _locator = locator;
        _classifier = CurrentSettings.Classifier();
        Status = new PageStatusHolder(Localizer, services.Dispatcher, services.Lists.StatusLog);
        UpdateIdle();
        services.Settings.Changed += OnSettingsChanged;
        services.Sessions.SessionChanged += OnSessionChanged;
    }

    /// <summary>Raised with every tone, also with <em>Sounds</em> off: the view flashes the scan box (D4).</summary>
    public event EventHandler<ScanTone>? FeedbackGiven;

    public override string WindowTitle => Localizer[L.CardOwner.WindowTitle];

    /// <summary>The window's status line (L12).</summary>
    public PageStatusHolder Status { get; }

    /// <summary>One result card per owner, sorted by name (L8).</summary>
    public ObservableCollection<CardOwnerResultViewModel> Results { get; } = [];

    /// <summary>The result card the keyboard shortcuts act on: the first after every lookup (L9).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenPropertiesCommand), nameof(ShowInTreeCommand), nameof(AssignNewCardCommand), nameof(UseThisFormatCommand))]
    [NotifyCanExecuteChangedFor(nameof(CopyNameCommand), nameof(CopyLoginCommand), nameof(CopyDnCommand), nameof(CopyCardValueCommand))]
    public partial CardOwnerResultViewModel? SelectedResult { get; set; }

    /// <summary><em>Recent lookups (this window only)</em>, newest first, at most <see cref="HistoryLimit"/> (L11).</summary>
    public ObservableCollection<CardOwnerHistoryEntryViewModel> History { get; } = [];

    /// <summary>The note under the scan box: a rejection, a stray scan, a missing line end, a paused window.</summary>
    [ObservableProperty]
    public partial CardWalkNote? Note { get; private set; }

    /// <summary>
    /// The one-sentence summary of a lookup for the assertive live region (<em>Łucja Żółkiewska – Enabled, Locked out</em>); null
    /// from the start of a lookup until its answer, so the same answer again changes it and is announced again.
    /// </summary>
    [ObservableProperty]
    public partial string? Announcement { get; private set; }

    /// <summary>The window has the keyboard (the view sets it, L9): the ready note says <em>Paused</em> while another window has it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReadyText))]
    public partial bool HasKeyboard { get; set; } = true;

    /// <summary>A lookup ended without an owner: the empty state with <em>Search every stored value</em> (L7).</summary>
    public bool IsEmpty => _result is { Owners.Count: 0 };

    /// <summary>
    /// <em>No one in contoso.test has this card in uLLegPracCSN</em>; when nothing could be searched, why (the attribute is not
    /// in the schema, T6). Null while no empty result is shown.
    /// </summary>
    public string? EmptyText
    {
        get
        {
            if (!IsEmpty || _context is not { } context)
            {
                return null;
            }

            // The sentence names the attributes that were searched, and those no form of the number fits (NoForm: there is no
            // reason to give, and the thorough read reads them too) – never one that is missing or of a kind no card is
            // searched in; when no attribute is left, the first of those reasons stands instead (T6).
            var searched = _result!.Attributes
                .Where(a => a.State is CardSearchState.Searched or CardSearchState.NoForm)
                .Select(a => a.Name)
                .ToList();
            if (searched.Count == 0 && AttributeNotes.FirstOrDefault() is { } why)
            {
                return why;
            }

            var names = searched.Count > 0 ? searched : context.Attributes;
            var domain = context.Reader.Info.DomainDnsName;
            return names.Count == 1
                ? Localizer.Format(L.CardOwner.EmptyOne, domain, names[0])
                : Localizer.Format(L.CardOwner.EmptyMany, domain, string.Join(", ", names));
        }
    }

    /// <summary><em>What was searched</em>: <em>77 70 59 23 read as hex, 04 A1 B2 C3 read as decimal</em>.</summary>
    public string? SearchedNumbersText => _query is { } query
        ? string.Join(", ", query.Numbers.Select(n => Localizer.Format(L.CardOwner.NumberReadAs, CardBytesText.Of(n.Uid), EncodingWord(Localizer, n.Encoding))))
        : null;

    /// <summary><em>What was searched</em>: <em>{n} forms: hex with and without separators, …</em>.</summary>
    public string? SearchedFormsText => _result is { } result ? Localizer.Format(L.CardOwner.SearchedForms, result.FormCount) : null;

    /// <summary>
    /// <em>What was searched</em>: <em>Attributes searched: serialNumber, uLLegPracCSN</em> – the attributes of the answer shown
    /// (another window may change the card settings meanwhile); null while no answer is shown.
    /// </summary>
    public string? SearchedAttributesText => _result is { } result
        ? Localizer.Format(L.CardOwner.SearchedIn, string.Join(", ", result.Attributes.Select(a => a.Name)))
        : null;

    /// <summary><em>Attributes searched: uLLegPracCSN, serialNumber</em> – the attributes of the card settings of this moment.</summary>
    public string SearchedInText => Localizer.Format(L.CardOwner.SearchedIn, string.Join(", ", AttributesOf(CurrentSettings)));

    /// <summary>The searched attributes that could not be searched and why (T6: never a fallback to another attribute).</summary>
    public IReadOnlyList<string> AttributeNotes => _result is { } result && _context is { } context
        ? [.. result.Attributes.Select(a => a.State switch
            {
                CardSearchState.NotInSchema => Localizer.Format(L.CardOwner.AttributeMissing, a.Name, context.Reader.Info.DomainDnsName),
                CardSearchState.Unsupported => Localizer.Format(L.CardOwner.AttributeUnsupported, a.Name),
                _ => null,
            }).OfType<string>()]
        : [];

    /// <summary><em>This card is assigned to 2 people – a card should have one owner…</em> (L10), or null.</summary>
    public string? SeveralOwnersNote => Results.Count > 1 ? Localizer.Format(L.CardOwner.SeveralOwners, Results.Count) : null;

    /// <summary><em>At least 20 people have this value – check that uLLegPracCSN holds card numbers</em> (L7), or null.</summary>
    public string? TooManyNote => _result is { LimitReached: true } result && _request is { } request
        ? Localizer.Format(L.CardOwner.TooMany, request.SizeLimit, string.Join(", ", result.Owners.SelectMany(o => o.Matches.Select(m => m.Attribute)).Distinct(StringComparer.OrdinalIgnoreCase)))
        : null;

    /// <summary>
    /// After <em>Use this format</em> saved the output only – a typed line, or reader settings that changed after the lookup –
    /// the next walk starts with a check scan (T7); else null.
    /// </summary>
    public string? FormatNote => _formatNote is { } key ? Localizer[key] : null;

    /// <summary>The ready note (L2): <em>Ready – scan a card</em>, or why the window takes no card now.</summary>
    public string ReadyText =>
        Services.Sessions.Current is null ? Localizer[L.Cards.PausedSessionEnded]
        : IsSettingsOpen ? Localizer[L.Cards.PausedSettings]
        : !HasKeyboard ? Localizer[L.Cards.PausedNoKeyboard]
        : Localizer[L.CardOwner.Ready];

    /// <summary>The tool tip of the ready note: the guard's side effect, said openly (L3).</summary>
    public string GuardNote => Localizer[L.CardOwner.GuardNote];

    /// <summary>Scan or typed by timing, with the scan gap of the card settings of this moment (L4).</summary>
    public KeyboardLineClassifier Classifier => _classifier;

    /// <summary>The window takes lines: it is open and its settings pane is closed (L3; the view adds that it is shown).</summary>
    public bool TakesLines => !IsDisposed && !IsSettingsOpen;

    /// <summary><em>End lines after a pause</em> of the card settings of this moment.</summary>
    public bool EndLinesAfterPause => CurrentSettings.Format.EndLinesAfterPause;

    /// <summary>The lookup has no Ctrl+Z.</summary>
    IRelayCommand? ICardScanTarget.UndoCommand => null;

    /// <summary>The lookup that runs, or ran last (tests wait for it).</summary>
    internal Task Lookup { get; private set; } = Task.CompletedTask;

    /// <summary>The read of the photos that runs, or ran last.</summary>
    internal Task PhotoRead { get; private set; } = Task.CompletedTask;

    /// <summary>The tones: those of the window's <see cref="CardServices"/>, else none.</summary>
    internal IScanFeedback Feedback => _feedback;

    /// <summary>The window follows the connection's current session (L13): it does not end with one.</summary>
    protected override bool UsesSession => false;

    private CardAssignmentSettings CurrentSettings => Services.Settings.Current.CardAssignment;

    /// <summary>The word of an encoding in a sentence: <em>hex</em>, <em>decimal</em>.</summary>
    internal static string EncodingWord(ILocalizer localizer, CardInputEncoding encoding) =>
        localizer[encoding == CardInputEncoding.Hex ? L.CardOwner.EncodingHex : L.CardOwner.EncodingDecimal];

    /// <summary>
    /// One finished line of the scan box (the line end removed): told scan or typed by its timing (D4), then looked up (L4).
    /// </summary>
    public void SubmitLine(string text, KeyTiming timing)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(timing);
        var typed = _classifier.Classify(text, timing) == KeyLineKind.Typed;
        Submit(text, typed, fresh: false, timing.Count == text.Length ? timing.LargestGap : null);
    }

    /// <summary>
    /// The guard stopped a scan (D5): in this window while its settings pane was open (<paramref name="otherWindowTitle"/> null),
    /// or in another window of the program. The note says where it went and what became of it, with the attention tone; nothing
    /// is looked up (question 11). The title is shown, never logged (rule 1).
    /// </summary>
    public void ReportStrayScan(string? otherWindowTitle = null, CardStrayOutcome outcome = CardStrayOutcome.NotRestored)
    {
        if (IsDisposed)
        {
            return;
        }

        if (otherWindowTitle is null)
        {
            SetNote(() => new CardWalkNote(CardNoteKind.Attention, L.Cards.StrayNotReady, Localizer[L.Cards.StrayNotReady]));
        }
        else
        {
            var restored = outcome switch
            {
                CardStrayOutcome.Restored => L.Cards.StrayRestored,
                CardStrayOutcome.PasswordField => L.Cards.StrayPasswordField,
                CardStrayOutcome.ListSelection => L.Cards.StrayListSelection,
                _ => L.Cards.StrayCheckWindow,
            };
            SetNote(() => new CardWalkNote(
                CardNoteKind.Attention,
                L.Cards.StrayOtherWindow,
                $"{Localizer.Format(L.Cards.StrayOtherWindow, otherWindowTitle)}. {Localizer[restored]}"));
        }

        Play(ScanTone.Attention);
    }

    /// <summary>A scan-speed run and then 1 s of silence: the reader sends no line end. The note offers <em>End lines after a pause</em>.</summary>
    public void ReportNoLineEnd()
    {
        if (IsDisposed)
        {
            return;
        }

        SetNote(() => new CardWalkNote(CardNoteKind.Attention, L.Cards.NoLineEnd, Localizer[L.Cards.NoLineEnd])
        {
            Actions = [new CardNoteAction(Localizer[L.Cards.EndLinesAfterPause], EndLinesAfterPauseCommand)],
        });
        Play(ScanTone.Attention);
    }

    /// <summary>Counts only (rule 1).</summary>
    public override string ToString() => $"CardOwnerLookupViewModel {{ Results = {Results.Count}, History = {History.Count} }}";

    // ---- Lines -------------------------------------------------------------------------------------------

    /// <summary><em>Find</em> with the text of the scan box: a typed line (it did not end at reader speed).</summary>
    [RelayCommand(CanExecute = nameof(CanFind))]
    private void Find(string? text)
    {
        if (CanFind(text))
        {
            Submit(text!.Trim(), typed: true, fresh: false, largestGap: null);
        }
    }

    private bool CanFind(string? text) => TakesLines && !string.IsNullOrWhiteSpace(text);

    /// <summary>
    /// <em>Look up again</em>: the line of a history entry (also the Retry of a failed lookup, with the entry of its line), or
    /// the last line – looked up fresh on the current session, never a cached answer (L11, L13).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanLookUpAgain))]
    private void LookUpAgain(CardOwnerHistoryEntryViewModel? entry)
    {
        if (!CanLookUpAgain(entry))
        {
            return;
        }

        var (raw, typed) = entry is not null ? (entry.RawLine, entry.IsTyped) : _lastLine!.Value;
        Submit(raw, typed, fresh: true, largestGap: null);
    }

    private bool CanLookUpAgain(CardOwnerHistoryEntryViewModel? entry) =>
        TakesLines && Services.Sessions.Current is not null && (entry is not null || _lastLine is not null);

    /// <summary><em>Clear</em> of the history.</summary>
    [RelayCommand]
    private void ClearHistory() => History.Clear();

    /// <summary><em>End lines after a pause</em>: the offer of a reader that sends no line end (D4).</summary>
    [RelayCommand]
    private async Task EndLinesAfterPauseAsync()
    {
        SetNote(null);
        await Services.Settings.UpdateAsync(s => s.CardAssignment.Format.EndLinesAfterPause = true).ConfigureAwait(true);
    }

    /// <summary>
    /// A line of the scan box or the history: dropped when it repeats the line of the lookup that runs or the latest line within
    /// <see cref="RepeatWindow"/> (unless <paramref name="fresh"/>); else read with the card settings of this moment (L4) and
    /// looked up on the current session (L5). The latest line wins.
    /// </summary>
    private void Submit(string text, bool typed, bool fresh, int? largestGap)
    {
        if (IsDisposed || text.Length == 0 || IsSettingsOpen)
        {
            return;
        }

        var now = Services.Time.GetUtcNow();
        if (!fresh && _recent is { } recent && string.Equals(recent.Text, text, StringComparison.Ordinal)
            && (string.Equals(_running, text, StringComparison.Ordinal) || now - recent.At <= RepeatWindow))
        {
            // A reader resends while the card stays in the field: every resend is a line end of its own.
            _recent = recent with { At = now };
            return;
        }

        var settings = CurrentSettings;
        var query = CardLookupQuery.Parse(text, settings.Format.ToInputFormat());
        if (query.Error == CardLookupError.Empty)
        {
            // Nothing but separators: dropped quietly – no answer, no tone, not the latest line of the repeat rule and not the
            // live preview of the settings pane.
            return;
        }

        _previewLine = new PreviewLine(text, largestGap);
        _recent = new RecentLine(text, now);
        if (Services.Sessions.Current is not { } session)
        {
            SetNote(() => new CardWalkNote(CardNoteKind.Error, L.Cards.PausedSessionEnded, Localizer[L.Cards.PausedSessionEnded]));
            Play(ScanTone.Rejected);
            return;
        }

        _lastLine = (text, typed);
        if (!query.IsValid)
        {
            Reject(query, text, typed, now);
            return;
        }

        SetNote(null);
        Lookup = RunLookupAsync(session, query, settings, typed, text, now);
    }

    /// <summary>
    /// A line that is no card number (L4): the note, the rejection tone and the history; no search, and no old answer – neither
    /// the result cards nor what the status line said about them (a result, a failure and its Retry), L12.
    /// </summary>
    private void Reject(CardLookupQuery query, string text, bool typed, DateTimeOffset at)
    {
        _generation++;
        _running = null;
        Status.Clear();
        StopPhotos();
        ClearResult();
        var key = query.Error == CardLookupError.TooLong ? L.CardOwner.TooLong : L.CardOwner.NotANumber;
        SetNote(() => new CardWalkNote(CardNoteKind.Error, key, Localizer[key]));
        var entry = AddHistory(query, text, typed, at);
        entry.SetOutcome(CardOwnerOutcome.NotANumber);
        Announcement = Localizer[key];
        Play(ScanTone.Rejected);
    }

    // ---- The lookup (L5–L8) ------------------------------------------------------------------------------

    private async Task RunLookupAsync(
        IDirectorySession session, CardLookupQuery query, CardAssignmentSettings settings, bool typed, string text, DateTimeOffset at)
    {
        var generation = ++_generation;
        StopPhotos();
        ClearResult();
        _running = text;
        var reader = Reader(session);
        var attributes = AttributesOf(settings);
        var request = new CardOwnerSearchRequest(query, attributes)
        {
            StoredFormat = settings.Format.ToOutputFormat(),
            NameComparer = StringComparer.Create(Localizer.Culture, ignoreCase: true),
        };
        var context = new CardOwnerLookupContext(
            session, reader, request.Attributes, settings.Format.ToInputFormat(), typed, Services.Time.GetUtcNow(), Services.Time.LocalTimeZone)
        {
            TypedEncoding = settings.TypedEncoding,
            EndLinesAfterPause = settings.Format.EndLinesAfterPause,
            SentText = query.Text,
            ExpiringDays = Services.Settings.Current.ExpiringDays,
        };
        using var scope = Status.Begin(Localizer[L.CardOwner.Working], new PageStatusLog(L.CardOwner.Working));
        var token = scope.Token;
        try
        {
            var result = await Task.Run(() => CardOwnerSearch.FindAsync(reader, request, token), token).WaitAsync(token).ConfigureAwait(true);
            if (generation != _generation || IsDisposed)
            {
                return;
            }

            var entry = AddHistory(query, text, typed, at);
            Show(result, request, context, query, entry, settings.ShowPhotos, scope);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Replaced by a newer line, stopped, or the window closed: nothing to say, nothing kept.
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (generation == _generation && !IsDisposed)
            {
                // Retry looks up this line again – never whatever line came later.
                var entry = AddHistory(query, text, typed, at);
                entry.SetOutcome(CardOwnerOutcome.Failed);
                Failed(ex, scope, new PageStatusAction(Localizer[L.Common.Retry], LookUpAgainCommand, entry));
            }
        }
        finally
        {
            if (generation == _generation)
            {
                _running = null;
            }
        }
    }

    /// <summary>
    /// <em>Search every stored value</em> (L7): D12's read of every stored value of each searched attribute, on the session of the
    /// lookup it extends, the numbers looked up in memory and the read dropped at once.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSearchEveryValue))]
    private Task SearchEveryValueAsync()
    {
        if (!CanSearchEveryValue() || _request is not { } request || _context is not { } context || _query is not { } query)
        {
            return Task.CompletedTask;
        }

        // The whole read – its search and its answer – is the lookup that runs, as a line's lookup is.
        return Lookup = ReadEveryValueAsync(request, context, query);
    }

    private async Task ReadEveryValueAsync(CardOwnerSearchRequest request, CardOwnerLookupContext context, CardOwnerLookupQuerySummary query)
    {
        var entry = _entry;
        var generation = ++_generation;
        StopPhotos();
        using var scope = Status.Begin(
            Localizer.Format(L.CardOwner.ReadingStored, request.Attributes[0], 0), new PageStatusLog(L.CardOwner.ReadingStored, 0));
        var token = scope.Token;
        var progress = new StoredValuesProgress(p => scope.Report(
            Localizer.Format(L.CardOwner.ReadingStored, p.Attribute, p.Read), log: new PageStatusLog(L.CardOwner.ReadingStored, p.Read)));
        try
        {
            var result = await Task.Run(() => CardOwnerSearch.SearchEveryValueAsync(context.Reader, request, progress, token), token)
                .WaitAsync(token).ConfigureAwait(true);
            if (generation != _generation || IsDisposed)
            {
                return;
            }

            ClearResult();
            Show(result, request, context with { Thorough = true }, query.Query, entry, CurrentSettings.ShowPhotos, scope);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Replaced, stopped or closed: the empty state stays.
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (generation == _generation && !IsDisposed)
            {
                // The quick search's No owner stays the line's outcome; Retry reads every value again.
                Failed(ex, scope, new PageStatusAction(Localizer[L.Common.Retry], SearchEveryValueCommand));
            }
        }
    }

    private bool CanSearchEveryValue() =>
        !IsDisposed && _result is { Owners.Count: 0, Thorough: false } result && _context is { } context
        && ReferenceEquals(context.Session, Services.Sessions.Current)
        && result.Attributes.Any(a => a.State is CardSearchState.Searched or CardSearchState.NoForm);

    /// <summary>Shows an answer (L6–L10): the result cards, the notes, the status, the tone, the history and the photos.</summary>
    private void Show(
        CardOwnerResult result,
        CardOwnerSearchRequest request,
        CardOwnerLookupContext context,
        CardLookupQuery query,
        CardOwnerHistoryEntryViewModel? entry,
        bool showPhotos,
        OperationScope scope)
    {
        _result = result;
        _request = request;
        _context = context;
        _query = new CardOwnerLookupQuerySummary(query);
        _entry = entry;
        _formatNote = null;
        foreach (var hit in result.Owners)
        {
            Results.Add(new CardOwnerResultViewModel(Localizer, () => CurrentSettings, hit, context));
        }

        SelectedResult = Results.FirstOrDefault();
        var count = Results.Count;
        var first = Results.FirstOrDefault();
        if (count == 1)
        {
            scope.CompleteDone(Localizer[L.CardOwner.OwnerFound], new PageStatusLog(L.CardOwner.OwnerFound));
            entry?.SetOutcome(CardOwnerOutcome.OneOwner, first!.Name);
            Announcement = Localizer.Format(L.CardOwner.Summary, first!.Name, string.Join(", ", first.Pills.Select(p => p.Text)));
            Play(first.HasUsableAccount && first.IsCertain ? ScanTone.Accepted : ScanTone.Attention);
        }
        else if (count > 1)
        {
            var text = Localizer.Format(L.CardOwner.OwnersFound, count);
            scope.CompleteAttention(text, new PageStatusLog(L.CardOwner.OwnersFound, count));
            entry?.SetOutcome(CardOwnerOutcome.SeveralOwners, owners: count);
            Announcement = text;
            Play(ScanTone.Attention);
        }
        else
        {
            scope.CompleteDone(Localizer[L.CardOwner.NoOwner], new PageStatusLog(L.CardOwner.NoOwner));
            entry?.SetOutcome(CardOwnerOutcome.NoOwner);
            Announcement = EmptyText ?? Localizer[L.CardOwner.NoOwner];
            Play(ScanTone.Rejected);
        }

        RaiseResultChanged();
        if (showPhotos && count > 0)
        {
            ReadPhotos(context, [.. Results.Take(PhotoLimit)]);
        }
    }

    /// <summary>A failed lookup or thorough read (L12): the error with its Retry, the rejection tone.</summary>
    private void Failed(Exception ex, OperationScope scope, PageStatusAction retry)
    {
        var code = ResultCode.Of(ex);
        var text = PageStatusText.Failure(Localizer[L.CardOwner.Failed], Errors.Translate(ex), Localizer[L.Feedback.RetryNext], code);
        scope.CompleteError(text, new PageStatusLog(L.CardOwner.Failed).WithCode(code), retry);
        Announcement = text;
        Play(ScanTone.Rejected);
        RaiseResultChanged();
    }

    /// <summary>A new line in the history (newest first, at most <see cref="HistoryLimit"/>).</summary>
    private CardOwnerHistoryEntryViewModel AddHistory(CardLookupQuery query, string rawLine, bool typed, DateTimeOffset at)
    {
        var entry = new CardOwnerHistoryEntryViewModel(Localizer, at, Services.Time.LocalTimeZone, query.Text, rawLine, typed);
        History.Insert(0, entry);
        while (History.Count > HistoryLimit)
        {
            History.RemoveAt(History.Count - 1);
        }

        return entry;
    }

    /// <summary>The shown answer goes (a new line, a line that is no number, the window closes).</summary>
    private void ClearResult()
    {
        SelectedResult = null;
        Results.Clear();
        _result = null;
        _request = null;
        _context = null;
        _query = null;
        _entry = null;
        _formatNote = null;

        // The live region speaks when the text changes: without this the same answer again (the same card a minute later)
        // would be silent.
        Announcement = null;
        RaiseResultChanged();
    }

    private void RaiseResultChanged()
    {
        if (IsDisposed)
        {
            return;
        }

        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyText));
        OnPropertyChanged(nameof(SearchedNumbersText));
        OnPropertyChanged(nameof(SearchedAttributesText));
        OnPropertyChanged(nameof(SearchedFormsText));
        OnPropertyChanged(nameof(AttributeNotes));
        OnPropertyChanged(nameof(SeveralOwnersNote));
        OnPropertyChanged(nameof(TooManyNote));
        OnPropertyChanged(nameof(FormatNote));
        RefreshCommands();
    }

    /// <summary>The thumbnailPhoto of each owner, after the search, on the lookup's session (L8). Memory only.</summary>
    private void ReadPhotos(CardOwnerLookupContext context, IReadOnlyList<CardOwnerResultViewModel> results)
    {
        StopPhotos();
        var cancel = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _photoCancel = cancel;
        PhotoRead = ReadPhotosAsync(context.Reader, results, cancel.Token);
    }

    /// <summary>
    /// Stops the read of the photos and disposes its source, which also takes its registration off the window's lifetime (a desk
    /// window open all day would otherwise collect one per lookup). A read still running sees its token cancelled.
    /// </summary>
    private void StopPhotos()
    {
        if (_photoCancel is { } cancel)
        {
            _photoCancel = null;
            cancel.Cancel();
            cancel.Dispose();
        }
    }

    private async Task ReadPhotosAsync(IDirectoryReader reader, IReadOnlyList<CardOwnerResultViewModel> results, CancellationToken token)
    {
        foreach (var result in results)
        {
            byte[]? photo;
            try
            {
                var dn = result.DistinguishedName;
                var read = await Task.Run(() => reader.GetAsync(dn, [Core.ActiveDirectory.Attr.ThumbnailPhoto], token), token).ConfigureAwait(false);
                photo = read?.GetBytes(Core.ActiveDirectory.Attr.ThumbnailPhoto);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex) when (ex is DirectoryException or ObjectDisposedException)
            {
                photo = null;
            }

            await Services.Dispatcher.RunAsync(() =>
            {
                if (!token.IsCancellationRequested && !IsDisposed && photo is not null)
                {
                    result.Photo = photo;
                }
            }).ConfigureAwait(false);
        }
    }

    // ---- Actions (L9) ------------------------------------------------------------------------------------

    /// <summary><em>Open properties</em> (Alt+Enter): the property sheet of the result card (the selected one by default).</summary>
    [RelayCommand(CanExecute = nameof(CanRead))]
    private Task OpenPropertiesAsync(CardOwnerResultViewModel? result) =>
        CanRead(result) ? Services.Dialogs.ShowPropertiesAsync(Target(result)!.DistinguishedName) : Task.CompletedTask;

    /// <summary><em>Show in the tree</em>: the main window of this connection locates the person and comes to the front.</summary>
    [RelayCommand(CanExecute = nameof(CanShowInTree))]
    private void ShowInTree(CardOwnerResultViewModel? result)
    {
        if (CanShowInTree(result))
        {
            _locator!.Request(Target(result)!.DistinguishedName);
        }
    }

    private bool CanShowInTree(CardOwnerResultViewModel? result) => _locator is not null && CanRead(result);

    [RelayCommand(CanExecute = nameof(HasTarget))]
    private void CopyName(CardOwnerResultViewModel? result) => Copy(Target(result)?.Name);

    [RelayCommand(CanExecute = nameof(HasTarget))]
    private void CopyLogin(CardOwnerResultViewModel? result) => Copy(Target(result)?.Login);

    [RelayCommand(CanExecute = nameof(HasTarget))]
    private void CopyDn(CardOwnerResultViewModel? result) => Copy(Target(result)?.DistinguishedName);

    /// <summary><em>Copy the card value</em>: the value as stored.</summary>
    [RelayCommand(CanExecute = nameof(HasTarget))]
    private void CopyCardValue(CardOwnerResultViewModel? result) => Copy(Target(result)?.Match?.StoredValue);

    /// <summary>
    /// <em>Assign a new card…</em>: <em>Assign cards</em> for this person with <see cref="CardAssignmentRequest.Reissue"/>, so the
    /// new card replaces the old one (D10). Only for a card found in the attribute the walk writes (L9).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAssignNewCard))]
    private Task AssignNewCardAsync(CardOwnerResultViewModel? result)
    {
        if (!CanAssignNewCard(result))
        {
            return Task.CompletedTask;
        }

        var request = new CardAssignmentRequest([Target(result)!.DistinguishedName]) { Reissue = true };
        return Services.Dialogs.ShowBatchEditorAsync(new BatchEditorRequest([]) { Cards = request });
    }

    private bool CanAssignNewCard(CardOwnerResultViewModel? result) => CanRead(result) && Target(result)!.ReissueDisabledReason is null;

    /// <summary>
    /// <em>Use this format for assigning cards</em> (T7): the output that wrote the stored value is saved; a scan matched in the
    /// reader's encoding also confirms the settings (the read confirms the input), a typed number does not – the next walk
    /// starts with a check scan.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanUseFormat))]
    private async Task UseThisFormatAsync(CardOwnerResultViewModel? result)
    {
        if (!CanUseFormat(result) || Target(result) is not { StoredFormat: { } stored } target)
        {
            return;
        }

        var output = stored.Format.Output;
        var confirm = !target.Context.Typed && stored.Match.Number?.Encoding == target.Context.InputEncoding;
        var confirmed = false;
        await Services.Settings.UpdateAsync(s =>
        {
            var format = s.CardAssignment.Format;
            format.OutputEncoding = output.Encoding;
            format.ByteOrder = output.ByteOrder;
            format.Separator = output.Separator;
            format.Padding = output.Padding;
            format.FixedWidth = output.FixedWidth;
            confirmed = confirm
                && format.ToInputFormat() == target.Context.Input
                && format.EndLinesAfterPause == target.Context.EndLinesAfterPause;
            if (confirmed)
            {
                s.CardAssignment.Confirm();
            }
        }).ConfigureAwait(true);

        // The note says why the next walk checks the reader: the line was typed, or the reader input of the settings (its
        // encoding, prefix, suffix, other lengths or line ends) is no longer the one this scan was read with (another window
        // changed it).
        _formatNote = confirmed ? null : target.Context.Typed ? L.CardOwner.TypedNotConfirmed : L.CardOwner.ReaderChangedNotConfirmed;
        OnPropertyChanged(nameof(FormatNote));
    }

    private bool CanUseFormat(CardOwnerResultViewModel? result) => Acts && Target(result) is { CanUseFormat: true };

    private CardOwnerResultViewModel? Target(CardOwnerResultViewModel? result) => result ?? SelectedResult;

    private bool HasTarget(CardOwnerResultViewModel? result) => Acts && Target(result) is not null;

    /// <summary>
    /// The actions of a result card can run: not while the settings pane lies over the window - its Alt+Enter is a key binding of
    /// the whole window, which the disabled lookup under the pane does not stop.
    /// </summary>
    private bool Acts => !IsDisposed && !IsSettingsOpen;

    /// <summary>An action that reads: the result was found on the session that is still the connection's (rule 4, L13).</summary>
    private bool CanRead(CardOwnerResultViewModel? result) =>
        HasTarget(result) && ReferenceEquals(Target(result)!.Context.Session, Services.Sessions.Current);

    private void Copy(string? text)
    {
        if (!string.IsNullOrEmpty(text))
        {
            Services.Clipboard.SetText(text);
        }
    }

    // ---- State -------------------------------------------------------------------------------------------

    /// <summary>The tone (with <em>Sounds</em>) and its visual twin (always).</summary>
    private void Play(ScanTone tone)
    {
        FeedbackGiven?.Invoke(this, tone);
        if (CurrentSettings.Sounds)
        {
            _feedback.Play(tone);
        }
    }

    private void SetNote(Func<CardWalkNote>? build)
    {
        _note = build;
        Note = build?.Invoke();
    }

    /// <summary>The idle status (L12): <em>Looking up cards in uLLegPracCSN (contoso.test)</em>.</summary>
    private void UpdateIdle()
    {
        var attributes = AttributesOf(CurrentSettings);
        Status.SetIdle(Services.Sessions.Current is { } session
            ? Localizer.Format(attributes.Count == 1 ? L.CardOwner.IdleOne : L.CardOwner.IdleMany, string.Join(", ", attributes), session.Info.DomainDnsName)
            : Localizer[L.Errors.NotConnected]);
    }

    /// <summary>The walk's attribute and the <em>Also look in</em> attributes (T8), each once.</summary>
    private static IReadOnlyList<string> AttributesOf(CardAssignmentSettings settings) =>
        [.. new[] { settings.Attribute }.Concat(settings.LookupAttributes ?? []).Where(a => !string.IsNullOrWhiteSpace(a)).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// The read-only view of <paramref name="session"/>: the lookups of one session share it; the reader of an earlier session is
    /// detached (its result can no longer read, rule 4 and L13).
    /// </summary>
    private ReadOnlyDirectoryReader Reader(IDirectorySession session)
    {
        if (_reader is { } reader && ReferenceEquals(_readerSession, session))
        {
            return reader;
        }

        DetachReader();
        _reader = ReadOnlyDirectoryReader.Of(session);
        _readerSession = session;
        return _reader;
    }

    private void DetachReader()
    {
        _reader?.Detach();
        _reader = null;
        _readerSession = null;
    }

    private void RefreshCommands()
    {
        FindCommand.NotifyCanExecuteChanged();
        LookUpAgainCommand.NotifyCanExecuteChanged();
        SearchEveryValueCommand.NotifyCanExecuteChanged();
        OpenPropertiesCommand.NotifyCanExecuteChanged();
        ShowInTreeCommand.NotifyCanExecuteChanged();
        CopyNameCommand.NotifyCanExecuteChanged();
        CopyLoginCommand.NotifyCanExecuteChanged();
        CopyDnCommand.NotifyCanExecuteChanged();
        CopyCardValueCommand.NotifyCanExecuteChanged();
        AssignNewCardCommand.NotifyCanExecuteChanged();
        UseThisFormatCommand.NotifyCanExecuteChanged();
        OpenSettingsCommand.NotifyCanExecuteChanged();
        ApplySettingsCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Another window changed the card settings (L4, L12): the next lookup reads them; the texts that name them follow.</summary>
    private void OnSettingsChanged(object? sender, EventArgs e) => _ = Services.Dispatcher.RunAsync(() =>
    {
        if (IsDisposed)
        {
            return;
        }

        _classifier = CurrentSettings.Classifier();
        UpdateIdle();
        OnPropertyChanged(nameof(Classifier));
        OnPropertyChanged(nameof(EndLinesAfterPause));
        OnPropertyChanged(nameof(SearchedInText));
        foreach (var result in Results)
        {
            result.Refresh();
        }

        RefreshCommands();
    });

    /// <summary>
    /// The connection's session changed (L13): a lookup of the old session stops, its results stay readable, and the actions that
    /// read follow the new state.
    /// </summary>
    private void OnSessionChanged(object? sender, EventArgs e) => _ = Services.Dispatcher.RunAsync(() =>
    {
        if (IsDisposed)
        {
            return;
        }

        if ((_context is { } context && !ReferenceEquals(context.Session, Services.Sessions.Current)) || _running is not null)
        {
            _generation++;
            _running = null;
            Status.Operation?.Dispose();
            StopPhotos();
        }

        if (_readerSession is not null && !ReferenceEquals(_readerSession, Services.Sessions.Current))
        {
            DetachReader();
        }

        if (Services.Sessions.Current is null)
        {
            CloseSettingsPane();
        }

        UpdateIdle();
        OnPropertyChanged(nameof(ReadyText));
        RefreshCommands();
    });

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        UpdateIdle();
        Note = _note?.Invoke();
        OnPropertyChanged(string.Empty);
        foreach (var result in Results)
        {
            result.Refresh();
        }

        foreach (var entry in History)
        {
            entry.Relocalize();
        }
    }

    /// <summary>Drops the results, the photos, the history and the last line, and stops what runs (rule 1).</summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Services.Settings.Changed -= OnSettingsChanged;
            Services.Sessions.SessionChanged -= OnSessionChanged;
            _generation++;
            _lifetime.Cancel();
            StopPhotos();
            _lifetime.Dispose();
            Status.Operation?.Dispose();
            CloseSettingsPane();
            SelectedResult = null;
            Results.Clear();
            History.Clear();
            _result = null;
            _request = null;
            _context = null;
            _query = null;
            _entry = null;
            _recent = null;
            _running = null;
            _lastLine = null;
            _previewLine = null;
            _note = null;
            Note = null;
            Announcement = null;
            DetachReader();
        }

        base.Dispose(disposing);
    }

    /// <summary>The latest line of the scan box and when it ended (memory only).</summary>
    internal sealed record RecentLine(string Text, DateTimeOffset At)
    {
        public override string ToString() => $"RecentLine {{ Length = {Text.Length} }}";
    }

    /// <summary>The last line read with its largest gap: the live preview of the settings pane (memory only).</summary>
    internal sealed record PreviewLine(string RawText, int? LargestGap)
    {
        public override string ToString() => $"PreviewLine {{ Length = {RawText.Length} }}";
    }

    private sealed class StoredValuesProgress(Action<CardStoredValuesProgress> report) : IProgress<CardStoredValuesProgress>
    {
        public void Report(CardStoredValuesProgress value) => report(value);
    }
}

/// <summary>The query of the answer shown (for <em>What was searched</em> and the thorough read). Memory only.</summary>
internal sealed record CardOwnerLookupQuerySummary(CardLookupQuery Query)
{
    public IReadOnlyList<CardLookupNumber> Numbers => Query.Numbers;

    /// <summary>Counts only.</summary>
    public override string ToString() => $"CardOwnerLookupQuerySummary {{ Numbers = {Numbers.Count} }}";
}
