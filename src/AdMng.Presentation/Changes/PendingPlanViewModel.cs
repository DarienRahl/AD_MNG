using System.Collections.Frozen;
using System.Globalization;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Pending;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.MailAddresses;
using AdMng.Core.Model;
using AdMng.Core.PowerShell;
using AdMng.Core.Templates;
using AdMng.Presentation.Connections;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.MailAddresses;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Changes;

/// <summary>
/// The pending change plan of one PowerShell window (track R, stage R2; docs/dev/r2-powershell-writes.md 3 and 6): the set the
/// window's commands fill, planning some of it for them (<see cref="IPowerShellPlanHost"/>), the count, the objects and the
/// warnings for the panel of the window (<see cref="Items"/>, <see cref="Warnings"/>: from the set and from what the last
/// planning of each object's operations said - the panel itself reads nothing), and Preview, which plans the whole set with
/// fresh values and shows it in the change plan preview. A large set takes a
/// while: the panel shows how far it is and can stop it (<see cref="PlanningText"/>, <see cref="CancelPreviewCommand"/>).
/// Nothing is written before the operator presses Execute there; the execution is the preview's (CLAUDE.md rule 5).
/// </summary>
/// <remarks>
/// <para>Pinned to the session of its window: after that session ended, nothing is planned and Preview is disabled (rule 4),
/// and the typed passwords of the set are discarded. Memory only: the set lives as long as the window and is never saved
/// (rule 1).</para>
/// <para>Threads: <see cref="Changes"/>, <see cref="PlanAsync"/>, <see cref="Describe"/> and <see cref="RequestPreview"/> are
/// called on the pipeline thread of the window's PowerShell and never wait for the UI thread; everything else is UI-thread. A
/// change of the set reaches the properties through <see cref="IUiDispatcher"/>.</para>
/// <para>A plan that writes an alias, a target address or a mail address has the address checks of the other editors
/// (docs/dev/p3-exchange-attributes.md 4). The preview searches the forest through the global catalog of the window's DC; the
/// planning of a command, which must not wait for the UI thread that opens the catalog, searches this domain only.</para>
/// </remarks>
public sealed partial class PendingPlanViewModel : ObservableObject, IPowerShellPlanHost, IDisposable
{
    private readonly DialogServices _services;
    private readonly PendingPlanServices? _plan;
    private readonly Func<IDirectorySession?> _session;
    private readonly AddressChecks _addressChecks;
    private readonly CancellationTokenSource _lifetime = new();
    private volatile bool _disposed;

    /// <summary>
    /// What the last planning of each object said about its operations (and the one before it: a command that is refused plans
    /// operations the set does not take). Guarded by <see cref="_issuesGate"/>: commands plan on the pipeline thread.
    /// </summary>
    private readonly Dictionary<Guid, (PlannedIssues Last, PlannedIssues? Earlier)> _issues = [];
    private readonly Lock _issuesGate = new();

    /// <summary>A refresh waits for the UI thread: a set changed many times in a row is shown once.</summary>
    private int _refreshQueued;

    /// <summary>Stops the plan of the preview that is being made; null while none is.</summary>
    private CancellationTokenSource? _planning;
    private int _planningTotal;

    /// <param name="services">The services of the window.</param>
    /// <param name="plan">The services of the plan; null when the host has no preview window.</param>
    /// <param name="session">The session of the window while it is current, else null (<c>WindowViewModelBase.Session</c>).</param>
    public PendingPlanViewModel(DialogServices services, PendingPlanServices? plan, Func<IDirectorySession?> session)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _plan = plan;
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _addressChecks = new AddressChecks(plan?.Connector, services.Time);
        Changes.Changed += OnSetChanged;
    }

    /// <inheritdoc />
    public PendingChangeSet Changes { get; } = new();

    /// <summary>The window's commands can fill this plan: the host can show its preview.</summary>
    public bool CanHost => _plan is not null;

    /// <summary>The area of the plan is shown: there is something in it.</summary>
    public bool IsVisible => OperationCount > 0;

    /// <summary>The changes waiting in the plan (the operations of all its objects).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible))]
    public partial int OperationCount { get; private set; }

    /// <summary>The objects the plan changes.</summary>
    [ObservableProperty]
    public partial int ObjectCount { get; private set; }

    /// <summary>"Pending plan: 3 changes, 2 objects." - empty while there is nothing.</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    /// <summary>The objects of the plan, in the order of their first command.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PendingPlanItem> Items { get; private set; } = [];

    /// <summary>
    /// What to know before the preview: the objects that the plan deletes or moves, and those whose changes the last planning
    /// found will not run.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWarnings))]
    public partial IReadOnlyList<string> Warnings { get; private set; } = [];

    public bool HasWarnings => Warnings.Count > 0;

    /// <summary>The preview is being prepared or shown.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand))]
    public partial bool IsPreviewing { get; private set; }

    /// <summary>The plan of a preview is being made, before the preview window opens: it can be stopped.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlanningText))]
    [NotifyCanExecuteChangedFor(nameof(CancelPreviewCommand))]
    public partial bool IsPlanning { get; private set; }

    /// <summary>The objects of the set that the preview being made has planned so far.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlanningText))]
    public partial int PlannedCount { get; private set; }

    /// <summary>"Checking the changes: 120 of 300…" while the plan of a preview is made, else empty.</summary>
    public string PlanningText => !IsPlanning
        ? string.Empty
        : PlannedCount == 0
            ? _services.Localizer[L.BatchStatus.CheckingStart]
            : _services.Localizer.Format(L.BatchStatus.Checking, PageStatusText.Progress(_services.Localizer, PlannedCount, _planningTotal));

    /// <inheritdoc />
    public Task<ChangePlan> PlanAsync(IReadOnlyList<PendingChange> changes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changes);
        return ComposeForCommandAsync(changes, cancellationToken);
    }

    /// <inheritdoc />
    public string Describe(ValidationIssue issue) => _services.Errors.TranslateIssue(issue, _session()?.Schema);

    /// <inheritdoc />
    public bool RequestPreview()
    {
        if (_plan is null || _disposed || Changes.Count == 0 || _session() is null)
        {
            return false;
        }

        // Posted, not awaited: the engine calls this on the pipeline thread. The preview plans the set it finds when it opens.
        _services.Dispatcher.InvokeAsync(() =>
        {
            if (PreviewCommand.CanExecute(null))
            {
                PreviewCommand.Execute(null);
            }
        }).Forget();
        return true;
    }

    /// <summary>
    /// Takes the newest state of the set and of the session into the properties and the commands (also after a change of the
    /// language or the end of the session, which the window reports). UI thread.
    /// </summary>
    internal void Refresh()
    {
        if (_disposed)
        {
            return;
        }

        if (_session() is null)
        {
            // No plan can be made with them any more. It raises Changed, which brings the next refresh here; also for a
            // command that added one after the session ended.
            Changes.DiscardSecrets();
        }

        var changes = Changes.Snapshot();
        var operations = changes.Sum(c => c.Operations.Count);
        ObjectCount = changes.Count;
        OperationCount = operations;
        Summary = changes.Count == 0 ? string.Empty : SummaryText(operations, changes.Count);
        var items = ItemsOf(changes);
        Items = items;
        Warnings = WarningsOf(changes, items);
        OnPropertyChanged(nameof(PlanningText));
        PreviewCommand.NotifyCanExecuteChanged();
        ClearCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// The session of the window ended: the plan of a preview that is being made stops (also while it waits for the global
    /// catalog), the catalog is closed and nothing more is planned.
    /// </summary>
    internal void OnSessionEnded()
    {
        _planning?.Cancel();
        _addressChecks.Dispose();
        Refresh();
    }

    /// <summary>
    /// The close question of the window: with something in the plan it asks before it is thrown away, else it is true at once.
    /// </summary>
    internal Task<bool> ConfirmDiscardAsync()
    {
        var changes = Changes.Snapshot();
        if (changes.Count == 0)
        {
            return Task.FromResult(true);
        }

        var summary = SummaryText(changes.Sum(c => c.Operations.Count), changes.Count);
        return _services.Dialogs.ConfirmAsync(
            _services.Localizer[L.PendingPlan.Title], _services.Localizer.Format(L.PendingPlan.Discard, summary), destructive: true);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Changes.Changed -= OnSetChanged;
        _lifetime.Cancel();
        _addressChecks.Dispose();
        Changes.DiscardSecrets();
        lock (_issuesGate)
        {
            _issues.Clear();
        }
    }

    /// <summary>
    /// Plans the whole set with fresh values on the window's session and shows it; after the preview closed, what the execution
    /// applied leaves the set. Failed, cancelled and refused changes stay.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanPreview))]
    private async Task PreviewAsync()
    {
        if (!CanPreview() || _plan is not { } plan || _session() is not { } session)
        {
            return;
        }

        var changes = Changes.Snapshot();
        var title = _services.Localizer[L.PendingPlan.Title];
        ChangePlanPreviewViewModel? preview = null;
        IsPreviewing = true;
        try
        {
            var composed = await PlanPreviewAsync(plan, session, changes).ConfigureAwait(true);
            if (composed is null || _disposed || !ReferenceEquals(_session(), session))
            {
                // Stopped by the operator, or the window closed or its session ended while the plan was made: nothing opens.
                return;
            }

            // The panel says afterwards what this planning found about the objects that stay.
            Remember(changes, composed);
            Refresh();
            preview = new ChangePlanPreviewViewModel(_services, plan.Engines, Request(composed with { Title = title }, title, session, changes));
            await plan.Dialogs.ShowPlanPreviewAsync(preview).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The window closed.
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!_disposed)
            {
                await _services.Dialogs.ShowErrorAsync(title, _services.Errors.Translate(ex)).ConfigureAwait(true);
            }
        }
        finally
        {
            if (preview is not null)
            {
                // Also an object that was created although a later step failed: it exists, a second Create would fail.
                Changes.RemoveApplied([.. changes.Where(c =>
                    preview.AppliedObjects.Contains(c.Target.ObjectGuid) || preview.CreatedObjects.Contains(c.Target.ObjectGuid))]);
                preview.Dispose();
            }

            IsPreviewing = false;
        }
    }

    private bool CanPreview() => _plan is not null && !_disposed && !IsPreviewing && Changes.Count > 0 && _session() is not null;

    /// <summary>Stops the plan of the preview that is being made: no preview opens, the plan stays. Nothing was written.</summary>
    [RelayCommand(CanExecute = nameof(IsPlanning))]
    private void CancelPreview() => _planning?.Cancel();

    /// <summary>
    /// The plan of the whole set for the preview, made off the UI thread with its progress; null when the operator stopped it.
    /// </summary>
    private async Task<ChangePlan?> PlanPreviewAsync(PendingPlanServices plan, IDirectorySession session, IReadOnlyList<PendingChange> changes)
    {
        using var planning = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var progress = _services.Dispatcher.CreateProgress<int>(count =>
        {
            // A report that arrives late belongs to a plan that is over.
            if (ReferenceEquals(_planning, planning))
            {
                PlannedCount = count;
            }
        });
        _planning = planning;
        _planningTotal = changes.Count;
        PlannedCount = 0;
        IsPlanning = true;
        try
        {
            var token = planning.Token;

            // The forest is read and its global catalog opened from this thread; the plan is made off it.
            var options = await _addressChecks.ApplyAsync(Options(), session, NeedsAddressChecks(changes), token).ConfigureAwait(true);
            if (_disposed || !ReferenceEquals(_session(), session))
            {
                return null;
            }

            var composed = await Task.Run(() => plan.Composer.ComposeAsync(session, changes, options, progress, token), token)
                .ConfigureAwait(true);
            return token.IsCancellationRequested ? null : composed;
        }
        catch (OperationCanceledException) when (planning.IsCancellationRequested)
        {
            return null;
        }
        finally
        {
            _planning = null;
            IsPlanning = false;
        }
    }

    /// <summary>Empties the plan. Nothing is written.</summary>
    [RelayCommand(CanExecute = nameof(CanClear))]
    private void Clear() => Changes.Clear();

    private bool CanClear() => !_disposed && Changes.Count > 0;

    private void OnSetChanged(object? sender, EventArgs e)
    {
        if (Interlocked.Exchange(ref _refreshQueued, 1) == 0)
        {
            _services.Dispatcher.RunAsync(() =>
            {
                Interlocked.Exchange(ref _refreshQueued, 0);
                if (Changes.Count == 0)
                {
                    lock (_issuesGate)
                    {
                        _issues.Clear();
                    }
                }

                Refresh();
            }).Forget();
        }
    }

    /// <summary>Keeps what a planning of <paramref name="changes"/> said about each of them.</summary>
    private void Remember(IReadOnlyList<PendingChange> changes, ChangePlan plan)
    {
        var planned = new Dictionary<Guid, ObjectPlan>();
        foreach (var obj in plan.Objects)
        {
            if (obj.ObjectGuid is { } guid)
            {
                planned[guid] = obj;
            }
        }

        lock (_issuesGate)
        {
            foreach (var change in changes)
            {
                if (!planned.TryGetValue(change.Target.ObjectGuid, out var obj))
                {
                    continue;
                }

                var found = new PlannedIssues([.. change.Operations], [.. obj.Issues.Concat(obj.Changes.SelectMany(c => c.Issues))]);
                _issues[change.Target.ObjectGuid] = (found, _issues.TryGetValue(change.Target.ObjectGuid, out var before) ? before.Last : null);
            }
        }
    }

    private PendingPlanItem[] ItemsOf(IReadOnlyList<PendingChange> changes)
    {
        var schema = _session()?.Schema;
        var items = new PendingPlanItem[changes.Count];
        for (var i = 0; i < items.Length; i++)
        {
            var change = changes[i];
            var (state, note) = IssuesOf(change, schema);
            items[i] = new PendingPlanItem(
                ObjectIcons.For(change.Target.Kind, disabled: false, locked: false),
                change.Target.Name,
                change.Target.DistinguishedName,
                string.Join(", ", change.Operations.Select(DescribeOperation)),
                state,
                note)
            {
                IsNew = change.Operations is [NewObjectOperation],
            };
        }

        return items;
    }

    /// <summary>The issues of the last planning of exactly these operations (the same instances), in the window's language.</summary>
    private (PendingPlanItemState State, string? Note) IssuesOf(PendingChange change, Core.Schema.ISchemaCatalog? schema)
    {
        PlannedIssues? found = null;
        lock (_issuesGate)
        {
            if (_issues.TryGetValue(change.Target.ObjectGuid, out var kept))
            {
                found = kept.Last.Matches(change.Operations) ? kept.Last
                    : kept.Earlier is { } earlier && earlier.Matches(change.Operations) ? earlier
                    : null;
            }
        }

        if (found is null || !found.Issues.Any(i => i.Severity >= IssueSeverity.Warning))
        {
            return (PendingPlanItemState.Ready, null);
        }

        var error = found.Issues.Any(i => i.Severity == IssueSeverity.Error);
        var texts = found.Issues
            .Where(i => i.Severity == (error ? IssueSeverity.Error : IssueSeverity.Warning))
            .Select(i => _services.Errors.TranslateIssue(i, schema))
            .Distinct();
        return (error ? PendingPlanItemState.Error : PendingPlanItemState.Warning, string.Join(" ", texts));
    }

    private string[] WarningsOf(IReadOnlyList<PendingChange> changes, IReadOnlyList<PendingPlanItem> items)
    {
        var localizer = _services.Localizer;
        var warnings = new List<string>();
        Add(changes.Count(c => c.Operations.Any(o => o is DeleteOperation)), L.PendingPlan.WarningDelete);
        Add(changes.Count(c => c.Operations.Any(o => o is MoveOperation)), L.PendingPlan.WarningMove);
        AddPasswords(changes.SelectMany(c => c.Operations).Select(PendingOperations.PasswordOf).OfType<PendingPassword>().ToList());
        Add(items.Count(i => i.State == PendingPlanItemState.Error), L.PendingPlan.WarningWillNotRun);
        return [.. warnings];

        void AddPasswords(List<PendingPassword> passwords)
        {
            if (passwords.Count > 0)
            {
                var key = passwords.Any(p => p.IsGenerated) ? L.PendingPlan.WarningPasswordsGenerated : L.PendingPlan.WarningPasswords;
                warnings.Add(localizer.Format(key,
                    PageStatusText.Count(localizer, passwords.Count, L.PendingPlan.PasswordsOne, L.PendingPlan.PasswordsFew, L.PendingPlan.PasswordsMany)));
            }
        }

        void Add(int count, string key)
        {
            if (count > 0)
            {
                warnings.Add(localizer.Format(key, PageStatusText.Objects(localizer, count)));
            }
        }
    }

    /// <summary>One operation of a command, without the values of attributes (the preview shows them) and never a password.</summary>
    private string DescribeOperation(BatchOperation operation)
    {
        var localizer = _services.Localizer;
        return operation switch
        {
            SetValuesOperation set => localizer.Format(L.PendingPlan.OpSet, set.Attribute),
            SetAttributeOperation set => localizer.Format(L.PendingPlan.OpSet, set.Attribute),
            AddValuesOperation add => localizer.Format(L.PendingPlan.OpAddValues, add.Attribute),
            RemoveValuesOperation remove => localizer.Format(L.PendingPlan.OpRemoveValues, remove.Attribute),
            ClearAttributeOperation clear => localizer.Format(L.PendingPlan.OpClear, clear.Attribute),
            SetAccountEnabledOperation { Enabled: true } => localizer[L.PendingPlan.OpEnable],
            SetAccountEnabledOperation => localizer[L.PendingPlan.OpDisable],
            UnlockAccountOperation => localizer[L.PendingPlan.OpUnlock],
            AddToGroupsOperation add => localizer.Format(L.PendingPlan.OpAddToGroup, Names(add.GroupDns)),
            RemoveFromGroupsOperation remove => localizer.Format(L.PendingPlan.OpRemoveFromGroup, Names(remove.GroupDns)),
            MoveOperation move => localizer.Format(L.PendingPlan.OpMove, NameOf(move.TargetContainerDn)),
            RenameOperation rename => localizer.Format(L.PendingPlan.OpRename, TemplateLiteral.Unescape(rename.NameTemplate)),
            DeleteOperation { IncludeSubtree: true } => localizer[L.PendingPlan.OpDeleteSubtree],
            DeleteOperation => localizer[L.PendingPlan.OpDelete],
            NewObjectOperation create => DescribeNew(create),
            PendingPasswordResetOperation reset =>
                localizer[reset.Password.IsGenerated ? L.PendingPlan.OpResetPasswordGenerated : L.PendingPlan.OpResetPasswordTyped],
            _ => localizer[L.PendingPlan.OpOther],
        };

        static string Names(IReadOnlyList<string> dns) => string.Join(", ", dns.Select(NameOf));
    }

    /// <summary>"Create user, Generated password, Enable account": the kind, and of the account settings what matters.</summary>
    private string DescribeNew(NewObjectOperation create)
    {
        var localizer = _services.Localizer;
        var parts = new List<string>
        {
            localizer[create.Kind switch
            {
                ObjectKind.User => L.PendingPlan.OpNewUser,
                ObjectKind.Group => L.PendingPlan.OpNewGroup,
                ObjectKind.OrganizationalUnit => L.PendingPlan.OpNewOrganizationalUnit,
                ObjectKind.Contact => L.PendingPlan.OpNewContact,
                _ => L.PendingPlan.OpOther,
            }],
        };
        if (create.Account is { Password: { } password })
        {
            parts.Add(localizer[password.IsGenerated ? L.PendingPlan.OpPasswordGenerated : L.PendingPlan.OpPasswordTyped]);
        }

        if (create.Account is { Enabled: true })
        {
            parts.Add(localizer[L.PendingPlan.OpEnable]);
        }

        return string.Join(", ", parts);
    }

    /// <summary>The name of the object with this DN (the value of its first RDN); the text itself when it is not a DN.</summary>
    private static string NameOf(string dn) => DistinguishedName.TryParse(dn, out var parsed) && !parsed.IsRoot ? parsed.Name : dn;

    private async Task<ChangePlan> ComposeForCommandAsync(IReadOnlyList<PendingChange> changes, CancellationToken cancellationToken)
    {
        var plan = _plan ?? throw new InvalidOperationException("This window has no pending change plan.");
        var session = _session() ?? throw SessionEnded();
        try
        {
            // The catalog belongs to the UI thread (see the remarks): an alias or address is searched in this domain only.
            var options = Options() with { CheckMailAddresses = NeedsAddressChecks(changes) };
            var composed = await plan.Composer.ComposeAsync(session, changes, options, null, cancellationToken).ConfigureAwait(false);
            Remember(changes, composed);
            return composed;
        }
        catch (ObjectDisposedException) when (_session() is null)
        {
            throw SessionEnded();
        }
    }

    private PlanningOptions Options() => new() { MaxDegreeOfParallelism = _services.Settings.Current.BatchMaxParallelism };

    private static bool NeedsAddressChecks(IReadOnlyList<PendingChange> changes) =>
        MailAddressRules.NeedsChecks(changes.SelectMany(c => c.Operations));

    /// <summary>The engine says a directory error to the operator: the text is in the window's language.</summary>
    private DirectoryException SessionEnded() => new(DirectoryErrorKind.Unknown, _services.Localizer[L.WindowSession.Ended]);

    /// <summary>
    /// The request of the preview: a large or risky plan is confirmed by typing, like a batch of the batch editor, and so is a
    /// risky undo (the deletion of created objects). The objects with a generated password are named, so that the window hands
    /// those passwords out.
    /// </summary>
    private ChangePlanPreviewRequest Request(ChangePlan plan, string title, IDirectorySession session, IReadOnlyList<PendingChange> changes)
    {
        var confirmation = ConfirmationOf(plan, title, session);

        // A command (Invoke-AdmPlan) can open this preview while the operator is typing: Enter must not execute it.
        return new ChangePlanPreviewRequest(plan, title)
        {
            ExecuteByEnter = false,
            ConfirmationText = confirmation?.Text,
            ConfirmationMessage = confirmation?.Message,
            UndoConfirmation = undo => ConfirmationOf(undo, undo.Title, session),
            GeneratedPasswordObjects = changes
                .Where(c => c.Operations.Any(o => PendingOperations.PasswordOf(o) is { IsGenerated: true }))
                .Select(c => c.Target.ObjectGuid)
                .ToFrozenSet(),
        };
    }

    private PlanConfirmation? ConfirmationOf(ChangePlan plan, string title, IDirectorySession session)
    {
        if (!ChangePlanRisk.NeedsTypedConfirmation(plan, _services.Settings.Current.ConfirmationThreshold))
        {
            return null;
        }

        var executable = plan.ExecutableCount;
        var expected = executable.ToString(CultureInfo.InvariantCulture);
        return new PlanConfirmation(expected,
            _services.Localizer.Format(L.Batch.ConfirmExecute, executable, title, expected, ConfirmationText.Domain(session)));
    }

    /// <summary>What one planning of an object's operations found.</summary>
    private sealed record PlannedIssues(IReadOnlyList<BatchOperation> Operations, IReadOnlyList<ValidationIssue> Issues)
    {
        public bool Matches(IReadOnlyList<BatchOperation> operations) => Operations.SequenceEqual(operations, ReferenceEqualityComparer.Instance);

        /// <summary>Counts only.</summary>
        public override string ToString() => $"{nameof(PlannedIssues)} {{ Operations = {Operations.Count}, Issues = {Issues.Count} }}";
    }

    private string SummaryText(int operations, int objects) => _services.Localizer.Format(
        L.PendingPlan.Summary,
        PageStatusText.Count(_services.Localizer, operations, L.PendingPlan.ChangesOne, L.PendingPlan.ChangesFew, L.PendingPlan.ChangesMany),
        PageStatusText.Objects(_services.Localizer, objects));
}
