using System.Collections;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.RareTabs;
using AdMng.Core.Templates;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.PropertySheets;

/// <summary>One principal of the allowed or denied list with its pending state.</summary>
public sealed partial class PrincipalRowViewModel : ObservableObject
{
    private readonly DirectoryItem _item;

    internal PrincipalRowViewModel(DirectoryItem item, MembershipState state, DirectoryObject? principal)
    {
        _item = item;
        State = state;
        if (principal is not null)
        {
            IsPrivileged = PasswordReplicationRules.IsPrivileged(principal);
            IsBroad = PasswordReplicationRules.IsBroad(principal);
            IsDefaultDeny = PasswordReplicationRules.IsDefaultDeny(principal);
        }
    }

    public string Dn => _item.Dn;

    public string Name => _item.Name;

    public string Path => _item.Path;

    public ObjectIcon Icon => _item.Icon;

    public string TypeText => _item.TypeText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPendingAdd), nameof(IsPendingRemove))]
    public partial MembershipState State { get; internal set; }

    public bool IsPendingAdd => State == MembershipState.PendingAdd;

    public bool IsPendingRemove => State == MembershipState.PendingRemove;

    /// <summary>"To be added", "To be removed" or empty.</summary>
    [ObservableProperty]
    public partial string StatusText { get; internal set; } = string.Empty;

    /// <summary>That the principal is in the other list too (the deny list wins), or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsInBothLists))]
    public partial string BothText { get; internal set; } = string.Empty;

    public bool IsInBothLists => BothText.Length > 0;

    internal bool IsPrivileged { get; }

    internal bool IsBroad { get; }

    internal bool IsDefaultDeny { get; }

    /// <summary>No name, no DN.</summary>
    public override string ToString() => $"{nameof(PrincipalRowViewModel)} {{ State = {State} }}";
}

/// <summary>One account whose password is on the read-only domain controller (<c>msDS-RevealedList</c>).</summary>
public sealed class RevealedAccountRowViewModel
{
    internal RevealedAccountRowViewModel(RevealedAccount account, ILocalizer localizer)
    {
        Dn = account.DistinguishedName;
        Name = account.Name;
        SamAccountName = account.SamAccountName ?? string.Empty;
        Icon = ObjectIcons.For(account.Kind, disabled: false, locked: false);
        TypeText = localizer.ObjectKindName(account.Kind);
        Path = DirectoryItem.Unresolved(account.DistinguishedName, localizer).Path;
    }

    public string Dn { get; }

    public string Name { get; }

    public string SamAccountName { get; }

    public ObjectIcon Icon { get; }

    public string TypeText { get; }

    public string Path { get; }

    /// <summary>No name, no DN.</summary>
    public override string ToString() => $"{nameof(RevealedAccountRowViewModel)} {{ Icon = {Icon} }}";
}

/// <summary>
/// <i>Password Replication Policy</i> of a read-only domain controller (docs/dev/p6-aduc-tabs.md 3.3): the allowed and denied
/// principals (<c>msDS-RevealOnDemandGroup</c>, <c>msDS-NeverRevealGroup</c>) with staged additions and removals, applied with
/// the other changes of the sheet as additions and removals (never a whole replace), and the read-only list of the accounts
/// whose passwords are on the controller (<c>msDS-RevealedList</c>), read when that part is shown.
/// </summary>
/// <remarks>
/// Adding a privileged or very broad principal to the allowed list, or removing a default entry from the deny list, is
/// confirmed; declining stages nothing. A principal in both lists is marked: the deny list wins. Members of nested groups are
/// not expanded. No secret is read.
/// </remarks>
public sealed partial class PasswordReplicationPageViewModel : PropertyPageViewModel
{
    /// <summary><see cref="SelectedListIndex"/> of the list of revealed accounts.</summary>
    public const int RevealedListIndex = 1;

    private static readonly IReadOnlyList<string> PrincipalAttributes =
        [.. DirectoryItem.Attributes.Union(PasswordReplicationRules.PrincipalAttributes, StringComparer.OrdinalIgnoreCase)];

    private readonly List<PrincipalRowViewModel> _allowed = [];
    private readonly List<PrincipalRowViewModel> _denied = [];
    private DirectoryObject? _object;

    // Changes with every read of the object: an answer to a question or a pick of the previous read is not applied.
    private int _generation;
    private OperationScope? _revealedRead;
    private IList? _selectedRevealedItems;
    private bool _sessionEnded;

    internal PasswordReplicationPageViewModel(FieldContext context)
        : base(context, L.Pages.PasswordReplication, context.Localizer[L.Pages.PasswordReplication])
    {
        RevealedStatus = new PageStatusHolder(context.Localizer, context.Services.Dispatcher, context.Services.Lists.StatusLog);
    }

    /// <summary>Passwords may be cached; sorted by name.</summary>
    public BulkObservableCollection<PrincipalRowViewModel> Allowed { get; } = [];

    /// <summary>Passwords are never cached (wins over <see cref="Allowed"/>); sorted by name.</summary>
    public BulkObservableCollection<PrincipalRowViewModel> Denied { get; } = [];

    /// <summary>Accounts whose passwords are on the controller.</summary>
    public BulkObservableCollection<RevealedAccountRowViewModel> Revealed { get; } = [];

    /// <summary>What Add offers.</summary>
    public IReadOnlyList<ObjectKind> AddKinds { get; } = [ObjectKind.User, ObjectKind.Group, ObjectKind.Computer];

    public string Explanation => Context.Localizer[L.RareTabs.Explanation];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveAllowedCommand), nameof(OpenAllowedCommand))]
    public partial PrincipalRowViewModel? SelectedAllowed { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveDeniedCommand), nameof(OpenDeniedCommand))]
    public partial PrincipalRowViewModel? SelectedDenied { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CopyRevealedCommand), nameof(OpenRevealedCommand))]
    public partial RevealedAccountRowViewModel? SelectedRevealed { get; set; }

    /// <summary>Why the allowed list cannot be changed, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditAllowed))]
    [NotifyCanExecuteChangedFor(nameof(AddAllowedCommand), nameof(RemoveAllowedCommand))]
    public partial string? AllowedReadOnlyReason { get; private set; }

    /// <summary>Why the denied list cannot be changed, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditDenied))]
    [NotifyCanExecuteChangedFor(nameof(AddDeniedCommand), nameof(RemoveDeniedCommand))]
    public partial string? DeniedReadOnlyReason { get; private set; }

    public bool CanEditAllowed => AllowedReadOnlyReason is null;

    public bool CanEditDenied => DeniedReadOnlyReason is null;

    /// <summary>The policy (0) or the accounts on the controller (<see cref="RevealedListIndex"/>).</summary>
    [ObservableProperty]
    public partial int SelectedListIndex { get; set; }

    /// <summary>What the list of revealed accounts says while it is shown: its read, a failed read, its count.</summary>
    public PageStatusHolder RevealedStatus { get; }

    [ObservableProperty]
    public partial bool IsRevealedLoading { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRevealedEmpty))]
    public partial bool IsRevealedLoaded { get; private set; }

    public bool IsRevealedEmpty => IsRevealedLoaded && Revealed.Count == 0;

    [ObservableProperty]
    public partial string? RevealedError { get; private set; }

    /// <summary>The selected rows of the revealed list (set by the view for multi-select copying).</summary>
    public IList? SelectedRevealedItems
    {
        get => _selectedRevealedItems;
        set
        {
            _selectedRevealedItems = value;
            CopyRevealedCommand.NotifyCanExecuteChanged();
        }
    }

    internal override IEnumerable<string> ReadAttributes => [Attr.RevealOnDemandGroup, Attr.NeverRevealGroup];

    private bool IsSessionCurrent => !_sessionEnded && ReferenceEquals(Context.Services.Sessions.Current, Context.Session);

    /// <summary>Call with the DataGrid's selection of the revealed list after it changed.</summary>
    public void NotifyRevealedSelectionChanged() => CopyRevealedCommand.NotifyCanExecuteChanged();

    public override Task ActivateAsync() =>
        SelectedListIndex == RevealedListIndex && !IsRevealedLoaded && !IsRevealedLoading ? ReadRevealedAsync() : Task.CompletedTask;

    public override void Revert()
    {
        _allowed.RemoveAll(r => r.State == MembershipState.PendingAdd);
        _denied.RemoveAll(r => r.State == MembershipState.PendingAdd);
        foreach (var row in _allowed.Concat(_denied))
        {
            row.State = MembershipState.Unchanged;
        }

        Refresh();
    }

    internal override void Load(DirectoryObject obj)
    {
        _generation++;
        _object = obj;
        IsLoading = false;
        _allowed.Clear();
        _denied.Clear();

        // The revealed list belongs to the previous read: a running one ends without a message.
        _revealedRead = null;
        RevealedStatus.Operation?.Dispose();
        Revealed.ReplaceAll([]);
        SelectedRevealed = null;
        IsRevealedLoading = false;
        IsRevealedLoaded = false;
        RevealedError = null;
        RevealedStatus.SetLasting(null);
        RevealedStatus.SetIdle(null);

        AllowedReadOnlyReason = Context.ReadOnlyReason(Attr.RevealOnDemandGroup);
        DeniedReadOnlyReason = Context.ReadOnlyReason(Attr.NeverRevealGroup);
        Status.SetLasting(null);
        Refresh();
    }

    internal override async Task LoadDetailsAsync(DirectoryObject obj, CancellationToken cancellationToken)
    {
        var generation = _generation;
        IsLoading = true;
        Error = null;
        NotifyEditCommands();
        try
        {
            var session = Context.Session;
            var (allowedRows, deniedRows) = await Task.Run(
                async () =>
                {
                    var allowedDns = await DirectoryLookup.AllValuesAsync(session, obj, Attr.RevealOnDemandGroup, cancellationToken).ConfigureAwait(false);
                    var deniedDns = await DirectoryLookup.AllValuesAsync(session, obj, Attr.NeverRevealGroup, cancellationToken).ConfigureAwait(false);
                    var found = await DirectoryLookup.ReadManyAsync(session, allowedDns.Concat(deniedDns), PrincipalAttributes, cancellationToken)
                        .ConfigureAwait(false);
                    return (Rows(allowedDns, found), Rows(deniedDns, found));
                },
                cancellationToken).ConfigureAwait(true);
            if (generation != _generation)
            {
                return;
            }

            _allowed.AddRange(allowedRows);
            _denied.AddRange(deniedRows);
            Refresh();
        }
        catch (DirectoryException ex) when (generation == _generation)
        {
            Error = Context.Services.Errors.Translate(ex);
            SetReadFailed(Error, ResultCode.Of(ex), Context.Reload);
        }
        catch (DirectoryException)
        {
            // A replaced read failed.
        }
        finally
        {
            if (generation == _generation)
            {
                IsLoading = false;
                NotifyEditCommands();
            }
        }

        if (generation == _generation && SelectedListIndex == RevealedListIndex && Error is null)
        {
            await ReadRevealedAsync(cancellationToken).ConfigureAwait(true);
        }
    }

    internal override IEnumerable<BatchOperation> GetOperations()
    {
        var operations = new List<BatchOperation>();
        Add(Attr.RevealOnDemandGroup, _allowed);
        Add(Attr.NeverRevealGroup, _denied);
        return operations;

        void Add(string attribute, List<PrincipalRowViewModel> rows)
        {
            // AddValues renders templates: DNs may contain braces (CN={GUID}), so they are escaped.
            string[] adds = [.. rows.Where(r => r.State == MembershipState.PendingAdd).Select(r => TemplateLiteral.Escape(r.Dn))];
            if (adds.Length > 0)
            {
                operations.Add(new AddValuesOperation(attribute, adds));
            }

            string[] removes = [.. rows.Where(r => r.State == MembershipState.PendingRemove).Select(r => r.Dn)];
            if (removes.Length > 0)
            {
                operations.Add(new RemoveValuesOperation(attribute, removes));
            }
        }
    }

    internal override void EndSession()
    {
        _sessionEnded = true;
        RevealedStatus.Operation?.Dispose();
        NotifyEditCommands();
        RefreshRevealedCommand.NotifyCanExecuteChanged();
    }

    internal override void EndOperations()
    {
        base.EndOperations();
        RevealedStatus.Operation?.Dispose();
    }

    protected override bool ComputeHasChanges() => _allowed.Concat(_denied).Any(r => r.State != MembershipState.Unchanged);

    protected override bool ComputeHasErrors() => false;

    [RelayCommand(CanExecute = nameof(CanAddAllowed))]
    private Task AddAllowedAsync() => AddAsync(_allowed, confirmRisky: true);

    private bool CanAddAllowed() => CanEditAllowed && !IsLoading && IsSessionCurrent;

    [RelayCommand(CanExecute = nameof(CanAddDenied))]
    private Task AddDeniedAsync() => AddAsync(_denied, confirmRisky: false);

    private bool CanAddDenied() => CanEditDenied && !IsLoading && IsSessionCurrent;

    [RelayCommand(CanExecute = nameof(CanRemoveAllowed))]
    private Task RemoveAllowedAsync() => RemoveAsync(_allowed, SelectedAllowed, confirmDefault: false);

    private bool CanRemoveAllowed() => CanEditAllowed && SelectedAllowed is not null && IsSessionCurrent;

    [RelayCommand(CanExecute = nameof(CanRemoveDenied))]
    private Task RemoveDeniedAsync() => RemoveAsync(_denied, SelectedDenied, confirmDefault: true);

    private bool CanRemoveDenied() => CanEditDenied && SelectedDenied is not null && IsSessionCurrent;

    [RelayCommand(CanExecute = nameof(CanOpenAllowed))]
    private Task OpenAllowedAsync(PrincipalRowViewModel? row) => OpenAsync(row ?? SelectedAllowed);

    private bool CanOpenAllowed(PrincipalRowViewModel? row) => (row ?? SelectedAllowed) is not null;

    [RelayCommand(CanExecute = nameof(CanOpenDenied))]
    private Task OpenDeniedAsync(PrincipalRowViewModel? row) => OpenAsync(row ?? SelectedDenied);

    private bool CanOpenDenied(PrincipalRowViewModel? row) => (row ?? SelectedDenied) is not null;

    [RelayCommand(CanExecute = nameof(CanOpenRevealed))]
    private Task OpenRevealedAsync(RevealedAccountRowViewModel? row) =>
        (row ?? SelectedRevealed) is { } target ? Context.Services.Dialogs.ShowPropertiesAsync(target.Dn) : Task.CompletedTask;

    private bool CanOpenRevealed(RevealedAccountRowViewModel? row) => (row ?? SelectedRevealed) is not null;

    /// <summary>The names of the selected revealed accounts, one per line.</summary>
    [RelayCommand(CanExecute = nameof(CanCopyRevealed))]
    private void CopyRevealed()
    {
        var selected = RevealedSelection().ToHashSet();
        var names = Revealed.Where(selected.Contains).Select(r => r.Name).ToList();
        var services = Context.Services;
        ClipboardCopy.Values(
            services.Clipboard, services.Notifications, Context.Localizer, names, 0, Environment.NewLine, Context.Localizer[L.Copy.Name]);
    }

    private bool CanCopyRevealed() => RevealedSelection().Any();

    /// <summary>Reads the list of revealed accounts (again).</summary>
    [RelayCommand(CanExecute = nameof(CanRefreshRevealed))]
    private Task RefreshRevealedAsync() => ReadRevealedAsync();

    private bool CanRefreshRevealed() => IsSessionCurrent;

    partial void OnSelectedListIndexChanged(int value)
    {
        Status.Front = value == RevealedListIndex ? RevealedStatus : null;
        if (value == RevealedListIndex && !IsRevealedLoaded && !IsRevealedLoading)
        {
            ReadRevealedAsync().Forget();
        }
    }

    private Task OpenAsync(PrincipalRowViewModel? row) =>
        row is null ? Task.CompletedTask : Context.Services.Dialogs.ShowPropertiesAsync(row.Dn);

    private IEnumerable<RevealedAccountRowViewModel> RevealedSelection()
    {
        if (_selectedRevealedItems is { Count: > 0 } selected)
        {
            return selected.OfType<RevealedAccountRowViewModel>();
        }

        return SelectedRevealed is null ? [] : [SelectedRevealed];
    }

    private async Task AddAsync(List<PrincipalRowViewModel> list, bool confirmRisky)
    {
        var generation = _generation;
        var picked = await Context.Services.Dialogs.PickObjectsAsync(Context.Session, AddKinds, multiSelect: true).ConfigureAwait(true);
        if (picked.Count == 0 || generation != _generation || _object is not { } rodc || !IsSessionCurrent)
        {
            return;
        }

        var restore = new List<PrincipalRowViewModel>();
        var fresh = new List<string>();
        foreach (var dn in picked)
        {
            if (DistinguishedName.AreEqual(dn, rodc.DistinguishedName) || fresh.Any(f => DistinguishedName.AreEqual(f, dn)))
            {
                continue;
            }

            var existing = list.FirstOrDefault(r => DistinguishedName.AreEqual(r.Dn, dn));
            if (existing is null)
            {
                fresh.Add(dn);
            }
            else if (existing.State == MembershipState.PendingRemove)
            {
                restore.Add(existing);
            }
        }

        List<PrincipalRowViewModel> rows;
        try
        {
            var session = Context.Session;
            var found = await Task.Run(() => DirectoryLookup.ReadManyAsync(session, fresh, PrincipalAttributes, CancellationToken.None))
                .ConfigureAwait(true);
            rows = [.. fresh.Select(dn => Row(dn, found, MembershipState.PendingAdd))];
        }
        catch (DirectoryException ex)
        {
            // Without the principals nobody knows whether one is privileged: nothing is staged.
            await Context.Services.Dialogs.ShowErrorAsync(Title, Context.Services.Errors.Translate(ex)).ConfigureAwait(true);
            return;
        }

        if (generation != _generation)
        {
            return;
        }

        var risky = rows.Where(r => r.IsPrivileged || r.IsBroad).Select(r => r.Name).ToList();
        if (confirmRisky && risky.Count > 0 && !await ConfirmAsync(L.RareTabs.ConfirmCache, risky).ConfigureAwait(true))
        {
            return;
        }

        if (generation != _generation)
        {
            return;
        }

        foreach (var row in restore)
        {
            row.State = MembershipState.Unchanged;
        }

        list.AddRange(rows.Where(r => !list.Any(x => DistinguishedName.AreEqual(x.Dn, r.Dn))));
        Refresh();
    }

    private async Task RemoveAsync(List<PrincipalRowViewModel> list, PrincipalRowViewModel? row, bool confirmDefault)
    {
        if (row is null)
        {
            return;
        }

        switch (row.State)
        {
            case MembershipState.PendingAdd:
                list.Remove(row);
                break;
            case MembershipState.PendingRemove:
                row.State = MembershipState.Unchanged;
                break;
            default:
                var generation = _generation;
                if (confirmDefault && row.IsDefaultDeny && !await ConfirmAsync(L.RareTabs.ConfirmRemoveDeny, [row.Name]).ConfigureAwait(true))
                {
                    return;
                }

                if (generation != _generation)
                {
                    return;
                }

                row.State = MembershipState.PendingRemove;
                break;
        }

        Refresh();
    }

    private Task<bool> ConfirmAsync(string messageKey, IReadOnlyList<string> names) =>
        Context.Services.Dialogs.ConfirmAsync(Title, Context.Localizer.Format(messageKey, string.Join(", ", names)), destructive: true);

    private PrincipalRowViewModel Row(string dn, IReadOnlyDictionary<string, DirectoryObject> found, MembershipState state)
    {
        var principal = found.GetValueOrDefault(Lists.DnKey.For(dn));
        var item = principal is null ? DirectoryItem.Unresolved(dn, Context.Localizer) : DirectoryItem.From(principal, Context.Localizer);
        return new PrincipalRowViewModel(item, state, principal);
    }

    private List<PrincipalRowViewModel> Rows(IEnumerable<string> dns, IReadOnlyDictionary<string, DirectoryObject> found) =>
        [.. dns.Select(dn => Row(dn, found, MembershipState.Unchanged))];

    /// <summary>Re-applies sorting, the state and "in both lists" texts and the summary.</summary>
    private void Refresh()
    {
        Mark(_allowed, _denied, L.RareTabs.AlsoDenied);
        Mark(_denied, _allowed, L.RareTabs.AlsoAllowed);

        var comparer = StringComparer.Create(Context.Culture, ignoreCase: true);
        var selectedAllowed = SelectedAllowed;
        var selectedDenied = SelectedDenied;
        Allowed.ReplaceAll(_allowed.OrderBy(r => r.Name, comparer));
        Denied.ReplaceAll(_denied.OrderBy(r => r.Name, comparer));
        SelectedAllowed = selectedAllowed is not null && _allowed.Contains(selectedAllowed) ? selectedAllowed : null;
        SelectedDenied = selectedDenied is not null && _denied.Contains(selectedDenied) ? selectedDenied : null;

        Status.SetIdle(_object is null ? null : Context.Localizer.Format(
            L.RareTabs.Summary,
            _allowed.Count(r => r.State != MembershipState.PendingRemove),
            _denied.Count(r => r.State != MembershipState.PendingRemove)));
        NotifyEditCommands();
        UpdateState();
    }

    private void Mark(List<PrincipalRowViewModel> rows, List<PrincipalRowViewModel> others, string bothKey)
    {
        foreach (var row in rows)
        {
            row.StatusText = row.State switch
            {
                MembershipState.PendingAdd => Context.Localizer[L.RareTabs.PendingAdd],
                MembershipState.PendingRemove => Context.Localizer[L.RareTabs.PendingRemove],
                _ => string.Empty,
            };
            var both = row.State != MembershipState.PendingRemove
                && others.Any(o => o.State != MembershipState.PendingRemove && DistinguishedName.AreEqual(o.Dn, row.Dn));
            row.BothText = both ? Context.Localizer[bothKey] : string.Empty;
        }
    }

    private void NotifyEditCommands()
    {
        AddAllowedCommand.NotifyCanExecuteChanged();
        AddDeniedCommand.NotifyCanExecuteChanged();
        RemoveAllowedCommand.NotifyCanExecuteChanged();
        RemoveDeniedCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Reads <c>msDS-RevealedList</c> with the names, batch by batch: an operation of that list (<see cref="RevealedStatus"/>)
    /// that the operator can stop. A newer read or a fresh read of the object replaces a running one.
    /// </summary>
    private async Task ReadRevealedAsync(CancellationToken sheetRead = default)
    {
        if (_object is not { } rodc || !IsSessionCurrent)
        {
            return;
        }

        var localizer = Context.Localizer;
        var list = localizer[L.RareTabs.Revealed];
        using var scope = RevealedStatus.Begin(
            localizer.Format(L.PropertySheetStatus.ListReading, list), new PageStatusLog(L.PropertySheetStatus.ListReading));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(scope.Token, sheetRead);
        _revealedRead = scope;
        var token = cancellation.Token;
        IsRevealedLoading = true;
        IsRevealedLoaded = false;
        RevealedError = null;
        RevealedStatus.SetLasting(null);
        SelectedRevealed = null;
        Revealed.ReplaceAll([]);
        try
        {
            var session = Context.Session;
            var batches = RevealedAccountsReader.ReadAsync(session, rodc.DistinguishedName, token).GetAsyncEnumerator(token);
            await using (batches.ConfigureAwait(true))
            {
                while (await Task.Run(async () => await batches.MoveNextAsync().ConfigureAwait(false), token).ConfigureAwait(true))
                {
                    if (!ReferenceEquals(_revealedRead, scope))
                    {
                        return;
                    }

                    Revealed.AddRange(batches.Current.Select(a => new RevealedAccountRowViewModel(a, localizer)));
                }
            }

            if (!ReferenceEquals(_revealedRead, scope))
            {
                return;
            }

            var comparer = StringComparer.Create(Context.Culture, ignoreCase: true);
            Revealed.ReplaceAll(Revealed.OrderBy(r => r.Name, comparer).ToList());
            IsRevealedLoaded = true;

            // The result of the read is the list itself: its count is the summary.
            RevealedStatus.SetIdle(Revealed.Count == 0
                ? localizer[L.RareTabs.RevealedEmpty]
                : localizer.Format(L.RareTabs.RevealedCount, Revealed.Count));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Stopped by the operator: what is shown may be incomplete and Refresh is the way on. Superseded by another
            // read, or ended together with the read of the sheet (which says so itself): nothing to say here.
            if (ReferenceEquals(_revealedRead, scope) && scope.IsCancelling)
            {
                scope.CompleteAttention(
                    localizer.Format(L.PropertySheetStatus.ListStopped, list),
                    new PageStatusLog(L.PropertySheetStatus.ListStopped),
                    new PageStatusAction(localizer[L.Commands.Refresh], RefreshRevealedCommand));
            }
        }
        catch (DirectoryException ex) when (ReferenceEquals(_revealedRead, scope))
        {
            var code = ResultCode.Of(ex);
            RevealedError = Context.Services.Errors.Translate(ex);
            RevealedStatus.SetLasting(PageStatus.Error(
                PageStatusText.Failure(
                    localizer.Format(L.PropertySheetStatus.ListReadFailed, list), RevealedError, localizer[L.Feedback.RetryNext], code),
                new PageStatusLog(L.PropertySheetStatus.ListReadFailed).WithCode(code),
                new PageStatusAction(localizer[L.Common.Retry], RefreshRevealedCommand),
                canClose: false));
        }
        catch (DirectoryException)
        {
            // A replaced read failed.
        }
        finally
        {
            if (ReferenceEquals(_revealedRead, scope))
            {
                _revealedRead = null;
                IsRevealedLoading = false;
            }
        }
    }
}
