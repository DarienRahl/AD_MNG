using System.Globalization;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Inventory;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// <i>W bazie urzędu</i> (docs/dev/p-certificate-services.md 3.5): the database of one enterprise CA – <i>Wystawione</i>,
/// <i>Oczekujące</i>, <i>Nieudane</i>, <i>Odwołane</i> or every disposition –, filtered on the CA (requester, template, expiry,
/// submission time, request ID, serial number) and streamed in batches into the list, with the operator's roles on that CA and the
/// actions they allow: approve, deny, revoke, release a hold, publish a CRL (change plans, rule 5). The requesters are resolved to
/// accounts, so that a row can open the person. Read when the page is first shown, again with F5, another CA, another view or an
/// applied filter; a request of <i>Start</i>, <i>Kontrole</i>, <i>W katalogu</i> or <i>Wyniki</i> selects what it names. Everything
/// lives in memory only (rule 1).
/// </summary>
/// <remarks>
/// <b>What the view binds</b> besides <see cref="CertificatesPageBase"/>: <c>PageToolbar</c> – <see cref="Authorities"/> /
/// <see cref="SelectedAuthority"/>, <see cref="Views"/> / <see cref="SelectedView"/>, <see cref="RolesText"/>, the filters
/// (<see cref="RequesterFilter"/>, <see cref="Templates"/> / <see cref="SelectedTemplate"/>, <see cref="ExpiresInDaysFilter"/> –
/// enabled while <see cref="CanFilterByExpiry"/> –, <see cref="SubmittedFromDate"/>, <see cref="SubmittedToDate"/>,
/// <see cref="RequestIdFilter"/>, <see cref="SerialNumberFilter"/>, <see cref="FilterError"/>) with
/// <see cref="ApplyFiltersCommand"/> (Enter) and <see cref="ClearFiltersCommand"/>, the refresh, the actions
/// (<see cref="ApproveCommand"/>, <see cref="DenyCommand"/>, <see cref="RevokeCommand"/>, <see cref="UnrevokeCommand"/>,
/// <see cref="PublishCrlCommand"/>, <see cref="PublishDeltaCrlCommand"/>, each with its <c>…DisabledReason</c> as the tooltip,
/// <c>ToolTipService.ShowOnDisabled</c>). <c>PageContent</c> – the text filter <see cref="FilterText"/> with
/// <see cref="ShownText"/>, the grid of <see cref="Rows"/> (<see cref="SelectedRow"/>; the view hands a multi-selection to
/// <see cref="SetSelection"/>), the row commands (<see cref="OpenAccountCommand"/> – Enter, double-click –,
/// <see cref="ShowInTreeCommand"/>, <see cref="ShowHistoryCommand"/>, <see cref="ShowCertificateCommand"/> with
/// <see cref="CertificateDetails"/>, and <see cref="SaveCertificateCommand"/> on issued rows) and, while <see cref="Revocation"/> is not null, the revocation panel
/// (<see cref="CaRevocationViewModel"/>, <see cref="ConfirmRevocationCommand"/>, <see cref="CancelRevocationCommand"/>).
/// </remarks>
public sealed partial class CertificatesCaDatabasePageViewModel : CertificatesPageBase
{
    /// <summary>The longest expiry filter in days.</summary>
    public const int MaxExpiryDays = 36_500;

    /// <summary>
    /// The difference between the clock of the workstation and the CA that a request's <c>SubmittedFrom</c> (<i>Sprawdź w bazie
    /// urzędu</i>) allows for.
    /// </summary>
    public static readonly TimeSpan ClockMargin = TimeSpan.FromMinutes(5);

    private readonly List<CaRequestRowViewModel> _all = [];
    private readonly Dictionary<string, RequesterAccount?> _accounts = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyDictionary<string, string> _templateNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<(string Value, string Name)> _templateValues = [];
    private IReadOnlyList<CaRequestRowViewModel> _selection = [];
    private CaClientAvailability? _availability;
    private CaRoles? _roles;
    private bool _noAuthorities;
    private string? _filterErrorKey;

    // What a request asked for (applied to the CA picker after the CAs are read, to the rows after they arrived).
    private string? _wantedCaDn;

    // The next read picks the CA of signing certificates (a history that names no CA).
    private bool _preferSigningCa;
    private int? _selectRequestId;
    private string? _selectSerial;
    private CaRevocationReason? _pendingRevoke;
    private DateTimeOffset? _submittedFromExact;

    // The page sets its own choices and filters: no read is started for them.
    private bool _applying;

    /// <param name="services">The window's services.</param>
    /// <param name="navigate">Shows another page of the window.</param>
    public CertificatesCaDatabasePageViewModel(CertificatesServices services, Action<PkiPageRequest>? navigate = null)
        : base(services, PkiPageKind.CaDatabase, navigate)
    {
        _applying = true;
        Views = BuildViews();
        SelectedView = Views.First(v => v.View == CaView.Issued);
        Templates = [new CaTemplateChoice(null, Localizer[L.CertificatesCa.AllTemplates])];
        SelectedTemplate = Templates[0];
        _applying = false;
    }

    /// <summary>The rows the text filter keeps, in the CA's order.</summary>
    public BulkObservableCollection<CaRequestRowViewModel> Rows { get; } = [];

    /// <summary>Every row read, whatever the text filter hides.</summary>
    public IReadOnlyList<CaRequestRowViewModel> AllRows => _all;

    /// <summary>The enterprise CAs of the forest.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<CaAuthorityChoice> Authorities { get; private set; } = [];

    /// <summary>The CA whose database is shown; another one reads it.</summary>
    [ObservableProperty]
    public partial CaAuthorityChoice? SelectedAuthority { get; set; }

    /// <summary><i>Wszystkie</i>, <i>Wystawione</i>, <i>Odwołane</i>, <i>Oczekujące</i>, <i>Nieudane</i>.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<CaViewChoice> Views { get; private set; }

    /// <summary>The view; another one reads it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanFilterByExpiry))]
    public partial CaViewChoice? SelectedView { get; set; }

    /// <summary>The templates of the template filter: all, then the ones the CA publishes, then the others.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<CaTemplateChoice> Templates { get; private set; }

    [ObservableProperty]
    public partial CaTemplateChoice? SelectedTemplate { get; set; }

    /// <summary>The exact requester (<c>DOMAIN\name</c>), filtered by the CA.</summary>
    [ObservableProperty]
    public partial string RequesterFilter { get; set; } = string.Empty;

    /// <summary>The serial number of one certificate, filtered by the CA.</summary>
    [ObservableProperty]
    public partial string SerialNumberFilter { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string RequestIdFilter { get; set; } = string.Empty;

    /// <summary><i>Wygasa w ciągu N dni</i> (issued and revoked certificates).</summary>
    [ObservableProperty]
    public partial string ExpiresInDaysFilter { get; set; } = string.Empty;

    [ObservableProperty]
    public partial DateTime? SubmittedFromDate { get; set; }

    [ObservableProperty]
    public partial DateTime? SubmittedToDate { get; set; }

    /// <summary>A literal text filter over the loaded rows (no read).</summary>
    [ObservableProperty]
    public partial string FilterText { get; set; } = string.Empty;

    /// <summary>Why the filters cannot be applied, else empty.</summary>
    [ObservableProperty]
    public partial string FilterError { get; private set; } = string.Empty;

    /// <summary>"Twoje role: …", empty while not read.</summary>
    [ObservableProperty]
    public partial string RolesText { get; private set; } = string.Empty;

    /// <summary>"pokazano 3 z 20" while the text filter hides rows, else empty.</summary>
    [ObservableProperty]
    public partial string ShownText { get; private set; } = string.Empty;

    /// <summary>The row the row commands act on.</summary>
    [ObservableProperty]
    public partial CaRequestRowViewModel? SelectedRow { get; set; }

    /// <summary>Views with certificates can be filtered by their expiry.</summary>
    public bool CanFilterByExpiry => SelectedView?.View is not (CaView.Pending or CaView.Failed);

    /// <summary>The operator's roles on the selected CA, null while not read.</summary>
    public CaRoles? CaRolesRead => _roles;

    /// <summary>A multi-selection of the grid (empty: <see cref="SelectedRow"/> is the selection).</summary>
    public void SetSelection(IReadOnlyList<CaRequestRowViewModel> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        _selection = [.. rows];
        CloseStaleRevocation();
        RefreshActionStates();
    }

    /// <summary>Reads the database again with the filters as entered (Enter in a filter).</summary>
    [RelayCommand(CanExecute = nameof(CanRead))]
    private Task ApplyFiltersAsync() => LoadAsync();

    /// <summary>Removes every filter and reads again.</summary>
    [RelayCommand(CanExecute = nameof(CanRead))]
    private Task ClearFiltersAsync()
    {
        _applying = true;
        ResetFilters();
        _applying = false;
        return LoadAsync();
    }

    protected override bool Apply(PkiPageRequest request)
    {
        var narrows = request.CaDn is not null || request.View is not null || request.RequestId is not null
            || request.RequesterName is not null || request.SubmittedFrom is not null || request.SerialNumber is not null;
        if (!narrows)
        {
            return false;
        }

        _applying = true;
        ResetFilters();
        _wantedCaDn = request.CaDn ?? _wantedCaDn;
        _preferSigningCa = request.CaDn is null && request.RequesterName is not null && request.RequestId is null;

        // The view the request names; without one, a row asked for by its ID, requester, time or serial number is looked for in
        // every disposition (Sprawdź w bazie urzędu, a history), and a CA alone keeps the view.
        var view = request.View ?? (request.RequestId is not null || request.RequesterName is not null
            || request.SubmittedFrom is not null || request.SerialNumber is not null
                ? null
                : SelectedView?.View);
        SelectedView = Views.First(v => v.View == view);
        _selectRequestId = request.RequestId;
        _selectSerial = request.SerialNumber;
        _pendingRevoke = request.Revoke;
        RequestIdFilter = request.RequestId?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        if (request.RequestId is null)
        {
            // A request ID names the row by itself; without one the requester and the serial number narrow the view.
            RequesterFilter = request.RequesterName ?? string.Empty;
            SerialNumberFilter = request.SerialNumber ?? string.Empty;
        }

        if (request.SubmittedFrom is { } from)
        {
            var earliest = from - ClockMargin;
            SubmittedFromDate = TimeZoneInfo.ConvertTime(earliest, Services.Time.LocalTimeZone).Date;
            _submittedFromExact = earliest;
        }

        _applying = false;
        return true;
    }

    protected override async Task LoadCoreAsync(IDirectorySession session, CancellationToken cancellationToken)
    {
        var keep = SelectedRow;
        ClearRows();
        Revocation = null;
        ClearDetails();
        _roles = null;
        _noAuthorities = false;
        _availability = null;
        RolesText = string.Empty;
        _filterErrorKey = null;
        FilterError = string.Empty;
        SetSummary(string.Empty);
        RefreshCommands();

        var snapshot = await Services.Pki.Snapshot.GetAsync(false, null, cancellationToken).ConfigureAwait(true);
        var cas = await Services.Ca.GetCasAsync(cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        if (_preferSigningCa)
        {
            _preferSigningCa = false;
            _wantedCaDn = SigningCa(snapshot, cas)?.EnrollmentServiceDn ?? _wantedCaDn;
        }

        ShowAuthorities(cas);
        if (SelectedAuthority is not { } authority)
        {
            _noAuthorities = true;
            return;
        }

        ShowTemplates(snapshot, authority.Ca);
        _availability = Services.Ca.Availability;
        if (_availability.State != CaClientState.Available)
        {
            return;
        }

        var roles = await Services.Ca.GetRolesAsync(authority.Ca, IsRefresh, cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        _roles = roles;
        ShowRoles();
        RefreshCommands();
        if (!CaPermissions.CanReadDatabase(roles) || BuildQuery() is not { } query)
        {
            return;
        }

        var resolveAccounts = true;
        await foreach (var batch in Services.Ca.ReadAsync(authority.Ca, query, cancellationToken).ConfigureAwait(true))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var now = Services.Time.GetUtcNow();
            var added = batch.Select(r => NewRow(authority.Ca, r, now)).ToList();
            _all.AddRange(added);
            var filter = FilterText;
            Rows.AddRange(added.Where(r => r.Matches(filter)));
            ReportStage(L.CertificatesCa.PageStage, _all.Count);
            if (resolveAccounts)
            {
                resolveAccounts = await ResolveAccountsAsync(session, added, cancellationToken).ConfigureAwait(true);
            }
        }

        UpdateCounts();
        SelectRequested(keep is not null && keep.Ca == authority.Ca ? keep.RequestId : null);
    }

    protected override void OnLoadInterrupted() => UpdateCounts();

    protected override Task RefreshSourcesAsync(CancellationToken cancellationToken) =>
        Services.Pki.Snapshot.GetAsync(true, null, cancellationToken);

    protected override void OnClear()
    {
        _wantedCaDn ??= SelectedAuthority?.Ca.EnrollmentServiceDn;
        _applying = true;
        Authorities = [];
        SelectedAuthority = null;
        Templates = [new CaTemplateChoice(null, Localizer[L.CertificatesCa.AllTemplates])];
        SelectedTemplate = Templates[0];
        _applying = false;
        _templateNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        _templateValues = [];
        _accounts.Clear();
        _roles = null;
        _noAuthorities = false;
        _availability = null;
        RolesText = string.Empty;
        Revocation = null;
        ClearDetails();
        ClearRows();
        SetSummary(string.Empty);
    }

    protected override PageStatus? PageLastingState
    {
        get
        {
            if (_noAuthorities)
            {
                return PageStatus.Attention(
                    Localizer[L.CertificatesWindow.StartNoAuthorities], new PageStatusLog(L.CertificatesWindow.StartNoAuthorities), canClose: false);
            }

            if (_availability is { State: not CaClientState.Available } availability)
            {
                return PageStatus.Attention(
                    AvailabilityText(availability), new PageStatusLog(L.CertificatesCa.ClientStateKey(availability.State)), canClose: false);
            }

            if (_roles is { } roles && !CaPermissions.CanReadDatabase(roles))
            {
                return PageStatus.Attention(
                    Localizer.Format(L.CertificatesCa.PageNoReadRole, RoleNames(roles)),
                    new PageStatusLog(L.CertificatesCa.PageNoReadRole),
                    canClose: false);
            }

            return _filterErrorKey is { } key
                ? PageStatus.Attention(FilterError, new PageStatusLog(key), canClose: false)
                : null;
        }
    }

    protected override void RefreshCommands()
    {
        ApplyFiltersCommand.NotifyCanExecuteChanged();
        ClearFiltersCommand.NotifyCanExecuteChanged();
        RefreshActionStates();
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        var view = SelectedView?.View;
        var template = SelectedTemplate?.Value;
        _applying = true;
        Views = BuildViews();
        SelectedView = Views.First(v => v.View == view);
        BuildTemplateChoices(template);
        _applying = false;
        ShowRoles();
        FilterError = _filterErrorKey is { } key ? Localizer[key] : string.Empty;
        UpdateLasting();
        Revocation?.RefreshTexts();
        RebuildDetails();
        foreach (var row in _all)
        {
            row.RefreshTexts();
        }

        UpdateCounts();
        RefreshActionStates();
    }

    partial void OnSelectedAuthorityChanged(CaAuthorityChoice? value)
    {
        if (!_applying && value is not null)
        {
            _applying = true;
            SelectedTemplate = Templates[0];
            _applying = false;
            ForgetRequested();
            LoadAsync().Forget();
        }
    }

    partial void OnSelectedViewChanged(CaViewChoice? value)
    {
        if (!_applying && value is not null)
        {
            ForgetRequested();
            LoadAsync().Forget();
        }
    }

    partial void OnSubmittedFromDateChanged(DateTime? value) => _submittedFromExact = null;

    partial void OnFilterTextChanged(string value)
    {
        var filter = value;
        Rows.ReplaceAll(_all.Where(r => r.Matches(filter)));
        if (_selection.Count > 0)
        {
            var shown = Rows.ToHashSet();
            _selection = [.. _selection.Where(shown.Contains)];
        }

        if (SelectedRow is { } selected && !selected.Matches(filter))
        {
            SelectedRow = null;
        }

        CloseStaleRevocation();
        UpdateCounts();
        RefreshActionStates();
    }

    partial void OnSelectedRowChanged(CaRequestRowViewModel? value)
    {
        if (value is null)
        {
            _selection = [];
        }

        CloseStaleRevocation();
        ClearDetails();
        RefreshActionStates();
    }

    private string AvailabilityText(CaClientAvailability availability) =>
        availability is { State: CaClientState.NeedsWindowsAccount, AccountName: { } account }
            ? Localizer.Format(L.CertificatesCa.NeedsWindowsAccountNamed, account)
            : Localizer.Format(L.CertificatesWindow.StartReach, Localizer[L.CertificatesCa.ClientStateKey(availability.State)]);

    private string RoleNames(CaRoles roles)
    {
        var names = L.CertificatesCa.Roles.Where(r => (roles & r) == r).Select(r => Localizer[L.CertificatesCa.RoleKey(r)]).ToList();
        return names.Count == 0 ? Localizer[L.CertificatesWindow.StartNoRoles] : string.Join(", ", names);
    }

    private void ShowRoles() =>
        RolesText = _roles is { } roles ? Localizer.Format(L.CertificatesWindow.StartRoles, RoleNames(roles)) : string.Empty;

    private CaViewChoice[] BuildViews() =>
    [
        new(null, Localizer[L.CertificatesCa.PageAllRequests]),
        .. new[] { CaView.Issued, CaView.Revoked, CaView.Pending, CaView.Failed }
            .Select(v => new CaViewChoice(v, Localizer[L.CertificatesCa.ViewKey(v)])),
    ];

    /// <summary>
    /// The CA a person's history is looked for on when the request names none (3.5: history, also from <i>W katalogu</i> and
    /// <i>W folderze</i>): the one shown when it publishes a template fit for signing on behalf of others, else one that publishes
    /// the template used last, else any that publishes such a template (a root CA issues none). Null: the page's usual choice.
    /// </summary>
    private CaTarget? SigningCa(PkiSnapshot snapshot, IReadOnlyList<CaTarget> cas)
    {
        var fits = SigningTemplateFit.Evaluate(snapshot, null).Where(f => f.IsSelectable).ToList();
        var publishing = fits.SelectMany(f => f.Cas).Where(cas.Contains).ToList();
        if (SelectedAuthority?.Ca is { } shown && publishing.Contains(shown))
        {
            return shown;
        }

        var remembered = Services.Settings.Current.Pki.SigningTemplate;
        return fits.Where(f => string.Equals(f.TemplateCn, remembered, StringComparison.OrdinalIgnoreCase)).SelectMany(f => f.Cas).FirstOrDefault(cas.Contains)
            ?? publishing.FirstOrDefault();
    }

    /// <summary>The CA picker from the snapshot's CAs; the wanted or shown CA stays selected, else the first.</summary>
    private void ShowAuthorities(IReadOnlyList<CaTarget> cas)
    {
        var choices = cas.Select(c => new CaAuthorityChoice(c)).ToList();
        var wanted = _wantedCaDn ?? SelectedAuthority?.Ca.EnrollmentServiceDn;
        _wantedCaDn = null;
        _applying = true;
        if (!Authorities.SequenceEqual(choices))
        {
            Authorities = choices;
        }

        SelectedAuthority = Authorities.FirstOrDefault(c => wanted is not null && DistinguishedName.AreEqual(c.Ca.EnrollmentServiceDn, wanted))
            ?? Authorities.FirstOrDefault();
        _applying = false;
    }

    /// <summary>The templates of the forest for the filter and the names of the rows' template column (OID of v2+, name of v1).</summary>
    private void ShowTemplates(PkiSnapshot snapshot, CaTarget ca)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var template in snapshot.Templates)
        {
            var name = template.DisplayName ?? template.Cn;
            names[template.Cn] = name;
            if (template.Oid is { Length: > 0 } oid)
            {
                names[oid] = name;
            }
        }

        _templateNames = names;
        var published = snapshot.EnterpriseCas
            .Where(c => CaTarget.Of(c) == ca)
            .SelectMany(c => c.PublishedTemplates)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        _templateValues =
        [
            .. snapshot.Templates
                .OrderByDescending(t => published.Contains(t.Cn))
                .ThenBy(t => t.DisplayName ?? t.Cn, StringComparer.CurrentCultureIgnoreCase)
                .Select(t => (t.SchemaVersion >= 2 && t.Oid is { Length: > 0 } oid ? oid : t.Cn, t.DisplayName ?? t.Cn)),
        ];
        var chosen = SelectedTemplate?.Value;
        _applying = true;
        BuildTemplateChoices(chosen);
        _applying = false;
    }

    private void BuildTemplateChoices(string? chosen)
    {
        var all = new CaTemplateChoice(null, Localizer[L.CertificatesCa.AllTemplates]);
        Templates = [all, .. _templateValues.Select(t => new CaTemplateChoice(t.Value, t.Name))];
        SelectedTemplate = Templates.FirstOrDefault(t => string.Equals(t.Value, chosen, StringComparison.OrdinalIgnoreCase)) ?? Templates[0];
    }

    private string TemplateName(string? column) =>
        column is null ? string.Empty : _templateNames.TryGetValue(column, out var name) ? name : column;

    private CaRequestRowViewModel NewRow(CaTarget ca, CaRow row, DateTimeOffset now) =>
        new(ca, row, TemplateName(row.Template), Localizer, now, Services.WarningDays);

    /// <summary>
    /// The accounts of the requesters of <paramref name="rows"/> (<see cref="CaRequesterResolver"/> on the global catalog of the
    /// window's DC, else on the window's session; each name once per read). False when the directory cannot be searched: the rows
    /// stay without accounts and the next batch is not asked.
    /// </summary>
    private async Task<bool> ResolveAccountsAsync(IDirectorySession session, IReadOnlyList<CaRequestRowViewModel> rows, CancellationToken cancellationToken)
    {
        var missing = rows.Select(r => r.RequesterName)
            .Where(n => n.Length > 0 && !_accounts.ContainsKey(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (missing.Count > 0)
        {
            try
            {
                var reader = await Services.Lookups.GetForestReaderAsync(session, cancellationToken).ConfigureAwait(true);
                var configuration = session.Info.ConfigurationNamingContext;
                var resolved = await Task.Run(() => CaRequesterResolver.ResolveAsync(reader, configuration, missing, cancellationToken), cancellationToken)
                    .ConfigureAwait(true);
                foreach (var name in missing)
                {
                    _accounts[name] = resolved.GetValueOrDefault(name);
                }
            }
            catch (DirectoryException)
            {
                return false;
            }
        }

        foreach (var row in rows)
        {
            if (row.RequesterName.Length > 0 && _accounts.TryGetValue(row.RequesterName, out var account) && account is not null)
            {
                row.SetAccount(account);
            }
        }

        RefreshActionStates();
        return true;
    }

    /// <summary>
    /// The query of the view with the filters; null when a filter cannot be read (<see cref="FilterError"/> says which).
    /// </summary>
    private CaViewQuery? BuildQuery()
    {
        int? requestId = null;
        if (!string.IsNullOrWhiteSpace(RequestIdFilter))
        {
            if (!int.TryParse(RequestIdFilter.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
            {
                return Refuse(L.CertificatesCa.FilterBadRequestId);
            }

            requestId = id;
        }

        int? days = null;
        if (CanFilterByExpiry && !string.IsNullOrWhiteSpace(ExpiresInDaysFilter))
        {
            if (!int.TryParse(ExpiresInDaysFilter.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n > MaxExpiryDays)
            {
                return Refuse(L.CertificatesCa.FilterBadDays);
            }

            days = n;
        }

        if (SubmittedFromDate is { } first && SubmittedToDate is { } last && first.Date > last.Date)
        {
            return Refuse(L.CertificatesCa.FilterBadDates);
        }

        var now = Services.Time.GetUtcNow();
        var serial = new string([.. SerialNumberFilter.Where(c => !char.IsWhiteSpace(c) && c != ':').Select(char.ToUpperInvariant)]);
        return new CaViewQuery(SelectedView?.View)
        {
            RequestId = requestId,
            SerialNumber = serial.Length > 0 ? serial : null,
            RequesterName = string.IsNullOrWhiteSpace(RequesterFilter) ? null : RequesterFilter.Trim(),
            Template = SelectedTemplate?.Value,
            NotAfterFrom = days is null ? null : now,
            NotAfterTo = days is { } within ? now.AddDays(within) : null,
            SubmittedFrom = _submittedFromExact ?? StartOfDay(SubmittedFromDate),
            SubmittedTo = StartOfDay(SubmittedToDate?.Date.AddDays(1)),
        };
    }

    private CaViewQuery? Refuse(string key)
    {
        _filterErrorKey = key;
        FilterError = Localizer[key];
        UpdateLasting();
        return null;
    }

    private DateTimeOffset? StartOfDay(DateTime? date)
    {
        if (date is not { } day)
        {
            return null;
        }

        var local = DateTime.SpecifyKind(day.Date, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, Services.Time.LocalTimeZone.GetUtcOffset(local));
    }

    private void ResetFilters()
    {
        RequesterFilter = string.Empty;
        SerialNumberFilter = string.Empty;
        RequestIdFilter = string.Empty;
        ExpiresInDaysFilter = string.Empty;
        SubmittedFromDate = null;
        SubmittedToDate = null;
        _submittedFromExact = null;
        FilterText = string.Empty;
        SelectedTemplate = Templates.Count > 0 ? Templates[0] : null;
        ForgetRequested();
    }

    /// <summary>Drops the row a request asked for and its revocation: the operator chose something else.</summary>
    private void ForgetRequested()
    {
        _selectRequestId = null;
        _selectSerial = null;
        _pendingRevoke = null;
    }

    private void ClearRows()
    {
        _all.Clear();
        _selection = [];
        SelectedRow = null;
        Rows.ReplaceAll([]);
        ShownText = string.Empty;
    }

    private void UpdateCounts()
    {
        ShownText = Rows.Count == _all.Count ? string.Empty : Localizer.Format(L.CertificatesInventory.Shown, Rows.Count, _all.Count);
        if (_roles is not { } roles || !CaPermissions.CanReadDatabase(roles))
        {
            SetSummary(string.Empty);
            return;
        }

        var summary = Localizer.Format(L.CertificatesCa.PageSummary, PkiDisplay.Count(Localizer, _all.Count));
        SetSummary(ShownText.Length == 0 ? summary : $"{summary} · {ShownText}");
    }

    /// <summary>What a request named, or the row shown before the read, selected once the rows arrived.</summary>
    private void SelectRequested(int? keep)
    {
        var requestId = _selectRequestId;
        var serial = _selectSerial;
        var revoke = _pendingRevoke;
        _selectRequestId = null;
        _selectSerial = null;
        _pendingRevoke = null;
        CaRequestRowViewModel? row;
        if (requestId is not null || serial is not null)
        {
            row = Rows.FirstOrDefault(r => r.RequestId == requestId)
                ?? Rows.FirstOrDefault(r => serial is not null && r.SerialNumber.Length > 0 && SameSerial(r.SerialNumber, serial));
            if (row is null)
            {
                Status.Show(PageStatus.Attention(Localizer[L.CertificatesCa.PageNotFound], new PageStatusLog(L.CertificatesCa.PageNotFound)));
                return;
            }
        }
        else
        {
            row = keep is { } id ? Rows.FirstOrDefault(r => r.RequestId == id) : null;
        }

        SelectedRow = row;
        if (row is not null && revoke is { } reason)
        {
            OpenRevocation([row], reason);
        }

        // The CA writes a serial number with leading zeros, the certificate's summary may not.
        static bool SameSerial(string left, string right) =>
            string.Equals(left.Trim().TrimStart('0'), right.Trim().TrimStart('0'), StringComparison.OrdinalIgnoreCase);
    }

    private bool CanRead() => HasSession;
}
