using System.Collections;
using AdMng.Core.Reports;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PasteList;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Dn = AdMng.Core.Ldap.DistinguishedName;

namespace AdMng.Presentation.Reports;

/// <summary>The read, the matrix and the list, the filters, the export and the hand-offs of the membership report.</summary>
public sealed partial class MembershipReportViewModel
{
    private MembershipReport? _report;

    // The accounts the last read asked for, in their order: another list makes the result outdated.
    private List<string> _reportKeys = [];

    private IList? _selectedMatrixRows;
    private IList? _selectedListRows;

    // ---- Filters ------------------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial IReadOnlyList<Option<MembershipGroupFilter>> GroupFilterChoices { get; private set; } = [];

    [ObservableProperty]
    public partial MembershipGroupFilter GroupFilter { get; set; }

    /// <summary>Distribution groups are hidden.</summary>
    [ObservableProperty]
    public partial bool SecurityGroupsOnly { get; set; }

    // ---- Result -------------------------------------------------------------------------------------------------

    /// <summary>The headers of the account columns of the matrix, in the order of the cells.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> MatrixColumns { get; private set; } = [];

    /// <summary>One row per group that passes the filters.</summary>
    public BulkObservableCollection<MembershipMatrixRowViewModel> MatrixRows { get; } = [];

    /// <summary>One row per account and group that passes the filters, with the path.</summary>
    public BulkObservableCollection<MembershipListRowViewModel> ListRows { get; } = [];

    /// <summary>
    /// The list with the paths is the one shown, not the matrix (set by the view): the hand-offs of groups take the chosen
    /// rows of the one shown.
    /// </summary>
    [ObservableProperty]
    public partial bool IsListShown { get; set; }

    /// <summary>
    /// The matrix's multi-selection: the view sets it once (e.g. <c>DataGrid.SelectedItems</c>) and calls
    /// <see cref="NotifySelectionChanged"/> when it changes. The view model keeps the reference until it is disposed and
    /// ignores rows that are no longer shown.
    /// </summary>
    public IList? SelectedMatrixRows
    {
        get => _selectedMatrixRows;
        set
        {
            _selectedMatrixRows = value;
            NotifySelectionChanged();
        }
    }

    /// <summary>The multi-selection of the list with the paths, with the rules of <see cref="SelectedMatrixRows"/>.</summary>
    public IList? SelectedListRows
    {
        get => _selectedListRows;
        set
        {
            _selectedListRows = value;
            NotifySelectionChanged();
        }
    }

    [ObservableProperty]
    public partial bool HasResult { get; private set; }

    /// <summary>The accounts changed since the read: nothing can be exported or handed on.</summary>
    [ObservableProperty]
    public partial bool IsOutdated { get; private set; }

    /// <summary>"Users: 3; groups shown: 12 of 14." (also the status line at rest).</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    public string EmptyMessage =>
        MatrixRows.Count > 0 || IsBusy || IsSessionEnded || Session is null || IsDisposed ? string.Empty
        : _report is { Groups.Count: 0 } ? Localizer[L.Reports.NoGroups]
        : _report is not null ? Localizer[L.Reports.Membership.NoMatch]
        : Accounts.Count == 0 ? Localizer[L.Reports.Membership.NoAccounts]
        : Localizer[L.Reports.Membership.NotReadYet];

    /// <summary>
    /// The label of the empty list's button <em>Read</em>: offered while users are listed and nothing was read (empty
    /// otherwise).
    /// </summary>
    public string EmptyActionText =>
        _report is null && Accounts.Count > 0 && !IsSessionEnded && Session is not null && !IsDisposed
            ? Localizer[L.Reports.View.Read]
            : string.Empty;

    // ---- Read -----------------------------------------------------------------------------------------------------

    private bool CanRead() => CanEdit && Session is not null && Accounts.Count > 0;

    /// <summary>Reads the membership of the accounts listed. Stop shows nothing: a partial report would be wrong.</summary>
    [RelayCommand(CanExecute = nameof(CanRead))]
    private async Task ReadAsync()
    {
        if (!CanRead() || Session is not { } session)
        {
            return;
        }

        var asked = Accounts.Select(a => a.DistinguishedName).ToList();
        var keys = Accounts.Select(a => a.Key).ToList();
        var pageSize = Math.Clamp(Services.Settings.Current.PageSize, 1, 5000);
        DropResult();
        foreach (var account in Accounts)
        {
            account.MarkPending();
        }

        var generation = _generation;
        using var reading = Status.Begin(
            Localizer.Format(L.Reports.Membership.Reading, 0), new PageStatusLog(L.Reports.Membership.Reading, 0));
        var token = reading.Token;
        IsBusy = true;
        try
        {
            var progress = new ReportProgress(count => reading.Report(
                Localizer.Format(L.Reports.Membership.Reading, count), log: new PageStatusLog(L.Reports.Membership.Reading, count)));
            var report = await Task.Run(
                () => MembershipReportReader.ReadAsync(session, asked, pageSize, progress, token), token).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            if (!IsCurrent(generation) || reading.IsEnded)
            {
                return;
            }

            _report = report;
            _reportKeys = keys;
            Mark(report);
            HasResult = true;
            UpdateOutdated();
            Refresh();
            var parts = new List<string>
            {
                Localizer.Format(L.Reports.Membership.ReadDone, report.Accounts.Count, report.Groups.Count),
            };
            if (report.LeftOut > 0)
            {
                parts.Add(Localizer.Format(L.Reports.Membership.LeftOut, report.LeftOut));
            }

            if (report.NotRead > 0)
            {
                parts.Add(Localizer.Format(L.Reports.Membership.NotRead, report.NotRead));
            }

            var message = string.Join(" ", parts);
            var log = new PageStatusLog(L.Reports.Membership.ReadDone, report.Accounts.Count, report.Groups.Count, report.LeftOut, report.NotRead);
            reading.Complete(report.LeftOut > 0 || report.NotRead > 0 ? PageStatus.Attention(message, log) : PageStatus.Done(message, log));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || IsSessionEnded))
        {
            if (IsCurrent(generation) && !IsSessionEnded && reading.IsCancelling)
            {
                reading.CompleteAttention(
                    Localizer[L.Reports.Membership.Stopped],
                    new PageStatusLog(L.Reports.Membership.Stopped),
                    new PageStatusAction(Localizer[L.Common.Retry], ReadCommand));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!IsCurrent(generation))
            {
                return;
            }

            var code = ResultCode.Of(ex);
            reading.CompleteError(
                PageStatusText.Failure(Localizer[L.Reports.Membership.ReadFailed], Errors.Translate(ex), Localizer[L.Feedback.RetryNext], code),
                new PageStatusLog(L.Reports.Membership.ReadFailed).WithCode(code),
                new PageStatusAction(Localizer[L.Common.Retry], ReadCommand));
        }
        finally
        {
            IsBusy = false;
        }
    }

    // ---- Export and hand-offs --------------------------------------------------------------------------------------

    private bool CanUseResult() => CanEdit && Session is not null && _report is not null && !IsOutdated;

    private bool CanExport() => CanUseResult() && MatrixRows.Count > 0;

    /// <summary>Group by user: a column per account with "direct", "primary group", "nested" or nothing.</summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task ExportMatrixCsvAsync() =>
        ReportActions.ExportCsvAsync(Services, _csv, Localizer[L.Reports.Membership.MatrixFileName], MatrixTable);

    /// <summary>One line per account and group, with how and the path.</summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task ExportListCsvAsync() =>
        ReportActions.ExportCsvAsync(Services, _csv, Localizer[L.Reports.Membership.ListFileName], ListTable);

    private bool CanHandOffAccounts() => CanUseResult() && AccountTargets().Count > 0;

    private bool CanHandOffGroups() => CanUseResult() && GroupTargets().Count > 0;

    /// <summary><em>Change many…</em>: the chosen users of the report (else all of them) in the batch editor.</summary>
    [RelayCommand(CanExecute = nameof(CanHandOffAccounts))]
    private Task EditAccountsInBatchAsync() => CanHandOffAccounts() ? EditAsync(AccountTargets()) : Task.CompletedTask;

    /// <summary><em>Change many…</em>: the groups of the chosen rows of the list shown (else all shown groups) in the batch editor.</summary>
    [RelayCommand(CanExecute = nameof(CanHandOffGroups))]
    private Task EditGroupsInBatchAsync() => CanHandOffGroups() ? EditAsync(GroupTargets()) : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanHandOffAccounts))]
    private Task AddAccountsToBasketAsync() => CanHandOffAccounts() ? AddToBasketAsync(AccountTargets()) : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanHandOffGroups))]
    private Task AddGroupsToBasketAsync() => CanHandOffGroups() ? AddToBasketAsync(GroupTargets()) : Task.CompletedTask;

    private bool CanOpen(object? row) => !IsSessionEnded && row is not null;

    /// <summary>The properties of an account, or of the group of a matrix or list row (double click, Enter).</summary>
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private Task PropertiesAsync(object? row)
    {
        var dn = row switch
        {
            MembershipAccountViewModel account => account.DistinguishedName,
            MembershipMatrixRowViewModel group => group.DistinguishedName,
            MembershipListRowViewModel membership => membership.GroupDn,
            string text => text,
            _ => null,
        };
        return dn is null || IsSessionEnded ? Task.CompletedTask : Services.Dialogs.ShowPropertiesAsync(dn);
    }

    private Task EditAsync(IReadOnlyList<string> dns) =>
        Services.Dialogs.ShowBatchEditorAsync(new BatchEditorRequest(dns) { Title = Localizer[L.Commands.BatchEdit] });

    private async Task AddToBasketAsync(IReadOnlyList<string> dns)
    {
        IsBusy = true;
        try
        {
            await ReportActions.AddToBasketAsync(Services, _basket, Status, dns, () => IsDisposed || IsSessionEnded).ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>The chosen accounts that are users of the report, or every user of it when none is chosen.</summary>
    private List<string> AccountTargets()
    {
        if (_report is null)
        {
            return [];
        }

        var chosen = ChosenAccounts();
        return chosen.Count > 0
            ? [.. chosen.Where(a => a.State == MembershipAccountState.Read).Select(a => a.DistinguishedName)]
            : [.. _report.Accounts.Select(a => a.DistinguishedName)];
    }

    /// <summary>The groups of the chosen rows of the list shown, or every group shown when none of its rows is chosen.</summary>
    private List<string> GroupTargets()
    {
        var chosen = IsListShown
            ? Chosen(_selectedListRows, ListRows, r => r.GroupDn)
            : Chosen(_selectedMatrixRows, MatrixRows, r => r.DistinguishedName);
        return chosen.Count > 0
            ? [.. chosen.DistinctBy(Dn.KeyOf)]
            : [.. MatrixRows.Select(r => r.DistinguishedName)];
    }

    // The view's selection may still hold rows that a filter or a new read replaced.
    private static List<string> Chosen<T>(IList? selected, IEnumerable<T> shown, Func<T, string> distinguishedName)
        where T : class
    {
        if (selected is not { Count: > 0 })
        {
            return [];
        }

        var present = shown.ToHashSet();
        return [.. selected.OfType<T>().Where(present.Contains).Select(distinguishedName)];
    }

    private (IReadOnlyList<string>, IReadOnlyList<IReadOnlyList<string>>)? MatrixTable()
    {
        if (!CanExport())
        {
            return null;
        }

        List<string> headers =
        [
            Localizer[L.Reports.Membership.ColumnGroup], Localizer[L.Reports.Membership.ColumnType], Localizer[L.Copy.DistinguishedName],
            .. MatrixColumns,
        ];
        var rows = MatrixRows.Select(r => (IReadOnlyList<string>)[r.Name, r.TypeText, r.DistinguishedName, .. r.Cells]).ToList();
        return (headers, rows);
    }

    private (IReadOnlyList<string>, IReadOnlyList<IReadOnlyList<string>>)? ListTable()
    {
        if (!CanExport())
        {
            return null;
        }

        string[] headers =
        [
            Localizer[L.Reports.Membership.ColumnAccount], Localizer[L.Reports.Membership.ColumnGroup],
            Localizer[L.Reports.Membership.ColumnType], Localizer[L.Reports.Membership.ColumnHow],
            Localizer[L.Reports.Membership.ColumnPath], Localizer[L.Reports.Membership.ColumnGroupDn],
        ];
        var rows = ListRows.Select(r => (IReadOnlyList<string>)[r.Account, r.GroupName, r.TypeText, r.HowText, r.PathText, r.GroupDn]).ToList();
        return (headers, rows);
    }

    // ---- State ----------------------------------------------------------------------------------------------------

    /// <summary>Names, logon names and states of the listed accounts from what was read.</summary>
    private void Mark(MembershipReport report)
    {
        var found = report.Accounts.ToDictionary(a => Dn.KeyOf(a.DistinguishedName), StringComparer.Ordinal);
        var asked = _reportKeys.ToHashSet(StringComparer.Ordinal);
        foreach (var account in Accounts)
        {
            if (found.TryGetValue(account.Key, out var read))
            {
                account.MarkRead(read);
            }
            else if (asked.Contains(account.Key))
            {
                account.MarkLeftOut();
            }
        }
    }

    private void UpdateOutdated()
    {
        IsOutdated = _report is not null && !Accounts.Select(a => a.Key).SequenceEqual(_reportKeys, StringComparer.Ordinal);
        UpdateLasting();
    }

    private bool Shows(MembershipReport report, ReportGroup group)
    {
        if (SecurityGroupsOnly && !group.IsSecurity)
        {
            return false;
        }

        return GroupFilter switch
        {
            MembershipGroupFilter.CommonToAll => IsCommon(),
            MembershipGroupFilter.Differences => !IsCommon(),
            _ => true,
        };

        bool IsCommon() => report.Accounts.All(a => a.MembershipOf(group) is not null);
    }

    /// <summary>The matrix and the list again, from what was read and the filters.</summary>
    private void Refresh()
    {
        if (_report is not { } report)
        {
            MatrixColumns = [];
            MatrixRows.ReplaceAll([]);
            ListRows.ReplaceAll([]);
        }
        else
        {
            var groups = report.Groups.Where(g => Shows(report, g)).ToList();
            var words = Enum.GetValues<MembershipHow>().ToDictionary(h => h, h => MembershipText.How(Localizer, h));
            MatrixColumns = [.. report.Accounts.Select(a => string.IsNullOrEmpty(a.SamAccountName) ? a.Name : a.SamAccountName)];
            MatrixRows.ReplaceAll(groups.Select(group =>
            {
                var values = report.Accounts.Select(a => a.MembershipOf(group)?.How).ToList();
                return new MembershipMatrixRowViewModel(
                    group, values, [.. values.Select(v => v is { } how ? words[how] : string.Empty)], Localizer);
            }).ToList());
            var shown = groups.ToHashSet();
            ListRows.ReplaceAll(report.Accounts
                .SelectMany(a => a.Memberships.Where(m => shown.Contains(m.Group)).Select(m => new MembershipListRowViewModel(a, m, Localizer)))
                .ToList());
        }

        RaiseEmptyStateChanged();
        UpdateSummary();
        NotifyCommands();
    }

    private void UpdateSummary()
    {
        Summary = _report is { } report
            ? Localizer.Format(L.Reports.Membership.Summary, report.Accounts.Count, MatrixRows.Count, report.Groups.Count)
            : string.Empty;
        Status.SetIdle(Summary);
    }

    private void DropResult()
    {
        _generation++;
        _report = null;
        _reportKeys = [];
        HasResult = false;
        IsOutdated = false;
        Refresh();
        UpdateLasting();
    }

    /// <summary>Everything read and typed goes away (the session ended, the window closes).</summary>
    private void DropAll()
    {
        _keys.Clear();
        SelectedAccount = null;
        _listEntries = null;
        Accounts.ReplaceAll([]);
        Unresolved.ReplaceAll([]);
        PastedText = string.Empty;
        Notes = [];
        DropResult();
        OnPropertyChanged(nameof(AccountsText));
    }

    private void RefreshOptions()
    {
        var filter = GroupFilter;
        GroupFilterChoices =
        [
            new(MembershipGroupFilter.All, Localizer[L.Reports.Membership.FilterAll]),
            new(MembershipGroupFilter.CommonToAll, Localizer[L.Reports.Membership.FilterCommon]),
            new(MembershipGroupFilter.Differences, Localizer[L.Reports.Membership.FilterDifferences]),
        ];
        GroupFilter = filter;

        // A combo box loses its selection when its items are replaced: it reads the value again.
        OnPropertyChanged(nameof(GroupFilter));
    }

    protected override void OnSessionEnded()
    {
        Status.Operation?.Dispose();
        DropAll();
        UpdateLasting();
        NotifyCommands();
        OnPropertyChanged(nameof(CanEdit));
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        RefreshOptions();
        foreach (var account in Accounts)
        {
            account.RefreshTexts();
        }

        foreach (var entry in Unresolved)
        {
            entry.RefreshTexts();
        }

        Notes = IsSessionEnded ? [] : PasteListNotes.For(Localizer, _listEntries, _confidential, OpenedSessionSchema);
        OnPropertyChanged(nameof(AccountsText));
        Refresh();
        UpdateLasting();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Status.Operation?.Dispose();
            _basket.Changed -= OnBasketChanged;
            DropAll();
            _selectedAccounts = null;
            _selectedMatrixRows = null;
            _selectedListRows = null;
        }
    }

    private void UpdateLasting() => Status.SetLasting(SessionEndedStatus
        ?? (Session is null ? PageStatus.Error(NoSessionMessage, new PageStatusLog(L.Errors.NotConnected), canClose: false)
            : IsOutdated ? PageStatus.Attention(Localizer[L.Reports.Membership.Outdated], new PageStatusLog(L.Reports.Membership.Outdated), canClose: false)
            : null));

    private void NotifyCommands()
    {
        AddFromListCommand.NotifyCanExecuteChanged();
        AddFromBasketCommand.NotifyCanExecuteChanged();
        RemoveCommand.NotifyCanExecuteChanged();
        ClearCommand.NotifyCanExecuteChanged();
        ReadCommand.NotifyCanExecuteChanged();
        ExportMatrixCsvCommand.NotifyCanExecuteChanged();
        ExportListCsvCommand.NotifyCanExecuteChanged();
        EditAccountsInBatchCommand.NotifyCanExecuteChanged();
        EditGroupsInBatchCommand.NotifyCanExecuteChanged();
        AddAccountsToBasketCommand.NotifyCanExecuteChanged();
        AddGroupsToBasketCommand.NotifyCanExecuteChanged();
        PropertiesCommand.NotifyCanExecuteChanged();
    }

    partial void OnGroupFilterChanged(MembershipGroupFilter value) => Refresh();

    partial void OnSecurityGroupsOnlyChanged(bool value) => Refresh();

    partial void OnIsListShownChanged(bool value) => NotifyCommands();

    partial void OnIsOutdatedChanged(bool value) => NotifyCommands();
}
