using System.ComponentModel;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.GroupSync;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.PrivilegedAccess;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Extraction;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Filters;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.PasteList;
using AdMng.Presentation.Services;
using AdMng.Presentation.Views;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.GroupSync;

/// <summary>Step of the group synchronisation.</summary>
public enum GroupSyncStep
{
    /// <summary>The group, the source of the wanted members and the object types.</summary>
    Setup,

    /// <summary>The difference: what to add, what is not in the source, what stays and why, what was not resolved.</summary>
    Comparison,

    /// <summary>The change plan.</summary>
    Preview,
}

/// <summary>Where the wanted members come from.</summary>
public enum GroupSyncSourceKind
{
    /// <summary>A pasted list or a file, looked up as in "Paste a list".</summary>
    List,

    /// <summary>A query: a container, with an LDAP filter or saved filters.</summary>
    Container,

    /// <summary>A query: a saved view.</summary>
    SavedView,
}

/// <summary>
/// "Synchronise group members" (README phase 3, design note docs/dev/p3-group-sync.md 11): one group, the wanted members from
/// a list or a query, the difference to its direct members, and the change of that difference as single add and remove member
/// steps through a <see cref="Changes.ChangePlanPreviewViewModel"/> (rule 5): preview, execution, results and undo.
/// <c>member</c> is never replaced; removing is off by default.
/// </summary>
/// <remarks>
/// <para><b>One status line</b> (<see cref="Status"/>): reading the group, comparing and checking the changes (each with Stop),
/// why nothing came of it. While the list is shown the line is that of the list (<see cref="List"/>), while the plan is shown
/// that of the preview (<see cref="PageStatusHolder.Front"/>).</para>
/// <para><b>A comparison is old</b> as soon as the group, the source, a query choice, the list, its choices, the types or a
/// saved view or filter it used changes, after an execution and when the session ends: it is dropped with the acknowledgement,
/// and going on needs a new one. A comparison that was stopped or failed leaves none.</para>
/// <para>The list, the typed filter, the members, the comparison and the plan are in memory only (rule 1): nothing is saved in
/// the settings, and nothing but message keys and counts reaches the diagnostic log.</para>
/// <para>Members are UI-thread members; the reads run off the UI thread.</para>
/// </remarks>
public sealed partial class GroupSyncViewModel : WindowViewModelBase, IHasPageStatus
{
    private readonly BatchEngines _engines;
    private readonly ViewLibrary _views;
    private readonly FilterLibrary _filters;
    private readonly ExtractionRequestFactory _requests;

    // Set while the window fills its own controls: their change handlers do nothing then.
    private bool _applying;

    // The group as read; null while none is chosen, or it could not be read.
    private GroupSyncTarget? _target;

    // Counts the group reads: a later choice of a group makes an earlier read say nothing.
    private int _groupReads;

    public GroupSyncViewModel(DialogServices services, BatchEngines engines, ViewLibrary views, FilterLibrary filters, BasketService basket)
        : base(services)
    {
        _engines = engines ?? throw new ArgumentNullException(nameof(engines));
        _views = views ?? throw new ArgumentNullException(nameof(views));
        _filters = filters ?? throw new ArgumentNullException(nameof(filters));
        _requests = new ExtractionRequestFactory(views, filters);
        Status = new PageStatusHolder(Localizer, services.Dispatcher, services.Lists.StatusLog);

        // The list is a window of its own inside this one; both sources use the same object types, users only at first.
        List = new PasteListViewModel(services, basket);
        List.IncludeComputers = List.IncludeGroups = List.IncludeContacts = false;

        _applying = true;
        IncludeUsers = true;
        Scope = SearchScope.Subtree;
        TypedFilter = string.Empty;
        RefreshOptions();
        _applying = false;

        List.PropertyChanged += OnListPropertyChanged;
        List.ResultsChanged += OnListResultsChanged;
        List.Status.PropertyChanged += OnListStatusChanged;
        _views.Changed += OnLibraryChanged;
        _filters.Changed += OnLibraryChanged;
        UpdateLasting();
        UpdateFront();
    }

    public override string WindowTitle => Localizer[L.GroupSync.Title];

    /// <summary>
    /// The group the window starts with (<em>Synchronise members…</em> of a group); null: the operator chooses one.
    /// </summary>
    public string? StartGroupDn { get; init; }

    /// <summary>Reads the group the window was opened for, if any.</summary>
    public override Task InitializeAsync() => StartGroupDn is { } dn ? SelectGroupAsync(dn) : Task.CompletedTask;

    /// <summary>What the window says in its one status line (see the remarks of the class).</summary>
    public PageStatusHolder Status { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSetupStep), nameof(IsComparisonStep), nameof(IsPreviewStep), nameof(CanEdit), nameof(CanChangeTypes), nameof(CanChangeSource))]
    public partial GroupSyncStep Step { get; private set; }

    public bool IsSetupStep => Step == GroupSyncStep.Setup;

    public bool IsComparisonStep => Step == GroupSyncStep.Comparison;

    public bool IsPreviewStep => Step == GroupSyncStep.Preview;

    /// <summary>The group is being read.</summary>
    [ObservableProperty]
    public partial bool IsReadingGroup { get; private set; }

    /// <summary>The group, its members and the query are being read and compared.</summary>
    [ObservableProperty]
    public partial bool IsComparing { get; private set; }

    /// <summary><em>Next</em> is checking the changes.</summary>
    [ObservableProperty]
    public partial bool IsPlanning { get; private set; }

    public bool IsBusy => IsReadingGroup || IsComparing || IsPlanning;

    /// <summary>
    /// The choices of the Setup and Comparison steps can be changed; the type boxes follow <see cref="CanChangeTypes"/> and
    /// the source <see cref="CanChangeSource"/>.
    /// </summary>
    public bool CanEdit => !IsComparing && !IsPlanning && !IsSessionEnded && Session is not null && Step != GroupSyncStep.Preview;

    /// <summary>
    /// The type boxes can be changed: as <see cref="CanEdit"/>, but not while the list is looked up, because other types would
    /// throw that lookup away.
    /// </summary>
    public bool CanChangeTypes => CanEdit && !List.IsFinding;

    /// <summary>
    /// The source can be changed: as <see cref="CanEdit"/>, but not while the list is looked up or a file is read. The status
    /// line is the list's only while the list is shown, so another source would leave that work with no progress and no Stop.
    /// </summary>
    public bool CanChangeSource => CanEdit && !List.Status.IsWorking;

    // The group ------------------------------------------------------------------------------------------------------

    /// <summary>The chosen group; null while none is chosen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GroupText))]
    public partial string? GroupDn { get; private set; }

    /// <summary>The group was read: it can be compared.</summary>
    public bool HasGroup => _target is not null;

    public string GroupText => _target?.Name
        ?? (GroupDn is { } dn && DistinguishedName.TryParse(dn, out var name) && !name.IsRoot ? name.Name : Localizer[L.GroupSync.NotChosen]);

    /// <summary>Where the group lies; empty without one.</summary>
    public string GroupLocation => _target is { } target ? PasteListText.Location(target.DistinguishedName) : string.Empty;

    public GroupSyncPrivilegeLevel PrivilegeLevel => _target?.Privilege.Level ?? GroupSyncPrivilegeLevel.None;

    /// <summary>What the group gives, itself or through a group that contains it; null for an ordinary group.</summary>
    public string? PrivilegeWarning
    {
        get
        {
            if (_target is not { Privilege.Level: not GroupSyncPrivilegeLevel.None } target)
            {
                return null;
            }

            var privilege = target.Privilege;
            var privileged = privilege.Level == GroupSyncPrivilegeLevel.Privileged;

            // Privileged by adminCount alone: the right of the catalogue entry, if there is one, is a smaller one.
            if (privileged && !(PrivilegedGroupCatalog.Find(privilege.CatalogId)?.DefaultLevel >= Core.PrivilegedAccess.PrivilegeLevel.High))
            {
                return Localizer.Format(L.GroupSync.PrivilegedAdminCount, target.Name);
            }

            return privilege.ThroughGroup is { } through
                ? Localizer.Format(privileged ? L.GroupSync.PrivilegedThrough : L.GroupSync.SensitiveThrough, target.Name, through)
                : Localizer.Format(privileged ? L.GroupSync.PrivilegedDirect : L.GroupSync.SensitiveDirect, target.Name);
        }
    }

    // The source -------------------------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial IReadOnlyList<Option<GroupSyncSourceKind>> SourceKinds { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsListSource), nameof(IsContainerSource), nameof(IsSavedViewSource))]
    public partial GroupSyncSourceKind SourceKind { get; set; }

    public bool IsListSource => SourceKind == GroupSyncSourceKind.List;

    public bool IsContainerSource => SourceKind == GroupSyncSourceKind.Container;

    public bool IsSavedViewSource => SourceKind == GroupSyncSourceKind.SavedView;

    /// <summary>The list source: paste, file, column, Find and the choice of candidates. It lives with this window.</summary>
    public PasteListViewModel List { get; }

    /// <summary>The container of a container source; null while none is chosen.</summary>
    [ObservableProperty]
    public partial string? ContainerDn { get; set; }

    public string ContainerText => ContainerDn is { } dn ? AddressResolver.ToDisplayPath(dn) : Localizer[L.GroupSync.NotChosen];

    [ObservableProperty]
    public partial IReadOnlyList<Option<SearchScope>> Scopes { get; private set; } = [];

    /// <summary>The container alone or with all sub-OUs.</summary>
    [ObservableProperty]
    public partial SearchScope Scope { get; set; }

    /// <summary>An LDAP filter of a container source, as typed; empty for none.</summary>
    [ObservableProperty]
    public partial string TypedFilter { get; set; }

    /// <summary>The typed filter is not a filter; null when it is, or empty.</summary>
    [ObservableProperty]
    public partial string? FilterError { get; private set; }

    /// <summary>The saved filters of a container source.</summary>
    public BulkObservableCollection<ExtractionSavedFilterViewModel> SavedFilterChoices { get; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<Option<string>> SavedViews { get; private set; } = [];

    [ObservableProperty]
    public partial string? SelectedViewId { get; set; }

    // Both sources ---------------------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial bool IncludeUsers { get; set; }

    [ObservableProperty]
    public partial bool IncludeComputers { get; set; }

    [ObservableProperty]
    public partial bool IncludeGroups { get; set; }

    [ObservableProperty]
    public partial bool IncludeContacts { get; set; }

    /// <summary>The object types of the source; members of other types are never removed.</summary>
    public ExtractionObjectTypes Types =>
        (IncludeUsers ? ExtractionObjectTypes.Users : 0)
        | (IncludeComputers ? ExtractionObjectTypes.Computers : 0)
        | (IncludeGroups ? ExtractionObjectTypes.Groups : 0)
        | (IncludeContacts ? ExtractionObjectTypes.Contacts : 0);

    /// <summary>A query source reads enabled accounts only (off: a disabled member of the source must not look unwanted).</summary>
    [ObservableProperty]
    public partial bool EnabledOnly { get; set; }

    /// <summary>Counts and choices only: no name, DN or filter.</summary>
    public override string ToString() => $"GroupSyncViewModel({Step}, {SourceKind}, {_allRows.Count} rows)";

    // Commands -------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The list has no lookup of its rows yet: <em>Find</em> is what comes next on the Setup step (and what Enter does there).
    /// </summary>
    public bool IsFindNext => IsSetupStep && IsListSource && List.LookupState == PasteListLookupState.NotRun;

    /// <summary><em>Compare</em> is what comes next on the Setup step (and what Enter does there).</summary>
    public bool IsCompareNext => IsSetupStep && !IsFindNext;

    private bool CanPick() => CanEdit;

    [RelayCommand(CanExecute = nameof(CanPick))]
    private async Task PickGroupAsync()
    {
        if (Session is not { } session)
        {
            return;
        }

        var picked = await Services.Dialogs.PickObjectsAsync(session, [ObjectKind.Group], multiSelect: false).ConfigureAwait(true);
        if (picked is [var dn, ..] && !IsSessionEnded && !IsDisposed)
        {
            await SelectGroupAsync(dn).ConfigureAwait(true);
        }
    }

    [RelayCommand(CanExecute = nameof(CanPick))]
    private async Task PickContainerAsync()
    {
        if (Session is not { } session)
        {
            return;
        }

        var dn = await Services.Dialogs.PickContainerAsync(session, ContainerDn).ConfigureAwait(true);
        if (dn is not null && CanEdit && !IsDisposed)
        {
            ContainerDn = dn;
        }
    }

    /// <summary>
    /// Chooses the group and reads it with its privilege. A DN that is no group of this domain leaves none. A later call
    /// replaces a read that still runs.
    /// </summary>
    public async Task SelectGroupAsync(string distinguishedName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(distinguishedName);
        if (!CanEdit || IsDisposed || Session is not { } session)
        {
            return;
        }

        var read = ++_groupReads;
        DropComparison();
        SetTarget(null);
        GroupDn = distinguishedName;

        using var reading = Status.Begin(Localizer[L.GroupSync.ReadingGroup], new PageStatusLog(L.GroupSync.ReadingGroup));
        var token = reading.Token;
        IsReadingGroup = true;
        try
        {
            var target = await Task.Run(() => GroupSyncReader.ReadTargetAsync(session, distinguishedName, token), token).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            if (read != _groupReads || IsDisposed || reading.IsEnded || !ReferenceEquals(Session, session))
            {
                return;
            }

            if (target is null)
            {
                GroupDn = null;
                reading.CompleteAttention(Localizer[L.GroupSync.NotAGroup], new PageStatusLog(L.GroupSync.NotAGroup));
                return;
            }

            SetTarget(target);
            reading.Complete(null);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || IsSessionEnded))
        {
            // Stopped by the operator: no group. Replaced, closed or the session ended: nothing to say.
            if (read == _groupReads && !IsDisposed && !IsSessionEnded && reading.IsCancelling)
            {
                GroupDn = null;
                reading.CompleteAttention(Localizer[L.GroupSync.ReadGroupStopped], new PageStatusLog(L.GroupSync.ReadGroupStopped));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (read == _groupReads)
            {
                GroupDn = null;
                var code = ResultCode.Of(ex);
                reading.CompleteError(
                    PageStatusText.Failure(Localizer[L.GroupSync.ReadGroupFailed], Errors.Translate(ex), null, code),
                    new PageStatusLog(L.GroupSync.ReadGroupFailed).WithCode(code));
            }
        }
        finally
        {
            if (read == _groupReads)
            {
                IsReadingGroup = false;
            }
        }
    }

    private void SetTarget(GroupSyncTarget? target)
    {
        _target = target;
        OnPropertyChanged(nameof(HasGroup));
        OnPropertyChanged(nameof(GroupText));
        OnPropertyChanged(nameof(GroupLocation));
        OnPropertyChanged(nameof(PrivilegeLevel));
        OnPropertyChanged(nameof(PrivilegeWarning));
        NotifyCommands();
    }

    // Choices ----------------------------------------------------------------------------------------------------------

    partial void OnSourceKindChanged(GroupSyncSourceKind value)
    {
        ChoicesChanged();
        UpdateFront();
    }

    partial void OnContainerDnChanged(string? value)
    {
        OnPropertyChanged(nameof(ContainerText));
        ChoicesChanged();
    }

    partial void OnScopeChanged(SearchScope value) => ChoicesChanged();

    partial void OnTypedFilterChanged(string value)
    {
        var typed = value?.Trim() ?? string.Empty;
        FilterError = typed.Length == 0 || LdapFilter.Validate(LdapFilter.Wrap(typed)) is null ? null : Localizer[L.Views.InvalidFilter];
        ChoicesChanged();
    }

    partial void OnSelectedViewIdChanged(string? value) => ChoicesChanged();

    partial void OnIncludeUsersChanged(bool value) => TypesChanged();

    partial void OnIncludeComputersChanged(bool value) => TypesChanged();

    partial void OnIncludeGroupsChanged(bool value) => TypesChanged();

    partial void OnIncludeContactsChanged(bool value) => TypesChanged();

    partial void OnEnabledOnlyChanged(bool value) => ChoicesChanged();

    private void TypesChanged()
    {
        OnPropertyChanged(nameof(Types));
        if (_applying)
        {
            return;
        }

        // The list looks up the same types, so that a member of a type it does not look for is never taken for unwanted.
        List.IncludeUsers = IncludeUsers;
        List.IncludeComputers = IncludeComputers;
        List.IncludeGroups = IncludeGroups;
        List.IncludeContacts = IncludeContacts;
        ChoicesChanged();
    }

    private void ChoicesChanged()
    {
        if (_applying || IsDisposed)
        {
            return;
        }

        DropComparison();
        NotifyCommands();
    }

    private void OnSavedFilterChoiceChanged(object? sender, PropertyChangedEventArgs e) => ChoicesChanged();

    private void OnListPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            // The list has its own type boxes: the window follows them.
            case nameof(PasteListViewModel.IncludeUsers):
                IncludeUsers = List.IncludeUsers;
                break;
            case nameof(PasteListViewModel.IncludeComputers):
                IncludeComputers = List.IncludeComputers;
                break;
            case nameof(PasteListViewModel.IncludeGroups):
                IncludeGroups = List.IncludeGroups;
                break;
            case nameof(PasteListViewModel.IncludeContacts):
                IncludeContacts = List.IncludeContacts;
                break;
            // What was compared with the former list says nothing about the one that comes: it goes before it arrives.
            case nameof(PasteListViewModel.IsBeingReplaced):
                if (List.IsBeingReplaced && IsListSource)
                {
                    ChoicesChanged();
                }

                NotifyCommands();
                break;
            case nameof(PasteListViewModel.IsFinding):
                OnPropertyChanged(nameof(CanChangeTypes));
                NotifyCommands();
                break;
        }
    }

    private void OnListStatusChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PageStatusHolder.IsWorking))
        {
            OnPropertyChanged(nameof(CanChangeSource));
        }
    }

    private void OnListResultsChanged(object? sender, EventArgs e)
    {
        if (IsListSource)
        {
            ChoicesChanged();
        }

        NotifyCommands();
    }

    // Options ------------------------------------------------------------------------------------------------------------

    private void RefreshOptions()
    {
        SourceKinds =
        [
            new(GroupSyncSourceKind.List, Localizer[L.GroupSync.SourceList]),
            new(GroupSyncSourceKind.Container, Localizer[L.GroupSync.SourceContainer]),
            new(GroupSyncSourceKind.SavedView, Localizer[L.GroupSync.SourceSavedView]),
        ];
        Scopes =
        [
            new(SearchScope.OneLevel, Localizer[DisplayNames.ScopeKey(SearchScope.OneLevel)]),
            new(SearchScope.Subtree, Localizer[DisplayNames.ScopeKey(SearchScope.Subtree)]),
        ];
        UpdateViewOptions();
        UpdateSavedFilterOptions();
        UpdateResultFilters();

        // A combo box loses its selection when its items are replaced: it reads the value again.
        OnPropertyChanged(nameof(SourceKind));
        OnPropertyChanged(nameof(Scope));
    }

    private void UpdateViewOptions()
    {
        var selected = SelectedViewId;
        var options = _views.SavedViews
            .OrderBy(v => v.Name, StringComparer.Create(Localizer.Culture, ignoreCase: true))
            .Select(v => new Option<string>(v.Id, v.Name))
            .ToList();
        if (selected is not null && _views.FindView(selected) is null)
        {
            options.Insert(0, new Option<string>(selected, Localizer[L.Extraction.MissingView]));
        }

        SavedViews = options;

        // A combo box clears its selection when its items are replaced.
        SelectedViewId = selected;
        OnPropertyChanged(nameof(SelectedViewId));
    }

    private IReadOnlyList<string> SelectedFilterIds() => [.. SavedFilterChoices.Where(f => f.IsSelected).Select(f => f.Id)];

    private void UpdateSavedFilterOptions()
    {
        var selected = SelectedFilterIds().ToHashSet(StringComparer.Ordinal);
        foreach (var choice in SavedFilterChoices)
        {
            choice.PropertyChanged -= OnSavedFilterChoiceChanged;
        }

        var choices = _filters.Filters
            .OrderBy(f => f.Name, StringComparer.Create(Localizer.Culture, ignoreCase: true))
            .Select(f => new ExtractionSavedFilterViewModel(f.Id, f.Name, isMissing: false, selected.Contains(f.Id)))
            .Concat(selected.Where(id => _filters.Find(id) is null)
                .Order(StringComparer.Ordinal)
                .Select(id => new ExtractionSavedFilterViewModel(id, Localizer[L.Extraction.MissingFilter], isMissing: true, isSelected: true)))
            .ToList();
        foreach (var choice in choices)
        {
            choice.PropertyChanged += OnSavedFilterChoiceChanged;
        }

        SavedFilterChoices.ReplaceAll(choices);
    }

    // Views and filters are shared by every window: a query source that used one that changed is read again.
    private void OnLibraryChanged(object? sender, EventArgs e) => _ = Services.Dispatcher.RunAsync(() =>
    {
        if (IsDisposed)
        {
            return;
        }

        _applying = true;
        UpdateViewOptions();
        UpdateSavedFilterOptions();
        _applying = false;
        if (!IsListSource && _signature is { } signature && !string.Equals(signature, QuerySignature(), StringComparison.Ordinal))
        {
            DropComparison();
        }

        NotifyCommands();
    });

    // State ------------------------------------------------------------------------------------------------------------

    /// <summary>Cancel (also Esc): the same close as the title bar's.</summary>
    [RelayCommand]
    private Task CancelAsync() => CloseAfterAskingAsync();

    partial void OnStepChanged(GroupSyncStep value)
    {
        UpdateFront();
        UpdateLasting();
        UpdateSummary();
        OnPropertyChanged(nameof(CanRemoveMissing));
        NotifyCommands();
    }

    partial void OnIsReadingGroupChanged(bool value) => BusyChanged();

    partial void OnIsComparingChanged(bool value) => BusyChanged();

    partial void OnIsPlanningChanged(bool value) => BusyChanged();

    private void BusyChanged()
    {
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(CanChangeTypes));
        OnPropertyChanged(nameof(CanChangeSource));
        OnPropertyChanged(nameof(CanRemoveMissing));
        NotifyCommands();
    }

    private void NotifyCommands()
    {
        OnPropertyChanged(nameof(IsFindNext));
        OnPropertyChanged(nameof(IsCompareNext));
        PickGroupCommand.NotifyCanExecuteChanged();
        PickContainerCommand.NotifyCanExecuteChanged();
        CompareCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
        BackCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The line of the window: the preview's while the plan is shown, the list's while the list is.</summary>
    private void UpdateFront() => Status.Front = IsDisposed ? null
        : Preview?.Status ?? (IsSetupStep && IsListSource && !IsSessionEnded ? List.Status : null);

    /// <summary>The summary of the comparison while it is shown.</summary>
    private void UpdateSummary() => Status.SetIdle(IsComparisonStep ? Summary : null);

    /// <summary>
    /// The state of the window that lasts: its session ended, or there is none. None while the plan is shown: the line is the
    /// preview's then, which says itself that its session ended.
    /// </summary>
    private void UpdateLasting() => Status.SetLasting(Preview is not null
        ? null
        : SessionEndedStatus ?? (Session is null ? PageStatus.Error(NoSessionMessage, new PageStatusLog(L.Errors.NotConnected), canClose: false) : null));

    protected override void OnSessionEnded()
    {
        // A read or a check that still runs says nothing any more.
        _groupReads++;
        IsReadingGroup = false;
        Status.Operation?.Dispose();

        // A plan that was never executed goes with what was read; a window that wrote keeps its results (and says what).
        if (Preview is { Result: null, IsExecutingStep: false, ChangedDirectory: false })
        {
            ClosePreview();
            Step = GroupSyncStep.Setup;
        }

        SetTarget(null);
        GroupDn = null;
        ContainerDn = null;
        DropComparison();
        UpdateFront();
        UpdateLasting();
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(CanChangeTypes));
        OnPropertyChanged(nameof(CanChangeSource));
        NotifyCommands();
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        _applying = true;
        RefreshOptions();
        _applying = false;
        if (FilterError is not null)
        {
            FilterError = Localizer[L.Views.InvalidFilter];
        }

        RefreshComparisonTexts();
        OnPropertyChanged(nameof(GroupText));
        OnPropertyChanged(nameof(ContainerText));
        OnPropertyChanged(nameof(PrivilegeWarning));
        UpdateSummary();
        UpdateLasting();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _groupReads++;
            Status.Operation?.Dispose();
            Status.Front = null;
            ClosePreview();
            List.PropertyChanged -= OnListPropertyChanged;
            List.ResultsChanged -= OnListResultsChanged;
            List.Status.PropertyChanged -= OnListStatusChanged;
            List.Dispose();
            _views.Changed -= OnLibraryChanged;
            _filters.Changed -= OnLibraryChanged;
            foreach (var choice in SavedFilterChoices)
            {
                choice.PropertyChanged -= OnSavedFilterChoiceChanged;
            }

            // What was read lives only as long as the window.
            _applying = true;
            _target = null;
            ForgetComparison();
            TypedFilter = string.Empty;
            ContainerDn = null;
            GroupDn = null;
        }

        base.Dispose(disposing);
    }
}
