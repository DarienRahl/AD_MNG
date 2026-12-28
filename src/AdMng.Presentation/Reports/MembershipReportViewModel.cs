using System.Collections;
using AdMng.Core.Csv;
using AdMng.Core.Extraction;
using AdMng.Core.Model;
using AdMng.Core.PasteList;
using AdMng.Core.Reports;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PasteList;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Dn = AdMng.Core.Ldap.DistinguishedName;

namespace AdMng.Presentation.Reports;

/// <summary>Which groups of the membership report are shown.</summary>
public enum MembershipGroupFilter
{
    All,

    /// <summary>Groups that every user of the report is a member of.</summary>
    CommonToAll,

    /// <summary>Groups that some users are members of and others are not.</summary>
    Differences,
}

/// <summary>
/// The <em>effective membership</em> of several users (docs/dev/p4-reports.md 3.3 and 5): users added from a selection, the
/// basket or a pasted list, and every group each of them belongs to - directly, through nesting and through the primary
/// group - as a matrix and as a list with the path. Read on the window's domain controller; the result can be filtered
/// without a new read, exported to CSV files the operator chooses and handed to the batch editor or the basket. Nothing is
/// written and nothing is kept (rule 1).
/// </summary>
/// <remarks>
/// <para>The list of accounts, the pasted text and the result live only here: they are dropped when the window closes and
/// when its session ends, the result also when a new read starts. A change of the accounts leaves the result on screen
/// but outdated: it cannot be exported or handed on until it is read again.</para>
/// <para>Members are UI-thread members; the reads run off the UI thread.</para>
/// </remarks>
public sealed partial class MembershipReportViewModel : WindowViewModelBase, IHasPageStatus
{
    private readonly ICsvCodec _csv;
    private readonly BasketService _basket;
    private readonly IReadOnlyList<string> _confidential;

    // The DNs of the accounts listed (one account once).
    private readonly HashSet<string> _keys = new(StringComparer.Ordinal);

    private ListEntries? _listEntries;
    private IList? _selectedAccounts;

    // Changes when the data is dropped: a lookup or a read that started before leaves the window alone.
    private int _generation;

    public MembershipReportViewModel(DialogServices services, ICsvCodec csv, BasketService basket, MembershipReportStart? start = null)
        : base(services)
    {
        _csv = csv ?? throw new ArgumentNullException(nameof(csv));
        _basket = basket ?? throw new ArgumentNullException(nameof(basket));
        _confidential = Session is { } session ? ListLookup.ConfidentialAttributes(session.Schema) : [];
        Status = new PageStatusHolder(Localizer, services.Dispatcher, services.Lists.StatusLog);
        RefreshOptions();
        _basket.Changed += OnBasketChanged;
        Notes = PasteListNotes.For(Localizer, null, _confidential, OpenedSessionSchema);
        UpdateLasting();

        if (start is not null && (start.Selection.Count > 0 || start.LeftOut > 0))
        {
            AddSelection(start, sayAlways: false);
        }
    }

    public override string WindowTitle => Localizer[L.Reports.Membership.Title];

    /// <inheritdoc/>
    public PageStatusHolder Status { get; }

    // ---- The accounts ---------------------------------------------------------------------------------------------

    /// <summary>The accounts of the report, in the order added, one DN once.</summary>
    public BulkObservableCollection<MembershipAccountViewModel> Accounts { get; } = [];

    /// <summary>"Accounts listed: 3 (at most 200)."</summary>
    public string AccountsText => Localizer.Format(L.Reports.Membership.AccountsText, Accounts.Count, MembershipReportReader.MaxAccounts);

    /// <summary>
    /// The selected accounts: the view sets it once and calls <see cref="NotifySelectionChanged"/> when it changes. The view
    /// model keeps the reference until it is disposed and ignores accounts that are no longer listed.
    /// </summary>
    public IList? SelectedAccounts
    {
        get => _selectedAccounts;
        set
        {
            _selectedAccounts = value;
            NotifySelectionChanged();
        }
    }

    [ObservableProperty]
    public partial MembershipAccountViewModel? SelectedAccount { get; set; }

    /// <summary>The logon names, addresses, names or DNs that "Add from list" looks up.</summary>
    [ObservableProperty]
    public partial string PastedText { get; set; } = string.Empty;

    /// <summary>The entries of the last pasted list that were not added, with why.</summary>
    public BulkObservableCollection<MembershipUnresolvedViewModel> Unresolved { get; } = [];

    /// <summary>What reading the last pasted list left out, and what is not searched.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> Notes { get; private set; } = [];

    /// <summary>A lookup, a read or the basket is at work.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    public partial bool IsBusy { get; private set; }

    /// <summary>The accounts and the pasted text can be changed.</summary>
    public bool CanEdit => !IsBusy && !IsSessionEnded;

    /// <summary>Counts only: no name, DN or entry.</summary>
    public override string ToString() => $"Membership report ({Accounts.Count} accounts, {MatrixRows.Count} groups)";

    public void NotifySelectionChanged() => NotifyCommands();

    /// <summary>
    /// Adds the users of the selection of a list (DN and kind, in list order). Other objects are no accounts of the report
    /// and take no place in it; at most <see cref="MembershipReportReader.MaxAccounts"/> accounts are taken. The window says
    /// how many were left out or did not fit.
    /// </summary>
    public void AddAccounts(IEnumerable<(string DistinguishedName, ObjectKind Kind)> selectedInListOrder)
    {
        ArgumentNullException.ThrowIfNull(selectedInListOrder);
        if (IsDisposed || IsSessionEnded)
        {
            return;
        }

        AddSelection(MembershipReportStart.ForSelection(selectedInListOrder), sayAlways: true);
    }

    /// <summary>
    /// As <see cref="AddAccounts(IEnumerable{ValueTuple{string, ObjectKind}})"/>, for the users of a selection that opened the
    /// window while it was open already (the shell hands them over as a <see cref="MembershipReportStart"/>).
    /// </summary>
    public void AddAccounts(MembershipReportStart selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        if (!IsDisposed && !IsSessionEnded)
        {
            AddSelection(selection, sayAlways: true);
        }
    }

    private bool CanAddFromList() => CanEdit && Session is not null && !string.IsNullOrWhiteSpace(PastedText);

    /// <summary>
    /// Looks the pasted entries up on the window's domain controller, users only: a found user is added; an ambiguous, not
    /// found or not valid entry is listed (choosing a candidate is left to "Paste a list" and the basket).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAddFromList))]
    private async Task AddFromListAsync()
    {
        if (!CanAddFromList() || Session is not { } session)
        {
            return;
        }

        var text = PastedText;
        var generation = _generation;
        IsBusy = true;
        try
        {
            var entries = await Task.Run(() => Parse(text)).ConfigureAwait(true);
            if (!IsCurrent(generation) || IsSessionEnded)
            {
                return;
            }

            _listEntries = entries;
            Notes = PasteListNotes.For(Localizer, entries, _confidential, OpenedSessionSchema);
            Unresolved.ReplaceAll([]);
            if (entries.Entries.Count == 0)
            {
                Status.Show(PageStatus.Attention(Localizer[L.Reports.Membership.EmptyList], new PageStatusLog(L.Reports.Membership.EmptyList)));
                return;
            }

            await LookUpAsync(session, entries.Entries, generation).ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanAddFromBasket() => CanEdit && Session is not null && _basket.Count > 0;

    /// <summary>The basket is read again; its users are added, the rest is counted as left out.</summary>
    [RelayCommand(CanExecute = nameof(CanAddFromBasket))]
    private async Task AddFromBasketAsync()
    {
        if (!CanAddFromBasket())
        {
            return;
        }

        var generation = _generation;
        using var reading = Status.Begin(
            Localizer[L.PasteList.Basket.Refreshing], new PageStatusLog(L.PasteList.Basket.Refreshing, _basket.Count));
        var token = reading.Token;
        IsBusy = true;
        try
        {
            var outcome = await _basket.RefreshAsync(token).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            if (!IsCurrent(generation) || reading.IsEnded)
            {
                return;
            }

            var users = outcome.Items.Where(i => i.ObjectType == ExtractionObjectTypes.Users).ToList();
            var inserted = Insert(users.Select(i => new Candidate(i.DistinguishedName, i.Name, i.LogonName, i.IsDisabled)));
            AccountsChanged();
            var leftOut = outcome.Items.Count - users.Count;
            var parts = new List<string>();
            if (outcome.Items.Count == 0)
            {
                parts.Add(Localizer[L.PasteList.Basket.Empty]);
            }
            else
            {
                parts.Add(Localizer.Format(L.Reports.Membership.AddedFromBasket, inserted.Added));
                if (leftOut > 0)
                {
                    parts.Add(Localizer.Format(L.Reports.Membership.LeftOutNotUsers, leftOut));
                }
            }

            if (outcome.Gone > 0)
            {
                parts.Add(Localizer.Format(L.PasteList.Basket.Gone, outcome.Gone));
            }

            AppendOutcome(parts, inserted);
            var log = new PageStatusLog(L.Reports.Membership.AddedFromBasket, inserted.Added, inserted.AlreadyThere, inserted.DidNotFit, leftOut, outcome.Gone);
            var message = string.Join(" ", parts);
            var attention = outcome.Items.Count == 0 || leftOut > 0 || outcome.Gone > 0 || inserted.DidNotFit > 0;
            reading.Complete(attention ? PageStatus.Attention(message, log) : PageStatus.Done(message, log));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || IsSessionEnded))
        {
            if (IsCurrent(generation) && !IsSessionEnded && reading.IsCancelling)
            {
                reading.CompleteAttention(Localizer[L.Reports.AddStopped], new PageStatusLog(L.Reports.AddStopped));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var code = ResultCode.Of(ex);
            reading.CompleteError(
                PageStatusText.Failure(Localizer[L.PasteList.Basket.RefreshFailed], Errors.Translate(ex), null, code),
                new PageStatusLog(L.PasteList.Basket.RefreshFailed).WithCode(code));
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanRemove() => CanEdit && ChosenAccounts().Count > 0;

    /// <summary>Removes the selected accounts.</summary>
    [RelayCommand(CanExecute = nameof(CanRemove))]
    private void Remove()
    {
        if (!CanRemove())
        {
            return;
        }

        var gone = ChosenAccounts().ToHashSet();
        foreach (var account in gone)
        {
            _keys.Remove(account.Key);
        }

        SelectedAccount = null;
        Accounts.ReplaceAll(Accounts.Where(a => !gone.Contains(a)).ToList());
        AccountsChanged();
    }

    private bool CanClear() => CanEdit && Accounts.Count > 0;

    [RelayCommand(CanExecute = nameof(CanClear))]
    private void Clear()
    {
        if (!CanClear())
        {
            return;
        }

        _keys.Clear();
        SelectedAccount = null;
        Accounts.ReplaceAll([]);
        AccountsChanged();
    }

    [RelayCommand]
    private Task CloseAsync() => CloseByOperatorAsync(false);

    // ---- The pasted list -------------------------------------------------------------------------------------------

    /// <summary>The entries of the pasted text: the default column of a table (every cell when that column holds passwords).</summary>
    private static ListEntries Parse(string text)
    {
        var input = ListInput.FromClipboard(text);
        var column = !input.IsTable || input.IsPasswordColumn(input.DefaultColumn) ? (int?)null : input.DefaultColumn;
        return input.Read(column);
    }

    private async Task LookUpAsync(Core.Directory.IDirectorySession session, IReadOnlyList<ListEntry> entries, int generation)
    {
        var options = new ListLookupOptions
        {
            Types = ExtractionObjectTypes.Users,
            PageSize = Math.Clamp(Services.Settings.Current.PageSize, 1, 5000),
        };
        using var looking = Status.Begin(
            Localizer.Format(L.PasteList.Finding, entries.Count), new PageStatusLog(L.PasteList.Finding, entries.Count));
        var token = looking.Token;
        try
        {
            var results = await Task.Run(() => ReadResultsAsync(session, entries, options, looking, token), token).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            if (!IsCurrent(generation) || looking.IsEnded)
            {
                return;
            }

            var byEntry = new Dictionary<ListEntry, ListLookupResult>(ReferenceEqualityComparer.Instance);
            foreach (var result in results)
            {
                byEntry[result.Entry] = result;
            }

            var found = new List<Candidate>();
            var unresolved = new List<MembershipUnresolvedViewModel>();
            foreach (var entry in entries)
            {
                var result = byEntry.GetValueOrDefault(entry);
                if (result is { Status: ListLookupStatus.Found, Matches: [var match, ..] })
                {
                    found.Add(new Candidate(match.Item.DistinguishedName, match.Item.Name, match.Item.LogonName, match.Item.IsDisabled));
                }
                else
                {
                    unresolved.Add(new MembershipUnresolvedViewModel(entry.Text, result?.Status, result?.TotalCount ?? 0, Localizer));
                }
            }

            var inserted = Insert(found);
            Unresolved.ReplaceAll(unresolved);
            AccountsChanged();
            var parts = new List<string> { Localizer.Format(L.Reports.Membership.AddedFromList, inserted.Added) };
            if (unresolved.Count > 0)
            {
                parts.Add(Localizer.Format(L.Reports.Membership.Unresolved, unresolved.Count));
            }

            AppendOutcome(parts, inserted);
            var log = new PageStatusLog(L.Reports.Membership.AddedFromList, inserted.Added, inserted.AlreadyThere, inserted.DidNotFit, unresolved.Count);
            var message = string.Join(" ", parts);
            looking.Complete(unresolved.Count > 0 || inserted.DidNotFit > 0 ? PageStatus.Attention(message, log) : PageStatus.Done(message, log));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || IsSessionEnded))
        {
            if (IsCurrent(generation) && !IsSessionEnded && looking.IsCancelling)
            {
                looking.CompleteAttention(Localizer[L.Reports.Membership.LookupStopped], new PageStatusLog(L.Reports.Membership.LookupStopped));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var code = ResultCode.Of(ex);
            looking.CompleteError(
                PageStatusText.Failure(Localizer[L.PasteList.FindFailed], Errors.Translate(ex), Localizer[L.Feedback.RetryNext], code),
                new PageStatusLog(L.PasteList.FindFailed).WithCode(code),
                new PageStatusAction(Localizer[L.Common.Retry], AddFromListCommand));
        }
    }

    private async Task<List<ListLookupResult>> ReadResultsAsync(
        Core.Directory.IDirectorySession session,
        IReadOnlyList<ListEntry> entries,
        ListLookupOptions options,
        OperationScope looking,
        CancellationToken token)
    {
        var results = new List<ListLookupResult>(entries.Count);
        var batches = 0;
        await foreach (var batch in ListLookup.ReadAsync(session, entries, options, token).ConfigureAwait(false))
        {
            results.AddRange(batch);
            var processed = Math.Min(++batches * ListLookup.BatchSize, entries.Count);
            looking.Report(
                Localizer.Format(L.PasteList.FindingProgress, PageStatusText.Progress(Localizer, processed, entries.Count)),
                PageProgress.Of(processed, entries.Count),
                new PageStatusLog(L.PasteList.FindingProgress, processed, entries.Count));
        }

        return results;
    }

    // ---- The list of accounts ----------------------------------------------------------------------------------------

    /// <summary>
    /// The users of a selection into the list. Without <paramref name="sayAlways"/> the window says something only when a part
    /// of the selection is not listed.
    /// </summary>
    private void AddSelection(MembershipReportStart selection, bool sayAlways)
    {
        var outcome = Insert(selection.Selection.Select(d => new Candidate(d, null, null, false)));
        AccountsChanged();
        var attention = selection.LeftOut > 0 || outcome.DidNotFit > 0;
        if (!sayAlways && !attention)
        {
            return;
        }

        var parts = new List<string> { Localizer.Format(L.Reports.Membership.Added, outcome.Added) };
        if (selection.LeftOut > 0)
        {
            parts.Add(Localizer.Format(L.Reports.Membership.LeftOutNotUsers, selection.LeftOut));
        }

        AppendOutcome(parts, outcome);
        var log = new PageStatusLog(L.Reports.Membership.Added, outcome.Added, outcome.AlreadyThere, outcome.DidNotFit, selection.LeftOut);
        var message = string.Join(" ", parts);
        Say(attention ? PageStatus.Attention(message, log) : PageStatus.Done(message, log));
    }

    /// <summary>Takes what is new and fits; one DN once. What is no DN is ignored.</summary>
    private InsertOutcome Insert(IEnumerable<Candidate> candidates)
    {
        var added = new List<MembershipAccountViewModel>();
        var already = 0;
        var didNotFit = new HashSet<string>(StringComparer.Ordinal);
        foreach (var candidate in candidates)
        {
            if (!Dn.TryParse(candidate.Dn, out var parsed) || parsed.IsRoot)
            {
                continue;
            }

            var key = Dn.KeyOf(candidate.Dn);
            if (_keys.Contains(key))
            {
                already++;
            }
            else if (_keys.Count >= MembershipReportReader.MaxAccounts)
            {
                didNotFit.Add(key);
            }
            else
            {
                _keys.Add(key);
                added.Add(new MembershipAccountViewModel(candidate.Dn, candidate.Name, candidate.LogonName, candidate.IsDisabled, Localizer));
            }
        }

        Accounts.AddRange(added);
        return new InsertOutcome(added.Count, already, didNotFit.Count);
    }

    private void AppendOutcome(List<string> parts, InsertOutcome outcome)
    {
        if (outcome.AlreadyThere > 0)
        {
            parts.Add(Localizer.Format(L.Reports.Membership.AlreadyListed, outcome.AlreadyThere));
        }

        if (outcome.DidNotFit > 0)
        {
            parts.Add(Localizer.Format(L.Reports.Membership.DidNotFit, MembershipReportReader.MaxAccounts, outcome.DidNotFit));
        }
    }

    /// <summary>A status of its own, unless something runs: then a toast, so that the operation is not replaced.</summary>
    private void Say(PageStatus status)
    {
        if (Status.IsWorking)
        {
            var severity = status.Kind == PageStatusKind.Done ? NotificationSeverity.Success : NotificationSeverity.Warning;
            Services.Notifications.Show(severity, status.Message);
            return;
        }

        Status.Show(status);
    }

    private void AccountsChanged()
    {
        OnPropertyChanged(nameof(AccountsText));
        RaiseEmptyStateChanged();
        UpdateOutdated();
        NotifyCommands();
    }

    /// <summary>The selected accounts that are still listed (the view's selection may hold removed ones).</summary>
    private List<MembershipAccountViewModel> ChosenAccounts()
    {
        if (_selectedAccounts is { Count: > 0 } items)
        {
            var listed = Accounts.ToHashSet();
            return [.. items.OfType<MembershipAccountViewModel>().Where(listed.Contains)];
        }

        return SelectedAccount is { } account && Accounts.Contains(account) ? [account] : [];
    }

    private bool IsCurrent(int generation) => generation == _generation && !IsDisposed;

    partial void OnPastedTextChanged(string value) => AddFromListCommand.NotifyCanExecuteChanged();

    partial void OnSelectedAccountChanged(MembershipAccountViewModel? value) => NotifySelectionChanged();

    partial void OnIsBusyChanged(bool value)
    {
        RaiseEmptyStateChanged();
        NotifyCommands();
    }

    private void RaiseEmptyStateChanged()
    {
        OnPropertyChanged(nameof(EmptyMessage));
        OnPropertyChanged(nameof(EmptyActionText));
    }

    private void OnBasketChanged(object? sender, EventArgs e) => AddFromBasketCommand.NotifyCanExecuteChanged();

    private readonly record struct Candidate(string Dn, string? Name, string? LogonName, bool IsDisabled)
    {
        public override string ToString() => nameof(Candidate);
    }

    private readonly record struct InsertOutcome(int Added, int AlreadyThere, int DidNotFit);
}
