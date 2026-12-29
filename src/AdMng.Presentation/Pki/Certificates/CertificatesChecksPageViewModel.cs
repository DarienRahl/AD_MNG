using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Inventory;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// <i>Kontrole</i> (docs/dev/p-certificate-services.md 3.6): the pure rules of <see cref="PkiChecks"/> over the three sources –
/// what <i>W katalogu</i> and <i>W folderze</i> read, the valid and pending rows of the CA databases with their requesters resolved
/// (<see cref="ICertificateInventoryService.RunChecksAsync"/>) – problems first. Each row navigates to its page
/// (<see cref="GoToCommand"/>), many offer an action: <i>Odwołaj…</i> (the certificate on <i>W bazie urzędu</i> with its revocation
/// – nothing is revoked before the preview, rule 5), <i>Utwórz .sig…</i> (only while <see cref="OffersSig"/>, as is the check
/// of a <c>.pfx</c> without one), <i>Wystaw ponownie…</i>, <i>Otwórz folder</i>, <i>Otwórz konto</i>.
/// </summary>
/// <remarks>
/// <para>When the page is first shown it checks what was read so far (and the CA databases); <see cref="CheckAllCommand"/>
/// (<i>Sprawdź wszystko</i>) first reads the sources that were not read – the certificates of the whole domain (also when <i>W
/// katalogu</i> read one container only) and the folder of the settings – and <see cref="MissingText"/> says which were left out or
/// read in part. F5 (<see cref="CertificatesPageBase.RefreshCommand"/>, <i>Sprawdź</i>) checks again over what was read; the page
/// checks again by itself when it is shown after another page read more.</para>
/// <para><b>What the view binds:</b> <c>PageToolbar</c> – the refresh (<see cref="RefreshLabel"/>), <see cref="CheckAllCommand"/>,
/// the filter box (<see cref="FilterText"/>), the severity filter (<see cref="SeverityOptions"/>, <see cref="SelectedSeverity"/>);
/// <c>PageContent</c> – <see cref="CountsText"/>, <see cref="MissingText"/> (a note while not empty), <see cref="Rows"/>
/// (<see cref="PkiCheckRowViewModel"/>: severity, title, details, page) with <see cref="SelectedRow"/>; Enter or a double-click is
/// <see cref="GoToCommand"/>; the row commands take the row as parameter, or the selected row.</para>
/// </remarks>
public sealed partial class CertificatesChecksPageViewModel : CertificatesPageBase
{
    private readonly List<PkiCheckRowViewModel> _all = [];
    private bool _readMissing;
    private bool _stale;

    /// <param name="services">The window's services.</param>
    /// <param name="navigate">Shows another page of the window.</param>
    public CertificatesChecksPageViewModel(CertificatesServices services, Action<PkiPageRequest>? navigate = null)
        : base(services, PkiPageKind.Checks, navigate)
    {
        SeverityOptions = BuildSeverityOptions();
        SelectedSeverity = SeverityOptions[0];
        Services.Inventory.Changed += OnInventoryChanged;
    }

    /// <summary>
    /// The page offers <i>Utwórz .sig…</i> (<see cref="CertificateFeatures.SigFiles"/>); the view shows nothing of it
    /// otherwise.
    /// </summary>
    public bool OffersSig => Services.Features.SigFiles;

    /// <summary>The rows the filters let through, problems first.</summary>
    public BulkObservableCollection<PkiCheckRowViewModel> Rows { get; } = [];

    /// <summary>Every row of the last check.</summary>
    public IReadOnlyList<PkiCheckRowViewModel> AllRows => _all;

    /// <summary>The selected row.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GoToCommand), nameof(RevokeCommand), nameof(CreateSigCommand), nameof(ReissueCommand),
        nameof(OpenFolderCommand), nameof(OpenAccountCommand))]
    public partial PkiCheckRowViewModel? SelectedRow { get; set; }

    /// <summary>The literal text filter.</summary>
    [ObservableProperty]
    public partial string FilterText { get; set; } = string.Empty;

    /// <summary>The severities the list can be filtered to (the first: all).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<Option<IssueSeverity?>> SeverityOptions { get; private set; }

    /// <summary>The severity filter. A combo box writes null back while <see cref="SeverityOptions"/> is replaced; the reads allow it.</summary>
    [ObservableProperty]
    public partial Option<IssueSeverity?> SelectedSeverity { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CountsText))]
    public partial int ErrorCount { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CountsText))]
    public partial int WarningCount { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CountsText))]
    public partial int InfoCount { get; private set; }

    /// <summary>"Błędy: 1, ostrzeżenia: 3, informacje: 2" / "Żadna kontrola niczego nie wykazała."; empty before the first check.</summary>
    public string CountsText => !HasLoaded ? string.Empty
        : _all.Count == 0 ? Localizer[L.CertificatesInventory.ChecksNone]
        : Localizer.Format(L.CertificatesInventory.CheckCounts, ErrorCount, WarningCount, InfoCount);

    /// <summary>The sources the last check did not read (<i>Nie sprawdzono: W katalogu. „Sprawdź wszystko” najpierw je odczyta.</i>), else empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMissing))]
    public partial string MissingText { get; private set; } = string.Empty;

    public bool HasMissing => MissingText.Length > 0;

    /// <summary><i>Sprawdź</i>.</summary>
    public override string RefreshLabel => Localizer[L.CertificatesInventory.ChecksRun];

    /// <summary><i>Sprawdź wszystko</i>: reads the certificates of the domain and the folder of the settings when they were not read, then checks.</summary>
    [RelayCommand(CanExecute = nameof(CanCheck))]
    private Task CheckAllAsync()
    {
        _readMissing = true;
        return LoadAsync();
    }

    /// <summary><i>Przejdź do strony</i> (Enter, double-click): the row's page, pointed at what it names.</summary>
    [RelayCommand(CanExecute = nameof(CanGoTo))]
    private void GoTo(PkiCheckRowViewModel? row)
    {
        if ((row ?? SelectedRow) is { } target)
        {
            NavigateTo(RequestOf(target));
        }
    }

    /// <summary><i>Odwołaj…</i>: the certificate on <i>W bazie urzędu</i>, whose revocation opens with the suggested reason (the preview decides).</summary>
    [RelayCommand(CanExecute = nameof(CanRevoke))]
    private void Revoke(PkiCheckRowViewModel? row)
    {
        if ((row ?? SelectedRow) is { CanRevoke: true } target)
        {
            NavigateTo(new PkiPageRequest(PkiPageKind.CaDatabase)
            {
                CaDn = target.Row.Ca?.EnrollmentServiceDn,
                View = CaView.Issued,
                RequestId = target.Row.RequestId,
                SerialNumber = target.Row.SerialNumber,
                Revoke = target.SuggestedReason,
            });
        }
    }

    /// <summary><i>Utwórz .sig…</i> of a <c>.pfx</c> without <c>.sig</c>.</summary>
    [RelayCommand(CanExecute = nameof(CanCreateSig))]
    private void CreateSig(PkiCheckRowViewModel? row)
    {
        if (OffersSig && (row ?? SelectedRow) is { CanCreateSig: true } target)
        {
            NavigateTo(new PkiPageRequest(PkiPageKind.SigFromPfx) { Path = target.Row.Path });
        }
    }

    /// <summary><i>Wystaw ponownie…</i>: the wizard with the expiring certificate's account.</summary>
    [RelayCommand(CanExecute = nameof(CanReissue))]
    private void Reissue(PkiCheckRowViewModel? row)
    {
        if ((row ?? SelectedRow) is { CanReissue: true } target)
        {
            NavigateTo(new PkiPageRequest(PkiPageKind.Issue) { People = [target.Row.AccountDn!] });
        }
    }

    /// <summary><i>Otwórz folder</i>: Explorer with the row's file or folder selected.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenFolder))]
    private void OpenFolder(PkiCheckRowViewModel? row)
    {
        if ((row ?? SelectedRow) is { CanOpenFolder: true } target)
        {
            CertificatePageActions.ShowInFolder(this, Services, target.Row.Path);
        }
    }

    /// <summary><i>Otwórz konto</i>: the properties of the row's account.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenAccount))]
    private Task OpenAccountAsync(PkiCheckRowViewModel? row) =>
        (row ?? SelectedRow)?.Row.AccountDn is { } dn ? Services.Ui.Dialogs.ShowPropertiesAsync(dn) : Task.CompletedTask;

    /// <summary>The page a row navigates to, pointed at what it names.</summary>
    public static PkiPageRequest RequestOf(PkiCheckRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var check = row.Row;
        return row.TargetPage switch
        {
            PkiPageKind.InFolder => new PkiPageRequest(PkiPageKind.InFolder) { Path = check.Path },
            PkiPageKind.CaDatabase => new PkiPageRequest(PkiPageKind.CaDatabase)
            {
                CaDn = check.Ca?.EnrollmentServiceDn,
                View = check.Kind == PkiCheckKind.PendingRequests ? CaView.Pending : CaView.Issued,
                RequestId = check.RequestId,
                SerialNumber = check.SerialNumber,
            },
            PkiPageKind.Templates => new PkiPageRequest(PkiPageKind.Templates) { TemplateCn = check.TemplateCn },
            PkiPageKind.SecurityReview => new PkiPageRequest(PkiPageKind.SecurityReview) { FindingCode = check.FindingCode },
            PkiPageKind.Overview => new PkiPageRequest(PkiPageKind.Overview) { CaDn = check.Ca?.EnrollmentServiceDn },
            PkiPageKind.Issue => new PkiPageRequest(PkiPageKind.Issue) { People = check.AccountDn is { } dn ? [dn] : [] },
            PkiPageKind.SigFromPfx => new PkiPageRequest(PkiPageKind.SigFromPfx) { Path = check.Path },
            PkiPageKind.InDirectory => new PkiPageRequest(PkiPageKind.InDirectory) { SerialNumber = check.SerialNumber },
            var kind => new PkiPageRequest(kind),
        };
    }

    protected override bool NeedsReload => _stale;

    protected override async Task LoadCoreAsync(IDirectorySession session, CancellationToken cancellationToken)
    {
        var readMissing = _readMissing;
        _readMissing = false;
        var inventory = Services.Inventory;
        if (readMissing && (inventory.DirectoryRows is null || inventory.DirectoryBaseDn is not null))
        {
            ReportStage(L.CertificatesInventory.ChecksStageDirectory, 0);
            var count = 0;
            await foreach (var batch in inventory.ReadDirectoryAsync(null, cancellationToken).ConfigureAwait(true))
            {
                count += batch.Count;
                ReportStage(L.CertificatesInventory.ChecksStageDirectory, count);
            }
        }

        if (readMissing && inventory.FolderRows is null && FolderRoot is { } root)
        {
            ReportStage(L.CertificatesInventory.ChecksStageFolder, 0);
            var count = 0;
            await foreach (var batch in inventory.ScanFolderAsync(root, includeBackups: false, cancellationToken).ConfigureAwait(true))
            {
                count += batch.Count;
                ReportStage(L.CertificatesInventory.ChecksStageFolder, count);
            }
        }

        ReportStage(L.CertificatesInventory.ChecksStageRules);
        _stale = false;
        var rows = await inventory.RunChecksAsync(cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        _all.Clear();
        _all.AddRange(rows.Select(r => new PkiCheckRowViewModel(r, Localizer)));
        ErrorCount = rows.Count(r => r.Severity == IssueSeverity.Error);
        WarningCount = rows.Count(r => r.Severity == IssueSeverity.Warning);
        InfoCount = rows.Count(r => r.Severity == IssueSeverity.Info);
        UpdateMissing();
        ApplyFilter();
    }

    protected override void OnClear()
    {
        _all.Clear();
        ErrorCount = WarningCount = InfoCount = 0;
        MissingText = string.Empty;
        ApplyFilter();
    }

    protected override void RefreshCommands()
    {
        CheckAllCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CountsText));
        UpdateSummary();
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        var severity = SelectedSeverity?.Value;
        SeverityOptions = BuildSeverityOptions();
        SelectedSeverity = SeverityOptions.FirstOrDefault(o => o.Value == severity) ?? SeverityOptions[0];
        foreach (var row in _all)
        {
            row.RefreshTexts();
        }

        UpdateMissing();
        OnPropertyChanged(nameof(CountsText));
        UpdateSummary();
    }

    partial void OnFilterTextChanged(string value) => ApplyFilter();

    partial void OnSelectedSeverityChanged(Option<IssueSeverity?> value) => ApplyFilter();

    /// <summary>The folder <i>Sprawdź wszystko</i> scans: the <c>KeyFileRoot</c> setting, when the host can scan.</summary>
    private string? FolderRoot => Services.CanScanFolders ? Services.Settings.Current.Pki.KeyFileRoot : null;

    private void UpdateMissing()
    {
        if (!HasLoaded && _all.Count == 0)
        {
            MissingText = string.Empty;
            return;
        }

        var missing = new List<string>();
        if (Services.Inventory.DirectoryRows is null)
        {
            missing.Add(Localizer[L.CertificatesWindow.PageKey(PkiPageKind.InDirectory)]);
        }
        else if (Services.Inventory.DirectoryBaseDn is { } scope)
        {
            missing.Add(Localizer.Format(L.CertificatesInventory.ChecksOtherContainers, Localizer[L.CertificatesWindow.PageKey(PkiPageKind.InDirectory)], scope));
        }

        if (Services.Inventory.FolderRows is null && FolderRoot is not null)
        {
            missing.Add(Localizer[L.CertificatesWindow.PageKey(PkiPageKind.InFolder)]);
        }

        MissingText = missing.Count == 0
            ? string.Empty
            : Localizer.Format(L.CertificatesInventory.ChecksMissing, string.Join(", ", missing), Localizer[L.CertificatesInventory.ChecksAll]);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Services.Inventory.Changed -= OnInventoryChanged;
        }
    }

    /// <summary>Another page read or dropped rows: the checks are run again when the page is shown next.</summary>
    private void OnInventoryChanged(object? sender, EventArgs e) => _stale = true;

    private void ApplyFilter()
    {
        if (SeverityOptions is null)
        {
            // The generated setters run while the constructor sets the first values.
            return;
        }

        var severity = SelectedSeverity?.Value;
        var filter = FilterText.Trim();
        Rows.ReplaceAll([.. _all.Where(r => (severity is not { } wanted || r.Severity == wanted) && (filter.Length == 0 || r.Matches(filter)))]);
        if (SelectedRow is not null && !Rows.Contains(SelectedRow))
        {
            SelectedRow = null;
        }

        UpdateSummary();
    }

    private void UpdateSummary()
    {
        var filtered = SelectedSeverity?.Value is not null || !string.IsNullOrWhiteSpace(FilterText);
        var shown = filtered ? Localizer.Format(L.CertificatesInventory.Shown, Rows.Count, _all.Count) : string.Empty;
        SetSummary(string.Join(" · ", new[] { CountsText, shown }.Where(t => t.Length > 0)));
    }

    private List<Option<IssueSeverity?>> BuildSeverityOptions() =>
    [
        new(null, Localizer[L.CertificatesInventory.AllSeverities]),
        .. new[] { IssueSeverity.Error, IssueSeverity.Warning, IssueSeverity.Info }
            .Select(s => new Option<IssueSeverity?>(s, Localizer[DisplayNames.IssueSeverityKey(s)])),
    ];

    private bool CanCheck() => HasSession;

    private bool CanGoTo(PkiCheckRowViewModel? row) => (row ?? SelectedRow) is not null;

    private bool CanRevoke(PkiCheckRowViewModel? row) => (row ?? SelectedRow) is { CanRevoke: true };

    private bool CanCreateSig(PkiCheckRowViewModel? row) => OffersSig && (row ?? SelectedRow) is { CanCreateSig: true };

    private bool CanReissue(PkiCheckRowViewModel? row) => (row ?? SelectedRow) is { CanReissue: true };

    private bool CanOpenFolder(PkiCheckRowViewModel? row) => (row ?? SelectedRow) is { CanOpenFolder: true };

    private bool CanOpenAccount(PkiCheckRowViewModel? row) => HasSession && (row ?? SelectedRow) is { CanOpenAccount: true };
}
