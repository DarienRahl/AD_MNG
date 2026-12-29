using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.MailAddresses;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PropertySheets;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.MailAddresses;

/// <summary>
/// "Mail addresses" (docs/dev/p3-mail-addresses.md 9): the recipients of a selection, an OU or a group with their addresses
/// and what is inconsistent in them, and one action for the chosen ones - add an alias, set the primary address, remove a
/// domain's aliases, set <c>mail</c> to the primary address, hide from the address lists or show again. <em>Next</em> builds
/// the change plan with the address checks on and shows it in a <see cref="Changes.ChangePlanPreviewViewModel"/> (rule 5):
/// preview, execution, results and undo. AD attributes only; no Exchange server is called.
/// </summary>
/// <remarks>
/// <para><b>One status line</b> (<see cref="Status"/>): reading the recipients (with Stop), checking the changes (with
/// Stop), why the list is incomplete or nothing changed, at rest the totals. While the plan is shown the line is the
/// preview's (<see cref="PageStatusHolder.Front"/>), so closing during the execution asks like every window.</para>
/// <para>A read that was stopped or failed leaves no list: nothing is planned from half of it.</para>
/// <para>The recipients and their addresses stay in memory (rule 1): no name, address, domain or template is saved in the
/// settings, and nothing but message keys and counts reaches the diagnostic log.</para>
/// <para>The global catalog of the window's DC (rule 4) is opened only in a forest of several domains whose DC is a ready
/// global catalog; it is read only and closed with the window or when the session ends.</para>
/// </remarks>
public sealed partial class MailAddressesViewModel : WindowViewModelBase, IHasPageStatus
{
    /// <summary>Recipients handed to the window at a time while it reads.</summary>
    internal const int RowsPerStep = 200;

    /// <summary>How long <em>Next</em> waits for the global-catalog session before it checks in this domain only.</summary>
    internal static readonly TimeSpan GlobalCatalogWait = TimeSpan.FromSeconds(20);

    private readonly BatchEngines _engines;
    private readonly IDirectoryConnector? _connector;
    private readonly MailAddressesStart _start;
    private readonly CancellationTokenSource _lifetime = new();

    private bool _initialized;

    // The forest (null: not read, or it could not be read) and its global catalog.
    private ForestInfo? _forest;
    private bool _forestRead;
    private IReadOnlyList<string> _suffixes = [];
    private Task? _globalCatalog;
    private bool _connectingCatalog;
    private IDirectorySession? _globalCatalogSession;
    private ReadOnlyDirectoryReader? _globalCatalogReader;

    // Why the list is incomplete, and what was counted of a complete one.
    private ReadProblem _readProblem;
    private Exception? _readError;
    private int _includedCount;
    private int _includedUnderPolicy;
    private int _notIncluded;
    private int _withoutAddress;
    private int _withoutPrimary;
    private int _severalPrimaries;
    private int _mailDiffers;

    public MailAddressesViewModel(DialogServices services, BatchEngines engines, IDirectoryConnector? connector, MailAddressesStart start)
        : base(services)
    {
        _engines = engines ?? throw new ArgumentNullException(nameof(engines));
        _connector = connector;
        _start = start ?? throw new ArgumentNullException(nameof(start));
        Status = new PageStatusHolder(Localizer, services.Dispatcher, services.Lists.StatusLog);
        RefreshActions();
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

    public override string WindowTitle => Localizer[L.MailAddresses.Title];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetailsStep), nameof(IsPreviewStep), nameof(CanEdit))]
    public partial MailAddressesStep Step { get; private set; }

    public bool IsDetailsStep => Step == MailAddressesStep.Details;

    public bool IsPreviewStep => Step == MailAddressesStep.Preview;

    // ---- Recipients ------------------------------------------------------------------------------------------

    public BulkObservableCollection<MailRecipientRow> Rows { get; } = [];

    /// <summary>The recipients are being read.</summary>
    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    /// <summary>The whole source was read: only then can a plan be made.</summary>
    [ObservableProperty]
    public partial bool IsComplete { get; private set; }

    /// <summary><em>Next</em> is checking the changes.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    public partial bool IsBusy { get; private set; }

    /// <summary>The recipients the next plan takes.</summary>
    public int IncludedCount => _includedCount;

    /// <summary>The fields of the Details step can be changed.</summary>
    public bool CanEdit => !IsBusy && !IsSessionEnded && Session is not null && Step == MailAddressesStep.Details;

    /// <summary>The counts of the list once it was read whole (also the status line at rest).</summary>
    [ObservableProperty]
    public partial string Totals { get; private set; } = string.Empty;

    /// <summary>What the list says when the source was read whole and holds no recipient; empty otherwise.</summary>
    [ObservableProperty]
    public partial string EmptyText { get; private set; } = string.Empty;

    // ---- What to do ------------------------------------------------------------------------------------------

    /// <summary>The actions; <em>Hide</em> and <em>Show</em> only when the schema has <c>msExchHideFromAddressLists</c>.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<Option<MailAction>> Actions { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsDomain), nameof(NeedsLocalPart), nameof(NeedsKeepOld))]
    public partial MailAction Action { get; set; }

    public bool NeedsDomain => Action is MailAction.AddAlias or MailAction.SetPrimary or MailAction.RemoveDomain;

    /// <summary>A local part template can be given (empty: the current one is kept).</summary>
    public bool NeedsLocalPart => AddsAddresses(Action);

    public bool NeedsKeepOld => Action == MailAction.SetPrimary;

    /// <summary>The domains of the recipients' addresses with counts, the domain name and the forest's UPN suffixes.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<MailDomainChoice> DomainChoices { get; private set; } = [];

    /// <summary>The domain of the action: typed or picked.</summary>
    [ObservableProperty]
    public partial string Domain { get; set; } = string.Empty;

    /// <summary>The local part in the batch editor's template syntax; empty keeps the current one.</summary>
    [ObservableProperty]
    public partial string LocalPartTemplate { get; set; } = string.Empty;

    /// <summary><em>Keep the old address as an alias</em> (on by default).</summary>
    [ObservableProperty]
    public partial bool KeepOldAsAlias { get; set; } = true;

    /// <summary>How far new addresses are checked for uniqueness; null for an action that adds none.</summary>
    [ObservableProperty]
    public partial string? ScopeNote { get; private set; }

    /// <summary>What Exchange may overwrite; null for an action that changes no address.</summary>
    [ObservableProperty]
    public partial string? ExchangeNote { get; private set; }

    /// <summary>What is missing or wrong in the fields, said after <em>Next</em>; cleared when they change.</summary>
    [ObservableProperty]
    public partial string? Error { get; private set; }

    /// <summary>The global-catalog session is open (a forest of several domains whose DC is a ready GC).</summary>
    internal bool HasGlobalCatalog => _globalCatalogReader is not null;

    /// <summary>The background read of the forest, its suffixes and the global catalog (tests await it).</summary>
    internal Task ContextRead { get; private set; } = Task.CompletedTask;

    /// <summary>The connect of the global catalog, if one was started (tests await it).</summary>
    internal Task GlobalCatalogConnected => _globalCatalog ?? Task.CompletedTask;

    /// <summary>
    /// Reads the recipients, the forest and the domain choices. Never throws; a stopped or failed read can be run again from
    /// the status line.
    /// </summary>
    public override Task InitializeAsync()
    {
        if (_initialized || Session is not { } session)
        {
            UpdateLasting();
            return Task.CompletedTask;
        }

        _initialized = true;
        ContextRead = ReadContextAsync(session);
        return Task.WhenAll(ContextRead, ReadAsync());
    }

    /// <summary><em>Read again</em>: the recipients from scratch.</summary>
    [RelayCommand(CanExecute = nameof(CanRead))]
    private Task ReadAgainAsync() => ReadAsync();

    private bool CanRead() => !IsLoading && !IsBusy && !IsSessionEnded && Session is not null && Step == MailAddressesStep.Details;

    protected override void OnSessionEnded()
    {
        _lifetime.Cancel();

        // A read or a check that still runs says nothing any more; the line says for good that the session ended.
        Status.Operation?.Dispose();
        CloseGlobalCatalog();
        ScopeNote = null;
        UpdateLasting();
        OnPropertyChanged(nameof(CanEdit));
        NotifyCommands();
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        RefreshActions();
        foreach (var row in Rows)
        {
            row.RefreshTexts(Localizer);
        }

        Error = null;
        UpdateDomainChoices();
        UpdateTotals();
        UpdateScopeNote();
        UpdateExchangeNote();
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
            CloseGlobalCatalog();

            // The recipients live only as long as the window.
            Rows.ReplaceAll([]);
            DomainChoices = [];
            _suffixes = [];
        }

        base.Dispose(disposing);
    }

    /// <summary>Counts only: no name, DN, address or domain.</summary>
    public override string ToString() => $"Mail addresses ({Step}, {Rows.Count} recipients, {Action})";

    // ---- Reading ---------------------------------------------------------------------------------------------

    private async Task ReadAsync()
    {
        var session = Session;
        if (session is null || IsLoading || IsSessionEnded || IsDisposed)
        {
            return;
        }

        ResetList();
        _readProblem = ReadProblem.None;
        _readError = null;
        UpdateLasting();

        using var reading = Status.Begin(Localizer[L.MailAddresses.Reading], new PageStatusLog(L.MailAddresses.Reading));
        var token = reading.Token;
        IsLoading = true;
        try
        {
            var total = _start.Source is ExtractionSource.Objects named ? named.DistinguishedNames.Count : 0;
            await Task.Run(() => StreamAsync(session, total, reading, token), token).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            if (IsDisposed || reading.IsEnded || !ReferenceEquals(Session, session))
            {
                return;
            }

            _notIncluded = total > 0 ? Math.Max(total - Rows.Count, 0) : 0;
            CountFindings();
            IsComplete = true;
            UpdateDomainChoices();
            UpdateTotals();
            UpdateExchangeNote();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || IsSessionEnded))
        {
            // Stopped by the operator: nothing is kept. Closed or the session ended: nothing to say (also for the error a
            // closed connection raises while a search runs).
            if (!IsSessionEnded && !IsDisposed && reading.IsCancelling)
            {
                ResetList();
                _readProblem = ReadProblem.Stopped;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ResetList();
            _readProblem = ReadProblem.Failed;
            _readError = ex;
        }
        finally
        {
            IsLoading = false;
            UpdateLasting();
        }
    }

    /// <summary>The recipients on a worker thread, handed to the window <see cref="RowsPerStep"/> at a time.</summary>
    private async Task StreamAsync(IDirectorySession session, int total, OperationScope reading, CancellationToken token)
    {
        var found = new List<MailRecipient>(RowsPerStep);
        var count = 0;
        await foreach (var recipient in MailAddressReader.ReadAsync(session, _start.Source, _start.Types, token).ConfigureAwait(false))
        {
            found.Add(recipient);
            if (found.Count == RowsPerStep)
            {
                await AddRowsAsync(found, count += found.Count, total, reading, token).ConfigureAwait(false);
                found = new List<MailRecipient>(RowsPerStep);
            }
        }

        if (found.Count > 0)
        {
            await AddRowsAsync(found, count + found.Count, total, reading, token).ConfigureAwait(false);
        }
    }

    private Task AddRowsAsync(IReadOnlyList<MailRecipient> found, int count, int total, OperationScope reading, CancellationToken token) =>
        Services.Dispatcher.InvokeAsync(
            () =>
            {
                if (IsDisposed || reading.IsEnded || token.IsCancellationRequested)
                {
                    return;
                }

                Rows.AddRange([.. found.Select(r => new MailRecipientRow(r, Localizer, OnIncludedChanged))]);
                _includedCount += found.Count;
                _includedUnderPolicy += found.Count(r => r.PolicyApplies);
                OnPropertyChanged(nameof(IncludedCount));
                if (total > 0)
                {
                    reading.Report(
                        Localizer.Format(L.MailAddresses.ReadingProgress, PageStatusText.Progress(Localizer, count, total)),
                        PageProgress.Of(count, total),
                        new PageStatusLog(L.MailAddresses.ReadingProgress, count, total));
                }
                else
                {
                    reading.Report(
                        Localizer.Format(L.MailAddresses.ReadingCount, count),
                        log: new PageStatusLog(L.MailAddresses.ReadingCount, count));
                }
            },
            UiDispatchPriority.Background);

    private void ResetList()
    {
        Rows.ReplaceAll([]);
        IsComplete = false;
        _includedCount = 0;
        _includedUnderPolicy = 0;
        _notIncluded = 0;
        _withoutAddress = _withoutPrimary = _severalPrimaries = _mailDiffers = 0;
        OnPropertyChanged(nameof(IncludedCount));
        UpdateDomainChoices();
        UpdateTotals();
        UpdateExchangeNote();
    }

    private void CountFindings()
    {
        _withoutAddress = _withoutPrimary = _severalPrimaries = _mailDiffers = 0;
        foreach (var row in Rows)
        {
            _withoutAddress += row.Findings.HasFlag(MailFindings.NoAddress) ? 1 : 0;
            _withoutPrimary += row.Findings.HasFlag(MailFindings.NoPrimary) ? 1 : 0;
            _severalPrimaries += row.Findings.HasFlag(MailFindings.SeveralPrimaries) ? 1 : 0;
            _mailDiffers += row.Findings.HasFlag(MailFindings.MailDiffers) ? 1 : 0;
        }
    }

    private void OnIncludedChanged(MailRecipientRow row)
    {
        var delta = row.IsIncluded ? 1 : -1;
        _includedCount += delta;
        if (row.PolicyApplies)
        {
            _includedUnderPolicy += delta;
        }

        Error = null;
        OnPropertyChanged(nameof(IncludedCount));
        UpdateTotals();
        UpdateExchangeNote();
        NextCommand.NotifyCanExecuteChanged();
    }

    // ---- The forest, the domains and the global catalog -------------------------------------------------------

    /// <summary>The UPN suffixes and the forest, then the global catalog when it is needed. Never throws.</summary>
    private async Task ReadContextAsync(IDirectorySession session)
    {
        var token = _lifetime.Token;
        try
        {
            var suffixes = await UpnFieldViewModel.ReadUpnSuffixesAsync(session, token).ConfigureAwait(true);
            if (IsDisposed || IsSessionEnded)
            {
                return;
            }

            _suffixes = suffixes;
            UpdateDomainChoices();
            ForestInfo? forest = null;
            try
            {
                forest = await Task.Run(() => ForestScope.ReadAsync(session, token), token).ConfigureAwait(true);
            }
            catch (DirectoryException)
            {
                // The planner reads the forest again; an unknown one counts as this domain only.
            }

            if (IsDisposed || IsSessionEnded)
            {
                return;
            }

            _forest = forest;
            _forestRead = true;
            if (forest is { DomainCount: > 1 } && _connector is { } connector && session.Info.IsGlobalCatalogReady == true)
            {
                _connectingCatalog = true;
                _globalCatalog = ConnectGlobalCatalogAsync(session, connector, token);
            }

            UpdateScopeNote();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Stopped with the window or the session; the domain choices and the note stay as they are.
        }
    }

    private async Task ConnectGlobalCatalogAsync(IDirectorySession session, IDirectoryConnector connector, CancellationToken cancellationToken)
    {
        try
        {
            var catalog = await connector.ConnectGlobalCatalogAsync(session, cancellationToken).ConfigureAwait(true);
            if (IsDisposed || IsSessionEnded || !ReferenceEquals(Session, session))
            {
                // Too late: the window closed or its session ended meanwhile.
                DisposeQuietly(catalog);
                return;
            }

            _globalCatalogSession = catalog;
            _globalCatalogReader = ReadOnlyDirectoryReader.Of(catalog);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // No GC session: new addresses are checked in this domain only, and the note and the plan say so.
        }
        finally
        {
            _connectingCatalog = false;
            UpdateScopeNote();
        }
    }

    /// <summary>
    /// Waits for the global-catalog session that is being connected (at most <see cref="GlobalCatalogWait"/>); after that the
    /// plan checks in this domain only and says so.
    /// </summary>
    private async Task WaitForGlobalCatalogAsync(CancellationToken cancellationToken)
    {
        // The forest decides whether there is one to wait for.
        if (!ContextRead.IsCompleted)
        {
            await ContextRead.WaitAsync(cancellationToken).ConfigureAwait(true);
        }

        if (_globalCatalog is not { IsCompleted: false } connecting)
        {
            return;
        }

        try
        {
            await connecting.WaitAsync(GlobalCatalogWait, Services.Time, cancellationToken).ConfigureAwait(true);
        }
        catch (TimeoutException)
        {
            // Checked in this domain only.
        }
    }

    private void CloseGlobalCatalog()
    {
        _globalCatalogReader?.Detach();
        _globalCatalogReader = null;
        if (_globalCatalogSession is { } catalog)
        {
            _globalCatalogSession = null;
            DisposeQuietly(catalog);
        }
    }

    private static void DisposeQuietly(IDirectorySession session) => Task.Run(async () =>
    {
        try
        {
            await session.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Closing a read-only session that is gone anyway.
        }
    }).Forget();

    // ---- Texts -----------------------------------------------------------------------------------------------

    private static bool AddsAddresses(MailAction action) => action is MailAction.AddAlias or MailAction.SetPrimary;

    private static bool ChangesAddresses(MailAction action) => action is not (MailAction.Hide or MailAction.Show);

    private void RefreshActions()
    {
        var chosen = Action;
        var actions = new List<Option<MailAction>>
        {
            new(MailAction.AddAlias, Localizer[L.MailAddresses.ActionAddAlias]),
            new(MailAction.SetPrimary, Localizer[L.MailAddresses.ActionSetPrimary]),
            new(MailAction.RemoveDomain, Localizer[L.MailAddresses.ActionRemoveDomain]),
            new(MailAction.AlignMail, Localizer[L.MailAddresses.ActionAlignMail]),
        };
        if ((Session?.Schema ?? OpenedSessionSchema)?.FindAttribute(Attr.HideFromAddressLists) is not null)
        {
            actions.Add(new(MailAction.Hide, Localizer[L.MailAddresses.ActionHide]));
            actions.Add(new(MailAction.Show, Localizer[L.MailAddresses.ActionShow]));
        }

        Actions = actions;
        Action = chosen;

        // A combo box loses its selection when its items are replaced: it reads the value again.
        OnPropertyChanged(nameof(Action));
    }

    private void UpdateDomainChoices()
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var domain in Rows.SelectMany(r => r.Domains))
        {
            counts[domain] = counts.GetValueOrDefault(domain) + 1;
        }

        if (Session is { } session)
        {
            foreach (var domain in _suffixes.Prepend(session.Info.DomainDnsName))
            {
                counts.TryAdd(domain, 0);
            }
        }

        // An editable combo box may clear its text - and write that back - when its items are replaced: the typed domain stays.
        var typed = Domain;
        DomainChoices =
        [
            .. counts
                .OrderByDescending(c => c.Value)
                .ThenBy(c => c.Key, StringComparer.OrdinalIgnoreCase)
                .Select(c => new MailDomainChoice(c.Key, c.Value, Localizer.Format(L.MailAddresses.DomainChoice, c.Key, c.Value))),
        ];

        Domain = typed;
        OnPropertyChanged(nameof(Domain));
    }

    private void UpdateTotals()
    {
        EmptyText = IsComplete && Rows.Count == 0 ? Localizer[L.MailAddresses.ViewNoRecipients] : string.Empty;
        if (!IsComplete)
        {
            Totals = string.Empty;
            Status.SetIdle(null);
            return;
        }

        var parts = new List<string> { Localizer.Format(L.MailAddresses.Recipients, Rows.Count) };
        AddCount(L.MailAddresses.LeftOut, Rows.Count - _includedCount);
        AddCount(L.MailAddresses.NotIncluded, _notIncluded);
        AddCount(L.MailAddresses.WithoutAddress, _withoutAddress);
        AddCount(L.MailAddresses.WithoutPrimary, _withoutPrimary);
        AddCount(L.MailAddresses.SeveralPrimaries, _severalPrimaries);
        AddCount(L.MailAddresses.MailDiffers, _mailDiffers);
        Totals = string.Join(" ", parts);
        Status.SetIdle(Totals);

        void AddCount(string key, int count)
        {
            if (count > 0)
            {
                parts.Add(Localizer.Format(key, count));
            }
        }
    }

    private void UpdateScopeNote()
    {
        if (!_forestRead || IsDisposed || IsSessionEnded || !AddsAddresses(Action) || Session is not { } session)
        {
            ScopeNote = null;
            return;
        }

        ScopeNote = _connectingCatalog
            ? Localizer[L.MailAddresses.ScopeConnecting]
            : ScopeText(session, _globalCatalogReader is not null);
    }

    /// <summary>How far new addresses are searched, with or without the global catalog.</summary>
    private string ScopeText(IDirectorySession session, bool hasForestReader) => MailAddressScope.For(_forest, hasForestReader) switch
    {
        UniquenessScope.Forest => Localizer.Format(L.MailAddresses.ScopeForest, session.Info.Server),
        UniquenessScope.ForestSingleDomain => Localizer[L.MailAddresses.ScopeForestSingleDomain],
        _ => Localizer[L.MailAddresses.ScopeDomain],
    };

    private void UpdateExchangeNote()
    {
        if (!ChangesAddresses(Action))
        {
            ExchangeNote = null;
            return;
        }

        var note = Localizer[L.MailAddresses.ExchangeNote];
        ExchangeNote = _includedUnderPolicy > 0
            ? note + " " + Localizer.Format(L.MailAddresses.UnderPolicy, _includedUnderPolicy)
            : note;
    }

    /// <summary>
    /// The state of the window that lasts: its session ended, there is none, or the list could not be read whole. None while
    /// the plan is shown: the line is the preview's then, which says itself that its session ended.
    /// </summary>
    private void UpdateLasting() => Status.SetLasting(Preview is not null
        ? null
        : SessionEndedStatus
            ?? (Session is null ? PageStatus.Error(NoSessionMessage, new PageStatusLog(L.Errors.NotConnected), canClose: false) : null)
            ?? ReadProblemStatus());

    private PageStatus? ReadProblemStatus()
    {
        var again = new PageStatusAction(Localizer[L.MailAddresses.ReadAgain], ReadAgainCommand);
        if (_readProblem == ReadProblem.Stopped)
        {
            return PageStatus.Attention(
                Localizer[L.MailAddresses.ReadStopped], new PageStatusLog(L.MailAddresses.ReadStopped), again, canClose: false);
        }

        if (_readProblem == ReadProblem.Failed && _readError is { } error)
        {
            var code = ResultCode.Of(error);
            return PageStatus.Error(
                PageStatusText.Failure(Localizer[L.MailAddresses.ReadFailed], Errors.Translate(error), Localizer[L.Feedback.RetryNext], code),
                new PageStatusLog(L.MailAddresses.ReadFailed).WithCode(code),
                again,
                canClose: false);
        }

        return null;
    }

    private void NotifyCommands()
    {
        ReadAgainCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
        BackCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsLoadingChanged(bool value) => NotifyCommands();

    partial void OnIsCompleteChanged(bool value) => NotifyCommands();

    partial void OnIsBusyChanged(bool value) => NotifyCommands();

    partial void OnStepChanged(MailAddressesStep value) => NotifyCommands();

    partial void OnActionChanged(MailAction value)
    {
        Error = null;
        UpdateScopeNote();
        UpdateExchangeNote();

        // An action the schema cannot do is not planned.
        NextCommand.NotifyCanExecuteChanged();
    }

    partial void OnDomainChanged(string value) => Error = null;

    partial void OnLocalPartTemplateChanged(string value) => Error = null;
}
