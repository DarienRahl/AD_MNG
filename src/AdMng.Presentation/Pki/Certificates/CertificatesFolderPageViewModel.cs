using AdMng.Core.Directory;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// <i>W folderze</i> (docs/dev/p-certificate-services.md 3.6): the key files of the root folder – the <c>KeyFileRoot</c> setting, or a
/// folder chosen for the page (<see cref="ChooseFolderCommand"/>, a request's <c>Path</c>) – scanned <b>live, asynchronously and
/// streamed</b> every time the page reads (no inventory file, rule 1) through <see cref="ICertificateInventoryService.ScanFolderAsync"/>
/// with the owner check against AD; <c>.bak</c> copies only with <see cref="ShowBackups"/>; problems first (the state, then the days
/// left), totals per state, the literal filter over person, file and e-mail, <i>Tylko problemy</i>.
/// </summary>
/// <remarks>
/// <b>What the view binds</b> besides <see cref="CertificateListPageBase{TRow}"/>: <c>PageToolbar</c> – <see cref="RootText"/>,
/// <see cref="ChooseFolderCommand"/>, <see cref="UseSettingsFolderCommand"/>, <see cref="ShowBackups"/>, the refresh; Enter or a
/// double-click on a row is <see cref="OpenFolderCommand"/> (Explorer with the file selected); the row commands
/// <see cref="OpenAccountCommand"/>, <see cref="ShowHistoryCommand"/>, <see cref="CreateSigCommand"/> (a <c>.pfx</c> without
/// <c>.sig</c>; shown only while <see cref="OffersSig"/>) and <see cref="ReissueCommand"/>; the columns of
/// <see cref="FolderKeyFileRowViewModel"/>. Without a key-file store in the host, or without a folder, the page says so as a
/// state that lasts (with <i>Wybierz folder…</i> as its action).
/// </remarks>
public sealed partial class CertificatesFolderPageViewModel : CertificateListPageBase<FolderKeyFileRowViewModel>
{
    private string? _pageRoot;
    private string? _settingsRoot;
    private string? _selectPath;

    /// <param name="services">The window's services.</param>
    /// <param name="navigate">Shows another page of the window.</param>
    public CertificatesFolderPageViewModel(CertificatesServices services, Action<PkiPageRequest>? navigate = null)
        : base(services, PkiPageKind.InFolder, navigate)
    {
        _settingsRoot = services.Settings.Current.Pki.KeyFileRoot;
        UpdateLasting();
    }

    /// <summary>The folder the page scans: the one chosen for the page, else the <c>KeyFileRoot</c> setting; null when neither.</summary>
    public string? Root => _pageRoot ?? Services.Settings.Current.Pki.KeyFileRoot;

    /// <summary>The page scans the folder of the settings.</summary>
    public bool IsRootFromSettings => _pageRoot is null && Root is not null;

    /// <summary>"Folder: \\serwer\klucze (folder z ustawień)"; empty without a folder.</summary>
    public string RootText => Root is { } root
        ? Localizer.Format(L.CertificatesInventory.FolderRoot, root) + (IsRootFromSettings ? " (" + Localizer[L.CertificatesInventory.FolderRootFromSettings] + ")" : string.Empty)
        : string.Empty;

    /// <summary>
    /// The page offers <i>Utwórz .sig…</i> (<see cref="CertificateFeatures.SigFiles"/>); the view shows nothing of it
    /// otherwise. The <c>.sig</c> files that exist are listed either way.
    /// </summary>
    public bool OffersSig => Services.Features.SigFiles;

    /// <summary>The host can scan key-file folders.</summary>
    public bool CanScan => Services.CanScanFolders;

    /// <summary><i>Pokaż kopie .bak</i> (a change reads the folder again).</summary>
    [ObservableProperty]
    public partial bool ShowBackups { get; set; }

    protected override PageStatus? PageLastingState
    {
        get
        {
            if (!CanScan)
            {
                return PageStatus.Attention(Localizer[L.CertificatesInventory.FolderNoStore], new PageStatusLog(L.CertificatesInventory.FolderNoStore));
            }

            return Root is null
                ? PageStatus.Attention(
                    Localizer[L.CertificatesInventory.FolderNoRoot],
                    new PageStatusLog(L.CertificatesInventory.FolderNoRoot),
                    new PageStatusAction(Localizer[L.CertificatesInventory.FolderChoose], ChooseFolderCommand))
                : null;
        }
    }

    /// <summary><i>Wybierz folder…</i>: the folder picker; the chosen folder is the page's (the setting does not change).</summary>
    [RelayCommand(CanExecute = nameof(CanChooseFolder))]
    private async Task ChooseFolderAsync()
    {
        var chosen = await Services.Dialogs.PickFolderAsync(Localizer[L.CertificatesInventory.FolderPickTitle], Root).ConfigureAwait(true);
        if (string.IsNullOrWhiteSpace(chosen) || IsDisposed)
        {
            return;
        }

        SetPageRoot(chosen);
        await LoadAsync().ConfigureAwait(true);
    }

    /// <summary><i>Folder z ustawień</i>: back to the <c>KeyFileRoot</c> setting.</summary>
    [RelayCommand(CanExecute = nameof(CanUseSettingsFolder))]
    private Task UseSettingsFolderAsync()
    {
        SetPageRoot(null);
        return LoadAsync();
    }

    /// <summary><i>Otwórz folder</i> (Enter, double-click): Explorer with the row's file selected.</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void OpenFolder() => CertificatePageActions.ShowInFolder(this, Services, SelectedRow?.Path);

    /// <summary><i>Otwórz konto</i>: the properties of the folder's account.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedAccount))]
    private Task OpenAccountAsync() =>
        SelectedRow?.AccountDn is { } dn ? Services.Ui.Dialogs.ShowPropertiesAsync(dn) : Task.CompletedTask;

    /// <summary><i>Historia w bazie urzędu</i> of the folder's account.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedAccount))]
    private Task ShowHistoryAsync() =>
        SelectedRow?.AccountDn is { } dn ? CertificatePageActions.ShowHistoryAsync(this, Services, dn, NavigateTo) : Task.CompletedTask;

    /// <summary><i>Utwórz .sig…</i> of a <c>.pfx</c> without <c>.sig</c>: the page <i>Utwórz .sig z pliku .pfx…</i> with that file.</summary>
    [RelayCommand(CanExecute = nameof(CanCreateSig))]
    private void CreateSig()
    {
        if (OffersSig && SelectedRow is { IsPfxWithoutSig: true } row)
        {
            NavigateTo(new PkiPageRequest(PkiPageKind.SigFromPfx) { Path = row.Row.PfxPath });
        }
    }

    /// <summary><i>Wystaw ponownie…</i>: the wizard with the folder's account.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedAccount))]
    private void Reissue()
    {
        if (SelectedRow?.AccountDn is { } dn)
        {
            NavigateTo(new PkiPageRequest(PkiPageKind.Issue) { People = [dn] });
        }
    }

    /// <summary>
    /// A request's <c>Path</c>: below the root, the file or person folder to select; else the folder the page scans from now on
    /// (read again).
    /// </summary>
    protected override bool Apply(PkiPageRequest request)
    {
        if (request.Path is not { Length: > 0 } path)
        {
            return false;
        }

        if (Root is { } root && IsBelow(path, root))
        {
            _selectPath = path;
            SelectRequested();
            return false;
        }

        if (Root is { } current && SamePath(path, current))
        {
            return false;
        }

        SetPageRoot(path);
        return true;
    }

    protected override async Task LoadCoreAsync(IDirectorySession session, CancellationToken cancellationToken)
    {
        ClearRows();
        if (!CanScan || Root is not { } root)
        {
            return;
        }

        await foreach (var batch in Services.Inventory.ScanFolderAsync(root, ShowBackups, cancellationToken).ConfigureAwait(true))
        {
            AppendRows([.. batch.Select(r => new FolderKeyFileRowViewModel(r, Localizer, OffersSig))]);
            ReportStage(L.CertificatesInventory.FolderStage, AllRows.Count);
        }

        SortRows();
        UpdateCounts();
        SelectRequested();
    }

    protected override void OnLoadInterrupted() => UpdateCounts();

    protected override string CountsText() => Localizer.Format(
        L.CertificatesInventory.FolderSummary,
        AllRows.Count,
        AllRows.Select(r => r.Row.FolderPath ?? r.Person).Distinct(StringComparer.OrdinalIgnoreCase).Count());

    protected override int Compare(FolderKeyFileRowViewModel left, FolderKeyFileRowViewModel right)
    {
        var order = base.Compare(left, right);
        if (order != 0)
        {
            return order;
        }

        order = string.Compare(left.Person, right.Person, StringComparison.OrdinalIgnoreCase);
        return order != 0 ? order : left.Row.Kind.CompareTo(right.Row.Kind);
    }

    protected override void OnSelectionChanged() => RefreshCommands();

    protected override void RefreshCommands()
    {
        ChooseFolderCommand.NotifyCanExecuteChanged();
        UseSettingsFolderCommand.NotifyCanExecuteChanged();
        OpenFolderCommand.NotifyCanExecuteChanged();
        OpenAccountCommand.NotifyCanExecuteChanged();
        ShowHistoryCommand.NotifyCanExecuteChanged();
        CreateSigCommand.NotifyCanExecuteChanged();
        ReissueCommand.NotifyCanExecuteChanged();
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        OnPropertyChanged(nameof(RootText));
    }

    /// <summary>The <c>KeyFileRoot</c> setting changed: a page that scans the setting's folder scans the new one.</summary>
    protected override void OnSettingsChanged()
    {
        base.OnSettingsChanged();
        var setting = Services.Settings.Current.Pki.KeyFileRoot;
        if (string.Equals(setting, _settingsRoot, StringComparison.Ordinal))
        {
            return;
        }

        _settingsRoot = setting;
        RootChanged();
        if (_pageRoot is null && IsActivated)
        {
            LoadAsync().Forget();
        }
    }

    partial void OnShowBackupsChanged(bool value)
    {
        if (IsActivated)
        {
            LoadAsync().Forget();
        }
    }

    private static bool IsBelow(string path, string root)
    {
        var trimmed = root.TrimEnd('\\', '/');
        return path.Length > trimmed.Length + 1
            && path.StartsWith(trimmed, StringComparison.OrdinalIgnoreCase)
            && path[trimmed.Length] is '\\' or '/';
    }

    private static bool SamePath(string left, string right) =>
        string.Equals(left.TrimEnd('\\', '/'), right.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    private void SetPageRoot(string? root)
    {
        _pageRoot = root is { } chosen && Services.Settings.Current.Pki.KeyFileRoot is { } setting && SamePath(chosen, setting) ? null : root;
        _selectPath = null;
        RootChanged();
    }

    private void RootChanged()
    {
        OnPropertyChanged(nameof(Root));
        OnPropertyChanged(nameof(IsRootFromSettings));
        OnPropertyChanged(nameof(RootText));
        UpdateLasting();
        RefreshCommands();
    }

    /// <summary>Selects the row of the requested path (its file, else the first row of its person folder) and shows it.</summary>
    private void SelectRequested()
    {
        if (_selectPath is not { } path || AllRows.Count == 0)
        {
            return;
        }

        if (SelectFirst(r => SamePath(r.Row.SigPath ?? string.Empty, path) || SamePath(r.Row.PfxPath ?? string.Empty, path))
            || SelectFirst(r => r.Row.FolderPath is { } folder && SamePath(folder, path)))
        {
            _selectPath = null;
        }
    }

    private bool CanChooseFolder() => CanScan;

    private bool CanUseSettingsFolder() => CanScan && _pageRoot is not null && Services.Settings.Current.Pki.KeyFileRoot is not null;

    private bool HasSelection() => SelectedRow?.Path is not null;

    private bool HasSelectedAccount() => HasSession && SelectedRow?.AccountDn is not null;

    private bool CanCreateSig() => OffersSig && SelectedRow is { IsPfxWithoutSig: true };
}
