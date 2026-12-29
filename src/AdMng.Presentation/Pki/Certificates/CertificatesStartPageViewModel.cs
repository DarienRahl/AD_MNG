using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Inventory;
using AdMng.Core.Pki.Issuance;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// <i>Start</i> of the <i>Certyfikaty</i> window (docs/dev/p-certificate-services.md 3.4): the enterprise CAs with their P1 health and
/// the operator's roles per CA, the pending requests, the certificates that expire within the threshold in AD, in the folder and in
/// the CA database, the checks' summary, the operator's enrollment-agent certificates with their expiry, and the buttons <i>Wystaw
/// dla wielu osób…</i> and <i>Utwórz .sig z pliku .pfx…</i> (only while <see cref="OffersSig"/>). It reads the snapshot, the
/// roles, the agent certificates and the checks over what was read (<see cref="ICertificateInventoryService.RunChecksAsync"/>:
/// the CA rows of every CA the operator may read); it is read again when shown after the inventory changed.
/// </summary>
/// <remarks>
/// <b>What the view binds:</b> <c>PageToolbar</c> – the refresh, <see cref="IssueCommand"/>, <see cref="SigFromPfxCommand"/>
/// (shown only while <see cref="OffersSig"/>);
/// <c>PageContent</c> – <see cref="Authorities"/> (<see cref="StartAuthorityRow"/>: name, host, health, roles or reach, pending; its
/// links <see cref="OpenAuthorityCommand"/> and <see cref="OpenPendingCommand"/> take the row), <see cref="NoAuthoritiesText"/> while
/// <see cref="HasNoAuthorities"/>; <see cref="ExpiringHeading"/> with <see cref="ExpiringDirectoryText"/>
/// (<see cref="OpenDirectoryCommand"/>), <see cref="ExpiringFolderText"/> (<see cref="OpenFolderCommand"/>) and
/// <see cref="ExpiringCaText"/> (<see cref="OpenCaDatabaseCommand"/>); <see cref="ChecksText"/> (<see cref="OpenChecksCommand"/>);
/// <see cref="Agents"/> (<see cref="StartAgentRow"/>) or <see cref="AgentNote"/>.
/// </remarks>
public sealed partial class CertificatesStartPageViewModel : CertificatesPageBase
{
    private PkiSnapshot? _snapshot;
    private IReadOnlyList<PkiCheckRow> _checks = [];
    private Dictionary<CaTarget, CaRolesRead> _roles = [];
    private IReadOnlyList<EnrollmentAgentCandidate>? _agents;
    private EnrollmentAgentCandidate? _chosenAgent;
    private string? _rememberedAgent;
    private bool _caRead;
    private bool _directoryRead;
    private bool _folderRead;
    private bool _stale;

    /// <param name="services">The window's services.</param>
    /// <param name="navigate">Shows another page of the window.</param>
    public CertificatesStartPageViewModel(CertificatesServices services, Action<PkiPageRequest>? navigate = null)
        : base(services, PkiPageKind.Start, navigate)
    {
        Services.Inventory.Changed += OnInventoryChanged;
    }

    /// <summary>The enterprise CAs of the forest.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoAuthorities))]
    public partial IReadOnlyList<StartAuthorityRow> Authorities { get; private set; } = [];

    /// <summary>The forest has no enterprise CA (after a read).</summary>
    public bool HasNoAuthorities => HasLoaded && Authorities.Count == 0;

    public string NoAuthoritiesText => Localizer[L.CertificatesWindow.StartNoAuthorities];

    /// <summary>"Wygasające w ciągu 30 dni".</summary>
    public string ExpiringHeading => Localizer.Format(L.CertificatesWindow.StartExpiring, Services.WarningDays);

    /// <summary>"W katalogu: 2" / "W katalogu: jeszcze nie odczytano".</summary>
    [ObservableProperty]
    public partial string ExpiringDirectoryText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string ExpiringFolderText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string ExpiringCaText { get; private set; } = string.Empty;

    /// <summary>The checks' summary ("Błędy: 0, ostrzeżenia: 3, informacje: 1").</summary>
    [ObservableProperty]
    public partial string ChecksText { get; private set; } = string.Empty;

    /// <summary>The operator's enrollment-agent certificates, the one the wizard chooses by itself first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<StartAgentRow> Agents { get; private set; } = [];

    /// <summary>Why no agent certificate is listed (none in the stores, none readable here), else empty.</summary>
    [ObservableProperty]
    public partial string AgentNote { get; private set; } = string.Empty;

    /// <summary><i>Wystaw dla wielu osób…</i>.</summary>
    [RelayCommand]
    private void Issue() => NavigateTo(new PkiPageRequest(PkiPageKind.Issue));

    /// <summary><i>Wystaw certyfikat…</i> (from a request file or for a server).</summary>
    [RelayCommand]
    private void RequestCertificate() => NavigateTo(new PkiPageRequest(PkiPageKind.Request));

    /// <summary>
    /// The page offers <i>Utwórz .sig z pliku .pfx…</i> (<see cref="CertificateFeatures.SigFiles"/>); the view shows nothing of
    /// it otherwise.
    /// </summary>
    public bool OffersSig => Services.Features.SigFiles;

    /// <summary><i>Utwórz .sig z pliku .pfx…</i>.</summary>
    [RelayCommand(CanExecute = nameof(OffersSig))]
    private void SigFromPfx() => NavigateTo(new PkiPageRequest(PkiPageKind.SigFromPfx));

    /// <summary><i>Kontrole</i>.</summary>
    [RelayCommand]
    private void OpenChecks() => NavigateTo(new PkiPageRequest(PkiPageKind.Checks));

    /// <summary><i>W katalogu</i>.</summary>
    [RelayCommand]
    private void OpenDirectory() => NavigateTo(new PkiPageRequest(PkiPageKind.InDirectory));

    /// <summary><i>W folderze</i>.</summary>
    [RelayCommand]
    private void OpenFolder() => NavigateTo(new PkiPageRequest(PkiPageKind.InFolder));

    /// <summary><i>W bazie urzędu</i> (the issued certificates).</summary>
    [RelayCommand]
    private void OpenCaDatabase() => NavigateTo(new PkiPageRequest(PkiPageKind.CaDatabase) { View = CaView.Issued });

    /// <summary>The CA on <i>Usługi kluczy publicznych</i>.</summary>
    [RelayCommand]
    private void OpenAuthority(StartAuthorityRow? row)
    {
        if (row is not null)
        {
            NavigateTo(new PkiPageRequest(PkiPageKind.Overview) { CaDn = row.CaDn });
        }
    }

    /// <summary>The CA's pending requests on <i>W bazie urzędu</i>.</summary>
    [RelayCommand]
    private void OpenPending(StartAuthorityRow? row)
    {
        if (row is not null)
        {
            NavigateTo(new PkiPageRequest(PkiPageKind.CaDatabase) { CaDn = row.CaDn, View = CaView.Pending });
        }
    }

    protected override bool NeedsReload => _stale;

    protected override async Task LoadCoreAsync(IDirectorySession session, CancellationToken cancellationToken)
    {
        _stale = false;
        var refresh = IsRefresh;
        var snapshot = await Services.Pki.Snapshot.GetAsync(false, null, cancellationToken).ConfigureAwait(true);
        var roles = new Dictionary<CaTarget, CaRolesRead>();
        var reachable = Services.Ca.Availability.State == CaClientState.Available;
        if (reachable)
        {
            foreach (var ca in snapshot.EnterpriseCas.Select(CaTarget.Of).OfType<CaTarget>().Distinct())
            {
                try
                {
                    roles[ca] = new CaRolesRead(await Services.Ca.GetRolesAsync(ca, refresh, cancellationToken).ConfigureAwait(true), null);
                }
                catch (CertificateAuthorityException ex)
                {
                    roles[ca] = new CaRolesRead(null, Services.Errors.Translate(ex));
                }
            }
        }

        IReadOnlyList<EnrollmentAgentCandidate>? agents = null;
        EnrollmentAgentCandidate? chosen = null;
        _rememberedAgent = Services.Settings.Current.Pki.EnrollmentAgentThumbprint;
        try
        {
            agents = await Services.Issuance.GetAgentsAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is DirectoryException or InvalidOperationException or System.Security.Cryptography.CryptographicException)
        {
            // The certificates are one part of the page: it says that they cannot be read and shows the rest.
        }

        if (agents is { Count: > 0 })
        {
            try
            {
                var account = await Services.Lookups.GetOperatorAsync(session, cancellationToken).ConfigureAwait(true);
                chosen = EnrollmentAgentSelection.Choose(agents, _rememberedAgent, account.Mail, account.UserPrincipalName);
            }
            catch (DirectoryException)
            {
                // Without the operator's account no certificate is marked as the automatic choice.
            }
        }

        var checks = await Services.Inventory.RunChecksAsync(cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        _snapshot = snapshot;
        _roles = roles;
        _agents = agents;
        _chosenAgent = chosen;
        _checks = checks;
        _caRead = reachable && roles.Values.Any(r => r.Roles is { } read && CaPermissions.CanReadDatabase(read));
        _directoryRead = Services.Inventory.DirectoryRows is not null && Services.Inventory.DirectoryBaseDn is null;
        _folderRead = Services.Inventory.FolderRows is not null;
        Build();
    }

    protected override void OnClear()
    {
        _snapshot = null;
        _checks = [];
        _roles = [];
        _agents = null;
        _chosenAgent = null;
        Authorities = [];
        Agents = [];
        AgentNote = string.Empty;
        ExpiringDirectoryText = ExpiringFolderText = ExpiringCaText = ChecksText = string.Empty;
        SetSummary(string.Empty);
    }

    protected override void RefreshCommands() => OnPropertyChanged(nameof(HasNoAuthorities));

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        OnPropertyChanged(nameof(NoAuthoritiesText));
        OnPropertyChanged(nameof(ExpiringHeading));
        if (_snapshot is not null)
        {
            Build();
        }
    }

    /// <summary>
    /// The thresholds: the health of the CAs is judged again at once; a new expiry threshold reads the page again (the base). Another
    /// remembered agent certificate (the wizard's choice) is read when the page is shown next.
    /// </summary>
    protected override void OnSettingsChanged()
    {
        base.OnSettingsChanged();
        if (!string.Equals(_rememberedAgent, Services.Settings.Current.Pki.EnrollmentAgentThumbprint, StringComparison.OrdinalIgnoreCase))
        {
            _stale = true;
        }

        OnPropertyChanged(nameof(ExpiringHeading));
        if (_snapshot is not null)
        {
            Build();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Services.Inventory.Changed -= OnInventoryChanged;
        }
    }

    /// <summary>The page's texts from what the read gave (again after a language switch).</summary>
    private void Build()
    {
        if (_snapshot is not { } snapshot)
        {
            return;
        }

        var now = Services.Time.GetUtcNow();
        var health = PkiHealth.Evaluate(snapshot, Services.Settings.Current.Pki.Thresholds(), now, Services.Pki.Snapshot.HttpResults);
        var availability = Services.Ca.Availability;
        var pending = _checks.Where(c => c.Kind == PkiCheckKind.PendingRequests && c.Ca is not null)
            .GroupBy(c => c.Ca!)
            .ToDictionary(g => g.Key, g => g.Count());
        Authorities = [.. snapshot.EnterpriseCas.Select(ca => AuthorityRow(ca, health, availability, pending))];

        ExpiringDirectoryText = Localizer.Format(L.CertificatesInventory.StateTotal, Localizer[L.CertificatesWindow.PageKey(PkiPageKind.InDirectory)], Count(_directoryRead, PkiCheckKind.ExpiringInDirectory));
        ExpiringFolderText = Localizer.Format(L.CertificatesInventory.StateTotal, Localizer[L.CertificatesWindow.PageKey(PkiPageKind.InFolder)], Count(_folderRead, PkiCheckKind.ExpiringInFolder));
        ExpiringCaText = Localizer.Format(L.CertificatesInventory.StateTotal, Localizer[L.CertificatesWindow.PageKey(PkiPageKind.CaDatabase)], Count(_caRead, PkiCheckKind.ExpiringInCaDatabase));
        ChecksText = _checks.Count == 0
            ? Localizer[L.CertificatesInventory.ChecksNone]
            : Localizer.Format(
                L.CertificatesInventory.CheckCounts,
                _checks.Count(c => c.Severity == IssueSeverity.Error),
                _checks.Count(c => c.Severity == IssueSeverity.Warning),
                _checks.Count(c => c.Severity == IssueSeverity.Info));

        if (_agents is not { } agents)
        {
            Agents = [];
            AgentNote = Localizer[L.CertificatesWindow.StartAgentUnavailable];
        }
        else
        {
            var ordered = _chosenAgent is { } chosen ? [chosen, .. agents.Where(a => !ReferenceEquals(a, chosen))] : agents;
            Agents = [.. ordered.Select(a => new StartAgentRow(
                Localizer.Format(
                    L.CertificatesWindow.StartAgentRow,
                    CertificateTexts.Name(a.Certificate.Subject),
                    PkiDisplay.Day(Localizer, a.Certificate.NotAfter),
                    CertificateTexts.Days(Localizer, CertificateStates.DaysLeft(a.Certificate, now))),
                ReferenceEquals(a, _chosenAgent),
                ReferenceEquals(a, _chosenAgent) ? Localizer[L.CertificatesWindow.StartAgentChosen] : string.Empty,
                CertificateStates.DaysLeft(a.Certificate, now) is { } days && days <= Services.WarningDays))];
            AgentNote = agents.Count == 0 ? Localizer[L.CertificatesWindow.StartAgentNone] : string.Empty;
        }

        SetSummary(Localizer.Format(L.CertificatesWindow.StartSummary, Authorities.Count, pending.Values.Sum()));
        OnPropertyChanged(nameof(HasNoAuthorities));
    }

    private string Count(bool read, PkiCheckKind kind) => read
        ? _checks.Count(c => c.Kind == kind).ToString("N0", Localizer.Culture)
        : Localizer[L.CertificatesWindow.StartNotRead];

    private StartAuthorityRow AuthorityRow(
        PkiEnrollmentService ca, IReadOnlyList<PkiHealthRow> health, CaClientAvailability availability, IReadOnlyDictionary<CaTarget, int> pending)
    {
        var status = CertificateTexts.CaHealth(health, ca.ObjectGuid);
        var target = CaTarget.Of(ca);
        string rolesText;
        int? pendingCount = null;
        if (availability.State != CaClientState.Available || target is null)
        {
            var reach = availability is { State: CaClientState.NeedsWindowsAccount, AccountName: { } account }
                ? Localizer.Format(L.CertificatesCa.NeedsWindowsAccountNamed, account)
                : Localizer.Format(L.CertificatesWindow.StartReach, Localizer[L.CertificatesCa.ClientStateKey(availability.State)]);
            rolesText = reach;
        }
        else if (_roles.TryGetValue(target, out var read) && read.Roles is { } roles)
        {
            var names = L.CertificatesCa.Roles.Where(r => (roles & r) == r).Select(r => Localizer[L.CertificatesCa.RoleKey(r)]).ToList();
            rolesText = Localizer.Format(L.CertificatesWindow.StartRoles, names.Count == 0 ? Localizer[L.CertificatesWindow.StartNoRoles] : string.Join(", ", names));
            if (CaPermissions.CanReadDatabase(roles))
            {
                pendingCount = pending.GetValueOrDefault(target);
            }
        }
        else
        {
            rolesText = Localizer.Format(L.CertificatesWindow.StartRolesFailed, _roles.GetValueOrDefault(target)?.Error ?? Localizer[L.Pki.None]);
        }

        return new StartAuthorityRow(
            ca.Dn,
            ca.DisplayName ?? ca.Name,
            ca.HostName ?? string.Empty,
            status,
            PkiDisplay.Status(Localizer, status),
            rolesText,
            pendingCount,
            pendingCount is { } count ? Localizer.Format(L.CertificatesWindow.StartPending, count) : string.Empty);
    }

    /// <summary>The inventory read or dropped rows: the counts are read again when the page is shown next.</summary>
    private void OnInventoryChanged(object? sender, EventArgs e) => _stale = true;

    /// <summary>The roles of one CA as read: the roles, or why they could not be read.</summary>
    private sealed record CaRolesRead(CaRoles? Roles, string? Error)
    {
        /// <summary>The roles only (never the error text).</summary>
        public override string ToString() => $"{nameof(CaRolesRead)}({Roles?.ToString() ?? "unread"})";
    }
}

/// <summary>
/// An enterprise CA on <i>Start</i> (3.4): its name and host, the P1 health of its certificate and CRLs, the operator's roles (or
/// whether the CA can be reached from the window) and its pending requests. <see cref="ToString"/> prints the health only.
/// </summary>
public sealed class StartAuthorityRow(
    string caDn, string name, string host, PkiHealthStatus health, string healthText, string rolesText, int? pendingCount, string pendingText)
{
    /// <summary>The enrollment service's DN (the links to the overview and the CA database).</summary>
    public string CaDn { get; } = caDn;

    public string Name { get; } = name;

    public string Host { get; } = host;

    public PkiHealthStatus Health { get; } = health;

    /// <summary><i>OK</i>, <i>Wygasa</i>…</summary>
    public string HealthText { get; } = healthText;

    /// <summary>"Twoje role: …", or why the CA cannot be reached from this window.</summary>
    public string RolesText { get; } = rolesText;

    /// <summary>The pending requests, null when the CA's database was not read.</summary>
    public int? PendingCount { get; } = pendingCount;

    /// <summary>"Oczekujące żądania: 2", empty when not read.</summary>
    public string PendingText { get; } = pendingText;

    /// <summary>The CA has pending requests (the link is shown).</summary>
    public bool HasPending => PendingCount > 0;

    /// <summary>The health only.</summary>
    public override string ToString() => $"{nameof(StartAuthorityRow)}({Health}, pending {PendingCount?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-"})";
}

/// <summary>An enrollment-agent certificate on <i>Start</i>: its text, whether the wizard chooses it, whether it expires soon. <see cref="ToString"/> prints flags only.</summary>
public sealed class StartAgentRow(string text, bool isChosen, string chosenText, bool isExpiring)
{
    /// <summary>"Jan Operator – ważny do 01.02.2027 (pozostało dni: 120)".</summary>
    public string Text { get; } = text;

    /// <summary>The wizard chooses this certificate by itself.</summary>
    public bool IsChosen { get; } = isChosen;

    /// <summary><i>wybierany automatycznie</i>, else empty.</summary>
    public string ChosenText { get; } = chosenText;

    /// <summary>Within the expiry threshold, or expired.</summary>
    public bool IsExpiring { get; } = isExpiring;

    /// <summary>Flags only.</summary>
    public override string ToString() => $"{nameof(StartAgentRow)}(chosen {IsChosen}, expiring {IsExpiring})";
}
