using AdMng.Core.Batch;
using AdMng.Core.Csv;
using AdMng.Core.Delegation;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.PrivilegedAccess;
using AdMng.Core.SecurityView;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Connections;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.SecurityView;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Delegation;

/// <summary>
/// The delegation review of an OU or the domain and everything below it (docs/dev/p6-delegation.md 4 and 7): the operator
/// chooses the root and the two read options and presses <em>Review</em>; rows arrive page by page with the number of objects
/// read, <em>Stop</em> keeps what was read and says that the list is not complete. Filters, grouping by principal, a CSV file
/// the operator asks for, and the removal of chosen explicit entries through the change plan (preview, conflict check and
/// undo; rule 5). After a removal the changed objects are read again.
/// </summary>
/// <remarks>
/// <para>Only rows are kept, never descriptors. Names, SIDs and DNs stay in memory with the window (rule 1); only message keys
/// and counts reach the log. A partial list is never shown as complete: a stopped or failed read says so.</para>
/// <para>Members are UI-thread members; reads, planning and the export run off the UI thread.</para>
/// </remarks>
public sealed partial class DelegationReviewViewModel : WindowViewModelBase, IHasPageStatus
{
    private readonly BatchEngines _engines;
    private readonly ICsvCodec _csv;
    private readonly IDirectoryConnector? _connector;
    private readonly List<DelegationEntryRowViewModel> _all = [];
    private readonly Dictionary<string, ResolvedPrincipal> _names = new(StringComparer.OrdinalIgnoreCase);

    // The options of the review that is shown, what its object-type GUIDs mean and how it went.
    private DelegationReviewRequest? _request;
    private AclObjectTypes? _types;
    private int _generation;
    private int _objectsRead;
    private int _unreadable;
    private bool _limitReached;
    private bool _namesFailed;

    public DelegationReviewViewModel(DialogServices services, BatchEngines engines, IDirectoryConnector? connector = null)
        : base(services)
    {
        _engines = engines ?? throw new ArgumentNullException(nameof(engines));
        _csv = engines.Csv;
        _connector = connector;
        Status = new PageStatusHolder(Localizer, services.Dispatcher, services.Lists.StatusLog);
        AccessChoices = BuildAccessChoices();
        PrincipalChoices = [AllPrincipals()];
        UpdateLasting();
    }

    public override string WindowTitle => Session is { } session
        ? Localizer.Format(L.Delegation.ReviewWindowTitle, session.Info.DomainDnsName)
        : Localizer[L.Delegation.ReviewTitle];

    /// <inheritdoc/>
    public PageStatusHolder Status { get; }

    /// <summary>The page of the search and the objects per part (tests make it small).</summary>
    internal int PageSize { get; init; } = DelegationReviewReader.DefaultPageSize;

    /// <summary>The most rows of one review (tests make it small).</summary>
    internal int RowLimit { get; init; } = DelegationReviewReader.DefaultRowLimit;

    // ---- What is reviewed ----------------------------------------------------------------------------------------

    /// <summary>The OU that is reviewed; null is the whole domain.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RootText))]
    [NotifyCanExecuteChangedFor(nameof(UseDomainCommand))]
    public partial string? RootDn { get; set; }

    /// <summary>Where the review starts ("contoso.test/Firma").</summary>
    public string RootText => RootDn is { } dn ? AddressResolver.ToDisplayPath(dn) : Session?.Info.DomainDnsName ?? string.Empty;

    /// <summary>Every object below the root, not only the domain, OUs and containers.</summary>
    [ObservableProperty]
    public partial bool AllObjects { get; set; }

    /// <summary>Keep every explicit entry with its class, not only the delegations.</summary>
    [ObservableProperty]
    public partial bool IncludeDefaults { get; set; }

    /// <summary>The root and the options can be changed.</summary>
    public bool CanEdit => !IsBusy && !IsSessionEnded && Session is not null;

    /// <summary>
    /// The window is opened for the container at <paramref name="containerDn"/> (null or the domain: the whole domain).
    /// Nothing is read.
    /// </summary>
    public void StartAt(string? containerDn)
    {
        if (containerDn is null || IsSessionEnded || IsDisposed || IsBusy)
        {
            return;
        }

        RootDn = Session is { } session && DistinguishedName.AreEqual(containerDn, session.Info.DefaultNamingContext)
            ? null
            : containerDn;
    }

    // ---- The result -------------------------------------------------------------------------------------------

    /// <summary>The rows the filters let through; in the order of the tree once the read ended.</summary>
    public BulkObservableCollection<DelegationEntryRowViewModel> Rows { get; } = [];

    /// <summary>
    /// The same rows by principal, empty unless <see cref="IsGroupedByPrincipal"/> and no review is being read: the groups are
    /// built anew for every change of the rows, so the list would jump with every part of a read.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyList<DelegationPrincipalGroup> Groups { get; private set; } = [];

    /// <summary>A read, a check of a removal or a read after it runs.</summary>
    [ObservableProperty]
    public partial bool IsBusy { get; private set; }

    /// <summary>A review is being read: <em>Stop</em> is offered.</summary>
    [ObservableProperty]
    public partial bool IsReading { get; private set; }

    /// <summary>A review was started and what it read is shown.</summary>
    [ObservableProperty]
    public partial bool HasResult { get; private set; }

    /// <summary>The list does not hold everything: stopped, failed, over the row limit.</summary>
    [ObservableProperty]
    public partial bool IsIncomplete { get; private set; }

    /// <summary>What the review says about its result.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<DelegationNote> Notes { get; private set; } = [];

    /// <summary>Why the list is empty; empty while it has rows.</summary>
    public string EmptyMessage =>
        Rows.Count > 0 || IsReading || IsSessionEnded || Session is null || IsDisposed ? string.Empty
        : !HasResult ? Localizer[L.Delegation.ReviewNotRead]
        : _all.Count > 0 ? Localizer[L.Delegation.ReviewNoMatch]
        : IsIncomplete ? Localizer[L.Delegation.NoteIncomplete]
        : Localizer[L.Delegation.ReviewNoneFound];

    // ---- The filters ------------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial string FilterText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial DelegationAccessFilter AccessFilter { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<DelegationAccessChoice> AccessChoices { get; private set; }

    /// <summary>The principal whose rows are shown; null: all of them.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedPrincipal))]
    public partial string? PrincipalSid { get; set; }

    /// <summary>The choices of <see cref="PrincipalSid"/>: all, then every principal of the rows by name.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedPrincipal))]
    public partial IReadOnlyList<DelegationPrincipalChoice> PrincipalChoices { get; private set; }

    /// <summary>
    /// <see cref="PrincipalSid"/> as the choice of a list control. A control that loses its selection while the choices
    /// change writes null: that is ignored, so the filter stays as it was.
    /// </summary>
    public DelegationPrincipalChoice? SelectedPrincipal
    {
        get => PrincipalChoices.FirstOrDefault(c => string.Equals(c.Sid, PrincipalSid, StringComparison.OrdinalIgnoreCase));
        set
        {
            if (value is not null)
            {
                PrincipalSid = value.Sid;
            }
        }
    }

    [ObservableProperty]
    public partial bool Tier0Only { get; set; }

    [ObservableProperty]
    public partial bool IsGroupedByPrincipal { get; set; }

    // ---- The selection ----------------------------------------------------------------------------------------

    /// <summary>The chosen rows that are shown; a hidden row is not removed.</summary>
    public int SelectedCount => Rows.Count(r => r.IsSelected);

    /// <summary>"Remove selected (2)…".</summary>
    public string RemoveText => SelectedCount is var count && count > 0
        ? Localizer.Format(L.Delegation.RemoveCount, count)
        : Localizer[L.Delegation.Remove];

    /// <summary>Counts only: no name or DN.</summary>
    public override string ToString() => $"Delegation review ({Rows.Count} of {_all.Count} rows)";

    // ---- Commands ---------------------------------------------------------------------------------------------

    private bool CanPickRoot() => CanEdit;

    /// <summary>The container picker; only an OU or the domain can be the root.</summary>
    [RelayCommand(CanExecute = nameof(CanPickRoot))]
    private async Task PickRootAsync()
    {
        if (!CanEdit || Session is not { } session)
        {
            return;
        }

        var dn = await Services.Dialogs.PickContainerAsync(session, RootDn ?? session.Info.DefaultNamingContext).ConfigureAwait(true);
        if (dn is null || !CanEdit || !ReferenceEquals(Session, session))
        {
            return;
        }

        if (!IsOuOrDomain(session, dn))
        {
            Status.Show(PageStatus.Attention(
                Localizer[L.Delegation.ReviewChooseOuOrDomain], new PageStatusLog(L.Delegation.ReviewChooseOuOrDomain)));
            return;
        }

        StartAt(dn);
    }

    private bool CanUseDomain() => CanEdit && RootDn is not null;

    /// <summary>Back to the whole domain.</summary>
    [RelayCommand(CanExecute = nameof(CanUseDomain))]
    private void UseDomain() => RootDn = null;

    private bool CanReview() => CanEdit;

    /// <summary>Reads the review from scratch.</summary>
    [RelayCommand(CanExecute = nameof(CanReview))]
    private async Task ReviewAsync()
    {
        if (!CanReview() || Session is not { } session)
        {
            return;
        }

        var request = new DelegationReviewRequest
        {
            RootDn = RootDn ?? session.Info.DefaultNamingContext,
            AllObjects = AllObjects,
            IncludeDefaults = IncludeDefaults,
        };
        Drop();
        var generation = _generation;
        _request = request;
        using var reading = Status.Begin(
            Localizer.Format(L.Delegation.ReviewReading, 0, 0), new PageStatusLog(L.Delegation.ReviewReading, 0, 0));
        var token = reading.Token;
        IsBusy = true;
        IsReading = true;
        var catalog = new CatalogOpener(_connector, session);
        try
        {
            var reader = new DelegationReviewReader(session, catalog.Open, PageSize, RowLimit);
            var enumerator = reader.ReadAsync(request, token).GetAsyncEnumerator(token);
            try
            {
                while (true)
                {
                    // Off the UI thread: the next part and the texts of its rows.
                    var (batch, rows) = await Task.Run(
                        async () => await enumerator.MoveNextAsync().ConfigureAwait(false)
                            ? (enumerator.Current, NewRows(enumerator.Current, session))
                            : (null, []),
                        token).ConfigureAwait(true);
                    if (batch is null || !IsCurrent(generation))
                    {
                        break;
                    }

                    Append(batch, rows);
                    reading.Report(
                        Localizer.Format(L.Delegation.ReviewReading, _objectsRead, _all.Count),
                        log: new PageStatusLog(L.Delegation.ReviewReading, _objectsRead, _all.Count));
                }
            }
            finally
            {
                await enumerator.DisposeAsync().ConfigureAwait(true);
            }

            token.ThrowIfCancellationRequested();
            if (!IsCurrent(generation))
            {
                return;
            }

            HasResult = true;
            IsIncomplete = _limitReached;
            SortRows();

            // A read to the end needs no result of its own: the summary says it, and follows the filters.
            if (_limitReached)
            {
                reading.CompleteAttention(
                    Localizer.Format(L.Delegation.NoteLimit, RowLimit), new PageStatusLog(L.Delegation.NoteLimit, RowLimit));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || IsSessionEnded))
        {
            // Whatever cancelled it: what came is not the whole list.
            if (IsCurrent(generation))
            {
                Interrupted();
                reading.CompleteAttention(
                    Localizer[L.Delegation.ReviewStopped],
                    new PageStatusLog(L.Delegation.ReviewStopped),
                    new PageStatusAction(Localizer[L.Common.Retry], ReviewCommand));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!IsCurrent(generation))
            {
                return;
            }

            Interrupted();
            var code = ResultCode.Of(ex);
            reading.CompleteError(
                PageStatusText.Failure(Localizer[L.Delegation.ReviewFailed], Errors.Translate(ex), Localizer[L.Feedback.RetryNext], code),
                new PageStatusLog(L.Delegation.ReviewFailed).WithCode(code),
                new PageStatusAction(Localizer[L.Common.Retry], ReviewCommand));
        }
        finally
        {
            catalog.Close();
            IsReading = false;
            IsBusy = false;
            if (IsCurrent(generation))
            {
                ShowFiltered(); // the groups waited for the end of the read
                UpdateResult();
            }
        }
    }

    private bool CanStop() => IsReading && !IsSessionEnded;

    /// <summary>Stops the read; what was read stays.</summary>
    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop() => Status.Operation?.Cancel();

    private bool CanRemove() => CanEdit && Services.Dialogs is IDelegationDialogs && SelectedCount > 0;

    /// <summary>
    /// Plans the removal of the chosen entries (their DACLs are read again), shows the preview and, after it ran, reads the
    /// objects of the plan again.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRemove))]
    private async Task RemoveSelectedAsync()
    {
        if (!CanRemove() || Session is not { } session || Services.Dialogs is not IDelegationDialogs dialogs)
        {
            return;
        }

        var chosen = Rows.Where(r => r.IsSelected).ToList();
        var generation = _generation;
        IsBusy = true;
        try
        {
            if (await PlanRemovalAsync(session, chosen).ConfigureAwait(true) is not { } planned || !IsCurrent(generation))
            {
                return;
            }

            var objects = planned.Plan.Objects.Select(o => o.DistinguishedName).ToList();

            // An object without a step: its entries (or it) are gone already, so what is shown of it is stale.
            var stale = planned.Plan.Objects.Any(o => o.IsNoOp);
            if (planned.Plan.Objects.Any(o => !o.IsNoOp || o.HasErrors))
            {
                using var preview = new ChangePlanPreviewViewModel(Services, _engines, PreviewRequest(session, planned));
                await dialogs.ShowPlanPreviewAsync(preview).ConfigureAwait(true);
                if (preview.Result is null && !preview.ChangedDirectory && !stale)
                {
                    return;
                }
            }
            else
            {
                Services.Notifications.Show(NotificationSeverity.Info, Localizer[L.Delegation.RemoveNothing]);
            }

            if (IsCurrent(generation))
            {
                await RereadAsync(session, objects, generation).ConfigureAwait(true);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>The plan, or null when it was stopped or failed (the status line says why).</summary>
    private async Task<DelegationPlan?> PlanRemovalAsync(IDirectorySession session, IReadOnlyList<DelegationEntryRowViewModel> chosen)
    {
        using var planning = Status.Begin(Localizer[L.Delegation.RemovePlanning], new PageStatusLog(L.Delegation.RemovePlanning));
        var token = planning.Token;
        var entries = chosen.Select(r => r.Entry).ToList();
        var names = new Dictionary<string, ResolvedPrincipal>(_names, StringComparer.OrdinalIgnoreCase);

        // The preview names a trustee as the list does: a well-known one by its localized name, not by its SID.
        foreach (var row in chosen.Where(r => r.Principal != r.Sid))
        {
            names.TryAdd(row.Sid, new ResolvedPrincipal { Sid = row.Sid, Name = row.Principal, Domain = string.Empty, DistinguishedName = string.Empty });
        }

        var planner = new DelegationPlanner(session, Services.Time);
        try
        {
            var planned = await Task.Run(() => planner.PlanRemoveAsync(entries, names, token), token).ConfigureAwait(true);
            return planning.IsCancelling || IsSessionEnded ? null : planned;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || IsSessionEnded))
        {
            return null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var code = ResultCode.Of(ex);
            planning.CompleteError(
                PageStatusText.Failure(Localizer[L.Delegation.RemoveFailed], Errors.Translate(ex), null, code),
                new PageStatusLog(L.Delegation.RemoveFailed).WithCode(code));
            return null;
        }
    }

    private ChangePlanPreviewRequest PreviewRequest(IDirectorySession session, DelegationPlan planned)
    {
        var title = Localizer[L.Delegation.RemoveChangeTitle];
        var plan = planned.Plan with { Title = title };
        var types = _types;
        var schema = session.Schema;
        var request = new ChangePlanPreviewRequest(plan, title)
        {
            Notes = [Localizer[L.Delegation.RemoveNoteIdentical]],

            // Never started by Enter: the button of the window was just pressed.
            ExecuteByEnter = false,
            ObjectTypeName = types is null
                ? null
                : (type, use) => SecurityViewText.ObjectTypeName(Localizer, type, use, types, schema),
        };
        if (!planned.NeedsTypedConfirmation
            && !ChangePlanRisk.NeedsTypedConfirmation(plan, Services.Settings.Current.ConfirmationThreshold))
        {
            return request;
        }

        var domain = ConfirmationText.Domain(session);
        return request with
        {
            ConfirmationText = domain,
            ConfirmationMessage = Localizer.Format(L.Delegation.Confirm, title, domain),
            UndoConfirmation = _ => new PlanConfirmation(domain, Localizer.Format(L.Delegation.ConfirmUndo, title, domain)),
        };
    }

    /// <summary>Reads the rows of the changed objects again; the others stay as read.</summary>
    private async Task RereadAsync(IDirectorySession session, IReadOnlyList<string> objectDns, int generation)
    {
        if (_request is not { } request || _types is not { } types)
        {
            return;
        }

        using var rereading = Status.Begin(Localizer[L.Delegation.Rereading], new PageStatusLog(L.Delegation.Rereading));
        var token = rereading.Token;
        var catalog = new CatalogOpener(_connector, session);
        var keys = objectDns.Select(DistinguishedName.KeyOf).ToHashSet(StringComparer.Ordinal);
        try
        {
            var reader = new DelegationReviewReader(session, catalog.Open, PageSize, RowLimit);
            var (batch, rows) = await Task.Run(
                async () =>
                {
                    var read = await reader.ReadObjectsAsync(request, objectDns, types, token).ConfigureAwait(false);
                    return (read, NewRows(read, session));
                },
                token).ConfigureAwait(true);
            if (!IsCurrent(generation))
            {
                return;
            }

            _all.RemoveAll(r => keys.Contains(DistinguishedName.KeyOf(r.ObjectDn)));
            _unreadable += batch.ObjectsUnreadable;
            _namesFailed |= batch.NameLookupFailed;
            foreach (var (sid, principal) in batch.Names)
            {
                _names[sid] = principal;
            }

            ShowNames(rows);
            _all.AddRange(rows);
            SortRows();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || IsSessionEnded))
        {
            if (IsCurrent(generation))
            {
                DropObjects(keys);
                rereading.CompleteAttention(Localizer[L.Delegation.RereadFailed], new PageStatusLog(L.Delegation.RereadFailed));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!IsCurrent(generation))
            {
                return;
            }

            DropObjects(keys);
            var code = ResultCode.Of(ex);
            rereading.CompleteError(
                PageStatusText.Failure(Localizer[L.Delegation.RereadFailed], Errors.Translate(ex), null, code),
                new PageStatusLog(L.Delegation.RereadFailed).WithCode(code));
        }
        finally
        {
            catalog.Close();
            if (IsCurrent(generation))
            {
                UpdateResult();
            }
        }
    }

    // The rows of the changed objects are stale now: better missing, and said so, than shown as they were.
    private void DropObjects(HashSet<string> keys)
    {
        _all.RemoveAll(r => keys.Contains(DistinguishedName.KeyOf(r.ObjectDn)));
        IsIncomplete = true;
    }

    private bool CanExport() => !IsBusy && !IsSessionEnded && Rows.Count > 0;

    /// <summary>The rows as filtered (in the order of the groups when grouped) to a CSV file the operator chooses.</summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task ExportCsvAsync() => DelegationReviewExport.ExportCsvAsync(Services, _csv, ReadRootName, Table);

    /// <summary>Shows every row again: the filters as they are when the window opens (the grouping stays).</summary>
    [RelayCommand]
    private void ClearFilters()
    {
        FilterText = string.Empty;
        AccessFilter = DelegationAccessFilter.All;
        PrincipalSid = null;
        Tier0Only = false;
    }

    [RelayCommand]
    private Task CloseAsync() => CloseByOperatorAsync(false);

    // ---- Rows and state ---------------------------------------------------------------------------------------

    private static bool IsOuOrDomain(IDirectorySession session, string dn) =>
        DistinguishedName.AreEqual(dn, session.Info.DefaultNamingContext)
        || (DistinguishedName.TryParse(dn, out var parsed) && !parsed.IsRoot
            && string.Equals(parsed.Leaf.Type, "OU", StringComparison.OrdinalIgnoreCase)
            && DistinguishedName.TryParse(session.Info.DefaultNamingContext, out var domain) && parsed.IsDescendantOf(domain));

    private bool IsCurrent(int generation) => generation == _generation && !IsDisposed && !IsSessionEnded;

    // The root of the rows shown, which the operator may have changed since: of the review read, else of the picker.
    private string ReadRootText => _request is { } request ? AddressResolver.ToDisplayPath(request.RootDn) : RootText;

    // The name of that root (the DNS name for the domain), for the file name.
    private string ReadRootName => _request is { } request
        && !(Session is { } session && DistinguishedName.AreEqual(request.RootDn, session.Info.DefaultNamingContext))
        && DistinguishedName.TryParse(request.RootDn, out var parsed) && !parsed.IsRoot
            ? parsed.Name
            : Session?.Info.DomainDnsName ?? string.Empty;

    private List<DelegationEntryRowViewModel> NewRows(DelegationReviewBatch batch, IDirectorySession session) =>
        [.. batch.Entries.Select(e => new DelegationEntryRowViewModel(e, batch.ObjectTypes, session.Schema, Localizer, OnSelectionChanged))];

    private void ShowNames(IEnumerable<DelegationEntryRowViewModel> rows)
    {
        var names = new PrincipalNames { Names = _names };
        foreach (var row in rows)
        {
            row.ShowNames(Localizer, names);
        }
    }

    private void Append(DelegationReviewBatch batch, List<DelegationEntryRowViewModel> rows)
    {
        _types = batch.ObjectTypes;
        _objectsRead = batch.ObjectsRead;
        _unreadable = batch.ObjectsUnreadable;
        _limitReached = batch.LimitReached;
        _namesFailed |= batch.NameLookupFailed;
        foreach (var (sid, principal) in batch.Names)
        {
            _names[sid] = principal;
        }

        // Names of rows that came before: the global catalog answers in a last part without rows.
        var earlier = batch.Names.Count == 0 ? [] : _all.Where(r => batch.Names.ContainsKey(r.Sid)).ToList();
        ShowNames(earlier);
        ShowNames(rows);
        _all.AddRange(rows);
        HasResult = true;
        ShowPrincipalChoices();
        if (earlier.Count > 0)
        {
            ApplyFilter();
            return;
        }

        var search = (FilterText ?? string.Empty).Trim();
        Rows.AddRange(rows.Where(r => Passes(r, search)));
        ShowFiltered();
    }

    // A read that did not run to its end: what came stays, in the order of the tree, and the list says it is not complete.
    private void Interrupted()
    {
        HasResult = true;
        IsIncomplete = true;
        SortRows();
    }

    // In the order of the tree; the rows of one object keep the order read (the owner, then the DACL).
    private void SortRows()
    {
        var order = new TreeOrder(StringComparer.Create(Localizer.Culture, ignoreCase: true));
        var sorted = _all.OrderBy(r => r.TreeKey, order).ToList();
        _all.Clear();
        _all.AddRange(sorted);
        ShowPrincipalChoices();
        ApplyFilter();
    }

    // The notes, the summary and the commands after the result changed.
    private void UpdateResult()
    {
        var notes = new List<DelegationNote>();
        if (IsIncomplete)
        {
            notes.Add(new DelegationNote(Localizer[L.Delegation.NoteIncomplete], IsWarning: true));
        }

        if (_limitReached)
        {
            notes.Add(new DelegationNote(Localizer.Format(L.Delegation.NoteLimit, RowLimit), IsWarning: true));
        }

        if (_unreadable > 0)
        {
            notes.Add(new DelegationNote(Localizer.Format(L.Delegation.NoteUnreadable, _unreadable), IsWarning: true));
        }

        if (_namesFailed)
        {
            notes.Add(new DelegationNote(Localizer[L.Delegation.NoteNames], IsWarning: false));
        }

        Notes = notes;
        UpdateSummary();
        OnPropertyChanged(nameof(EmptyMessage));
        NotifyCommands();
    }

    private void UpdateSummary()
    {
        if (!HasResult)
        {
            Status.SetIdle(null);
            return;
        }

        Status.SetIdle(Rows.Count == _all.Count
            ? Localizer.Format(L.Delegation.ReviewSummary, _all.Count, _objectsRead, ReadRootText)
            : Localizer.Format(L.Delegation.ReviewSummaryFiltered, Rows.Count, _all.Count, _objectsRead));
    }

    private void ApplyFilter()
    {
        var search = (FilterText ?? string.Empty).Trim();
        var filtered = _all.Where(r => Passes(r, search)).ToList();

        // The same rows keep the same list, so that a scroll position stays when only texts changed.
        if (!filtered.SequenceEqual(Rows))
        {
            Rows.ReplaceAll(filtered);
        }

        ShowFiltered();
    }

    private void ShowFiltered()
    {
        Groups = IsGroupedByPrincipal && !IsReading ? DelegationPrincipalGroup.Build(Rows, Localizer, Groups) : [];
        UpdateSummary();
        OnPropertyChanged(nameof(EmptyMessage));
        OnSelectionChanged();
        ExportCsvCommand.NotifyCanExecuteChanged();
    }

    private bool Passes(DelegationEntryRowViewModel row, string search)
    {
        var access = AccessFilter switch
        {
            DelegationAccessFilter.Allow => row.Entry.Qualifier == Core.Security.AceQualifier.Allow,
            DelegationAccessFilter.Deny => row.Entry.Qualifier == Core.Security.AceQualifier.Deny,
            _ => true,
        };
        if (!access
            || (Tier0Only && !row.IsTier0)
            || (PrincipalSid is { } sid && !string.Equals(row.Sid, sid, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        // Folded, not compared by the culture: Polish collation holds ą, ó, ż ... for letters of their own.
        return TextFolding.Contains(row.ObjectName, search)
            || TextFolding.Contains(row.ObjectPath, search)
            || TextFolding.Contains(row.Principal, search)
            || TextFolding.Contains(row.PrincipalName, search)
            || TextFolding.Contains(row.Sid, search)
            || TextFolding.Contains(row.Rights, search);
    }

    private DelegationPrincipalChoice AllPrincipals() => new(null, Localizer[L.Delegation.FilterPrincipalAll]);

    private IReadOnlyList<DelegationAccessChoice> BuildAccessChoices() =>
    [
        new(DelegationAccessFilter.All, Localizer[L.SecurityView.AccessAll]),
        new(DelegationAccessFilter.Allow, Localizer[L.SecurityView.AccessAllow]),
        new(DelegationAccessFilter.Deny, Localizer[L.SecurityView.AccessDeny]),
    ];

    private void ShowPrincipalChoices()
    {
        var byName = StringComparer.Create(Localizer.Culture, ignoreCase: true);
        List<DelegationPrincipalChoice> choices =
        [
            AllPrincipals(),
            .. _all.GroupBy(r => r.Sid, StringComparer.OrdinalIgnoreCase)
                .Select(g => new DelegationPrincipalChoice(g.Key, g.First().Principal))
                .OrderBy(c => c.Name, byName)
                .ThenBy(c => c.Sid, StringComparer.Ordinal),
        ];
        if (choices.SequenceEqual(PrincipalChoices))
        {
            return;
        }

        var chosen = PrincipalSid;
        PrincipalChoices = choices;

        // A list control may clear the selection when its items change: it is put back when the principal is still there.
        PrincipalSid = chosen is not null && choices.Any(c => string.Equals(c.Sid, chosen, StringComparison.OrdinalIgnoreCase))
            ? chosen
            : null;
        OnPropertyChanged(nameof(PrincipalSid));
        OnPropertyChanged(nameof(SelectedPrincipal));
    }

    private (IReadOnlyList<IReadOnlyList<string>> Rows, bool Incomplete)? Table()
    {
        if (!CanExport())
        {
            return null;
        }

        var shown = IsGroupedByPrincipal ? Groups.SelectMany(g => g.Rows) : Rows;
        return (shown.Select(r => DelegationReviewExport.Row(Localizer, r)).ToList(), IsIncomplete);
    }

    private void Drop()
    {
        _generation++;
        _all.Clear();
        _names.Clear();
        _request = null;
        _types = null;
        _objectsRead = 0;
        _unreadable = 0;
        _limitReached = false;
        _namesFailed = false;
        Rows.ReplaceAll([]);
        Groups = [];
        Notes = [];
        HasResult = false;
        IsIncomplete = false;
        ShowPrincipalChoices();
        UpdateSummary();
        OnPropertyChanged(nameof(EmptyMessage));
        OnSelectionChanged();
    }

    private void OnSelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(RemoveText));
        RemoveSelectedCommand.NotifyCanExecuteChanged();
    }

    private void UpdateLasting() => Status.SetLasting(
        SessionEndedStatus ?? (Session is null ? PageStatus.Error(NoSessionMessage, new PageStatusLog(L.Errors.NotConnected), canClose: false) : null));

    private void NotifyCommands()
    {
        OnPropertyChanged(nameof(CanEdit));
        PickRootCommand.NotifyCanExecuteChanged();
        UseDomainCommand.NotifyCanExecuteChanged();
        ReviewCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
        RemoveSelectedCommand.NotifyCanExecuteChanged();
        ExportCsvCommand.NotifyCanExecuteChanged();
    }

    protected override void OnSessionEnded()
    {
        Status.Operation?.Dispose();
        Drop();
        OnPropertyChanged(nameof(RootText));
        UpdateLasting();
        NotifyCommands();
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        foreach (var row in _all)
        {
            row.RefreshTexts(Localizer);
        }

        var access = AccessFilter;
        AccessChoices = BuildAccessChoices();
        AccessFilter = access;
        OnPropertyChanged(nameof(AccessFilter));
        ShowPrincipalChoices();
        ApplyFilter();
        UpdateResult();
        OnPropertyChanged(nameof(RootText));
        UpdateLasting();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Status.Operation?.Dispose();
            Drop();
        }

        base.Dispose(disposing);
    }

    partial void OnIsBusyChanged(bool value) => NotifyCommands();

    partial void OnIsReadingChanged(bool value)
    {
        OnPropertyChanged(nameof(EmptyMessage));
        StopCommand.NotifyCanExecuteChanged();
    }

    partial void OnFilterTextChanged(string value) => ApplyFilter();

    partial void OnAccessFilterChanged(DelegationAccessFilter value) => ApplyFilter();

    partial void OnPrincipalSidChanged(string? value) => ApplyFilter();

    partial void OnTier0OnlyChanged(bool value) => ApplyFilter();

    partial void OnIsGroupedByPrincipalChanged(bool value) => ApplyFilter();

    /// <summary>DNs compared level by level from the root: a container before what it holds, siblings by name.</summary>
    private sealed class TreeOrder(StringComparer names) : IComparer<IReadOnlyList<Rdn>>
    {
        public int Compare(IReadOnlyList<Rdn>? x, IReadOnlyList<Rdn>? y)
        {
            if (x is null || y is null)
            {
                return (x is null ? 0 : 1) - (y is null ? 0 : 1);
            }

            for (var level = 0; level < Math.Min(x.Count, y.Count); level++)
            {
                var order = names.Compare(x[level].Value, y[level].Value);
                if (order == 0)
                {
                    order = string.CompareOrdinal(x[level].Value.ToUpperInvariant(), y[level].Value.ToUpperInvariant());
                }

                if (order == 0)
                {
                    order = StringComparer.OrdinalIgnoreCase.Compare(x[level].Type, y[level].Type);
                }

                if (order != 0)
                {
                    return order;
                }
            }

            return x.Count.CompareTo(y.Count);
        }
    }

    /// <summary>
    /// Opens the global catalog of the window's DC (rule 4) when a trustee of another domain was not found, read only, and
    /// closes it at once when the read ended.
    /// </summary>
    private sealed class CatalogOpener(IDirectoryConnector? connector, IDirectorySession session)
    {
        private IDirectorySession? _catalog;

        public Func<CancellationToken, Task<IDirectoryReader?>>? Open => connector is null
            ? null
            : async cancellationToken =>
            {
                _catalog = await connector.ConnectGlobalCatalogAsync(session, cancellationToken).ConfigureAwait(false);
                return ReadOnlyDirectoryReader.Of(_catalog);
            };

        /// <summary>Without waiting: a close that hangs must not hold the window.</summary>
        public void Close()
        {
            if (_catalog is not { } opened)
            {
                return;
            }

            _catalog = null;
            Task.Run(async () =>
            {
                try
                {
                    await opened.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    // Closing a read-only session that is gone anyway.
                }
            }).Forget();
        }
    }
}
