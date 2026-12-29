using System.Collections.ObjectModel;
using System.Text;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Csv;
using AdMng.Core.Directory;
using AdMng.Core.MailAddresses;
using AdMng.Core.Model;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.MailAddresses;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Services;
using AdMng.Presentation.Session;
using AdMng.Presentation.Watchdog;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.PropertySheets;

/// <summary>A planner finding that is not attached to a single field (e.g. "protected by AdminSDHolder").</summary>
public sealed record SheetIssueViewModel(IssueSeverity Severity, string Text)
{
    public bool IsError => Severity == IssueSeverity.Error;
}

/// <summary>
/// ADUC-style property sheet of one object (modeless window). Pages depend on the object kind (see
/// <see cref="PropertyPageFactory"/>). Values are read live from the session's DC together with the operator's
/// effective permissions; Apply turns the pending changes of all pages into one <see cref="BatchRequest"/> for
/// the object, plans it (findings are shown on the fields), executes it through <see cref="IChangeCoordinator"/>
/// (audit, activity, list refresh) and reloads the object. Nothing is written outside the change pipeline.
/// </summary>
/// <remarks>
/// <para><b>One status line</b> (<see cref="Status"/>; track V, stage V2b, design note docs/dev/v-interface-renewal.md
/// 6.8): between the header and the pages the sheet says what it is doing and what happened - reading the object (with
/// Stop), saving (Apply) and how it ended, and the states that last: the session of the window ended, the object could
/// not be read (with Retry) or was deleted, a read that was stopped, values that are out of date (with Refresh).
/// <see cref="LoadError"/>, <see cref="ApplyError"/>, <see cref="IsOutdated"/> and <see cref="IsDeleted"/> are
/// unchanged for whoever reads them; the view shows the line.</para>
/// <para>The pages say their own (<see cref="PropertyPageViewModel.Status"/>): the sheet shows the page in front
/// (<see cref="PageStatusHolder.Front"/> follows <see cref="SelectedPage"/>), so a tab that could not be read says so
/// whenever it is selected, and the result of Apply is not lost when a page finishes loading.</para>
/// </remarks>
public sealed partial class PropertySheetViewModel : WindowViewModelBase, IHasPageStatus
{
    /// <summary>
    /// Attributes whose planned "old" values legitimately differ from what the sheet showed: userAccountControl
    /// options are merged bit by bit into the current value, pwdLastSet / lockoutTime have write-only semantics.
    /// </summary>
    private static readonly HashSet<string> MergedAttributes = new(StringComparer.OrdinalIgnoreCase)
    {
        Attr.UserAccountControl, Attr.PwdLastSet, Attr.LockoutTime,
    };

    private readonly IChangePlanner _planner;
    private readonly SerialCancellation _loads = new();

    // The address checks of Apply, made at the first one (the connector is set after the constructor).
    private AddressChecks? _addressChecks;
    private FieldContext? _context;
    private bool _applying;

    // The running Apply: a read that is its last step belongs to that operation and starts none of its own.
    private OperationScope? _saving;

    // The last read was stopped by the operator: the window may not show everything until the object is read again.
    private bool _loadStopped;

    // The result code that belongs to LoadError.
    private ResultCode _loadErrorCode;

    // Where and when the values on screen were read (the summary of the window).
    private string? _readFrom;
    private DateTimeOffset? _readAt;

    /// <summary>The object as the pages show it (values the operator based the edits on), and the attributes read.</summary>
    private DirectoryObject? _loaded;
    private HashSet<string> _loadedAttributes = new(StringComparer.OrdinalIgnoreCase);

    private readonly WatchdogObjectHistoryLauncher? _historyLauncher;

    public PropertySheetViewModel(DialogServices services, IChangePlanner planner, string distinguishedName)
        : base(services)
    {
        _planner = planner ?? throw new ArgumentNullException(nameof(planner));
        ArgumentException.ThrowIfNullOrWhiteSpace(distinguishedName);
        DistinguishedName = distinguishedName;
        Name = Core.Ldap.DistinguishedName.TryParse(distinguishedName, out var dn) && !dn.IsRoot ? dn.Name : distinguishedName;
        Status = new PageStatusHolder(Localizer, services.Dispatcher, services.Lists.StatusLog);
        Services.Changes.Changed += OnDirectoryChanged;
    }

    /// <summary>
    /// What the one status line of the sheet shows (<see cref="PageStatusHolder.Current"/>): the window's own status or
    /// the one of the selected page. <see cref="PageStatusHolder.IsWorking"/> and the operation are the window's own.
    /// </summary>
    public PageStatusHolder Status { get; }

    /// <summary>Raised after changes of this object were applied (the host may refresh other views).</summary>
    public event EventHandler<string>? ObjectChanged;

    /// <summary>"Historia zmian (Watchdog)" of the shown object (set by the factory when the app has a watchdog client).</summary>
    public WatchdogObjectHistoryLauncher? HistoryLauncher
    {
        get => _historyLauncher;
        init
        {
            _historyLauncher = value;
            if (value is not null)
            {
                value.AvailabilityChanged += OnHistoryAvailabilityChanged;
            }
        }
    }

    /// <summary>Writes the CSV export of the Security tab (set by the factory to the application's codec).</summary>
    public ICsvCodec Csv { get; init; } = new CsvCodec();

    /// <summary>
    /// Opens the global catalog of the sheet's DC, for the trustees of other domains on the Security tab and for the
    /// forest-wide check of mail addresses, aliases and target addresses (set by the factory).
    /// </summary>
    public IDirectoryConnector? Connector { get; init; }

    /// <summary>The address checks of the sheet's Apply.</summary>
    internal AddressChecks AddressChecks => _addressChecks ??= new AddressChecks(Connector, Services.Time);

    /// <summary>Reads of all domain controllers for the account state on the Account tab (set by the factory).</summary>
    public AccountReview.DomainControllerReader? DomainControllers { get; init; }

    /// <summary>U1 hook for "Wyślij wiadomość…" (set by the factory when U1 registers a launcher).</summary>
    public AccountReview.IUserMessageLauncher? MessageLauncher { get; init; }

    /// <summary>"Porównaj z obiektem w innym połączeniu…" (set by the factory when the app registers the comparison window).</summary>
    public Comparison.IObjectComparisonLauncher? ComparisonLauncher { get; init; }

    /// <summary>"Skąd blokada konta…" and "Dziennik zdarzeń tego komputera" (track E; set by the factory when the window has the event log documents).</summary>
    public EventLogs.EventLogLauncher? EventLogLauncher { get; init; }

    /// <summary>The sheet offers "Porównaj z obiektem w innym połączeniu…" (a user, group, computer or contact).</summary>
    public bool IsComparisonAvailable => ComparisonLauncher is not null && Comparison.ObjectMatcher.CanCompare(Kind);

    /// <summary>Opens the comparison window for the shown object (read-only; another connection is chosen there).</summary>
    [RelayCommand(CanExecute = nameof(CanCompareWithConnection))]
    private Task CompareWithConnectionAsync() =>
        ComparisonLauncher is null ? Task.CompletedTask : ComparisonLauncher.CompareAsync(DistinguishedName);

    private bool CanCompareWithConnection() => IsComparisonAvailable && !IsSessionEnded && !IsDeleted;

    /// <summary>A watchdog service is configured: the sheet offers "Historia zmian (Watchdog)".</summary>
    public bool IsWatchdogHistoryAvailable => HistoryLauncher?.IsAvailable == true;

    /// <summary>objectGUID of the shown object (after the load).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ShowWatchdogHistoryCommand))]
    public partial Guid? ObjectGuid { get; private set; }

    /// <summary>The Watchdog tab shows the events of this object.</summary>
    [RelayCommand(CanExecute = nameof(CanShowWatchdogHistory))]
    private void ShowWatchdogHistory()
    {
        if (ObjectGuid is { } guid)
        {
            HistoryLauncher?.Show(guid, Name);
        }
    }

    private bool CanShowWatchdogHistory() => HistoryLauncher?.CanShow(ObjectGuid) == true;

    /// <summary>The service address was set or removed while the sheet is open.</summary>
    private void OnHistoryAvailabilityChanged(object? sender, EventArgs e) => _ = Services.Dispatcher.RunAsync(() =>
    {
        if (!IsDisposed)
        {
            OnPropertyChanged(nameof(IsWatchdogHistoryAvailable));
            ShowWatchdogHistoryCommand.NotifyCanExecuteChanged();
        }
    });

    /// <summary>DN of the object (follows renames/moves made elsewhere in the application).</summary>
    public string DistinguishedName { get; private set; }

    /// <summary>
    /// True when this sheet shows the object at <paramref name="distinguishedName"/>, compared with the sheet's current
    /// DN (which follows renames and moves); escaping and case are ignored. A sheet whose object was deleted shows no
    /// object any more (a new object at that DN gets its own sheet). Used to keep one sheet per object.
    /// </summary>
    public bool Shows(string distinguishedName) =>
        !IsDeleted && Core.Ldap.DistinguishedName.AreEqual(DistinguishedName, distinguishedName);

    /// <summary>"Jan Kowalski Properties" / "Właściwości: Jan Kowalski".</summary>
    public override string WindowTitle => Localizer.Format(L.PropertySheet.WindowTitle, Name);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WindowTitle))]
    public partial string Name { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsComparisonAvailable))]
    [NotifyCanExecuteChangedFor(nameof(CompareWithConnectionCommand))]
    public partial ObjectKind Kind { get; private set; }

    [ObservableProperty]
    public partial ObjectIcon Icon { get; private set; } = ObjectIcon.Unknown;

    /// <summary>Localized type ("User", "Security Group - Global").</summary>
    [ObservableProperty]
    public partial string TypeText { get; private set; } = string.Empty;

    /// <summary>Folder of the object ("contoso.test/Firma/IT").</summary>
    [ObservableProperty]
    public partial string Path { get; private set; } = string.Empty;

    /// <summary>Tabs in ADUC order.</summary>
    public ObservableCollection<PropertyPageViewModel> Pages { get; } = [];

    /// <summary>The visible tab (two-way); selecting a lazy tab (Attribute Editor) loads it.</summary>
    [ObservableProperty]
    public partial PropertyPageViewModel? SelectedPage { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(OkCommand), nameof(RefreshCommand))]
    public partial bool IsLoading { get; private set; }

    /// <summary>Localized load error (object deleted, access denied, DC unreachable).</summary>
    [ObservableProperty]
    public partial string? LoadError { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(OkCommand), nameof(CancelCommand), nameof(RefreshCommand))]
    public partial bool IsApplying { get; private set; }

    /// <summary>Localized summary why Apply failed or was blocked (details on the fields and in <see cref="Issues"/>).</summary>
    [ObservableProperty]
    public partial string? ApplyError { get; private set; }

    /// <summary>Planner findings that are not shown on a field.</summary>
    public ObservableCollection<SheetIssueViewModel> Issues { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    public partial bool HasChanges { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    public partial bool HasErrors { get; private set; }

    /// <summary>The object was changed elsewhere in this application while this sheet had pending changes.</summary>
    [ObservableProperty]
    public partial bool IsOutdated { get; private set; }

    /// <summary>The object no longer exists.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(CompareWithConnectionCommand))]
    public partial bool IsDeleted { get; private set; }

    public override Task InitializeAsync() => LoadAsync();

    /// <summary>Reads the object and fills all pages (discarding pending changes). Never throws.</summary>
    public Task LoadAsync() => LoadCoreAsync(keepMessages: false);

    /// <remarks>
    /// The window stays open while changes are being applied: the save is a write that cannot be stopped, so the close
    /// question says that the window is still working (<see cref="Feedback.RunningWork"/>) before this is asked.
    /// </remarks>
    protected override async Task<bool> CanCloseCoreAsync() =>
        !HasChanges || await Services.Dialogs.ConfirmAsync(WindowTitle, Localizer[L.PropertySheet.DiscardChanges], destructive: true).ConfigureAwait(true);

    /// <summary>Applies the pending changes. Returns true when everything was written (or there was nothing to write).</summary>
    public async Task<bool> ApplyChangesAsync()
    {
        if (!HasChanges)
        {
            return true;
        }

        ApplyError = null;
        Issues.Clear();
        if (HasErrors)
        {
            ApplyError = Localizer[L.PropertySheet.FixErrors];
            Status.Show(NotSaved(L.PropertySheet.FixErrors, ApplyError));
            return false;
        }

        // Only in the session the sheet was opened (and read) in - never as the identity of a newer session.
        var session = Session;
        if (session is null)
        {
            ApplyError = NoSessionMessage;
            Status.Show(SaveFailed(ApplyError, ResultCode.None, next: false));
            return false;
        }

        // Attribute Editor changes come last so that they win over the same attribute edited on another tab.
        var operations = Pages.Where(p => p is not AttributeEditorPageViewModel)
            .Concat(Pages.OfType<AttributeEditorPageViewModel>())
            .SelectMany(p => p.GetOperations())
            .ToList();
        if (operations.Count == 0)
        {
            await LoadCoreAsync(keepMessages: false).ConfigureAwait(true);
            return true;
        }

        foreach (var page in Pages)
        {
            page.ClearIssues();
        }

        // What the planner cannot see of the whole request (a box of one tab against a box of another).
        var refused = Pages.OfType<FieldsPageViewModel>()
            .SelectMany(p => p.Fields)
            .Select(f => f.CheckRequest(operations))
            .OfType<ValidationIssue>()
            .ToList();
        if (refused.Count > 0)
        {
            foreach (var issue in refused)
            {
                Issues.Add(new SheetIssueViewModel(issue.Severity, Errors.TranslateIssue(issue, session.Schema)));
            }

            ApplyError = Localizer[L.PropertySheet.ApplyBlocked];
            Status.Show(NotSaved(L.PropertySheet.ApplyBlocked, ApplyError));
            return false;
        }

        // Saving is the operation of the window: the status line says so from here on and says how it ended. It
        // cannot be stopped from the line - the execution is an activity of the connection, as before.
        IsApplying = true;
        using var saving = Status.Begin(
            Localizer.Format(L.PropertySheetStatus.Saving, Name), new PageStatusLog(L.PropertySheetStatus.Saving), canCancel: false,
            writes: OperationWrites.Changes);
        _saving = saving;
        try
        {
            var title = Localizer.Format(L.PropertySheet.ApplyTitle, Name);
            var request = new BatchRequest([DistinguishedName], operations) { Title = title };
            var options = await AddressChecks.ApplyAsync(
                new PlanningOptions { MaxDegreeOfParallelism = 1 }, session, MailAddressRules.NeedsChecks(operations), CancellationToken.None)
                .ConfigureAwait(true);

            // The wait for the global catalog is long enough for the session to end: never plan in another one (rule 4).
            if (!ReferenceEquals(Session, session))
            {
                throw new SessionEndedException();
            }

            var plan = await Task.Run(() => _planner.PlanAsync(session, request, options, null, CancellationToken.None))
                .ConfigureAwait(true);
            // The object of the sheet is one object of the plan; protecting it adds one for its parent container.
            var objectPlan = plan.Objects.FirstOrDefault(o => Core.Ldap.DistinguishedName.AreEqual(o.DistinguishedName, DistinguishedName))
                ?? plan.Objects[^1];
            ShowIssues(plan, objectPlan, session);
            if (plan.Objects.Any(o => o.HasErrors))
            {
                ApplyError = Localizer[L.PropertySheet.ApplyBlocked];
                saving.Complete(NotSaved(L.PropertySheet.ApplyBlocked, ApplyError));
                return false;
            }

            if (plan.Objects.All(o => o.IsNoOp))
            {
                await LoadCoreAsync(keepMessages: true).ConfigureAwait(true);
                saving.CompleteDone(Localizer.Format(L.PropertySheetStatus.NothingToSave, Name), new PageStatusLog(L.PropertySheetStatus.NothingToSave));
                return true;
            }

            // The planner diffs against fresh values, so a value changed on the DC after this window was opened
            // (by another administrator or tool) would be overwritten silently - ask first.
            var changedOnServer = ChangedOnServer(objectPlan);
            if (changedOnServer.Count > 0)
            {
                IsOutdated = true;
                var names = string.Join(", ", changedOnServer.Select(a => Localizer.AttributeName(a, session.Schema)));
                if (!await Services.Dialogs.ConfirmAsync(WindowTitle, Localizer.Format(L.PropertySheet.ChangedOnServer, names), destructive: true)
                        .ConfigureAwait(true))
                {
                    // Nothing was written. The operation ends without a message: the window says that its values are
                    // out of date - its state that lasts - with Refresh.
                    ApplyError = Localizer[L.PropertySheet.Outdated];
                    return false;
                }
            }

            BatchResult result;
            _applying = true;
            try
            {
                result = await Services.Coordinator.ExecutePlanAsync(plan, title, session).ConfigureAwait(true);
            }
            finally
            {
                _applying = false;
            }

            var objectResult = result.Objects.FirstOrDefault(r => ReferenceEquals(r.Plan, objectPlan)) ?? result.Objects[^1];

            // What did not do what it should: every object ran, or had nothing to do.
            var unfinished = result.Objects
                .Where(r => r.Status != ObjectResultStatus.Succeeded && !(r.Status == ObjectResultStatus.Skipped && r.Plan.IsNoOp))
                .ToList();
            if (unfinished.Count == 0)
            {
                DistinguishedName = objectResult.FinalDn;
                await LoadCoreAsync(keepMessages: true).ConfigureAwait(true);
                ObjectChanged?.Invoke(this, DistinguishedName);

                // What happened, where, and where the report is.
                saving.CompleteDone(
                    Localizer.Format(L.PropertySheetStatus.Saved, Name, ConfirmationDomain), new PageStatusLog(L.PropertySheetStatus.Saved));
                return true;
            }

            // Keep the operator's values so the failed part can be corrected and applied again (succeeded steps
            // become no-ops then, because the next plan compares with fresh values).
            if (unfinished.All(r => r.Status == ObjectResultStatus.Cancelled))
            {
                ApplyError = Localizer[L.Errors.Cancelled];
                saving.CompleteAttention(
                    Localizer.Format(L.PropertySheetStatus.SaveStopped, Name), new PageStatusLog(L.PropertySheetStatus.SaveStopped));
            }
            else
            {
                ApplyError = DescribeFailure(unfinished, objectPlan);
                saving.Complete(SaveFailed(unfinished, objectPlan));
            }

            // Something was written all the same: part of the object, or (with several) a whole one.
            if (result.Objects.Any(r => r.Status == ObjectResultStatus.PartiallySucceeded
                || (result.Objects.Count > 1 && r.Status == ObjectResultStatus.Succeeded)))
            {
                ObjectChanged?.Invoke(this, objectResult.FinalDn);
            }

            return false;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ApplyError = Errors.Translate(ex);
            saving.Complete(SaveFailed(ApplyError, ResultCode.Of(ex)));
            return false;
        }
        finally
        {
            _saving = null;
            IsApplying = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanApply))]
    private Task ApplyAsync() => ApplyChangesAsync();

    private bool CanApply() => HasChanges && !HasErrors && !IsApplying && !IsLoading && !IsDeleted && !IsSessionEnded;

    [RelayCommand(CanExecute = nameof(CanOk))]
    private async Task OkAsync()
    {
        if (!HasChanges || await ApplyChangesAsync().ConfigureAwait(true))
        {
            RequestClose(true);
        }
    }

    private bool CanOk() => !IsApplying && !IsLoading;

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private async Task CancelAsync()
    {
        if (await CanCloseAsync().ConfigureAwait(true))
        {
            RequestClose(false);
        }
    }

    private bool CanCancel() => !IsApplying;

    /// <summary>Re-reads the object (asks before discarding pending changes).</summary>
    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private async Task RefreshAsync()
    {
        if (HasChanges && !await Services.Dialogs.ConfirmAsync(WindowTitle, Localizer[L.PropertySheet.DiscardChanges], destructive: true).ConfigureAwait(true))
        {
            return;
        }

        await LoadAsync().ConfigureAwait(true);
    }

    private bool CanRefresh() => !IsApplying && !IsLoading && !IsSessionEnded;

    partial void OnSelectedPageChanged(PropertyPageViewModel? value)
    {
        // The selected page is the page in front of the window's status line - first, so that a page that starts to
        // read when it is shown says so at once.
        Status.Front = value?.Status;
        value?.ActivateAsync().Forget();
    }

    partial void OnLoadErrorChanged(string? value) => UpdateLasting();

    partial void OnIsOutdatedChanged(bool value) => UpdateLasting();

    partial void OnIsDeletedChanged(bool value)
    {
        if (value)
        {
            DropSecrets();
        }

        UpdateLasting();
    }

    /// <remarks>The pending changes stay visible, but they can no longer be applied (reopen the sheet).</remarks>
    protected override void OnSessionEnded()
    {
        // A running read ends without a message; the line says for good that the session of this window ended.
        _loads.Cancel();
        AddressChecks.Dispose();
        if (_saving is null)
        {
            Status.Operation?.Dispose();
        }

        foreach (var page in Pages)
        {
            page.EndSession();
        }

        IsLoading = false;
        LoadError = SessionEndedMessage;
        UpdateLasting();
        ApplyCommand.NotifyCanExecuteChanged();
        RefreshCommand.NotifyCanExecuteChanged();
        CompareWithConnectionCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The window's own sentences in the new language (the pages say theirs again with their next read).</summary>
    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        UpdateSummary();
        UpdateLasting();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _loads.Cancel();
            _addressChecks?.Dispose();
            Status.Operation?.Dispose();
            Status.Front = null;
            Services.Changes.Changed -= OnDirectoryChanged;
            if (_historyLauncher is not null)
            {
                _historyLauncher.AvailabilityChanged -= OnHistoryAvailabilityChanged;
            }

            foreach (var page in Pages)
            {
                page.StateChanged -= OnPageStateChanged;
                page.EndOperations();
            }
        }
    }

    private async Task LoadCoreAsync(bool keepMessages)
    {
        // "The latest read wins" (a newer one cancels this token) - and the operator can stop the read in the status line.
        var latest = _loads.Next();
        DropSecrets();
        var session = Session;
        if (session is null)
        {
            _loadErrorCode = ResultCode.None;
            LoadError = NoSessionMessage;
            return;
        }

        // The read is the operation of the window: the status line says "working" from here on, and however this
        // method is left the window does not stay in it. As the last step of Apply it belongs to that operation.
        using var reading = _saving is null
            ? Status.Begin(Localizer.Format(L.PropertySheetStatus.Reading, Name), new PageStatusLog(L.PropertySheetStatus.Reading))
            : null;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(latest, reading?.Token ?? CancellationToken.None);
        var token = cancellation.Token;
        IsLoading = true;
        _loadStopped = false;
        _loadErrorCode = ResultCode.None;
        LoadError = null;
        var shown = false;   // The pages show what this read returned.
        if (!keepMessages)
        {
            ApplyError = null;
            Issues.Clear();
        }

        try
        {
            if (_context is null || !ReferenceEquals(_context.Session, session))
            {
                _context = new FieldContext(Services, session)
                {
                    DomainControllers = DomainControllers,
                    Messages = MessageLauncher,
                    EventLogs = EventLogLauncher,
                    Reload = RefreshCommand,
                    Csv = Csv,
                    Connector = Connector,
                };
                ReplacePages([]);
            }

            var context = _context;
            var dn = DistinguishedName;
            var attributes = AttributesToRead(Pages);
            var obj = await Task.Run(() => session.GetAsync(dn, attributes, token), token).ConfigureAwait(true);
            if (obj is not null && (Pages.Count == 0 || obj.Kind != Kind))
            {
                // First load (or the object changed its class): build the pages, then read what they need.
                var pages = PropertyPageFactory.Create(context, obj);
                var needed = AttributesToRead(pages);
                if (needed.Except(attributes, StringComparer.OrdinalIgnoreCase).Any())
                {
                    obj = await Task.Run(() => session.GetAsync(dn, needed, token), token).ConfigureAwait(true);
                    attributes = needed;
                }

                ReplacePages(pages);
            }

            if (obj is null)
            {
                IsDeleted = true;
                LoadError = Localizer[L.PropertySheet.NotFound];
                return;
            }

            context.Permissions = await ReadPermissionsAsync(session, obj.DistinguishedName, token).ConfigureAwait(true);
            context.Mandatory = new HashSet<string>(
                session.Schema.GetMandatoryAttributes(obj.GetStrings(Attr.ObjectClass)), StringComparer.OrdinalIgnoreCase);
            token.ThrowIfCancellationRequested();

            _loaded = obj;
            ObjectGuid = obj.ObjectGuid;
            _loadedAttributes = new HashSet<string>(attributes, StringComparer.OrdinalIgnoreCase);
            DistinguishedName = obj.DistinguishedName;
            Name = obj.Name;
            Kind = obj.Kind;
            Icon = ObjectIcons.For(obj);
            TypeText = Localizer.TypeName(obj);
            Path = Core.Ldap.DistinguishedName.TryParse(obj.DistinguishedName, out var parsed) && parsed.Parent is { IsRoot: false } parent
                ? AddressResolver.ToDisplayPath(parent.ToString())
                : string.Empty;
            IsDeleted = false;
            IsOutdated = false;
            foreach (var page in Pages)
            {
                page.Load(obj);
            }

            shown = true;
            SelectedPage ??= Pages.FirstOrDefault();
            foreach (var page in Pages)
            {
                await page.LoadDetailsAsync(obj, token).ConfigureAwait(true);
            }

            // A page that reads by itself ends its own read when this one is stopped and says so itself: the read of
            // the window was stopped all the same.
            token.ThrowIfCancellationRequested();
            _readFrom = session.Info.Server;
            _readAt = Services.Time.GetLocalNow();
            UpdateSummary();
            UpdateState();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Superseded by a newer load or the window closed - or stopped by the operator: then the window says, for
            // as long as it shows this read, that it may not show everything.
            if (_loads.IsCurrent(latest) && reading is { IsCancelling: true })
            {
                _loadStopped = true;
            }
        }
        catch (DirectoryException ex)
        {
            _loadErrorCode = ResultCode.Of(ex);
            LoadError = Errors.Translate(ex);
        }
        finally
        {
            if (_loads.IsCurrent(latest))
            {
                IsLoading = false;

                // A secret asked for while the object was read does not survive a read that failed or was stopped.
                if (!shown)
                {
                    DropSecrets();
                }
            }

            // The name may be another one now, and a stopped read is a state of the window.
            UpdateLasting();
        }
    }

    /// <summary>"Read from dc01.contoso.test · as of 12:03:05": the summary of the window, once the object was read.</summary>
    private void UpdateSummary() => Status.SetIdle(_readFrom is { Length: > 0 } server && _readAt is { } at
        ? Localizer.Format(L.PropertySheetStatus.Summary, server, at.ToString("T", Localizer.Culture))
        : null);

    /// <summary>
    /// The state of the window that lasts - the most important of its conditions - or none. The status line says it
    /// whenever nothing else is said and says it again when a result was closed.
    /// </summary>
    private void UpdateLasting() => Status.SetLasting(LastingState());

    private PageStatus? LastingState()
    {
        // The session of the window ended: nothing here can be read or written any more.
        if (SessionEndedStatus is { } ended)
        {
            return ended;
        }

        // The object could not be read (or no longer exists): the pages are empty or show the previous read.
        if (LoadError is { } reason)
        {
            var next = Localizer[IsDeleted ? L.PropertySheetStatus.GoneNext : L.Feedback.RetryNext];
            return PageStatus.Error(
                PageStatusText.Failure(Localizer.Format(L.PropertySheetStatus.ReadFailed, Name), reason, next, _loadErrorCode),
                new PageStatusLog(L.PropertySheetStatus.ReadFailed).WithCode(_loadErrorCode),
                new PageStatusAction(Localizer[L.Common.Retry], RefreshCommand),
                canClose: false);
        }

        // Deleted elsewhere in the application while the sheet was open.
        if (IsDeleted)
        {
            return PageStatus.Error(
                Localizer.Format(L.PropertySheetStatus.Deleted, Name), new PageStatusLog(L.PropertySheetStatus.Deleted), canClose: false);
        }

        if (_loadStopped)
        {
            return PageStatus.Attention(
                Localizer.Format(L.PropertySheetStatus.Stopped, Name),
                new PageStatusLog(L.PropertySheetStatus.Stopped),
                new PageStatusAction(Localizer[L.PropertySheet.Refresh], RefreshCommand),
                canClose: false);
        }

        // Changed elsewhere while this sheet has pending changes.
        return IsOutdated
            ? PageStatus.Attention(
                Localizer[L.PropertySheet.Outdated],
                new PageStatusLog(L.PropertySheet.Outdated),
                new PageStatusAction(Localizer[L.PropertySheet.Refresh], RefreshCommand),
                canClose: false)
            : null;
    }

    /// <summary>"Nothing was saved: why." - what Apply skipped and what to do (an attention, not an error).</summary>
    private PageStatus NotSaved(string key, string reason) =>
        PageStatus.Attention(PageStatusText.Failure(Localizer[L.PropertySheetStatus.NotSaved], reason), new PageStatusLog(key));

    /// <summary>"Could not save the changes to “Jan Kowalski”: why. Correct the values and press Apply again. (code)".</summary>
    private PageStatus SaveFailed(string reason, ResultCode code, bool next = true) => PageStatus.Error(
        PageStatusText.Failure(
            Localizer.Format(L.PropertySheetStatus.SaveFailed, Name), reason, next ? Localizer[L.PropertySheetStatus.SaveFailedNext] : null, code),
        new PageStatusLog(L.PropertySheetStatus.SaveFailed).WithCode(code));

    /// <summary>The steps that failed, each reason once; the code is their error kind when they share one.</summary>
    private PageStatus SaveFailed(IReadOnlyList<ObjectResult> results, ObjectPlan own)
    {
        var failed = results.SelectMany(r => r.Changes.Where(c => !c.Succeeded).Select(c => (r.Plan, Change: c))).ToList();
        var reasons = failed
            .Select(f => Finding(f.Plan, own, Errors.TranslateFailure(f.Change.ErrorKind, f.Change.ErrorMessage)))
            .Distinct(StringComparer.Ordinal);
        var kinds = failed.Select(f => f.Change.ErrorKind).Distinct().ToList();
        var code = kinds is [{ } kind] && kind != DirectoryErrorKind.Unknown ? ResultCode.Kind(kind) : ResultCode.None;
        return SaveFailed(string.Join(" ", reasons), code);
    }

    /// <summary>A finding of another object of the plan (the parent container) names it.</summary>
    private string Finding(ObjectPlan plan, ObjectPlan own, string text) =>
        ReferenceEquals(plan, own) ? text : Localizer.Format(L.PermissionOptions.ObjectFinding, plan.DisplayName, text);

    private static string[] AttributesToRead(IEnumerable<PropertyPageViewModel> pages) =>
        [.. PropertyPageFactory.BaseAttributes.Concat(pages.SelectMany(p => p.ReadAttributes)).Distinct(StringComparer.OrdinalIgnoreCase)];

    private static async Task<EffectivePermissions> ReadPermissionsAsync(IDirectorySession session, string dn, CancellationToken cancellationToken)
    {
        try
        {
            return await Task.Run(() => session.GetEffectivePermissionsAsync(dn, cancellationToken), cancellationToken).ConfigureAwait(true);
        }
        catch (DirectoryException)
        {
            // Unknown permissions: fields stay editable and the DC decides on Apply.
            return EffectivePermissions.Unknown;
        }
    }

    private void ReplacePages(IReadOnlyList<PropertyPageViewModel> pages)
    {
        var selectedKey = SelectedPage?.Key;
        foreach (var page in Pages)
        {
            page.DropSecrets();
            page.StateChanged -= OnPageStateChanged;
        }

        Pages.Clear();
        foreach (var page in pages)
        {
            page.StateChanged += OnPageStateChanged;
            Pages.Add(page);
        }

        SelectedPage = Pages.FirstOrDefault(p => p.Key == selectedKey) ?? Pages.FirstOrDefault();
    }

    private void OnPageStateChanged(object? sender, EventArgs e) => UpdateState();

    private void DropSecrets()
    {
        foreach (var page in Pages)
        {
            page.DropSecrets();
        }
    }

    private void UpdateState()
    {
        HasChanges = Pages.Any(p => p.HasChanges);
        HasErrors = Pages.Any(p => p.HasErrors);
    }

    private void ShowIssues(ChangePlan plan, ObjectPlan objectPlan, IDirectorySession session)
    {
        // Information is left out, except that a check of addresses or aliases reached this domain only.
        var issues = plan.Objects
            .SelectMany(o => o.Issues.Concat(o.Changes.SelectMany(c => c.Issues)).Select(i => (Plan: o, Issue: i)))
            .Where(i => i.Issue.Severity != IssueSeverity.Info || i.Issue.Code == MailIssueCodes.CheckedInDomainOnly)
            .Distinct();
        foreach (var (of, issue) in issues)
        {
            // Errors are shown on the fields (they block Apply); warnings do not block and must survive the reload
            // after a successful Apply, so they are listed on the sheet - as are those of another object of the plan.
            var text = Errors.TranslateIssue(issue, session.Schema);
            var shown = false;
            if (issue.Severity == IssueSeverity.Error && ReferenceEquals(of, objectPlan))
            {
                foreach (var page in Pages)
                {
                    shown |= page.ShowIssue(issue, text);
                }
            }

            if (!shown)
            {
                Issues.Add(new SheetIssueViewModel(issue.Severity, Finding(of, objectPlan, text)));
            }
        }

        // Membership steps report the group in TargetDn; name it so the operator knows which group failed.
        foreach (var step in objectPlan.Changes.Where(c => c.Action is ChangeAction.AddMember or ChangeAction.RemoveMember && c.HasErrors))
        {
            var group = Core.Ldap.DistinguishedName.TryParse(step.TargetDn, out var groupDn) && !groupDn.IsRoot ? groupDn.Name : step.TargetDn;
            Issues.Add(new SheetIssueViewModel(IssueSeverity.Error, Localizer.Format(L.PropertySheet.MembershipFailed, group)));
        }
    }

    /// <summary>
    /// Attributes the plan replaces whose current value on the DC differs from the value the operator saw (the
    /// sheet's read, or the Attribute Editor's read for values staged there).
    /// </summary>
    private List<string> ChangedOnServer(ObjectPlan plan)
    {
        var editor = Pages.OfType<AttributeEditorPageViewModel>().FirstOrDefault();
        var changed = new List<string>();
        foreach (var change in plan.Changes.Where(c => c.Action == ChangeAction.Modify).SelectMany(c => c.Attributes))
        {
            if (change.Kind is not (AttributeChangeKind.Replace or AttributeChangeKind.Clear)
                || MergedAttributes.Contains(change.Attribute)
                || changed.Contains(change.Attribute, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            var shown = editor?.StagedBaseline(change.Attribute) ?? LoadedValues(change.Attribute);
            if (shown is not null && !SameValues(shown, change.OldValues))
            {
                changed.Add(change.Attribute);
            }
        }

        return changed;
    }

    /// <summary>Values of the sheet's read, or null when the attribute was not read (or only partially - ranged).</summary>
    private IReadOnlyList<string>? LoadedValues(string attribute)
    {
        if (_loaded is null || !_loadedAttributes.Contains(attribute))
        {
            return null;
        }

        if (!_loaded.TryGet(attribute, out var values))
        {
            return [];
        }

        // The plan's old values are pipeline values (hex for logonHours), so the read is compared in the same form.
        return values.Name.Contains(";range=", StringComparison.OrdinalIgnoreCase) ? null : PipelineValues.Read(_loaded, attribute);
    }

    private static bool SameValues(IReadOnlyList<string> a, IReadOnlyList<string> b) =>
        a.Count == b.Count && a.Order(StringComparer.Ordinal).SequenceEqual(b.Order(StringComparer.Ordinal), StringComparer.Ordinal);

    private string DescribeFailure(IReadOnlyList<ObjectResult> results, ObjectPlan own)
    {
        var sb = new StringBuilder(Localizer[L.PropertySheet.ApplyFailed]);
        foreach (var result in results)
        {
            foreach (var failed in result.Changes.Where(c => !c.Succeeded))
            {
                sb.AppendLine();
                sb.Append("• ").Append(Finding(result.Plan, own, Errors.TranslateFailure(failed.ErrorKind, failed.ErrorMessage)));
            }
        }

        return sb.ToString();
    }

    private void OnDirectoryChanged(object? sender, DirectoryChangesEventArgs e)
    {
        if (_applying)
        {
            // Our own Apply; the sheet reloads by itself.
            return;
        }

        var dn = DistinguishedName;
        var relevant = e.Changes.Where(c => IsOwnChange(c, dn) || IsContainerChange(c, dn)).ToList();
        if (relevant.Count == 0)
        {
            return;
        }

        _ = Services.Dispatcher.RunAsync(() =>
        {
            if (IsDisposed)
            {
                return;
            }

            var affected = false;
            foreach (var change in relevant)
            {
                // Evaluated against the current DN: an earlier change of the batch may have moved the object already.
                var ownObject = IsOwnChange(change, DistinguishedName);
                if (!ownObject && !IsContainerChange(change, DistinguishedName))
                {
                    continue;
                }

                affected = true;
                switch (change.Kind)
                {
                    case DirectoryChangeKind.Deleted:
                        // The object itself, or a container deleted with its subtree.
                        IsDeleted = true;
                        return;
                    case DirectoryChangeKind.Moved when change.NewDistinguishedName is { } newDn:
                        // A parent OU renamed or moved takes the object along.
                        DistinguishedName = ownObject ? newDn : Rebase(DistinguishedName, change.DistinguishedName, newDn);
                        break;
                }
            }

            if (!affected)
            {
                return;
            }

            if (HasChanges)
            {
                IsOutdated = true;
            }
            else
            {
                LoadAsync().Forget();
            }
        });
    }

    private static bool IsOwnChange(DirectoryChange change, string distinguishedName) =>
        Core.Ldap.DistinguishedName.AreEqual(change.DistinguishedName, distinguishedName);

    /// <summary>A container of the object was moved/renamed or deleted (with its subtree).</summary>
    private static bool IsContainerChange(DirectoryChange change, string distinguishedName) =>
        change.Kind is DirectoryChangeKind.Moved or DirectoryChangeKind.Deleted
        && Core.Ldap.DistinguishedName.TryParse(distinguishedName, out var dn)
        && Core.Ldap.DistinguishedName.TryParse(change.DistinguishedName, out var container)
        && dn.IsDescendantOf(container);

    /// <summary>Replaces the <paramref name="oldContainer"/> suffix of <paramref name="distinguishedName"/> with <paramref name="newContainer"/>.</summary>
    private static string Rebase(string distinguishedName, string oldContainer, string newContainer)
    {
        if (!Core.Ldap.DistinguishedName.TryParse(distinguishedName, out var dn)
            || !Core.Ldap.DistinguishedName.TryParse(oldContainer, out var oldParent)
            || !Core.Ldap.DistinguishedName.TryParse(newContainer, out var rebased)
            || !dn.IsDescendantOf(oldParent))
        {
            return distinguishedName;
        }

        for (var i = dn.Rdns.Count - oldParent.Rdns.Count - 1; i >= 0; i--)
        {
            rebased = rebased.Child(dn.Rdns[i].Type, dn.Rdns[i].Value);
        }

        return rebased.ToString();
    }
}
