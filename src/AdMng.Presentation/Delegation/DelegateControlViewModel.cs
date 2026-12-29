using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Delegation;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Connections;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Wizards;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Delegation;

/// <summary>
/// The Delegate Control wizard of an OU or the domain (docs/dev/p6-delegation.md 5.1 and 7): principals from the object
/// picker and the common tasks of ADUC, the exact entries they would write (updated as the choice changes), then the change
/// plan in the preview: execution, results and undo (rule 5). A plan for a Tier 0 target or principal, or for a principal
/// that nearly everybody is, is confirmed by typing the domain's name, and so is its undo. Execute is never pressed by Enter.
/// </summary>
/// <remarks>
/// Names, SIDs and DNs stay in memory with the window (rule 1). Members are UI-thread members; reads and planning run off
/// the UI thread.
/// </remarks>
public sealed partial class DelegateControlViewModel : PlanWizardViewModel
{
    // What the operator chose; kept across a read that failed.
    private readonly List<string> _principalDns = [];

    private string _targetDn = string.Empty;
    private string _targetReadName = string.Empty;
    private DelegationDomain? _domain;
    private string? _unusableKey;

    public DelegateControlViewModel(DialogServices services, BatchEngines engines)
        : base(services, engines)
    {
        Tasks = [.. DelegationTaskCatalog.All.Select(t => new DelegationTaskChoice(t, Localizer, OnChoiceChanged))];
        UpdateLasting();
    }

    public override string WindowTitle => TargetName.Length > 0
        ? Localizer.Format(L.Delegation.ControlWindowTitle, TargetName)
        : Localizer[L.Delegation.ControlTitle];

    public override bool IsReady => _domain is not null;

    // ---- The target ------------------------------------------------------------------------------------------

    /// <summary>The DN of the OU or domain whose control is delegated.</summary>
    public string TargetDn => _targetDn;

    /// <summary>The name of the OU, the DNS name of the domain.</summary>
    public string TargetName
    {
        get
        {
            if (_targetDn.Length == 0)
            {
                return string.Empty;
            }

            if (Session is { } session && DistinguishedName.AreEqual(_targetDn, session.Info.DefaultNamingContext))
            {
                return session.Info.DomainDnsName;
            }

            return _targetReadName.Length > 0 ? _targetReadName
                : DistinguishedName.TryParse(_targetDn, out var dn) && !dn.IsRoot ? dn.Name : _targetDn;
        }
    }

    /// <summary>Where the target is ("contoso.test/Firma").</summary>
    public string TargetPath => AddressResolver.ToDisplayPath(_targetDn);

    /// <summary>The window is opened for the OU or domain at <paramref name="containerDn"/> (before it reads).</summary>
    public void StartAt(string containerDn)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(containerDn);
        _targetDn = containerDn;
        NotifyTarget();
    }

    // ---- The choices -----------------------------------------------------------------------------------------

    /// <summary>The principals that get the rights, as chosen.</summary>
    public BulkObservableCollection<DelegationPrincipalRow> Principals { get; } = [];

    /// <summary>The common tasks, in the order of ADUC's list.</summary>
    public IReadOnlyList<DelegationTaskChoice> Tasks { get; }

    /// <summary>The entries the chosen tasks would write for the principals (the plan writes what is missing of them).</summary>
    public BulkObservableCollection<DelegationPlannedEntryRow> Entries { get; } = [];

    /// <summary>"Add principals and choose tasks to see the entries." while the list is empty; else empty.</summary>
    public string EntriesHint => IsReady && Entries.Count == 0 ? Localizer[L.Delegation.ControlEntriesEmpty] : string.Empty;

    private protected override string ReadingKey => L.Delegation.ControlReading;

    private protected override PageStatus? UnusableStatus => _unusableKey is { } key
        ? PageStatus.Error(Localizer[key], new PageStatusLog(key), canClose: false)
        : null;

    private protected override bool HasSomethingToPlan =>
        _domain is not null && Principals.Count > 0 && Tasks.Any(t => t.IsSelected);

    /// <summary>Counts only: no name or DN.</summary>
    public override string ToString() => $"Delegate control ({Step}, {Principals.Count} principals, {Entries.Count} entries)";

    /// <summary>The object picker adds users, inetOrgPerson, groups and computers.</summary>
    [RelayCommand(CanExecute = nameof(CanPickPrincipals))]
    private async Task AddPrincipalsAsync()
    {
        var session = Session;
        if (session is null || !CanPickPrincipals())
        {
            return;
        }

        var picked = await Services.Dialogs.PickObjectsAsync(
            session, [ObjectKind.User, ObjectKind.InetOrgPerson, ObjectKind.Group, ObjectKind.Computer], multiSelect: true).ConfigureAwait(true);
        if (IsDisposed || !CanPickPrincipals() || !ReferenceEquals(Session, session) || _domain is not { } domain)
        {
            return;
        }

        var known = _principalDns.Select(DistinguishedName.KeyOf).ToHashSet(StringComparer.Ordinal);
        var added = picked.DistinctBy(DistinguishedName.KeyOf, StringComparer.Ordinal).Where(dn => !known.Contains(DistinguishedName.KeyOf(dn))).ToList();
        if (added.Count == 0)
        {
            return;
        }

        Error = null;
        using var reading = Status.Begin(Localizer[L.Delegation.ControlReadingPrincipals], new PageStatusLog(L.Delegation.ControlReadingPrincipals));
        var token = reading.Token;
        IsLoading = true;
        try
        {
            var read = await Task.Run(() => new DelegationPrincipalReader(session).ReadAsync(added, domain, token), token).ConfigureAwait(true);
            if (IsStale(session, reading) || reading.IsCancelling)
            {
                return;
            }

            _principalDns.AddRange(added);
            Principals.AddRange(read.Select(p => new DelegationPrincipalRow(p, Localizer)));
            OnChoiceChanged();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && token.IsCancellationRequested)
        {
            // Stopped, closed or the session ended: nothing was added.
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var code = ResultCode.Of(ex);
            reading.CompleteError(
                PageStatusText.Failure(Localizer[L.Wizards.ReadFailed], Errors.Translate(ex), null, code),
                new PageStatusLog(L.Wizards.ReadFailed).WithCode(code));
        }
        finally
        {
            IsLoading = false;
        }
    }

    private bool CanPickPrincipals() => CanEdit && !IsLoading;

    // An object, not a row: a list view hands a removed row's button its "disconnected item" placeholder as the parameter,
    // which a typed command refuses with an exception.
    [RelayCommand(CanExecute = nameof(CanRemovePrincipal))]
    private void RemovePrincipal(object? row)
    {
        if (row is not DelegationPrincipalRow principal || !Principals.Remove(principal))
        {
            return;
        }

        _principalDns.RemoveAll(dn => DistinguishedName.AreEqual(dn, principal.DistinguishedName));
        Error = null;
        OnChoiceChanged();
    }

    private bool CanRemovePrincipal(object? row) => CanEdit && !IsLoading;

    // ---- Reading ---------------------------------------------------------------------------------------------

    private protected override async Task LoadAsync(IDirectorySession session, OperationScope reading, CancellationToken cancellationToken)
    {
        var dn = _targetDn;
        var (domain, target) = await Task.Run(
            async () =>
            {
                var read = await DelegationDomain.ReadAsync(session, cancellationToken).ConfigureAwait(false);
                return (read, await ReadTargetAsync(session, dn, cancellationToken).ConfigureAwait(false));
            },
            cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        if (IsStale(session, reading))
        {
            return;
        }

        if (target is null || target.Kind is not (ObjectKind.OrganizationalUnit or ObjectKind.Domain))
        {
            _unusableKey = target is null ? L.Delegation.ControlNotFound : L.Delegation.ControlNotContainer;
            UpdateLasting();
            return;
        }

        var chosen = _principalDns.ToList();
        IReadOnlyList<DelegationPrincipal> principals = chosen.Count == 0
            ? []
            : await Task.Run(() => new DelegationPrincipalReader(session).ReadAsync(chosen, domain, cancellationToken), cancellationToken)
                .ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        if (IsStale(session, reading))
        {
            return;
        }

        _targetReadName = target.Name;
        _domain = domain;
        Principals.ReplaceAll(principals.Select(p => new DelegationPrincipalRow(p, Localizer)));
        OnPropertyChanged(nameof(IsReady));
        NotifyTarget();
        OnChoiceChanged();
        NotifyCommands();
    }

    private static async Task<DirectoryObject?> ReadTargetAsync(IDirectorySession session, string dn, CancellationToken cancellationToken)
    {
        if (dn.Length == 0)
        {
            return null;
        }

        try
        {
            return await session.GetAsync(dn, [Attr.ObjectClass, Attr.Name], cancellationToken).ConfigureAwait(false);
        }
        catch (DirectoryException ex) when (ex.Kind == DirectoryErrorKind.NoSuchObject)
        {
            return null;
        }
    }

    private protected override void ResetData()
    {
        _domain = null;
        _unusableKey = null;
        _targetReadName = string.Empty;
        Principals.ReplaceAll([]);
        Entries.ReplaceAll([]);
        Status.SetIdle(null);
        OnPropertyChanged(nameof(IsReady));
        OnPropertyChanged(nameof(EntriesHint));
        NotifyCommands();
    }

    private protected override void NotifyDerivedCommands()
    {
        AddPrincipalsCommand.NotifyCanExecuteChanged();
        RemovePrincipalCommand.NotifyCanExecuteChanged();
    }

    private protected override void RefreshTexts()
    {
        foreach (var task in Tasks)
        {
            task.RefreshTexts(Localizer);
        }

        foreach (var principal in Principals)
        {
            principal.RefreshTexts(Localizer);
        }

        NotifyTarget();
        UpdateEntries();
    }

    private void NotifyTarget()
    {
        OnPropertyChanged(nameof(TargetDn));
        OnPropertyChanged(nameof(TargetName));
        OnPropertyChanged(nameof(TargetPath));
        OnPropertyChanged(nameof(WindowTitle));
    }

    private void OnChoiceChanged()
    {
        Error = null;
        UpdateEntries();
        NextCommand.NotifyCanExecuteChanged();
    }

    // The list of the entries (the tasks, times every principal that can get them), then the summary.
    private void UpdateEntries()
    {
        var tasks = Tasks.Where(t => t.IsSelected).Select(t => t.Task).ToList();
        var trustees = Principals.Where(p => p.CanReceive)
            .Select(p => (Sid: p.Principal.Sid!, Name: p.Principal.TrusteeName))
            .DistinctBy(t => t.Sid, StringComparer.OrdinalIgnoreCase);
        var schema = Session?.Schema ?? OpenedSessionSchema ?? SchemaCatalog.Empty;
        Entries.ReplaceAll(DelegationTaskCatalog.Entries(tasks, trustees).Select(a => new DelegationPlannedEntryRow(a, Localizer, schema)));
        Status.SetIdle(_domain is null
            ? null
            : Localizer.Format(L.Delegation.ControlSummary, Principals.Count, tasks.Count, Entries.Count));
        OnPropertyChanged(nameof(EntriesHint));
    }

    // ---- Next ------------------------------------------------------------------------------------------------

    private protected override async Task<WizardPlan?> BuildPlanAsync(
        IDirectorySession session, OperationScope checking, CancellationToken cancellationToken)
    {
        var principals = Principals.Select(p => p.DistinguishedName).ToList();
        var tasks = Tasks.Where(t => t.IsSelected).Select(t => t.Task).ToList();
        var planner = new DelegationPlanner(session, Services.Time);
        var target = _targetDn;
        var planned = await Task.Run(() => planner.PlanGrantAsync(target, principals, tasks, cancellationToken), cancellationToken)
            .ConfigureAwait(true);

        var title = Localizer.Format(L.Delegation.ControlChangeTitle, TargetName);
        var plan = planned.Plan with { Title = title };
        var built = new WizardPlan(plan, title, [Localizer[L.Delegation.ControlNoteInheritance], Localizer[L.Delegation.ControlNoteReduced]]);
        if (!planned.NeedsTypedConfirmation
            && !ChangePlanRisk.NeedsTypedConfirmation(plan, Services.Settings.Current.ConfirmationThreshold))
        {
            return built;
        }

        var domainName = ConfirmationText.Domain(session);
        return built with
        {
            ConfirmationText = domainName,
            ConfirmationMessage = Localizer.Format(L.Delegation.Confirm, title, domainName),
            UndoConfirmation = _ => new PlanConfirmation(domainName, Localizer.Format(L.Delegation.ConfirmUndo, title, domainName)),
        };
    }
}
