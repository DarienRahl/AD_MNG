using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.GroupSync;
using AdMng.Core.PasteList;
using AdMng.Presentation.Extraction;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PasteList;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.GroupSync;

// Compare and the comparison shown (docs/dev/p3-group-sync.md 6 and 7).
public sealed partial class GroupSyncViewModel
{
    private GroupSyncComparison? _comparison;

    // All rows of the comparison, in the order shown; Rows holds those of the result chosen.
    private IReadOnlyList<GroupSyncRowViewModel> _allRows = [];

    // Why removing is blocked (a resource key), and whether the list had an entry with candidates that are not listed.
    private string? _blockedKey;
    private bool _hiddenCandidates;

    // What the query source of the comparison was (GroupSyncQueries.Signature): a change of a library that moves it drops it.
    private string? _signature;

    // Counts the drops: a comparison that started before one shows nothing.
    private int _version;

    /// <summary>The rows of the comparison of the chosen result.</summary>
    public BulkObservableCollection<GroupSyncRowViewModel> Rows { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedResultFilter))]
    public partial IReadOnlyList<Option<GroupSyncRowResult?>> ResultFilters { get; private set; } = [];

    /// <summary>The result the rows are limited to; null: all.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedResultFilter))]
    public partial GroupSyncRowResult? ResultFilter { get; set; }

    /// <summary>
    /// The item of <see cref="ResultFilters"/> that is <see cref="ResultFilter"/>, for a combo box: the "All" item holds a
    /// null value, which a selected value cannot tell from "nothing selected".
    /// </summary>
    public Option<GroupSyncRowResult?>? SelectedResultFilter
    {
        get => ResultFilters.FirstOrDefault(o => o.Value == ResultFilter);
        set
        {
            // While the items are replaced the combo box has no selection for a moment.
            if (value is not null)
            {
                ResultFilter = value.Value;
            }
        }
    }

    /// <summary>Why the list of rows is empty; empty while there are rows or no comparison.</summary>
    public string RowsEmptyMessage => HasComparison && Rows.Count == 0 ? Localizer[L.GroupSync.NoRows] : string.Empty;

    /// <summary>A comparison is shown.</summary>
    public bool HasComparison => _comparison is not null;

    public int AddCount => _comparison?.Add.Count ?? 0;

    /// <summary>Direct members that are not in the source and can be removed.</summary>
    public int RemoveCount => _comparison?.Remove.Count ?? 0;

    public int KeepCount => _comparison?.Keep.Count ?? 0;

    public int LeftAloneCount => _comparison?.LeftAlone.Count ?? 0;

    public int UnresolvedCount => _comparison?.Gaps.Unresolved ?? 0;

    /// <summary>The counts in one line (also the status line at rest).</summary>
    public string Summary
    {
        get
        {
            if (_comparison is null)
            {
                return string.Empty;
            }

            var summary = Localizer.Format(L.GroupSync.Summary, AddCount, KeepCount, RemoveCount, LeftAloneCount);
            return UnresolvedCount > 0 ? summary + " " + Localizer.Format(L.GroupSync.SummaryUnresolved, UnresolvedCount) : summary;
        }
    }

    /// <summary>What of the source is unresolved or was left out, one line each; empty when nothing.</summary>
    public IReadOnlyList<string> GapTexts
    {
        get
        {
            if (_comparison is null)
            {
                return [];
            }

            var gaps = _comparison.Gaps;
            var texts = new List<string>();
            Add(L.GroupSync.GapAmbiguous, gaps.Ambiguous);
            Add(L.PasteList.TotalNotFound, gaps.NotFound);
            Add(L.PasteList.TotalNotValid, gaps.NotValid);
            Add(L.PasteList.TotalOtherDomain, gaps.OtherDomain);
            Add(L.PasteList.TotalNotChecked, gaps.NotChecked);
            if (gaps.DroppedEntries > 0)
            {
                texts.Add(Localizer.Format(L.PasteList.NoteDroppedEntries, ListInput.MaxEntries, gaps.DroppedEntries));
            }

            Add(L.PasteList.NoteDroppedRows, gaps.DroppedRows);
            Add(L.PasteList.NoteDroppedColumns, gaps.DroppedColumns);
            Add(L.PasteList.NoteCutCells, gaps.CutCells);
            Add(L.PasteList.NoteErrorCells, gaps.ErrorCells);
            Add(L.PasteList.NoteHiddenRows, gaps.HiddenRows);
            Add(L.PasteList.NoteOtherSheets, gaps.OtherSheets);
            if (_hiddenCandidates)
            {
                texts.Add(Localizer.Format(L.GroupSync.GapHiddenCandidates, ListLookup.MaxCandidates));
            }

            return texts;

            void Add(string key, int count)
            {
                if (count > 0)
                {
                    texts.Add(Localizer.Format(key, count));
                }
            }
        }
    }

    // Removing -------------------------------------------------------------------------------------------------------

    /// <summary>Remove the members that are not in the source: off by default, and again with every comparison.</summary>
    [ObservableProperty]
    public partial bool RemoveMissing { get; set; }

    /// <summary>The acknowledgement of what is unresolved or left out; reset with every comparison.</summary>
    [ObservableProperty]
    public partial bool AcknowledgeGaps { get; set; }

    /// <summary>There is something to remove and the source allows it.</summary>
    public bool CanRemoveMissing => CanEdit && _comparison is { Removal: not GroupSyncRemovalState.Blocked, Remove.Count: > 0 };

    public string RemoveMissingText => Localizer.Format(L.GroupSync.RemoveMissing, RemoveCount);

    /// <summary>The operator chose to remove and the source has gaps: <see cref="AcknowledgeGaps"/> is needed.</summary>
    public bool NeedsAcknowledgement => RemoveMissing && _comparison?.Removal == GroupSyncRemovalState.NeedsAcknowledgement;

    /// <summary>The counts the operator acknowledges.</summary>
    public string AcknowledgeText => _comparison is { } comparison
        ? Localizer.Format(L.GroupSync.Acknowledge, comparison.Gaps.Unresolved, comparison.Gaps.LeftOut)
        : string.Empty;

    /// <summary>Why removing is blocked or what it takes; null when nothing has to be said.</summary>
    public string? RemovalNote => _comparison?.Removal switch
    {
        GroupSyncRemovalState.Blocked => _blockedKey is { } key ? Localizer[key] : null,
        GroupSyncRemovalState.NeedsAcknowledgement => Localizer[L.GroupSync.NeedsAcknowledgement],
        _ => null,
    };

    /// <summary>The removals take out every member of the chosen types; null otherwise.</summary>
    public string? RemovesAllWarning =>
        RemoveMissing && _comparison?.RemovesAllOfChosenTypes == true ? Localizer[L.GroupSync.RemovesAll] : null;

    partial void OnRemoveMissingChanged(bool value)
    {
        if (value && !CanRemoveMissing)
        {
            RemoveMissing = false;
            return;
        }

        OnPropertyChanged(nameof(NeedsAcknowledgement));
        OnPropertyChanged(nameof(RemovesAllWarning));
        NextCommand.NotifyCanExecuteChanged();
    }

    partial void OnAcknowledgeGapsChanged(bool value) => NextCommand.NotifyCanExecuteChanged();

    // Compare --------------------------------------------------------------------------------------------------------

    private bool CanCompare() => CanEdit && !IsReadingGroup && _target is not null && Types != ExtractionObjectTypes.None && IsSourceReady;

    /// <summary>The source can be compared: a list that was looked up, a chosen container with a valid filter, a saved view.</summary>
    private bool IsSourceReady => SourceKind switch
    {
        GroupSyncSourceKind.List => !List.IsBeingReplaced && !List.IsFinding && List.LookupState != PasteListLookupState.NotRun,
        GroupSyncSourceKind.Container => ContainerDn is not null && FilterError is null,
        GroupSyncSourceKind.SavedView => SelectedViewId is not null,
        _ => false,
    };

    /// <summary>
    /// Reads the group again, its current direct members and, for a query, the wanted objects, and shows the difference. A
    /// stopped or failed read shows nothing: there is never half a comparison.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCompare))]
    private async Task CompareAsync()
    {
        if (!CanCompare() || Session is not { } session || _target is not { } picked)
        {
            return;
        }

        var sourceKind = SourceKind;
        var types = Types;
        var pageSize = Math.Clamp(Services.Settings.Current.PageSize, 1, 5000);
        using var comparing = Status.Begin(Localizer[L.GroupSync.Comparing], new PageStatusLog(L.GroupSync.Comparing));
        var token = comparing.Token;
        DropComparison();
        var version = _version;
        var list = sourceKind == GroupSyncSourceKind.List ? SnapshotList() : null;
        _signature = sourceKind == GroupSyncSourceKind.List ? null : QuerySignature();
        IsComparing = true;
        try
        {
            ExtractionRequest? request = null;
            if (sourceKind != GroupSyncSourceKind.List)
            {
                var query = await BuildQueryAsync(session, sourceKind, types, pageSize, token).ConfigureAwait(true);
                token.ThrowIfCancellationRequested();
                if (query.Request is not { } built)
                {
                    var refusal = query.Refusal!;
                    comparing.CompleteAttention(
                        query.Detail is null ? Localizer[refusal] : Localizer.Format(refusal, query.Detail), new PageStatusLog(refusal));
                    return;
                }

                request = built;
            }

            var read = await Task.Run(
                () => ReadSourcesAsync(session, picked.DistinguishedName, request, pageSize, comparing, token), token).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();

            // Only the session the read was made in gets a comparison (rule 4), never one that took its place meanwhile.
            if (comparing.IsEnded || IsDisposed || !ReferenceEquals(Session, session))
            {
                return;
            }

            if (version != _version)
            {
                comparing.CompleteAttention(
                    Localizer[L.GroupSync.ChangedWhileComparing], new PageStatusLog(L.GroupSync.ChangedWhileComparing));
                return;
            }

            if (read is null)
            {
                SetTarget(null);
                GroupDn = null;
                comparing.CompleteAttention(Localizer[L.GroupSync.NotAGroup], new PageStatusLog(L.GroupSync.NotAGroup));
                return;
            }

            SetTarget(read.Target);
            var desired = list?.Desired ?? GroupSyncDesired.FromQuery(read.Objects);
            ShowComparison(GroupSyncComparer.Compare(read.Target, read.Members, desired, types, session.Info), list);
            var nothing = _comparison is { Add.Count: 0, Remove.Count: 0, Gaps.Any: false };
            comparing.Complete(nothing
                ? PageStatus.Done(Localizer[L.GroupSync.NothingToAddOrRemove], new PageStatusLog(L.GroupSync.NothingToAddOrRemove))
                : null);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || IsSessionEnded))
        {
            // Stopped by the operator: nothing is kept. Closed or the session ended: nothing to say.
            if (!IsSessionEnded && !IsDisposed && comparing.IsCancelling)
            {
                comparing.CompleteAttention(Localizer[L.GroupSync.CompareStopped], new PageStatusLog(L.GroupSync.CompareStopped));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var code = ResultCode.Of(ex);
            comparing.CompleteError(
                PageStatusText.Failure(Localizer[L.GroupSync.CompareFailed], Errors.Translate(ex), Localizer[L.Feedback.RetryNext], code),
                new PageStatusLog(L.GroupSync.CompareFailed).WithCode(code),
                new PageStatusAction(Localizer[L.Common.Retry], CompareCommand));
        }
        finally
        {
            IsComparing = false;
        }
    }

    private async Task<GroupSyncQuery> BuildQueryAsync(
        IDirectorySession session,
        GroupSyncSourceKind kind,
        ExtractionObjectTypes types,
        int pageSize,
        CancellationToken token)
    {
        var now = Services.Time.GetUtcNow();
        if (kind == GroupSyncSourceKind.Container)
        {
            return GroupSyncQueries.Container(
                session.Info, session.Schema, _filters, ContainerDn!, Scope, TypedFilter, SelectedFilterIds(), types, EnabledOnly, pageSize, now);
        }

        var viewId = SelectedViewId!;
        var enabledOnly = EnabledOnly;
        var policy = await Services.Sessions.GetDomainPolicyAsync(token).ConfigureAwait(true);
        var context = new ExtractionRequestContext(session.Info, session.Schema, policy, now, Services.Settings.Current);
        return GroupSyncQueries.SavedView(_requests, viewId, types, enabledOnly, context);
    }

    private string QuerySignature() => GroupSyncQueries.Signature(
        _views,
        _filters,
        IsSavedViewSource ? SelectedViewId : null,
        IsContainerSource ? SelectedFilterIds() : []);

    /// <summary>What the reads of a comparison found; null when there is no such group any more.</summary>
    private async Task<SourcesRead?> ReadSourcesAsync(
        IDirectorySession session,
        string groupDn,
        ExtractionRequest? request,
        int pageSize,
        OperationScope comparing,
        CancellationToken token)
    {
        var target = await GroupSyncReader.ReadTargetAsync(session, groupDn, token).ConfigureAwait(false);
        if (target is null)
        {
            return null;
        }

        comparing.Report(Localizer[L.GroupSync.ReadingMembers], log: new PageStatusLog(L.GroupSync.ReadingMembers));
        var members = await GroupSyncReader.ReadMembersAsync(session, target, pageSize, token).ConfigureAwait(false);
        if (request is null)
        {
            return new SourcesRead(target, members, []);
        }

        comparing.Report(Localizer[L.GroupSync.ReadingQuery], log: new PageStatusLog(L.GroupSync.ReadingQuery));
        var objects = await GroupSyncReader.ReadQueryAsync(session, request, token).ConfigureAwait(false);
        return new SourcesRead(target, members, objects);
    }

    // The list as it is now: the rows with their choices and the entries that have no object (memory only).
    private ListSnapshot? SnapshotList()
    {
        if (List.ReadEntries is not { } entries)
        {
            return null;
        }

        var rows = new List<GroupSyncListRow>(List.Rows.Count);
        var unresolved = new List<GroupSyncRowViewModel>();
        var hidden = false;
        foreach (var row in List.Rows)
        {
            var chosen = row.ChosenItems.ToList();
            ListLookupStatus? status = row.State switch
            {
                PasteListRowState.Found => ListLookupStatus.Found,
                PasteListRowState.Ambiguous => ListLookupStatus.Ambiguous,
                PasteListRowState.NotFound => ListLookupStatus.NotFound,
                PasteListRowState.NotValid => ListLookupStatus.NotValid,
                PasteListRowState.OtherDomain => ListLookupStatus.OtherDomain,
                _ => null,
            };
            rows.Add(new GroupSyncListRow(status, chosen, [.. row.Candidates.Select(c => c.Item)]));

            // An entry with more matches than are listed has candidates that cannot be kept from removal.
            hidden |= row.IsAmbiguous && row.TotalCount > row.Candidates.Count;
            if (chosen.Count == 0)
            {
                unresolved.Add(GroupSyncRowViewModel.Unresolved(row, Localizer));
            }
        }

        var completed = List.LookupState == PasteListLookupState.Completed;
        return new ListSnapshot(GroupSyncDesired.FromList(rows, entries, completed && !hidden), unresolved, completed && hidden);
    }

    private void ShowComparison(GroupSyncComparison comparison, ListSnapshot? list)
    {
        _comparison = comparison;
        _hiddenCandidates = list?.HiddenCandidates == true;
        _blockedKey = comparison.Removal != GroupSyncRemovalState.Blocked ? null
            : _hiddenCandidates ? L.GroupSync.BlockedHiddenCandidates
            : list?.Desired.IsComplete == false ? L.GroupSync.BlockedIncomplete
            : L.GroupSync.BlockedEmpty;

        var names = StringComparer.Create(Localizer.Culture, ignoreCase: true);
        _allRows =
        [
            .. comparison.Add.Select(a => GroupSyncRowViewModel.Added(a, Localizer))
                .Concat(comparison.Remove.Select(m => GroupSyncRowViewModel.Member(GroupSyncRowResult.Remove, m, Localizer)))
                .Concat(comparison.Keep.Select(m => GroupSyncRowViewModel.Member(GroupSyncRowResult.Keep, m, Localizer)))
                .Concat(comparison.LeftAlone.Select(m => GroupSyncRowViewModel.Member(GroupSyncRowResult.LeftAlone, m, Localizer)))
                .Concat(list?.Unresolved ?? [])
                .OrderBy(r => r.Result)
                .ThenBy(r => r.Name, names),
        ];
        _applying = true;
        ResultFilter = null;
        UpdateResultFilters();
        _applying = false;
        ApplyFilter();
        RaiseComparisonChanged();
        Step = GroupSyncStep.Comparison;
        UpdateSummary();
    }

    /// <summary>
    /// The comparison is old: it goes with the choice to remove and the acknowledgement, and the Setup step is shown again.
    /// </summary>
    private void DropComparison()
    {
        var had = _comparison is not null;
        ForgetComparison();
        RemoveMissing = false;
        AcknowledgeGaps = false;
        if (had)
        {
            UpdateResultFilters();
            RaiseComparisonChanged();
        }

        if (Step == GroupSyncStep.Comparison)
        {
            Step = GroupSyncStep.Setup;
        }

        // A message about the former choices says nothing about these.
        if (!Status.IsWorking)
        {
            Status.Clear();
        }

        NotifyCommands();
    }

    /// <summary>The comparison and its rows go (a comparison that is being made shows nothing).</summary>
    private void ForgetComparison()
    {
        _version++;
        _comparison = null;
        _blockedKey = null;
        _hiddenCandidates = false;
        _signature = null;
        _allRows = [];
        Rows.ReplaceAll([]);
    }

    private void RaiseComparisonChanged()
    {
        OnPropertyChanged(nameof(HasComparison));
        OnPropertyChanged(nameof(AddCount));
        OnPropertyChanged(nameof(RemoveCount));
        OnPropertyChanged(nameof(KeepCount));
        OnPropertyChanged(nameof(LeftAloneCount));
        OnPropertyChanged(nameof(UnresolvedCount));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(GapTexts));
        OnPropertyChanged(nameof(CanRemoveMissing));
        OnPropertyChanged(nameof(RemoveMissingText));
        OnPropertyChanged(nameof(NeedsAcknowledgement));
        OnPropertyChanged(nameof(AcknowledgeText));
        OnPropertyChanged(nameof(RemovalNote));
        OnPropertyChanged(nameof(RemovesAllWarning));
        OnPropertyChanged(nameof(RowsEmptyMessage));
    }

    private void RefreshComparisonTexts()
    {
        foreach (var row in _allRows)
        {
            row.RefreshTexts();
        }

        RaiseComparisonChanged();
    }

    private void UpdateResultFilters()
    {
        var chosen = ResultFilter;
        var counts = _allRows.GroupBy(r => r.Result).ToDictionary(g => g.Key, g => g.Count());
        ResultFilters =
        [
            new(null, Localizer.Format(L.GroupSync.FilterChoice, Localizer[L.GroupSync.FilterAll], _allRows.Count)),
            .. Enum.GetValues<GroupSyncRowResult>().Select(result => new Option<GroupSyncRowResult?>(
                result,
                Localizer.Format(L.GroupSync.FilterChoice, Localizer[GroupSyncRowViewModel.ResultKey(result)], counts.GetValueOrDefault(result)))),
        ];
        ResultFilter = chosen;

        // A combo box loses its selection when its items are replaced: it reads the value again.
        OnPropertyChanged(nameof(SelectedResultFilter));
    }

    partial void OnResultFilterChanged(GroupSyncRowResult? value)
    {
        if (!_applying)
        {
            ApplyFilter();
        }
    }

    private void ApplyFilter()
    {
        Rows.ReplaceAll(ResultFilter is { } result ? _allRows.Where(r => r.Result == result) : _allRows);
        OnPropertyChanged(nameof(RowsEmptyMessage));
    }

    private sealed record SourcesRead(
        GroupSyncTarget Target, IReadOnlyList<GroupSyncMember> Members, IReadOnlyList<BasketItem> Objects)
    {
        public override string ToString() => $"SourcesRead({Members.Count} members, {Objects.Count} objects)";
    }

    private sealed record ListSnapshot(GroupSyncDesired Desired, IReadOnlyList<GroupSyncRowViewModel> Unresolved, bool HiddenCandidates)
    {
        public override string ToString() => $"ListSnapshot({Unresolved.Count} unresolved)";
    }
}
