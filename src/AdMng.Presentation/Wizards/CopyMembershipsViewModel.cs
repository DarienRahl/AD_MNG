using AdMng.Core.Batch;
using AdMng.Core.Batch.Copying;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Presentation.BatchEditing;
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
/// "Copy memberships" from one account to one or several (docs/dev/p3-wizards.md 5, 9): the groups of the source (privileged
/// ones unchecked, the primary group and Domain Users shown as not copied) with the number of target accounts already in
/// each, and the targets chosen with the object picker. <em>Next</em> builds an add-only change plan, which the preview
/// executes and undoes. Nothing is ever removed from a group.
/// </summary>
public sealed partial class CopyMembershipsViewModel : PlanWizardViewModel
{
    private readonly IMembershipCopyReader _reader;
    private readonly IMembershipCopyPlanner _planner;
    private readonly string _sourceDn;

    // The accounts the operator chose (never the source); kept across a read that failed.
    private readonly List<string> _targetDns;

    private MembershipSource? _source;

    // A source that cannot be copied (kept to say why in the language of now) and why, as the state that lasts.
    private MembershipSource? _refused;
    private PageStatus? _unusable;

    public CopyMembershipsViewModel(
        DialogServices services, BatchEngines engines, IMembershipCopyReader reader, IMembershipCopyPlanner planner, string sourceDn,
        IReadOnlyList<string> targetDns)
        : base(services, engines)
    {
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _planner = planner ?? throw new ArgumentNullException(nameof(planner));
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceDn);
        ArgumentNullException.ThrowIfNull(targetDns);
        _sourceDn = sourceDn;
        _targetDns = [.. Distinct(targetDns).Where(dn => !IsSource(dn))];
        UpdateLasting();
    }

    public override string WindowTitle => _source is { } source
        ? Localizer.Format(L.Wizards.MembershipsWindowTitle, source.Name)
        : Localizer[L.Wizards.MembershipsTitle];

    public override bool IsReady => _source is not null;

    // ---- The source ------------------------------------------------------------------------------------------

    /// <summary>The source's object name.</summary>
    [ObservableProperty]
    public partial string SourceName { get; private set; } = string.Empty;

    /// <summary>The source's logon name (sAMAccountName).</summary>
    [ObservableProperty]
    public partial string SourceLogonName { get; private set; } = string.Empty;

    /// <summary>Where the source is ("contoso.test/Firma/IT").</summary>
    [ObservableProperty]
    public partial string SourcePath { get; private set; } = string.Empty;

    // ---- What is copied, and to whom -------------------------------------------------------------------------

    /// <summary>The groups of the source that can be copied, by name.</summary>
    public BulkObservableCollection<MembershipGroupRow> Groups { get; } = [];

    /// <summary>The primary group and Domain Users of the source.</summary>
    public BulkObservableCollection<MembershipNotCopiedRow> NotCopied { get; } = [];

    /// <summary>The accounts to add to the groups.</summary>
    public BulkObservableCollection<MembershipTargetRow> Targets { get; } = [];

    /// <summary>The findings of the source (groups that cannot be read).</summary>
    public BulkObservableCollection<string> Messages { get; } = [];

    private protected override string ReadingKey => L.Wizards.MembershipsReading;

    private protected override PageStatus? UnusableStatus => _unusable;

    private protected override bool HasSomethingToPlan =>
        _source is not null && Targets.Any(t => t.CanReceive) && Groups.Any(g => g.IsSelected);

    /// <summary>Counts only: no name or DN.</summary>
    public override string ToString() => $"Copy memberships ({Step}, {Groups.Count} groups, {Targets.Count} accounts)";

    /// <summary>The object picker adds accounts (users, inetOrgPerson, computers) to the targets; the source is never one.</summary>
    [RelayCommand(CanExecute = nameof(CanPickTargets))]
    private async Task AddTargetsAsync()
    {
        var session = Session;
        if (session is null || !CanPickTargets())
        {
            return;
        }

        var picked = await Services.Dialogs.PickObjectsAsync(
            session, [ObjectKind.User, ObjectKind.InetOrgPerson, ObjectKind.Computer], multiSelect: true).ConfigureAwait(true);
        if (IsDisposed || !CanPickTargets() || !ReferenceEquals(Session, session))
        {
            return;
        }

        Error = picked.Any(IsSource) ? Localizer[L.Wizards.MembershipsSourceIsTarget] : null;
        var known = _targetDns.Select(DistinguishedName.KeyOf).ToHashSet(StringComparer.Ordinal);
        var added = Distinct(picked).Where(dn => !IsSource(dn) && !known.Contains(DistinguishedName.KeyOf(dn))).ToList();
        if (added.Count == 0)
        {
            return;
        }

        using var reading = Status.Begin(Localizer[L.Wizards.MembershipsReadingTargets], new PageStatusLog(L.Wizards.MembershipsReadingTargets));
        var token = reading.Token;
        IsLoading = true;
        try
        {
            var targets = await Task.Run(() => _reader.ReadTargetsAsync(session, added, token), token).ConfigureAwait(true);
            if (IsStale(session, reading) || reading.IsCancelling)
            {
                return;
            }

            _targetDns.AddRange(added);
            Targets.AddRange(targets.Select(NewTargetRow));
            Recount();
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

    private bool CanPickTargets() => CanEdit && !IsLoading;

    // An object, not a row: a list view hands a removed row's button its "disconnected item" placeholder as the parameter,
    // which a typed command refuses with an exception.
    [RelayCommand(CanExecute = nameof(CanRemoveTarget))]
    private void RemoveTarget(object? row)
    {
        if (row is not MembershipTargetRow target || !Targets.Remove(target))
        {
            return;
        }

        _targetDns.RemoveAll(dn => DistinguishedName.AreEqual(dn, target.DistinguishedName));
        Error = null;
        Recount();
    }

    private bool CanRemoveTarget(object? row) => CanEdit && !IsLoading;

    // ---- Reading ---------------------------------------------------------------------------------------------

    private protected override async Task LoadAsync(IDirectorySession session, OperationScope reading, CancellationToken cancellationToken)
    {
        var source = await Task.Run(() => _reader.ReadSourceAsync(session, _sourceDn, cancellationToken), cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        if (IsStale(session, reading))
        {
            return;
        }

        if (!source.CanCopy)
        {
            ShowRefused(source);
            return;
        }

        var chosen = _targetDns.ToList();
        IReadOnlyList<MembershipTarget> targets = chosen.Count == 0
            ? []
            : await Task.Run(() => _reader.ReadTargetsAsync(session, chosen, cancellationToken), cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        if (IsStale(session, reading))
        {
            return;
        }

        _source = source;
        SourceName = source.Name;
        SourceLogonName = source.SamAccountName ?? string.Empty;
        SourcePath = DistinguishedName.TryParse(source.DistinguishedName, out var dn) && dn.Parent is { } parent
            ? AddressResolver.ToDisplayPath(parent.ToString())
            : string.Empty;
        Groups.ReplaceAll(source.Groups.Select(g => new MembershipGroupRow(g, OnSelectionChanged)));
        NotCopied.ReplaceAll(source.NotCopied.Select(NewNotCopiedRow));
        Targets.ReplaceAll(targets.Select(NewTargetRow));
        ShowMessages(source);
        Recount();
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(IsReady));
        NotifyCommands();
    }

    private protected override void ResetData()
    {
        _source = null;
        _refused = null;
        _unusable = null;
        SourceName = string.Empty;
        SourceLogonName = string.Empty;
        SourcePath = string.Empty;
        Groups.ReplaceAll([]);
        NotCopied.ReplaceAll([]);
        Targets.ReplaceAll([]);
        Messages.ReplaceAll([]);
        Status.SetIdle(null);
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(IsReady));
        NotifyCommands();
    }

    private protected override void NotifyDerivedCommands()
    {
        AddTargetsCommand.NotifyCanExecuteChanged();
        RemoveTargetCommand.NotifyCanExecuteChanged();
    }

    private void ShowRefused(MembershipSource source)
    {
        _refused = source;
        var name = source.Name.Length > 0
            ? source.Name
            : DistinguishedName.TryParse(source.DistinguishedName, out var dn) && !dn.IsRoot ? dn.Leaf.Value : source.DistinguishedName;
        var reason = source.Issues.Where(i => i.Severity == IssueSeverity.Error).Select(Translate).FirstOrDefault();
        var lead = Localizer.Format(L.Wizards.MembershipsCannotCopy, name);
        _unusable = PageStatus.Error(
            PageStatusText.Failure(lead, reason), new PageStatusLog(L.Wizards.MembershipsCannotCopy), canClose: false);
        UpdateLasting();
    }

    private string Translate(ValidationIssue issue) => Errors.TranslateIssue(issue, Session?.Schema ?? OpenedSessionSchema);

    private MembershipTargetRow NewTargetRow(MembershipTarget target)
    {
        var row = new MembershipTargetRow(target);
        row.RefreshTexts(Localizer, Translate);
        return row;
    }

    private MembershipNotCopiedRow NewNotCopiedRow(UserCopyGroup group)
    {
        var row = new MembershipNotCopiedRow(group);
        row.RefreshTexts(Localizer);
        return row;
    }

    private void ShowMessages(MembershipSource source) => Messages.ReplaceAll(source.Issues.Select(Translate));

    // ---- The counts ------------------------------------------------------------------------------------------

    private void OnSelectionChanged()
    {
        Error = null;
        UpdateSummary();
        NextCommand.NotifyCanExecuteChanged();
    }

    // How many of the accounts are in each group already, then the summary.
    private void Recount()
    {
        var accounts = Targets.Where(t => t.CanReceive).Select(t => t.Target).ToList();
        foreach (var group in Groups)
        {
            group.Update(Localizer, accounts);
        }

        UpdateSummary();
        NextCommand.NotifyCanExecuteChanged();
    }

    private void UpdateSummary()
    {
        if (_source is null)
        {
            Status.SetIdle(null);
            return;
        }

        Status.SetIdle(Groups.Count == 0
            ? Localizer[L.Wizards.MembershipsNoGroups]
            : Localizer.Format(
                L.Wizards.MembershipsSummary, Groups.Count, Groups.Count(g => g.IsSelected), Targets.Count(t => t.CanReceive)));
    }

    private protected override void RefreshTexts()
    {
        foreach (var target in Targets)
        {
            target.RefreshTexts(Localizer, Translate);
        }

        foreach (var row in NotCopied)
        {
            row.RefreshTexts(Localizer);
        }

        if (_source is { } source)
        {
            ShowMessages(source);
        }

        if (_refused is { } refused)
        {
            ShowRefused(refused);
        }

        Recount();
    }

    // ---- Next ------------------------------------------------------------------------------------------------

    private protected override async Task<WizardPlan?> BuildPlanAsync(
        IDirectorySession session, OperationScope checking, CancellationToken cancellationToken)
    {
        if (_source is not { } source)
        {
            return null;
        }

        var targets = Targets.Select(t => t.Target).ToList();
        var groups = Groups.Where(g => g.IsSelected).Select(g => g.DistinguishedName).ToList();
        var title = Localizer.Format(L.Wizards.MembershipsChangeTitle, source.Name);
        var options = new PlanningOptions { MaxDegreeOfParallelism = Services.Settings.Current.BatchMaxParallelism };
        var total = targets.Count(t => t.CanReceive);
        var progress = Services.Dispatcher.CreateProgress<int>(done => checking.Report(
            Localizer.Format(L.Wizards.CheckingProgress, PageStatusText.Progress(Localizer, done, total)),
            PageProgress.Of(done, total),
            new PageStatusLog(L.Wizards.CheckingProgress, done, total)));
        var plan = await Task.Run(
            () => _planner.PlanAsync(session, source, targets, groups, options, title, progress, cancellationToken), cancellationToken)
            .ConfigureAwait(true);
        return new WizardPlan(plan, title, []);
    }

    private bool IsSource(string dn) => DistinguishedName.AreEqual(dn, _sourceDn);

    private static IEnumerable<string> Distinct(IEnumerable<string> dns) => dns.DistinctBy(DistinguishedName.KeyOf, StringComparer.Ordinal);
}
