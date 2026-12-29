using AdMng.Core.Batch.Quarantine;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Presentation.AccountReview;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Wizards;

/// <summary>
/// "Delete quarantined accounts" (docs/dev/p3-inactive-delete.md), stage 2 of the inactive accounts wizard: <em>Find</em>
/// lists the disabled accounts of the quarantine OU whose note is old enough, with why one is not deleted here; nothing is
/// checked. <em>Next</em> reads the checked accounts and their last logon again and plans one delete each; the preview asks
/// for the number of objects (and, without the AD Recycle Bin, once more), reads them a last time and executes. There is no
/// undo.
/// </summary>
/// <remarks>
/// Nothing is read on open. A change of the OU or of the days drops the list; <em>Also delete child objects</em> (off when
/// the window opens, never saved) only changes which rows have a box. The accounts stay in memory; the settings keep the
/// quarantine OU (portable) and the days.
/// </remarks>
public sealed partial class QuarantineDeleteViewModel : PlanWizardViewModel
{
    /// <summary>Accounts handed to the window at a time while it reads.</summary>
    internal const int RowsPerStep = 100;

    private readonly DomainControllerReader _domainControllers;
    private readonly QuarantineReader _reader;

    // What the complete list was read with; null without one.
    private Listing? _listed;

    // Grows when the list is dropped: the answer of an older read belongs to no list any more.
    private int _generation;
    private int _tooRecent;
    private int _includedCount;

    public QuarantineDeleteViewModel(DialogServices services, BatchEngines engines, DomainControllerReader domainControllers)
        : base(services, engines)
    {
        _domainControllers = domainControllers ?? throw new ArgumentNullException(nameof(domainControllers));
        _reader = new QuarantineReader(services.Time);
        IsRecycleBinOff = RecycleBinWarning.Applies(Session?.Info);

        var saved = services.Settings.Current.InactiveAccounts;
        Days = saved.DeleteAfterDays ?? QuarantineDeleteRules.DefaultDays;
        if (Session is { } session && saved.QuarantineContainer is { } portable)
        {
            var dn = DistinguishedName.FromPortable(portable, session.Info.DefaultNamingContext);
            QuarantineDn = QuarantineTarget.IsAllowedDn(dn, session.Info) ? dn : null;
        }

        UpdateTotals();
        UpdateLasting();
    }

    public override string WindowTitle => Localizer[L.Quarantine.Delete.Title];

    public override bool IsReady => Session is not null;

    // ---- The fields ------------------------------------------------------------------------------------------

    /// <summary>The quarantine OU; null until chosen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(QuarantineText))]
    public partial string? QuarantineDn { get; private set; }

    public string QuarantineText => QuarantineDn is { } dn ? AddressResolver.ToDisplayPath(dn) : Localizer[L.Quarantine.NotChosen];

    /// <summary>"In quarantine for more than (days)".</summary>
    [ObservableProperty]
    public partial int Days { get; set; }

    /// <summary><em>Also delete child objects</em>: off when the window opens, not saved.</summary>
    [ObservableProperty]
    public partial bool DeleteChildren { get; set; }

    /// <summary>The AD Recycle Bin of the session is off (or could not be read): the window shows a warning bar.</summary>
    public bool IsRecycleBinOff { get; }

    /// <summary>The warning of the bar; empty while the Recycle Bin is on.</summary>
    public string RecycleBinText => IsRecycleBinOff ? RecycleBinWarning.Text(Localizer) : string.Empty;

    // ---- The list --------------------------------------------------------------------------------------------

    public BulkObservableCollection<QuarantineDeleteRow> Rows { get; } = [];

    [ObservableProperty]
    public partial QuarantineDeleteRow? SelectedRow { get; set; }

    /// <summary>The whole quarantine was read: only then can a plan be made.</summary>
    [ObservableProperty]
    public partial bool IsComplete { get; private set; }

    /// <summary>What the list says when the search found nothing to list; empty otherwise.</summary>
    [ObservableProperty]
    public partial string EmptyText { get; private set; } = string.Empty;

    /// <summary>The counts of the list once it was read whole (also the status line at rest).</summary>
    [ObservableProperty]
    public partial string Totals { get; private set; } = string.Empty;

    /// <summary>The accounts the next plan takes.</summary>
    public int IncludedCount => _includedCount;

    /// <summary>The fields can be changed (not while a search runs).</summary>
    public bool CanEditCriteria => CanEdit && !IsLoading;

    private protected override string ReadingKey => L.Quarantine.Delete.Reading;

    private protected override bool HasSomethingToPlan => IsComplete && IncludedCount > 0;

    /// <summary>Counts only: no name, DN or note.</summary>
    public override string ToString() => $"Delete quarantined accounts ({Step}, {Rows.Count} accounts, {IncludedCount} included)";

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
        if (Error is not null || Session is not { } session || QuarantineDn is not { } quarantine)
        {
            return false;
        }

        // The remembered OU can be gone, or be an object of another kind.
        if (!await IsAllowedTargetAsync(session, quarantine).ConfigureAwait(true))
        {
            return false;
        }

        await SaveSettingsAsync().ConfigureAwait(true);
        return true;
    }

    private string? SearchProblem()
    {
        if (QuarantineDn is not { } quarantine)
        {
            return Localizer[L.Quarantine.ChooseQuarantine];
        }

        if (Session is { } session && !QuarantineTarget.IsAllowedDn(quarantine, session.Info))
        {
            return Localizer[L.Quarantine.TargetInvalid];
        }

        return Days is < QuarantineDeleteRules.MinDays or > QuarantineDeleteRules.MaxDays
            ? Localizer.Format(L.Quarantine.Delete.DaysInvalid, QuarantineDeleteRules.MinDays, QuarantineDeleteRules.MaxDays)
            : null;
    }

    // Says why when the OU cannot be used; false too when the window went on meanwhile.
    private async Task<bool> IsAllowedTargetAsync(IDirectorySession session, string quarantine)
    {
        bool allowed;
        try
        {
            // The kind of the object too: CN=Builtin and CN=LostAndFound can be picked but hold no accounts.
            allowed = await QuarantineTarget.IsAllowedAsync(session, quarantine, Lifetime).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!IsDisposed && !IsSessionEnded)
            {
                Error = Localizer.Format(L.Quarantine.TargetNotRead, Errors.Translate(ex));
            }

            return false;
        }

        if (IsDisposed || !ReferenceEquals(Session, session))
        {
            return false;
        }

        if (!allowed)
        {
            Error = Localizer[L.Quarantine.TargetInvalid];
        }

        return allowed;
    }

    private protected override async Task LoadAsync(IDirectorySession session, OperationScope reading, CancellationToken cancellationToken)
    {
        if (QuarantineDn is not { } quarantine)
        {
            return;
        }

        var listing = new Listing(quarantine, Days);
        var today = Today();
        var criteria = Criteria(quarantine);
        await Task.Run(() => StreamAsync(session, criteria, listing.Days, today, reading, cancellationToken), cancellationToken)
            .ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        if (IsStale(session, reading))
        {
            return;
        }

        var byName = StringComparer.Create(Localizer.Culture, ignoreCase: true);
        Rows.ReplaceAll([.. Rows.OrderBy(r => r.Name, byName).ThenBy(r => r.DistinguishedName, StringComparer.OrdinalIgnoreCase)]);
        _listed = listing;
        IsComplete = true;
        Recount();
        NotifyCommands();
    }

    /// <summary>The accounts on a worker thread, handed to the window <see cref="RowsPerStep"/> at a time.</summary>
    private async Task StreamAsync(
        IDirectorySession session, QuarantineDeleteCriteria criteria, int days, DateOnly today, OperationScope reading, CancellationToken token)
    {
        var found = new List<QuarantineDeleteCandidate>(RowsPerStep);
        await foreach (var candidate in _reader.ReadQuarantinedAsync(session, criteria, null, token).ConfigureAwait(false))
        {
            found.Add(candidate);
            if (found.Count == RowsPerStep)
            {
                await AddRowsAsync(found, days, today, reading, token).ConfigureAwait(false);
                found = new List<QuarantineDeleteCandidate>(RowsPerStep);
            }
        }

        if (found.Count > 0)
        {
            await AddRowsAsync(found, days, today, reading, token).ConfigureAwait(false);
        }
    }

    private Task AddRowsAsync(
        IReadOnlyList<QuarantineDeleteCandidate> found, int days, DateOnly today, OperationScope reading, CancellationToken token) =>
        Services.Dispatcher.InvokeAsync(
            () =>
            {
                if (IsDisposed || reading.IsEnded || token.IsCancellationRequested)
                {
                    return;
                }

                var zone = Services.Time.LocalTimeZone;
                var listed = found.Where(c => QuarantineDeleteRules.IsOldEnough(c.NoteDate, today, days)).ToList();
                _tooRecent += found.Count - listed.Count;
                Rows.AddRange([.. listed.Select(c => new QuarantineDeleteRow(c, DeleteChildren, Localizer, zone, OnIncludedChanged))]);
                reading.Report(
                    Localizer.Format(L.Quarantine.Delete.ReadingCount, Rows.Count),
                    log: new PageStatusLog(L.Quarantine.Delete.ReadingCount, Rows.Count));
            },
            UiDispatchPriority.Background);

    private protected override void ResetData()
    {
        _generation++;
        _listed = null;
        _tooRecent = 0;
        SelectedRow = null;
        Rows.ReplaceAll([]);
        IsComplete = false;
        _includedCount = 0;
        OnPropertyChanged(nameof(IncludedCount));
        UpdateTotals();
        NotifyCommands();
    }

    // ---- The fields and the switch ---------------------------------------------------------------------------

    partial void OnQuarantineDnChanged(string? value) => CriteriaChanged();

    partial void OnDaysChanged(int value) => CriteriaChanged();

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

    partial void OnDeleteChildrenChanged(bool value)
    {
        Error = null;
        foreach (var row in Rows)
        {
            row.AllowChildren(value, Localizer);
        }

        Recount();
    }

    partial void OnSelectedRowChanged(QuarantineDeleteRow? value) => PropertiesCommand.NotifyCanExecuteChanged();

    private void OnIncludedChanged(QuarantineDeleteRow row)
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

    // ---- Commands --------------------------------------------------------------------------------------------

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

        // The choice made before stays when this one cannot be used.
        if (!await IsAllowedTargetAsync(session, picked).ConfigureAwait(true) || !CanEditCriteria)
        {
            return;
        }

        QuarantineDn = picked;
        Error = null;
        await SaveSettingsAsync().ConfigureAwait(true);
    }

    /// <summary>Checks every row with a box and no remark; boxes set by hand stay.</summary>
    [RelayCommand(CanExecute = nameof(CanSelect))]
    private void SelectEligible()
    {
        foreach (var row in Rows.Where(r => r.IsEligible))
        {
            row.SetChoice(true);
        }

        Error = null;
        Recount();
    }

    /// <summary>Unchecks every row.</summary>
    [RelayCommand(CanExecute = nameof(CanSelect))]
    private void Clear()
    {
        foreach (var row in Rows)
        {
            row.SetChoice(false);
        }

        Error = null;
        Recount();
    }

    private bool CanSelect() => CanEditCriteria && IsComplete && Rows.Count > 0;

    [RelayCommand(CanExecute = nameof(CanOpenProperties))]
    private Task PropertiesAsync(QuarantineDeleteRow? row) =>
        (row ?? SelectedRow) is { IsGone: false } target
            ? Services.Dialogs.ShowPropertiesAsync(target.DistinguishedName)
            : Task.CompletedTask;

    private bool CanOpenProperties(QuarantineDeleteRow? row) => !IsSessionEnded && (row ?? SelectedRow) is { IsGone: false };

    private protected override void NotifyDerivedCommands()
    {
        OnPropertyChanged(nameof(CanEditCriteria));
        ChooseQuarantineCommand.NotifyCanExecuteChanged();
        SelectEligibleCommand.NotifyCanExecuteChanged();
        ClearCommand.NotifyCanExecuteChanged();
        PropertiesCommand.NotifyCanExecuteChanged();
    }

    // ---- Texts -----------------------------------------------------------------------------------------------

    private protected override void RefreshTexts()
    {
        foreach (var row in Rows)
        {
            row.RefreshTexts(Localizer);
        }

        OnPropertyChanged(nameof(QuarantineText));
        OnPropertyChanged(nameof(RecycleBinText));
        UpdateTotals();
    }

    private void UpdateTotals()
    {
        EmptyText = IsComplete && Rows.Count == 0 ? Localizer[L.Quarantine.Delete.NoAccounts] : string.Empty;
        if (!IsComplete)
        {
            Totals = string.Empty;
            Status.SetIdle(Session is null ? null : Localizer[L.Quarantine.Delete.Idle]);
            return;
        }

        var parts = new List<string>
        {
            Localizer.Format(L.Quarantine.Listed, Rows.Count),
            Localizer.Format(L.Quarantine.CheckedCount, _includedCount),
        };
        AddCount(L.Quarantine.Delete.BlockedCount, Rows.Count(r => !r.IsGone && r.Blocks != QuarantineDeleteBlocks.None));
        AddCount(L.Quarantine.Delete.TooRecentCount, _tooRecent);
        AddCount(L.Quarantine.Delete.GoneCount, Rows.Count(r => r.IsGone));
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

    // ---- Settings and reads ----------------------------------------------------------------------------------

    private Task SaveSettingsAsync()
    {
        var quarantine = Session is { } session && QuarantineDn is { } dn
            ? DistinguishedName.ToPortable(dn, session.Info.DefaultNamingContext)
            : null;
        var days = Days;
        return Services.Settings.UpdateAsync(s =>
        {
            var saved = s.InactiveAccounts;
            saved.QuarantineContainer = quarantine ?? saved.QuarantineContainer;

            // A number of days that cannot be used is not remembered.
            if (days is >= QuarantineDeleteRules.MinDays and <= QuarantineDeleteRules.MaxDays)
            {
                saved.DeleteAfterDays = days == QuarantineDeleteRules.DefaultDays ? null : days;
            }
        });
    }

    private QuarantineDeleteCriteria Criteria(string quarantine) => new QuarantineDeleteCriteria
    {
        QuarantineContainerDn = quarantine,
        PageSize = Services.Settings.Current.PageSize,
    }.Normalized();

    private DateOnly Today() => DateOnly.FromDateTime(Services.Time.GetLocalNow().DateTime);

    // The OU and the days a list was read with.
    private sealed record Listing(string QuarantineDn, int Days)
    {
        public override string ToString() => $"Listing({Days} days)";
    }
}
