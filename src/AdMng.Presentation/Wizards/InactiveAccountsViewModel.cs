using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Quarantine;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Presentation.AccountReview;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Wizards;

/// <summary>
/// "Inactive accounts" (docs/dev/p3-inactive-wizard.md), stage 1: <em>Find</em> lists the inactive users and computers of the
/// domain or one container with why each is not checked by default; the operator chooses the quarantine OU and the note;
/// <em>Next</em> reads the checked accounts again and plans disable, note and move, which the preview executes and undoes.
/// Opened from the account review (docs/dev/p3-daily-small.md 4), <em>Find</em> lists only the handed accounts that the
/// search and the rules would offer.
/// </summary>
/// <remarks>
/// Nothing is read on open. A change of what is searched drops the list; the switches and the number of days of "recently
/// created" only change which rows are checked. The accounts stay in memory; the settings keep the quarantine OU (portable),
/// the note and the days.
/// </remarks>
public sealed partial class InactiveAccountsViewModel : PlanWizardViewModel
{
    /// <summary>Accounts handed to the window at a time while it reads.</summary>
    internal const int RowsPerStep = 100;

    private readonly DomainControllerReader _domainControllers;
    private readonly QuarantineReader _reader;

    // The domain of the window's session, kept for the texts after the session ended.
    private readonly string _domainName;

    // What the complete list was read with; null without one.
    private QuarantineCriteria? _listed;

    // The accounts handed over from the account review, each once; null = the search is not limited to them.
    private IReadOnlyList<string>? _handedOver;

    // Grows when the list is dropped: the answer of an older read of the domain controllers belongs to no list any more.
    private int _generation;
    private bool _checkedAllDomainControllers;
    private bool _noteIsDefault;
    private bool _applyingNote;
    private int _includedCount;

    public InactiveAccountsViewModel(
        DialogServices services, BatchEngines engines, DomainControllerReader domainControllers, InactiveAccountsStart start)
        : base(services, engines)
    {
        ArgumentNullException.ThrowIfNull(start);
        _domainControllers = domainControllers ?? throw new ArgumentNullException(nameof(domainControllers));
        _reader = new QuarantineReader(services.Time);
        _domainName = Session?.Info.DomainDnsName ?? string.Empty;

        var settings = services.Settings.Current;
        var saved = settings.InactiveAccounts;
        InactiveDays = Math.Clamp(
            saved.InactiveDays ?? settings.InactiveDays, QuarantineCriteria.MinInactiveDays, QuarantineCriteria.MaxInactiveDays);
        RecentlyCreatedDays = saved.RecentlyCreatedDays ?? QuarantineRuleOptions.DefaultRecentlyCreatedDays;
        _noteIsDefault = saved.NoteText is null;
        SetNote(saved.NoteText ?? Localizer[L.Quarantine.DefaultNote]);
        if (start.AccountDns is { } accounts)
        {
            // The account review lists users of the domain.
            _handedOver = DistinctNames(accounts);
            IncludeComputers = false;
            IncludeDisabled = start.IncludeDisabled;
        }

        if (Session is { } session)
        {
            ContainerDn = _handedOver is null ? Container(start.ContainerDn, session) : null;
            if (saved.QuarantineContainer is { } portable)
            {
                var dn = DistinguishedName.FromPortable(portable, session.Info.DefaultNamingContext);
                QuarantineDn = IsInDomain(dn, session) ? dn : null;
            }
        }

        UpdateTotals();
        UpdateLasting();
    }

    public override string WindowTitle => Localizer[L.Quarantine.Title];

    public override bool IsReady => Session is not null;

    // ---- What is searched ------------------------------------------------------------------------------------

    /// <summary>The container searched; null for the whole domain.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScopeText), nameof(HasContainer))]
    public partial string? ContainerDn { get; private set; }

    public bool HasContainer => ContainerDn is not null;

    /// <summary>Only the accounts handed over from the account review are searched.</summary>
    public bool IsHandedOver => _handedOver is not null;

    /// <summary>
    /// How many accounts the account review handed over and, once the list was read, how many of them are not in it; empty
    /// when the search is not limited to them.
    /// </summary>
    public string HandedOverText
    {
        get
        {
            if (_handedOver is not { } handed)
            {
                return string.Empty;
            }

            var text = Localizer.Format(L.Quarantine.HandedOver, handed.Count);
            var missing = handed.Count - Rows.Count;
            return IsComplete && missing > 0 ? $"{text} {Localizer.Format(L.Quarantine.HandedOverNotListed, missing)}" : text;
        }
    }

    /// <summary>The domain name or the path of the container.</summary>
    public string ScopeText => ContainerDn is { } dn ? AddressResolver.ToDisplayPath(dn) : _domainName;

    /// <summary>The containers below the chosen one too (the domain always with all of them).</summary>
    [ObservableProperty]
    public partial bool IncludeSubcontainers { get; set; } = true;

    [ObservableProperty]
    public partial bool IncludeUsers { get; set; } = true;

    [ObservableProperty]
    public partial bool IncludeComputers { get; set; } = true;

    /// <summary>Also accounts that are disabled already.</summary>
    [ObservableProperty]
    public partial bool IncludeDisabled { get; set; }

    /// <summary>Inactive for (days), at least <see cref="QuarantineCriteria.MinInactiveDays"/>.</summary>
    [ObservableProperty]
    public partial int InactiveDays { get; set; }

    /// <summary>What the search cannot know: the last logon is replicated late and misses Microsoft 365.</summary>
    public string LogonHint => Localizer[L.Quarantine.LogonHint];

    // ---- What is checked by default --------------------------------------------------------------------------

    [ObservableProperty]
    public partial bool ExcludeServiceAccounts { get; set; } = true;

    [ObservableProperty]
    public partial bool ExcludeRecentlyCreated { get; set; } = true;

    /// <summary>"Created in the last M days".</summary>
    [ObservableProperty]
    public partial int RecentlyCreatedDays { get; set; }

    [ObservableProperty]
    public partial bool ExcludeRecentPasswordChange { get; set; } = true;

    // ---- What is done ----------------------------------------------------------------------------------------

    /// <summary>The quarantine OU; null until chosen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(QuarantineText))]
    public partial string? QuarantineDn { get; private set; }

    public string QuarantineText => QuarantineDn is { } dn ? AddressResolver.ToDisplayPath(dn) : Localizer[L.Quarantine.NotChosen];

    /// <summary>The operator's note; empty writes the marker alone.</summary>
    [ObservableProperty]
    public partial string NoteText { get; set; } = string.Empty;

    /// <summary>Note the container each object comes from.</summary>
    [ObservableProperty]
    public partial bool RecordOrigin { get; set; } = true;

    // ---- The list --------------------------------------------------------------------------------------------

    public BulkObservableCollection<InactiveAccountRow> Rows { get; } = [];

    [ObservableProperty]
    public partial InactiveAccountRow? SelectedRow { get; set; }

    /// <summary>The whole search was read: only then can a plan be made.</summary>
    [ObservableProperty]
    public partial bool IsComplete { get; private set; }

    /// <summary>What the list says when the search found nothing; empty otherwise.</summary>
    [ObservableProperty]
    public partial string EmptyText { get; private set; } = string.Empty;

    /// <summary>The counts of the list once it was read whole (also the status line at rest).</summary>
    [ObservableProperty]
    public partial string Totals { get; private set; } = string.Empty;

    /// <summary>The exact last logon is being read from the domain controllers.</summary>
    [ObservableProperty]
    public partial bool IsReadingDomainControllers { get; private set; }

    /// <summary>The accounts the next plan takes.</summary>
    public int IncludedCount => _includedCount;

    /// <summary>The fields that change what is searched or done (not while a search runs).</summary>
    public bool CanEditCriteria => CanEdit && !IsLoading;

    private protected override string ReadingKey => L.Quarantine.Reading;

    private protected override bool HasSomethingToPlan => IsComplete && IncludedCount > 0;

    private protected override bool IsOccupied => IsReadingDomainControllers;

    /// <summary>Counts only: no name, DN or note.</summary>
    public override string ToString() => $"Inactive accounts ({Step}, {Rows.Count} accounts, {IncludedCount} included)";

    /// <summary>Nothing is read on open: <em>Find</em> (<see cref="PlanWizardViewModel.ReadAgainCommand"/>) reads.</summary>
    public override Task InitializeAsync()
    {
        UpdateLasting();
        return Task.CompletedTask;
    }

    // ---- Reading ---------------------------------------------------------------------------------------------

    private protected override async Task<bool> PrepareReadAsync()
    {
        Error = SearchProblem();
        if (Error is not null)
        {
            return false;
        }

        await SaveSettingsAsync().ConfigureAwait(true);
        return true;
    }

    private string? SearchProblem()
    {
        if (!IncludeUsers && !IncludeComputers)
        {
            return Localizer[L.Quarantine.ChooseType];
        }

        if (InactiveDays is < QuarantineCriteria.MinInactiveDays or > QuarantineCriteria.MaxInactiveDays)
        {
            return Localizer.Format(L.Quarantine.DaysInvalid, QuarantineCriteria.MinInactiveDays, QuarantineCriteria.MaxInactiveDays);
        }

        return ContainerDn is { } dn && Session is { } session && !IsInDomain(dn, session)
            ? Localizer[L.Quarantine.ContainerOutside]
            : null;
    }

    private protected override async Task LoadAsync(IDirectorySession session, OperationScope reading, CancellationToken cancellationToken)
    {
        var criteria = Criteria(session);
        var options = RuleOptions(criteria.InactiveDays);
        await Task.Run(() => StreamAsync(session, criteria, options, reading, cancellationToken), cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        if (IsStale(session, reading))
        {
            return;
        }

        var byName = StringComparer.Create(Localizer.Culture, ignoreCase: true);
        Rows.ReplaceAll([.. Rows.OrderBy(r => r.Name, byName).ThenBy(r => r.DistinguishedName, StringComparer.OrdinalIgnoreCase)]);
        _listed = criteria;
        IsComplete = true;

        // A switch changed while the list was read: the rows read before it follow.
        if (RuleOptions(criteria.InactiveDays) != options)
        {
            EvaluateRows();
        }

        Recount();
        NotifyCommands();
    }

    /// <summary>The accounts on a worker thread, handed to the window <see cref="RowsPerStep"/> at a time.</summary>
    private async Task StreamAsync(
        IDirectorySession session, QuarantineCriteria criteria, QuarantineRuleOptions options, OperationScope reading, CancellationToken token)
    {
        var found = new List<QuarantineAccount>(RowsPerStep);
        var count = 0;
        await foreach (var account in _reader.ReadAsync(session, criteria, null, token).ConfigureAwait(false))
        {
            found.Add(account);
            if (found.Count == RowsPerStep)
            {
                await AddRowsAsync(found, count += found.Count, options, reading, token).ConfigureAwait(false);
                found = new List<QuarantineAccount>(RowsPerStep);
            }
        }

        if (found.Count > 0)
        {
            await AddRowsAsync(found, count + found.Count, options, reading, token).ConfigureAwait(false);
        }
    }

    private Task AddRowsAsync(
        IReadOnlyList<QuarantineAccount> found, int count, QuarantineRuleOptions options, OperationScope reading, CancellationToken token) =>
        Services.Dispatcher.InvokeAsync(
            () =>
            {
                if (IsDisposed || reading.IsEnded || token.IsCancellationRequested)
                {
                    return;
                }

                var zone = Services.Time.LocalTimeZone;
                Rows.AddRange([.. found.Select(a => new InactiveAccountRow(a, options, Localizer, zone, OnIncludedChanged))]);
                reading.Report(
                    Localizer.Format(L.Quarantine.ReadingCount, count),
                    log: new PageStatusLog(L.Quarantine.ReadingCount, count));
            },
            UiDispatchPriority.Background);

    private protected override void ResetData()
    {
        _generation++;
        _listed = null;
        _checkedAllDomainControllers = false;
        SelectedRow = null;
        Rows.ReplaceAll([]);
        IsComplete = false;
        _includedCount = 0;
        OnPropertyChanged(nameof(IncludedCount));
        UpdateTotals();
        NotifyCommands();
    }

    // ---- The criteria and the switches -----------------------------------------------------------------------

    partial void OnContainerDnChanged(string? value) => CriteriaChanged();

    partial void OnIncludeSubcontainersChanged(bool value)
    {
        if (ContainerDn is not null)
        {
            CriteriaChanged();
        }
    }

    partial void OnIncludeUsersChanged(bool value) => CriteriaChanged();

    partial void OnIncludeComputersChanged(bool value) => CriteriaChanged();

    partial void OnIncludeDisabledChanged(bool value) => CriteriaChanged();

    partial void OnInactiveDaysChanged(int value) => CriteriaChanged();

    // What was listed or is being read belongs to other criteria.
    private void CriteriaChanged()
    {
        Error = null;
        if (IsLoading)
        {
            // The view disables the fields while reading; a change all the same stops the read.
            Status.Operation?.Cancel();
        }
        else if (_listed is not null || Rows.Count > 0)
        {
            ResetData();
        }
    }

    partial void OnExcludeServiceAccountsChanged(bool value) => RulesChanged();

    partial void OnExcludeRecentlyCreatedChanged(bool value) => RulesChanged();

    partial void OnExcludeRecentPasswordChangeChanged(bool value) => RulesChanged();

    partial void OnRecentlyCreatedDaysChanged(int value)
    {
        var clamped = Math.Clamp(value, 0, InactiveAccountsSettings.MaxRecentlyCreatedDays);
        if (clamped != value)
        {
            RecentlyCreatedDays = clamped;
            return;
        }

        RulesChanged();
    }

    private void RulesChanged()
    {
        Error = null;
        if (_listed is null)
        {
            return;
        }

        EvaluateRows();
        Recount();
    }

    private void EvaluateRows()
    {
        var options = RuleOptions(_listed!.InactiveDays);
        foreach (var row in Rows)
        {
            row.Evaluate(options, Localizer);
        }
    }

    partial void OnNoteTextChanged(string value)
    {
        if (!_applyingNote)
        {
            _noteIsDefault = false;
        }

        Error = null;
    }

    private void SetNote(string text)
    {
        _applyingNote = true;
        try
        {
            NoteText = text;
        }
        finally
        {
            _applyingNote = false;
        }
    }

    partial void OnSelectedRowChanged(InactiveAccountRow? value) => PropertiesCommand.NotifyCanExecuteChanged();

    /// <summary>
    /// <em>Search all accounts</em>: the search is no longer limited to the handed accounts and their list is dropped; the
    /// other fields stay as they are.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSearchAll))]
    private void SearchAll()
    {
        if (!CanSearchAll())
        {
            return;
        }

        _handedOver = null;
        Error = null;
        OnPropertyChanged(nameof(IsHandedOver));
        ResetData();
    }

    private bool CanSearchAll() => IsHandedOver && CanEditCriteria;

    private void OnIncludedChanged(InactiveAccountRow row)
    {
        _includedCount += row.IsIncluded ? 1 : -1;
        Error = null;
        OnPropertyChanged(nameof(IncludedCount));
        UpdateTotals();
        NextCommand.NotifyCanExecuteChanged();
    }

    private void Recount()
    {
        _includedCount = Rows.Count(r => r.IsIncluded);
        OnPropertyChanged(nameof(IncludedCount));
        UpdateTotals();
        NextCommand.NotifyCanExecuteChanged();
    }

    private QuarantineCriteria Criteria(IDirectorySession session) => new QuarantineCriteria
    {
        BaseDn = ContainerDn ?? session.Info.DefaultNamingContext,
        Scope = ContainerDn is not null && !IncludeSubcontainers ? SearchScope.OneLevel : SearchScope.Subtree,
        Users = IncludeUsers,
        Computers = IncludeComputers,
        InactiveDays = InactiveDays,
        IncludeDisabled = IncludeDisabled,
        QuarantineContainerDn = QuarantineDn,
        OnlyDistinguishedNames = _handedOver,
        PageSize = Services.Settings.Current.PageSize,
    }.Normalized();

    private QuarantineRuleOptions RuleOptions(int inactiveDays) => new()
    {
        InactiveDays = inactiveDays,
        RecentlyCreatedDays = RecentlyCreatedDays,
        ExcludeServiceAccounts = ExcludeServiceAccounts,
        ExcludeRecentlyCreated = ExcludeRecentlyCreated,
        ExcludeRecentPasswordChange = ExcludeRecentPasswordChange,
    };

    // ---- Commands --------------------------------------------------------------------------------------------

    [RelayCommand(CanExecute = nameof(CanEditCriteria))]
    private async Task ChooseContainerAsync()
    {
        if (Session is not { } session)
        {
            return;
        }

        var picked = await Services.Dialogs.PickContainerAsync(session, ContainerDn).ConfigureAwait(true);
        if (picked is not null && CanEditCriteria && ReferenceEquals(Session, session))
        {
            ContainerDn = Container(picked, session);
        }
    }

    [RelayCommand(CanExecute = nameof(CanUseWholeDomain))]
    private void UseWholeDomain() => ContainerDn = null;

    private bool CanUseWholeDomain() => CanEditCriteria && ContainerDn is not null;

    [RelayCommand(CanExecute = nameof(CanEditCriteria))]
    private async Task ChooseQuarantineAsync()
    {
        if (Session is not { } session)
        {
            return;
        }

        var picked = await Services.Dialogs.PickContainerAsync(session, QuarantineDn).ConfigureAwait(true);
        if (picked is null || !CanEditCriteria || !ReferenceEquals(Session, session))
        {
            return;
        }

        bool allowed;
        try
        {
            // The kind of the object too: CN=Builtin and CN=LostAndFound can be picked but take no accounts.
            allowed = await QuarantineTarget.IsAllowedAsync(session, picked, Lifetime).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!IsDisposed && !IsSessionEnded)
            {
                Error = Localizer.Format(L.Quarantine.TargetNotRead, Errors.Translate(ex));
            }

            return;
        }

        if (IsDisposed || !CanEditCriteria || !ReferenceEquals(Session, session))
        {
            return;
        }

        if (!allowed)
        {
            // The choice made before stays.
            Error = Localizer[L.Quarantine.TargetInvalid];
            return;
        }

        QuarantineDn = picked;
        Error = null;
        RemoveRowsInQuarantine();
        await SaveSettingsAsync().ConfigureAwait(true);
    }

    // Objects in the quarantine OU are not offered (they are there already).
    private void RemoveRowsInQuarantine()
    {
        if (!DistinguishedName.TryParse(QuarantineDn, out var quarantine) || quarantine.IsRoot)
        {
            return;
        }

        var kept = Rows.Where(r => !(DistinguishedName.TryParse(r.DistinguishedName, out var dn) && dn.IsDescendantOf(quarantine)))
            .ToList();
        if (kept.Count != Rows.Count)
        {
            Rows.ReplaceAll(kept);
            Recount();
            NotifyCommands();
        }
    }

    /// <summary>Checks the rows without a reason that counts; boxes set by hand are forgotten.</summary>
    [RelayCommand(CanExecute = nameof(CanSelect))]
    private void SelectSuggested() => SetAll(null);

    /// <summary>Unchecks every row.</summary>
    [RelayCommand(CanExecute = nameof(CanSelect))]
    private void Clear() => SetAll(false);

    private bool CanSelect() => CanEditCriteria && IsComplete && Rows.Count > 0;

    private void SetAll(bool? choice)
    {
        foreach (var row in Rows)
        {
            row.SetChoice(choice);
        }

        Error = null;
        Recount();
    }

    [RelayCommand(CanExecute = nameof(CanOpenProperties))]
    private Task PropertiesAsync(InactiveAccountRow? row) =>
        (row ?? SelectedRow) is { IsGone: false } target
            ? Services.Dialogs.ShowPropertiesAsync(target.DistinguishedName)
            : Task.CompletedTask;

    private bool CanOpenProperties(InactiveAccountRow? row) => !IsSessionEnded && (row ?? SelectedRow) is { IsGone: false };

    /// <summary>
    /// The exact last logon (<c>lastLogon</c>) of the listed accounts on every domain controller. An account that logged on
    /// within the period is unchecked; a domain controller that cannot be read is named, then the values are a lower bound,
    /// as they are when the domain controllers cannot be listed.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSelect))]
    private async Task CheckDomainControllersAsync()
    {
        if (Session is not { } session || !CanSelect())
        {
            return;
        }

        var rows = Rows.Where(r => !r.IsGone).ToList();
        if (rows.Count == 0)
        {
            return;
        }

        var generation = _generation;
        Error = null;
        using var reading = Status.Begin(
            Localizer.Format(L.Quarantine.ReadingDomainControllers, rows.Count),
            new PageStatusLog(L.Quarantine.ReadingDomainControllers, rows.Count));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(reading.Token, Lifetime);
        var token = linked.Token;
        IsReadingDomainControllers = true;
        try
        {
            var names = rows.Select(r => r.DistinguishedName).ToList();
            var reads = await Task.Run(() => _domainControllers.ReadWithListAsync(session, names, [Attr.LastLogon], token), token)
                .ConfigureAwait(true);
            if (IsStale(session, reading) || generation != _generation)
            {
                return;
            }

            if (reading.IsCancelling)
            {
                DomainControllersStopped(reading);
                return;
            }

            ApplyExactLastLogon(rows, reads, reading);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (reading.IsCancelling && !IsDisposed && !IsSessionEnded)
            {
                DomainControllersStopped(reading);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!IsDisposed && !IsSessionEnded)
            {
                var code = ResultCode.Of(ex);
                reading.CompleteError(
                    PageStatusText.Failure(Localizer[L.Quarantine.DomainControllersFailed], Errors.Translate(ex), null, code),
                    new PageStatusLog(L.Quarantine.DomainControllersFailed).WithCode(code));
            }
        }
        finally
        {
            IsReadingDomainControllers = false;
        }
    }

    partial void OnIsReadingDomainControllersChanged(bool value) => NotifyCommands();

    private void ApplyExactLastLogon(
        IReadOnlyList<InactiveAccountRow> rows, DomainControllerReads read, OperationScope reading)
    {
        var reads = read.Reads;
        var answered = reads.Where(r => r.Succeeded).ToList();
        if (answered.Count == 0)
        {
            reading.CompleteError(
                PageStatusText.Failure(Localizer[L.Quarantine.DomainControllersFailed], DomainControllerRead.DescribeFailures(reads)),
                new PageStatusLog(L.Quarantine.DomainControllersFailed),
                new PageStatusAction(Localizer[L.Quarantine.ViewCheckDomainControllers], CheckDomainControllersCommand));
            return;
        }

        var recent = 0;
        foreach (var row in rows)
        {
            // A logon seen by an earlier check stays seen, also when that domain controller does not answer this time.
            var exact = answered.Select(r => r.Find(row.DistinguishedName)?.GetFileTime(Attr.LastLogon))
                .Append(row.ExactLastLogon)
                .Max();
            row.ExactLastLogonOnlyServer = read.OnlyServer;
            row.SetExactLastLogon(exact, Localizer);
            if (row.Reasons.HasFlag(QuarantineReasons.RecentLogon))
            {
                recent++;
            }
        }

        _checkedAllDomainControllers = read.ListRead && answered.Count == reads.Count;
        Recount();
        if (!read.ListRead)
        {
            reading.CompleteAttention(
                Localizer.Format(L.Quarantine.DomainControllersNotListed, recent),
                new PageStatusLog(L.Quarantine.DomainControllersNotListed, recent));
            return;
        }

        var done = Localizer.Format(
            L.Quarantine.DomainControllersDone, PageStatusText.Progress(Localizer, answered.Count, reads.Count), recent);
        var log = new PageStatusLog(L.Quarantine.DomainControllersDone, answered.Count, reads.Count, recent);
        if (answered.Count == reads.Count)
        {
            reading.CompleteDone(done, log);
        }
        else
        {
            // The names of the domain controllers are on screen only; the log copy has the numbers.
            reading.CompleteAttention(
                $"{done} {Localizer.Format(L.Quarantine.DomainControllersNotRead, DomainControllerRead.DescribeFailures(reads))}",
                log);
        }
    }

    private void DomainControllersStopped(OperationScope reading) =>
        reading.CompleteAttention(
            Localizer[L.Quarantine.DomainControllersStopped],
            new PageStatusLog(L.Quarantine.DomainControllersStopped),
            new PageStatusAction(Localizer[L.Quarantine.ViewCheckDomainControllers], CheckDomainControllersCommand));

    private protected override void NotifyDerivedCommands()
    {
        OnPropertyChanged(nameof(CanEditCriteria));
        ChooseContainerCommand.NotifyCanExecuteChanged();
        UseWholeDomainCommand.NotifyCanExecuteChanged();
        SearchAllCommand.NotifyCanExecuteChanged();
        ChooseQuarantineCommand.NotifyCanExecuteChanged();
        SelectSuggestedCommand.NotifyCanExecuteChanged();
        ClearCommand.NotifyCanExecuteChanged();
        CheckDomainControllersCommand.NotifyCanExecuteChanged();
        PropertiesCommand.NotifyCanExecuteChanged();
    }

    // ---- Texts -----------------------------------------------------------------------------------------------

    private protected override void RefreshTexts()
    {
        if (_noteIsDefault)
        {
            SetNote(Localizer[L.Quarantine.DefaultNote]);
        }

        foreach (var row in Rows)
        {
            row.RefreshTexts(Localizer);
        }

        OnPropertyChanged(nameof(ScopeText));
        OnPropertyChanged(nameof(QuarantineText));
        OnPropertyChanged(nameof(LogonHint));
        UpdateTotals();
    }

    private void UpdateTotals()
    {
        // It counts the rows that are (not) listed, so it follows every change of the list.
        OnPropertyChanged(nameof(HandedOverText));
        EmptyText = IsComplete && Rows.Count == 0 ? Localizer[L.Quarantine.NoAccounts] : string.Empty;
        if (!IsComplete)
        {
            Totals = string.Empty;
            Status.SetIdle(Session is null ? null : Localizer[L.Quarantine.Idle]);
            return;
        }

        var parts = new List<string>
        {
            Localizer.Format(L.Quarantine.Listed, Rows.Count),
            Localizer.Format(L.Quarantine.CheckedCount, _includedCount),
        };
        AddCount(L.Quarantine.PrivilegedCount, Rows.Count(r => r.Reasons.HasFlag(QuarantineReasons.Privileged)));
        AddCount(L.Quarantine.ProtectedCount, Rows.Count(r => r.Reasons.HasFlag(QuarantineReasons.Protected)));
        AddCount(L.Quarantine.DisabledCount, Rows.Count(r => r.IsDisabled));
        AddCount(L.Quarantine.GoneCount, Rows.Count(r => r.IsGone));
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

    // ---- Settings and DNs ------------------------------------------------------------------------------------

    private Task SaveSettingsAsync()
    {
        var quarantine = Session is { } session && QuarantineDn is { } dn
            ? DistinguishedName.ToPortable(dn, session.Info.DefaultNamingContext)
            : null;
        var note = _noteIsDefault ? null : NoteText;
        var days = InactiveDays;
        var created = RecentlyCreatedDays;
        return Services.Settings.UpdateAsync(s =>
        {
            var saved = s.InactiveAccounts;
            saved.QuarantineContainer = quarantine ?? saved.QuarantineContainer;
            saved.NoteText = note;
            saved.RecentlyCreatedDays = created == QuarantineRuleOptions.DefaultRecentlyCreatedDays ? null : created;

            // A number of days that cannot be searched is not remembered.
            if (days is >= QuarantineCriteria.MinInactiveDays and <= QuarantineCriteria.MaxInactiveDays)
            {
                saved.InactiveDays = days == Math.Clamp(s.InactiveDays, QuarantineCriteria.MinInactiveDays, QuarantineCriteria.MaxInactiveDays)
                    ? null
                    : days;
            }
        });
    }

    // Each handed account once, as the search asks for it (compared as DNs); the count of the not listed is over these.
    private static List<string> DistinctNames(IEnumerable<string> accounts) =>
        [.. accounts.Where(n => DistinguishedName.TryParse(n, out var dn) && !dn.IsRoot).DistinctBy(DistinguishedName.KeyOf)];

    // The domain itself is "the whole domain".
    private static string? Container(string? dn, IDirectorySession session) =>
        dn is null || DistinguishedName.AreEqual(dn, session.Info.DefaultNamingContext) ? null : dn;

    private static bool IsInDomain(string dn, IDirectorySession session) =>
        DistinguishedName.TryParse(dn, out var parsed)
        && DistinguishedName.TryParse(session.Info.DefaultNamingContext, out var domain)
        && parsed.DomainComponent.Equals(domain)
        && !IsWithin(parsed, session.Info.ConfigurationNamingContext);

    private static bool IsWithin(DistinguishedName dn, string? containerDn) =>
        DistinguishedName.TryParse(containerDn, out var container) && !container.IsRoot
        && (dn == container || dn.IsDescendantOf(container));
}
