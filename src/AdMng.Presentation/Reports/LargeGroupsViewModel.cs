using System.Collections;
using AdMng.Core.Csv;
using AdMng.Core.Directory;
using AdMng.Core.Reports;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.PasteList;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Reports;

/// <summary>Which groups the <em>large groups</em> report shows.</summary>
public enum LargeGroupKind
{
    All,
    Security,
    Distribution,
}

/// <summary>
/// The <em>large groups</em> report (docs/dev/p4-reports.md 3.1 and 5): the groups of the domain or of a container ordered by
/// their number of direct members, read on the window's domain controller and shown as they arrive. Nested counts are read
/// only for the chosen groups. The rows can be filtered without a new read, exported to a CSV file the operator chooses and
/// handed to the batch editor or the basket. Nothing is written and nothing is kept (rule 1).
/// </summary>
/// <remarks>
/// <para>A stopped or failed read keeps its rows - each one is correct - but the list is <see cref="IsIncomplete"/> and cannot
/// be exported, because the file would not say so. The result is dropped when a new read starts, when the session of the
/// window ends and when the window closes.</para>
/// <para>Members are UI-thread members; the reads run off the UI thread.</para>
/// </remarks>
public sealed partial class LargeGroupsViewModel : WindowViewModelBase, IHasPageStatus
{
    private const int FlushSize = 200;
    private static readonly TimeSpan FlushInterval = TimeSpan.FromMilliseconds(200);

    private readonly ICsvCodec _csv;
    private readonly BasketService _basket;
    private readonly IObjectLocator? _locator;
    private readonly List<LargeGroupRowViewModel> _all = [];
    private readonly HashSet<LargeGroupRowViewModel> _visible = [];

    private PrimaryGroupCounts? _primaryCounts;
    private IList? _selectedItems;
    private string _readBaseDn = string.Empty;

    // Changes when the result is dropped: a read that started before leaves the window alone.
    private int _generation;

    public LargeGroupsViewModel(DialogServices services, ICsvCodec csv, BasketService basket, IObjectLocator? locator = null)
        : base(services)
    {
        _csv = csv ?? throw new ArgumentNullException(nameof(csv));
        _basket = basket ?? throw new ArgumentNullException(nameof(basket));
        _locator = locator;
        Status = new PageStatusHolder(Localizer, services.Dispatcher, services.Lists.StatusLog);
        RefreshOptions();
        UpdateLasting();
    }

    public override string WindowTitle => Session is { } session
        ? Localizer.Format(L.Reports.LargeGroups.WindowTitle, session.Info.DomainDnsName)
        : Localizer[L.Reports.LargeGroups.Title];

    /// <inheritdoc/>
    public PageStatusHolder Status { get; }

    // ---- Base ---------------------------------------------------------------------------------------------------

    /// <summary>The container the groups are read under; null is the whole domain.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BaseText))]
    [NotifyCanExecuteChangedFor(nameof(UseDomainCommand))]
    public partial string? BaseDn { get; set; }

    public string BaseText => BaseDn is { } dn ? AddressResolver.ToDisplayPath(dn) : Session?.Info.DomainDnsName ?? string.Empty;

    // ---- Filters ------------------------------------------------------------------------------------------------

    /// <summary>Groups with fewer direct members are hidden.</summary>
    [ObservableProperty]
    public partial int MinimumMembers { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<Option<LargeGroupKind>> KindChoices { get; private set; } = [];

    [ObservableProperty]
    public partial LargeGroupKind Kind { get; set; }

    /// <summary>Text in the name or the logon name, ignoring case and diacritics.</summary>
    [ObservableProperty]
    public partial string FilterText { get; set; } = string.Empty;

    // ---- Result -------------------------------------------------------------------------------------------------

    /// <summary>
    /// The groups that pass the filters, the largest first. While a read runs they come in the order they arrive; the list
    /// is sorted when it ends.
    /// </summary>
    public BulkObservableCollection<LargeGroupRowViewModel> Rows { get; } = [];

    /// <summary>
    /// The list's multi-selection: the view sets it once (e.g. <c>ListView.SelectedItems</c>) and calls
    /// <see cref="NotifySelectionChanged"/> when it changes. The view model keeps the reference until it is disposed and
    /// ignores rows that are no longer shown.
    /// </summary>
    public IList? SelectedItems
    {
        get => _selectedItems;
        set
        {
            _selectedItems = value;
            NotifySelectionChanged();
        }
    }

    [ObservableProperty]
    public partial LargeGroupRowViewModel? SelectedItem { get; set; }

    /// <summary>A read, a nested count or the basket is at work.</summary>
    [ObservableProperty]
    public partial bool IsBusy { get; private set; }

    /// <summary>There are rows to show, or a read ran to the end.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmptyActionText))]
    public partial bool HasResult { get; private set; }

    /// <summary>The read was stopped or failed: the rows are correct but there may be more groups.</summary>
    [ObservableProperty]
    public partial bool IsIncomplete { get; private set; }

    /// <summary>"Groups: 120; shown: 15. Read from: contoso.test." (also the status line at rest).</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    /// <summary>Why a nested count can be lower than the number of direct members.</summary>
    public string NestedNote => Localizer[L.Reports.LargeGroups.NestedNote];

    /// <summary>The sentence of an empty list; empty while there are rows or something runs.</summary>
    public string EmptyMessage =>
        Rows.Count > 0 || IsBusy || IsSessionEnded || Session is null || IsDisposed ? string.Empty
        : !HasResult ? Localizer[L.Reports.LargeGroups.NotRead]
        : _all.Count == 0 ? Localizer[L.Reports.NoGroups]
        : Localizer[L.Reports.LargeGroups.NoMatch];

    /// <summary>The label of the empty list's button <em>Read</em>: offered until a read ran (empty otherwise).</summary>
    public string EmptyActionText => HasResult ? string.Empty : Localizer[L.Reports.View.Read];

    /// <summary>A read runs and no group has arrived yet: the list shows placeholder rows.</summary>
    public bool ShowsSkeleton => IsBusy && _all.Count == 0 && !IsSessionEnded && !IsDisposed;

    /// <summary>"Show in the tree" is offered only when the host answers it.</summary>
    public bool CanLocate => _locator is not null;

    /// <summary>Counts only: no name or DN.</summary>
    public override string ToString() => $"LargeGroups ({Rows.Count} of {_all.Count} groups)";

    public void NotifySelectionChanged() => NotifyCommands();

    // ---- Commands -----------------------------------------------------------------------------------------------

    private bool CanPickBase() => !IsBusy && !IsSessionEnded && Session is not null;

    [RelayCommand(CanExecute = nameof(CanPickBase))]
    private async Task PickContainerAsync()
    {
        if (Session is not { } session)
        {
            return;
        }

        var dn = await Services.Dialogs.PickContainerAsync(session, BaseDn ?? session.Info.DefaultNamingContext).ConfigureAwait(true);
        if (dn is not null && !IsSessionEnded && !IsDisposed)
        {
            BaseDn = dn;
        }
    }

    private bool CanUseDomain() => CanPickBase() && BaseDn is not null;

    /// <summary>Back to the whole domain.</summary>
    [RelayCommand(CanExecute = nameof(CanUseDomain))]
    private void UseDomain() => BaseDn = null;

    private bool CanRead() => CanPickBase();

    /// <summary>
    /// Reads the primary group members of the domain (so that every row is complete) and then the groups, shown as they
    /// arrive. Stop keeps the rows read so far.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRead))]
    private async Task ReadAsync()
    {
        if (!CanRead() || Session is not { } session)
        {
            return;
        }

        var baseDn = BaseDn ?? session.Info.DefaultNamingContext;
        var pageSize = Math.Clamp(Services.Settings.Current.PageSize, 1, 5000);
        Drop();
        _readBaseDn = baseDn;
        var generation = _generation;

        using var reading = Status.Begin(
            Localizer.Format(L.Reports.LargeGroups.ReadingPrimary, 0), new PageStatusLog(L.Reports.LargeGroups.ReadingPrimary, 0));
        var token = reading.Token;
        IsBusy = true;
        try
        {
            var progress = new ReportProgress(count => reading.Report(
                Localizer.Format(L.Reports.LargeGroups.ReadingPrimary, count),
                log: new PageStatusLog(L.Reports.LargeGroups.ReadingPrimary, count)));
            var counts = await Task.Run(() => PrimaryGroupCounts.ReadAsync(session, pageSize, progress, token), token).ConfigureAwait(true);
            if (!IsCurrent(generation))
            {
                return;
            }

            _primaryCounts = counts;
            reading.Report(
                Localizer.Format(L.Reports.LargeGroups.ReadingGroups, 0), log: new PageStatusLog(L.Reports.LargeGroups.ReadingGroups, 0));
            await Task.Run(() => StreamAsync(session, baseDn, counts, pageSize, generation, reading, token), token).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            if (!IsCurrent(generation))
            {
                return;
            }

            HasResult = true;
            reading.CompleteDone(
                Localizer.Format(L.Reports.LargeGroups.ReadDone, _all.Count), new PageStatusLog(L.Reports.LargeGroups.ReadDone, _all.Count));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || IsSessionEnded))
        {
            // Stopped by the operator: the finished rows stay. Closed or the session ended: nothing to say.
            if (IsCurrent(generation) && !IsSessionEnded && reading.IsCancelling)
            {
                MarkIncomplete();
                var key = _all.Count > 0 ? L.Reports.LargeGroups.Stopped : L.Reports.LargeGroups.StoppedEmpty;
                reading.CompleteAttention(
                    Localizer.Format(key, _all.Count),
                    new PageStatusLog(key, _all.Count),
                    new PageStatusAction(Localizer[L.Common.Retry], ReadCommand));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!IsCurrent(generation))
            {
                return;
            }

            MarkIncomplete();
            var code = ResultCode.Of(ex);
            var reason = ex is ArgumentException ? Localizer[L.Reports.BaseOutsideDomain] : Errors.Translate(ex);
            reading.CompleteError(
                PageStatusText.Failure(Localizer[L.Reports.LargeGroups.ReadFailed], reason, Localizer[L.Feedback.RetryNext], code),
                new PageStatusLog(L.Reports.LargeGroups.ReadFailed).WithCode(code),
                new PageStatusAction(Localizer[L.Common.Retry], ReadCommand));
        }
        finally
        {
            IsBusy = false;
            Refresh();
        }
    }

    private bool CanCountNested() => CanPickBase() && _primaryCounts is not null && Selection().Count > 0;

    /// <summary>Counts the members through nesting of each chosen group (one group after the other).</summary>
    [RelayCommand(CanExecute = nameof(CanCountNested))]
    private async Task CountNestedAsync()
    {
        if (!CanCountNested() || Session is not { } session || _primaryCounts is not { } counts)
        {
            return;
        }

        var rows = Selection();
        var pageSize = Math.Clamp(Services.Settings.Current.PageSize, 1, 5000);
        var generation = _generation;
        using var counting = Status.Begin(
            Localizer.Format(L.Reports.LargeGroups.Counting, PageStatusText.Progress(Localizer, 0, rows.Count)),
            new PageStatusLog(L.Reports.LargeGroups.Counting, 0, rows.Count),
            PageProgress.Of(0, rows.Count));
        var token = counting.Token;
        var done = 0;
        IsBusy = true;
        try
        {
            foreach (var row in rows)
            {
                var result = await Task.Run(
                    () => NestedMemberCounter.CountAsync(session, row.Size, counts, pageSize, token), token).ConfigureAwait(true);
                if (!IsCurrent(generation) || counting.IsEnded)
                {
                    return;
                }

                row.SetNested(result);
                done++;
                counting.Report(
                    Localizer.Format(L.Reports.LargeGroups.Counting, PageStatusText.Progress(Localizer, done, rows.Count)),
                    PageProgress.Of(done, rows.Count),
                    new PageStatusLog(L.Reports.LargeGroups.Counting, done, rows.Count));
                token.ThrowIfCancellationRequested();
            }

            counting.CompleteDone(
                Localizer.Format(L.Reports.LargeGroups.CountDone, done), new PageStatusLog(L.Reports.LargeGroups.CountDone, done));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || IsSessionEnded))
        {
            // The counted rows keep their numbers.
            if (IsCurrent(generation) && !IsSessionEnded && counting.IsCancelling)
            {
                counting.CompleteAttention(
                    Localizer.Format(L.Reports.LargeGroups.CountStopped, done, rows.Count),
                    new PageStatusLog(L.Reports.LargeGroups.CountStopped, done, rows.Count),
                    new PageStatusAction(Localizer[L.Reports.LargeGroups.CountAgain], CountNestedCommand));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!IsCurrent(generation))
            {
                return;
            }

            var code = ResultCode.Of(ex);
            counting.CompleteError(
                PageStatusText.Failure(Localizer[L.Reports.LargeGroups.CountFailed], Errors.Translate(ex), Localizer[L.Feedback.RetryNext], code),
                new PageStatusLog(L.Reports.LargeGroups.CountFailed).WithCode(code),
                new PageStatusAction(Localizer[L.Common.Retry], CountNestedCommand));
        }
        finally
        {
            IsBusy = false;
            NotifyCommands();
        }
    }

    private bool CanExport() => !IsBusy && !IsSessionEnded && !IsIncomplete && Rows.Count > 0;

    /// <summary>The rows shown (filters applied, in the shown order) to a CSV file the operator chooses.</summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task ExportCsvAsync() => ReportActions.ExportCsvAsync(Services, _csv, Localizer[L.Reports.LargeGroups.Title], Table);

    private bool CanHandOff() => CanPickBase() && Rows.Count > 0;

    /// <summary><em>Change many…</em>: the chosen groups (else all shown) in the batch editor.</summary>
    [RelayCommand(CanExecute = nameof(CanHandOff))]
    private Task EditInBatchAsync()
    {
        var dns = Targets();
        return !CanHandOff() || dns.Count == 0
            ? Task.CompletedTask
            : Services.Dialogs.ShowBatchEditorAsync(new BatchEditorRequest(dns) { Title = Localizer[L.Commands.BatchEdit] });
    }

    /// <summary>The chosen groups (else all shown) go to the basket of the window.</summary>
    [RelayCommand(CanExecute = nameof(CanHandOff))]
    private async Task AddToBasketAsync()
    {
        var dns = Targets();
        if (!CanHandOff() || dns.Count == 0)
        {
            return;
        }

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

    private bool CanOpen(LargeGroupRowViewModel? row) => !IsSessionEnded && (row ?? SelectedItem) is not null;

    /// <summary>The properties of a row (double click, Enter); without a row the selected one.</summary>
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private Task PropertiesAsync(LargeGroupRowViewModel? row)
    {
        row ??= SelectedItem;
        return row is null || IsSessionEnded ? Task.CompletedTask : Services.Dialogs.ShowPropertiesAsync(row.DistinguishedName);
    }

    private bool CanShowInTree(LargeGroupRowViewModel? row) => _locator is not null && CanOpen(row);

    [RelayCommand(CanExecute = nameof(CanShowInTree))]
    private void ShowInTree(LargeGroupRowViewModel? row)
    {
        row ??= SelectedItem;
        if (row is not null && !IsSessionEnded)
        {
            _locator?.Request(row.DistinguishedName);
        }
    }

    [RelayCommand]
    private Task CloseAsync() => CloseByOperatorAsync(false);

    // ---- Rows ---------------------------------------------------------------------------------------------------

    private bool IsCurrent(int generation) => generation == _generation && !IsDisposed;

    /// <summary>The groups on a worker thread; each batch is handed to the window.</summary>
    private async Task StreamAsync(
        IDirectorySession session,
        string baseDn,
        PrimaryGroupCounts counts,
        int pageSize,
        int generation,
        OperationScope reading,
        CancellationToken token)
    {
        var time = Services.Time;
        var buffer = new List<GroupSize>(FlushSize);
        var lastFlush = time.GetTimestamp();
        try
        {
            await foreach (var group in LargeGroupsReader.ReadAsync(session, baseDn, counts, pageSize, token).ConfigureAwait(false))
            {
                buffer.Add(group);
                if (buffer.Count >= FlushSize || time.GetElapsedTime(lastFlush) >= FlushInterval)
                {
                    await FlushAsync(buffer, generation, reading).ConfigureAwait(false);
                    buffer = new List<GroupSize>(FlushSize);
                    lastFlush = time.GetTimestamp();
                }
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Stopped or failed: the rows read so far stay (the list says it is incomplete).
            await FlushAsync(buffer, generation, reading).ConfigureAwait(false);
            throw;
        }

        await FlushAsync(buffer, generation, reading).ConfigureAwait(false);
    }

    private Task FlushAsync(List<GroupSize> batch, int generation, OperationScope reading) => Services.Dispatcher.InvokeAsync(
        () =>
        {
            if (!IsCurrent(generation) || reading.IsEnded || batch.Count == 0)
            {
                return;
            }

            var rows = batch.Select(g => new LargeGroupRowViewModel(g, Localizer)).ToList();
            _all.AddRange(rows);
            HasResult = true;
            Append(rows);
            reading.Report(
                Localizer.Format(L.Reports.LargeGroups.ReadingGroups, _all.Count),
                log: new PageStatusLog(L.Reports.LargeGroups.ReadingGroups, _all.Count));
        },
        UiDispatchPriority.Background);

    private void MarkIncomplete()
    {
        if (_all.Count > 0)
        {
            HasResult = true;
            IsIncomplete = true;
        }
    }

    private bool Matches(LargeGroupRowViewModel row) =>
        row.Total >= MinimumMembers
        && Kind switch
        {
            LargeGroupKind.Security => row.IsSecurity,
            LargeGroupKind.Distribution => !row.IsSecurity,
            _ => true,
        }
        && (FilterText.Length == 0 || TextFolding.Contains(row.Name, FilterText) || TextFolding.Contains(row.LogonName, FilterText));

    /// <summary>
    /// The rows of a batch that pass the filters, after those shown. Sorting every row again for every batch would cost more
    /// with each group, so the list is ordered once, when the read ends.
    /// </summary>
    private void Append(List<LargeGroupRowViewModel> rows)
    {
        var matching = rows.Where(Matches).ToList();
        _visible.UnionWith(matching);
        Rows.AddRange(matching);
        OnRowsChanged();
    }

    /// <summary>The filtered rows again, the largest groups first.</summary>
    private void Refresh()
    {
        var names = StringComparer.Create(Localizer.Culture, ignoreCase: true);
        var rows = _all.Where(Matches)
            .OrderByDescending(r => r.Total)
            .ThenBy(r => r.Name, names)
            .ThenBy(r => r.DistinguishedName, StringComparer.Ordinal)
            .ToList();
        _visible.Clear();
        _visible.UnionWith(rows);
        Rows.ReplaceAll(rows);
        OnRowsChanged();
    }

    private void OnRowsChanged()
    {
        OnPropertyChanged(nameof(EmptyMessage));
        OnPropertyChanged(nameof(ShowsSkeleton));
        UpdateSummary();
        NotifyCommands();
    }

    private void UpdateSummary()
    {
        Summary = !HasResult
            ? string.Empty
            : Localizer.Format(
                IsIncomplete ? L.Reports.LargeGroups.SummaryIncomplete : L.Reports.LargeGroups.Summary,
                _all.Count, Rows.Count, AddressResolver.ToDisplayPath(_readBaseDn));
        Status.SetIdle(Summary);
    }

    private List<LargeGroupRowViewModel> Selection() =>
        _selectedItems is { Count: > 0 } items ? [.. items.OfType<LargeGroupRowViewModel>().Where(_visible.Contains)]
        : SelectedItem is { } row && _visible.Contains(row) ? [row]
        : [];

    /// <summary>The DNs of the chosen rows, or of all shown rows when none is chosen.</summary>
    private List<string> Targets()
    {
        var rows = Selection();
        return [.. (rows.Count > 0 ? rows : [.. Rows]).Select(r => r.DistinguishedName)];
    }

    private (IReadOnlyList<string>, IReadOnlyList<IReadOnlyList<string>>)? Table()
    {
        if (!CanExport())
        {
            return null;
        }

        string[] headers =
        [
            Localizer[L.Reports.LargeGroups.ColumnName], Localizer[L.Reports.LargeGroups.ColumnLogonName],
            Localizer[L.Reports.LargeGroups.ColumnType], Localizer[L.Reports.LargeGroups.ColumnDirect],
            Localizer[L.Reports.LargeGroups.ColumnMemberValues], Localizer[L.Reports.LargeGroups.ColumnPrimaryMembers],
            Localizer[L.Reports.LargeGroups.ColumnNestedUsers], Localizer[L.Reports.LargeGroups.ColumnNestedComputers],
            Localizer[L.Reports.LargeGroups.ColumnNestedGroups], Localizer[L.Reports.LargeGroups.ColumnNestedContacts],
            Localizer[L.Reports.LargeGroups.ColumnNestedOther], Localizer[L.Reports.LargeGroups.ColumnNestedTotal],
            Localizer[L.Copy.DistinguishedName],
        ];
        var rows = Rows.Select(r => (IReadOnlyList<string>)
        [
            r.Name, r.LogonName, r.TypeText, ReportActions.Number(r.Total), ReportActions.Number(r.MemberValues),
            ReportActions.Number(r.PrimaryMembers), Nested(r, n => n.Users), Nested(r, n => n.Computers), Nested(r, n => n.Groups),
            Nested(r, n => n.Contacts), Nested(r, n => n.Other), Nested(r, n => n.Total), r.DistinguishedName,
        ]).ToList();
        return (headers, rows);

        static string Nested(LargeGroupRowViewModel row, Func<NestedMemberCounts, int> count) =>
            row.Nested is { } nested ? ReportActions.Number(count(nested)) : string.Empty;
    }

    private void RefreshOptions()
    {
        var kind = Kind;
        KindChoices =
        [
            new(LargeGroupKind.All, Localizer[L.Reports.LargeGroups.KindAll]),
            new(LargeGroupKind.Security, Localizer[L.Reports.LargeGroups.KindSecurity]),
            new(LargeGroupKind.Distribution, Localizer[L.Reports.LargeGroups.KindDistribution]),
        ];
        Kind = kind;

        // A combo box loses its selection when its items are replaced: it reads the value again.
        OnPropertyChanged(nameof(Kind));
    }

    // ---- State ----------------------------------------------------------------------------------------------------

    /// <summary>The result goes away (a new read, the end of the session, the close of the window).</summary>
    private void Drop()
    {
        _generation++;
        _all.Clear();
        _primaryCounts = null;
        SelectedItem = null;
        HasResult = false;
        IsIncomplete = false;
        Refresh();
    }

    protected override void OnSessionEnded()
    {
        // A read that still runs says nothing any more; the result goes with the session.
        Status.Operation?.Dispose();
        Drop();
        OnPropertyChanged(nameof(BaseText));
        UpdateLasting();
        NotifyCommands();
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        RefreshOptions();
        foreach (var row in _all)
        {
            row.RefreshTexts();
        }

        OnPropertyChanged(nameof(NestedNote));
        OnPropertyChanged(nameof(EmptyActionText));
        Refresh();
        UpdateLasting();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Status.Operation?.Dispose();
            Drop();
            _selectedItems = null;
        }
    }

    private void UpdateLasting() => Status.SetLasting(
        SessionEndedStatus ?? (Session is null ? PageStatus.Error(NoSessionMessage, new PageStatusLog(L.Errors.NotConnected), canClose: false) : null));

    private void NotifyCommands()
    {
        PickContainerCommand.NotifyCanExecuteChanged();
        UseDomainCommand.NotifyCanExecuteChanged();
        ReadCommand.NotifyCanExecuteChanged();
        CountNestedCommand.NotifyCanExecuteChanged();
        ExportCsvCommand.NotifyCanExecuteChanged();
        EditInBatchCommand.NotifyCanExecuteChanged();
        AddToBasketCommand.NotifyCanExecuteChanged();
        PropertiesCommand.NotifyCanExecuteChanged();
        ShowInTreeCommand.NotifyCanExecuteChanged();
    }

    partial void OnMinimumMembersChanged(int value)
    {
        if (value < 0)
        {
            MinimumMembers = 0;
            return;
        }

        Refresh();
    }

    partial void OnKindChanged(LargeGroupKind value) => Refresh();

    partial void OnFilterTextChanged(string value) => Refresh();

    partial void OnSelectedItemChanged(LargeGroupRowViewModel? value) => NotifySelectionChanged();

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(EmptyMessage));
        OnPropertyChanged(nameof(ShowsSkeleton));
        NotifyCommands();
    }
}
