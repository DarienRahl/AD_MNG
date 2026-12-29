using AdMng.Core.Batch;
using AdMng.Core.Csv;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Core.Security;
using AdMng.Core.SecurityView;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Helpdesk;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Permissions;
using AdMng.Presentation.PropertySheets;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.SecurityView;

/// <summary>
/// The Security tab of an object, readable and read only (docs/dev/p5-security-view.md): the owner, whether inheritance is
/// disabled, every entry of the DACL with the trustee's name, rights in words, scope, source and marks, the state of the
/// managed settings, a filter, grouping by principal and a CSV export the operator asks for. It is read when the tab is first
/// shown: the entries, then the names, then where the inherited entries come from. All of it stays in memory, in this page.
/// </summary>
public sealed partial class SecurityPageViewModel : HelpdeskPageViewModel
{
    public const string PageKey = L.SecurityView.Page;

    private readonly ICsvCodec _csv;
    private readonly IDirectoryConnector? _connector;
    private string _dn = string.Empty;
    private OperationScope? _reading;
    private bool _activated;

    // What is shown: the last reading and its rows (all of them; Rows are the ones the filter lets through).
    private SecurityViewReading? _shown;
    private List<PermissionEntryRowViewModel> _all = [];

    /// <param name="context">The sheet's context.</param>
    /// <param name="csv">Writes the export.</param>
    /// <param name="connector">
    /// Opens the global catalog of the sheet's DC for the trustees of other domains of the forest; null: they stay SIDs.
    /// </param>
    internal SecurityPageViewModel(FieldContext context, ICsvCodec csv, IDirectoryConnector? connector = null)
        : base(context, PageKey, context.Localizer[L.SecurityView.Page])
    {
        _csv = csv ?? throw new ArgumentNullException(nameof(csv));
        _connector = connector;
        var localizer = context.Localizer;
        AccessChoices =
        [
            new(SecurityAccessFilter.All, localizer[L.SecurityView.AccessAll]),
            new(SecurityAccessFilter.Allow, localizer[L.SecurityView.AccessAllow]),
            new(SecurityAccessFilter.Deny, localizer[L.SecurityView.AccessDeny]),
        ];
        PrincipalChoices = [AllPrincipals()];
    }

    /// <summary>Read only; a mark is about one entry, not about what a person can do in the end.</summary>
    public string Explanation => Context.Localizer[L.SecurityView.Explanation];

    /// <summary>The owner's name (the SID until it is known); null before the read and when no owner came back.</summary>
    [ObservableProperty]
    public partial string? OwnerName { get; private set; }

    [ObservableProperty]
    public partial string? OwnerSid { get; private set; }

    [ObservableProperty]
    public partial PermissionRiskLevel OwnerRiskLevel { get; private set; }

    /// <summary>Why the owner is marked, or null.</summary>
    [ObservableProperty]
    public partial string? OwnerRiskText { get; private set; }

    /// <summary>The DACL is protected: inheritance from the parent is disabled.</summary>
    [ObservableProperty]
    public partial bool IsProtected { get; private set; }

    /// <summary>That inheritance is enabled or disabled; null when no descriptor was read.</summary>
    [ObservableProperty]
    public partial string? InheritanceText { get; private set; }

    /// <summary>What the page says about what it shows (no DACL, a failed name lookup ...).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<SecurityNoteViewModel> Notes { get; private set; } = [];

    /// <summary>The managed settings that apply to the object, with their state.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<SecuritySettingViewModel> Settings { get; private set; } = [];

    /// <summary>The entries of the object that the filter lets through, in DACL order.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PermissionEntryRowViewModel> Rows { get; private set; } = [];

    /// <summary>The same entries by principal; empty unless <see cref="IsGroupedByPrincipal"/>.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PrincipalGroupViewModel> Groups { get; private set; } = [];

    /// <summary>The number of entries of the object, whatever the filter shows.</summary>
    [ObservableProperty]
    public partial int TotalCount { get; private set; }

    /// <summary>
    /// Text looked for in the principal, the name of its object, its SID and the rights; case and diacritics do not matter.
    /// </summary>
    [ObservableProperty]
    public partial string FilterText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial SecurityAccessFilter AccessFilter { get; set; }

    /// <summary>The SID of the only principal shown; null = all.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedPrincipal))]
    public partial string? PrincipalSid { get; set; }

    [ObservableProperty]
    public partial bool ShowInherited { get; set; } = true;

    [ObservableProperty]
    public partial bool RiskyOnly { get; set; }

    [ObservableProperty]
    public partial bool IsGroupedByPrincipal { get; set; }

    /// <summary>The choices of <see cref="AccessFilter"/>.</summary>
    public IReadOnlyList<SecurityAccessChoice> AccessChoices { get; }

    /// <summary>The choices of <see cref="PrincipalSid"/>: all, then every principal of the object by name.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedPrincipal))]
    public partial IReadOnlyList<SecurityPrincipalChoice> PrincipalChoices { get; private set; }

    /// <summary>
    /// <see cref="PrincipalSid"/> as the choice of a list control. A control that loses its selection while the choices
    /// change writes null: that is ignored, so the filter stays as it was.
    /// </summary>
    public SecurityPrincipalChoice? SelectedPrincipal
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

    /// <summary>What the list says when the filters hide every entry; <see cref="EmptyListState.None"/> otherwise.</summary>
    [ObservableProperty]
    public partial EmptyListState EmptyState { get; private set; } = EmptyListState.None;

    internal override IEnumerable<string> ReadAttributes => [];

    public override Task ActivateAsync()
    {
        if (_activated)
        {
            return Task.CompletedTask;
        }

        _activated = true;
        return ReloadAsync();
    }

    public override void Revert()
    {
    }

    internal override void Load(DirectoryObject obj) => _dn = obj.DistinguishedName;

    internal override Task LoadDetailsAsync(DirectoryObject obj, CancellationToken cancellationToken) =>
        _activated ? ReloadAsync(cancellationToken) : Task.CompletedTask;

    internal override IEnumerable<BatchOperation> GetOperations() => [];

    protected override bool ComputeHasChanges() => false;

    protected override bool ComputeHasErrors() => false;

    private protected override async Task ReloadAsync(CancellationToken sheetRead = default)
    {
        if (_dn.Length == 0 || !IsSessionCurrent)
        {
            return;
        }

        using var scope = BeginReading();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(scope.Token, sheetRead);
        _reading = scope;
        var token = cancellation.Token;
        var shown = false;
        var localizer = Context.Localizer;
        IsLoading = true;
        ExportCommand.NotifyCanExecuteChanged();
        Error = null;
        Status.SetLasting(null);
        try
        {
            var session = Context.Session;
            var dn = _dn;

            // The entries first, then the names, then the sources: a slow lookup does not hold the list.
            var (reading, rows) = await Task.Run(
                async () =>
                {
                    var read = await new SecurityViewReader(session).ReadAsync(dn, token).ConfigureAwait(false);
                    return (read, BuildRows(read, localizer, session.Schema));
                },
                token).ConfigureAwait(true);
            if (scope.IsEnded)
            {
                return;
            }

            ShowReading(reading, rows);
            shown = true;

            if (reading.PrincipalSids.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                scope.Report(localizer[L.SecurityView.ReadingNames], log: new PageStatusLog(L.SecurityView.ReadingNames));
                await ShowNamesAsync(session, reading, scope, token).ConfigureAwait(true);
                if (scope.IsEnded)
                {
                    return;
                }
            }

            if (rows.Any(r => r.IsInherited))
            {
                token.ThrowIfCancellationRequested();
                scope.Report(localizer[L.SecurityView.ReadingSources], log: new PageStatusLog(L.SecurityView.ReadingSources));
                await ShowSourcesAsync(session, reading, rows, scope, token).ConfigureAwait(true);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (scope.IsCancelling)
            {
                if (shown)
                {
                    AddNote(localizer[L.SecurityView.NoteIncomplete]);
                }

                scope.Complete(ReadStopped(RefreshCommand));
            }
        }
        catch (Exception ex) when (ex is DirectoryException or InvalidOperationException or ObjectDisposedException)
        {
            if (ReferenceEquals(_reading, scope) && !scope.IsEnded)
            {
                Error = Context.Services.Errors.Translate(ex);
                SetReadFailed(Error, ResultCode.Of(ex), RefreshCommand);
            }
        }
        finally
        {
            if (ReferenceEquals(_reading, scope))
            {
                _reading = null;
                IsLoading = false;
                ExportCommand.NotifyCanExecuteChanged();
                ShowEmptyState();
            }
        }
    }

    private static List<PermissionEntryRowViewModel> BuildRows(SecurityViewReading reading, ILocalizer localizer, ISchemaCatalog schema) =>
        reading.ObjectTypes is { } types
            ? [.. reading.Entries.Select(e => new PermissionEntryRowViewModel(e, localizer, types, schema))]
            : [];

    /// <summary>
    /// Names the trustees and the owner in two steps, so that the names of the sheet's domain are on the page while the global
    /// catalog is asked (a blocked port takes long to say no). The catalog of the sheet's DC (rule 4) is opened only when a
    /// trustee of another domain was not found, read only, and closed at once.
    /// </summary>
    private async Task ShowNamesAsync(IDirectorySession session, SecurityViewReading reading, OperationScope scope, CancellationToken token)
    {
        var localizer = Context.Localizer;
        IDirectorySession? catalog = null;
        Func<CancellationToken, Task<IDirectoryReader?>>? open = null;
        if (_connector is { } connector)
        {
            open = async cancellationToken =>
            {
                catalog = await connector.ConnectGlobalCatalogAsync(session, cancellationToken).ConfigureAwait(false);
                return ReadOnlyDirectoryReader.Of(catalog);
            };
        }

        var resolver = new PrincipalNameResolver(session, open);
        try
        {
            var names = await Task.Run(() => resolver.ResolveDomainAsync(reading.PrincipalSids, reading.DomainSid, token), token)
                .ConfigureAwait(true);
            if (scope.IsEnded)
            {
                return;
            }

            ShowNames(names);
            if (names.DomainLookupFailed)
            {
                AddNote(localizer[L.SecurityView.NoteDomainNames]);
            }

            if (names.CatalogSids.Count == 0)
            {
                return;
            }

            var all = await Task.Run(() => resolver.ResolveCatalogAsync(names, token), token).ConfigureAwait(true);
            if (scope.IsEnded)
            {
                return;
            }

            ShowNames(all);
            if (all.CatalogLookupFailed)
            {
                AddNote(localizer[L.SecurityView.NoteCatalogNames]);
            }
        }
        finally
        {
            if (catalog is { } opened)
            {
                CloseQuietly(opened);
            }
        }
    }

    /// <summary>Closes the catalog session without waiting: a close that hangs must not hold the page.</summary>
    private static void CloseQuietly(IDirectorySession session) => Task.Run(async () =>
    {
        try
        {
            await session.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Closing a read-only session that is gone anyway.
        }
    }).Forget();

    private async Task ShowSourcesAsync(
        IDirectorySession session,
        SecurityViewReading reading,
        List<PermissionEntryRowViewModel> rows,
        OperationScope scope,
        CancellationToken token)
    {
        var localizer = Context.Localizer;
        try
        {
            var sources = await Task.Run(() => new InheritanceSourceFinder(session).FindAsync(reading, token), token).ConfigureAwait(true);
            if (scope.IsEnded)
            {
                return;
            }

            foreach (var row in rows.Where(r => r.IsInherited))
            {
                row.ShowSource(localizer, sources.GetValueOrDefault(row.Position));
            }
        }
        catch (DirectoryException ex) when (!token.IsCancellationRequested && !scope.IsEnded)
        {
            // The list, the names and the marks stay; only where the inherited entries come from is missing.
            AddNote(localizer.Format(L.SecurityView.NoteSources, Context.Services.Errors.Translate(ex)));
        }
    }

    private void ShowReading(SecurityViewReading reading, List<PermissionEntryRowViewModel> rows)
    {
        var localizer = Context.Localizer;
        _shown = reading;
        _all = rows;
        OwnerSid = reading.OwnerSid;
        OwnerName = reading.OwnerSid is { } owner ? SecurityViewText.Principal(localizer, owner, names: null) : null;
        OwnerRiskLevel = reading.OwnerRisk.Level;
        OwnerRiskText = reading.OwnerRisk.Level == PermissionRiskLevel.None
            ? null
            : SecurityViewText.Risk(localizer, reading.OwnerRisk, Context.Schema);
        IsProtected = reading.IsProtected;
        InheritanceText = reading.Status is SecurityViewStatus.Read or SecurityViewStatus.NoDacl
            ? localizer[reading.IsProtected ? L.SecurityView.InheritanceDisabled : L.SecurityView.InheritanceEnabled]
            : null;
        Settings = SettingsOf(localizer, reading.Options);
        Notes = NotesOf(localizer, reading);
        TotalCount = rows.Count;
        ShowPrincipalChoices();
        ApplyFilter();
    }

    private void ShowNames(PrincipalNames names)
    {
        var localizer = Context.Localizer;
        foreach (var row in _all)
        {
            row.ShowName(localizer, names);
        }

        if (OwnerSid is { } owner)
        {
            OwnerName = SecurityViewText.Principal(localizer, owner, names);
        }

        ShowPrincipalChoices();
        ApplyFilter();
    }

    private static IReadOnlyList<SecuritySettingViewModel> SettingsOf(ILocalizer localizer, PermissionOptionReading? options) =>
        options is null
            ? []
            :
            [
                .. Enum.GetValues<PermissionOption>()
                    .Select(o => (Option: o, options[o].State, options[o].Reason))
                    .Where(s => s.State != PermissionOptionState.NotApplicable)
                    .Select(s => new SecuritySettingViewModel(
                        PermissionText.Option(localizer, s.Option),
                        PermissionText.State(localizer, s.State),
                        PermissionText.Reason(localizer, s.Reason))),
            ];

    private static IReadOnlyList<SecurityNoteViewModel> NotesOf(ILocalizer localizer, SecurityViewReading reading)
    {
        var key = reading.Status switch
        {
            SecurityViewStatus.NotFound => L.SecurityView.NoteNotFound,
            SecurityViewStatus.NotReadable => L.SecurityView.NoteNotReadable,
            SecurityViewStatus.Malformed => L.SecurityView.NoteMalformed,
            SecurityViewStatus.NoDacl => L.SecurityView.NoteNoDacl,
            _ => reading.Entries.Count == 0 ? L.SecurityView.NoteEmptyDacl : null,
        };
        return key is null ? [] : [new SecurityNoteViewModel(localizer[key], IsWarning: true)];
    }

    private void AddNote(string text) => Notes = [.. Notes, new SecurityNoteViewModel(text, IsWarning: true)];

    private SecurityPrincipalChoice AllPrincipals() => new(null, Context.Localizer[L.SecurityView.PrincipalAll]);

    private void ShowPrincipalChoices()
    {
        var byName = StringComparer.Create(Context.Localizer.Culture, ignoreCase: true);
        List<SecurityPrincipalChoice> choices =
        [
            AllPrincipals(),
            .. _all.GroupBy(r => r.Sid, StringComparer.OrdinalIgnoreCase)
                .Select(g => new SecurityPrincipalChoice(g.Key, g.First().Principal))
                .OrderBy(c => c.Name, byName)
                .ThenBy(c => c.Sid, StringComparer.Ordinal),
        ];
        var chosen = PrincipalSid;
        PrincipalChoices = choices;

        // A list control may clear the selection when its items change: it is put back when the principal is still there.
        PrincipalSid = chosen is not null && choices.Any(c => string.Equals(c.Sid, chosen, StringComparison.OrdinalIgnoreCase))
            ? chosen
            : null;
    }

    partial void OnFilterTextChanged(string value) => ApplyFilter();

    partial void OnAccessFilterChanged(SecurityAccessFilter value) => ApplyFilter();

    partial void OnPrincipalSidChanged(string? value) => ApplyFilter();

    partial void OnShowInheritedChanged(bool value) => ApplyFilter();

    partial void OnRiskyOnlyChanged(bool value) => ApplyFilter();

    partial void OnIsGroupedByPrincipalChanged(bool value) => ApplyFilter();

    private void ApplyFilter()
    {
        var search = (FilterText ?? string.Empty).Trim();
        var filtered = _all.Where(r => Passes(r, search)).ToList();

        // The same rows keep the same list, so that a selection stays when only texts changed.
        if (!filtered.SequenceEqual(Rows))
        {
            Rows = filtered;
        }

        Groups = IsGroupedByPrincipal ? PrincipalGroupViewModel.Build(filtered, Context.Localizer) : [];
        ShowSummary();
        ShowEmptyState();
        ExportCommand.NotifyCanExecuteChanged();
    }

    /// <summary>"No entry matches the filters" with "Clear filters", once the read ended and there are entries to hide.</summary>
    private void ShowEmptyState() => EmptyState = !IsLoading && _all.Count > 0 && Rows.Count == 0
        ? new EmptyListState(
            Context.Localizer[L.SecurityView.EmptyFiltered],
            ObjectIcon.Query,
            new PageStatusAction(Context.Localizer[L.SecurityView.ClearFilters], ClearFiltersCommand))
        : EmptyListState.None;

    /// <summary>Shows every entry again: the filters as they are when the page is opened (the grouping stays).</summary>
    [RelayCommand]
    private void ClearFilters()
    {
        FilterText = string.Empty;
        AccessFilter = SecurityAccessFilter.All;
        PrincipalSid = null;
        ShowInherited = true;
        RiskyOnly = false;
    }

    private bool Passes(PermissionEntryRowViewModel row, string search)
    {
        var access = AccessFilter switch
        {
            SecurityAccessFilter.Allow => row.Qualifier == AceQualifier.Allow,
            SecurityAccessFilter.Deny => row.Qualifier == AceQualifier.Deny,
            _ => true,
        };
        if (!access
            || (!ShowInherited && row.IsInherited)
            || (RiskyOnly && !row.IsRisky)
            || (PrincipalSid is { } sid && !string.Equals(row.Sid, sid, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        // Folded, not compared by the culture: Polish collation holds ą, ó, ż ... for letters of their own.
        return TextFolding.Contains(row.Principal, search)
            || TextFolding.Contains(row.PrincipalName, search)
            || TextFolding.Contains(row.Sid, search)
            || TextFolding.Contains(row.Rights, search);
    }

    private void ShowSummary()
    {
        if (_shown?.Status != SecurityViewStatus.Read)
        {
            Status.SetIdle(null);
            return;
        }

        var localizer = Context.Localizer;
        Status.SetIdle(Rows.Count == _all.Count
            ? localizer.Format(L.SecurityView.Summary, _all.Count)
            : localizer.Format(L.SecurityView.SummaryFiltered, Rows.Count, _all.Count));
    }

    /// <summary>The rows as shown (the filter applied, in the order of the groups when grouped) to a CSV file.</summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task ExportAsync()
    {
        if (_shown is not { } reading)
        {
            return Task.CompletedTask;
        }

        var localizer = Context.Localizer;
        var shown = IsGroupedByPrincipal ? Groups.SelectMany(g => g.Rows) : Rows;
        var inheritance = localizer[reading.IsProtected ? L.Common.Yes : L.Common.No];
        var rows = shown
            .Select(r => SecurityViewExport.Row(reading.DistinguishedName, OwnerName ?? string.Empty, OwnerSid ?? string.Empty, inheritance, r))
            .ToList();
        return SecurityViewExport.ExportCsvAsync(Context.Services, _csv, reading.Name, rows);
    }

    private bool CanExport() => !IsLoading && Rows.Count > 0;
}
