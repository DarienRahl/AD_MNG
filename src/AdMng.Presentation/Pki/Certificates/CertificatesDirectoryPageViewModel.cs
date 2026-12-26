using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Presentation.Connections;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// <i>W katalogu</i> (docs/dev/p-certificate-services.md 3.6): the certificates published on accounts (<c>userCertificate</c>,
/// <c>userSMIMECertificate</c>) of the domain or a container, read from the session DC through
/// <see cref="ICertificateInventoryService.ReadDirectoryAsync"/> and streamed into the list – one row per certificate of an account,
/// the state through the CRL index of AD and the expiry threshold (<c>CertificateExpiryWarningDays</c>), problems first once the read
/// ended. Read when the page is first shown, again with F5 or another scope. A request with a <c>SerialNumber</c> (a row of
/// <i>Kontrole</i>) selects that certificate.
/// </summary>
/// <remarks>
/// <b>What the view binds</b> besides <see cref="CertificateListPageBase{TRow}"/>: <c>PageToolbar</c> – <see cref="ScopeText"/>,
/// <see cref="ChooseScopeCommand"/> (<i>Wybierz kontener…</i>), <see cref="WholeDomainCommand"/>, the refresh; the row commands
/// (the selected row: Enter or a double-click is <see cref="OpenAccountCommand"/>) – <see cref="ShowHistoryCommand"/> and
/// <see cref="ReissueCommand"/>; the columns of <see cref="DirectoryCertificateRowViewModel"/>.
/// </remarks>
public sealed partial class CertificatesDirectoryPageViewModel : CertificateListPageBase<DirectoryCertificateRowViewModel>
{
    private string? _selectSerial;

    /// <param name="services">The window's services.</param>
    /// <param name="navigate">Shows another page of the window.</param>
    public CertificatesDirectoryPageViewModel(CertificatesServices services, Action<PkiPageRequest>? navigate = null)
        : base(services, PkiPageKind.InDirectory, navigate)
    {
    }

    /// <summary>The container the page reads (null: the domain).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScopeText))]
    [NotifyCanExecuteChangedFor(nameof(WholeDomainCommand))]
    public partial string? BaseDn { get; private set; }

    /// <summary>"Cała domena contoso.test" / "Kontener: OU=…".</summary>
    public string ScopeText => BaseDn is { } dn
        ? Localizer.Format(L.CertificatesInventory.DirectoryScopeContainer, dn)
        : Localizer.Format(L.CertificatesInventory.DirectoryScopeDomain, Services.Sessions.Current is { } session ? ConfirmationText.Domain(session) : string.Empty);

    /// <summary><i>Wybierz kontener…</i>: the container picker, then a read of that container.</summary>
    [RelayCommand(CanExecute = nameof(CanRead))]
    private async Task ChooseScopeAsync()
    {
        if (Services.Sessions.Current is not { } session)
        {
            return;
        }

        var chosen = await Services.Ui.Dialogs.PickContainerAsync(session, BaseDn ?? session.Info.DefaultNamingContext).ConfigureAwait(true);
        if (chosen is null || IsDisposed)
        {
            return;
        }

        BaseDn = string.Equals(chosen, session.Info.DefaultNamingContext, StringComparison.OrdinalIgnoreCase) ? null : chosen;
        await LoadAsync().ConfigureAwait(true);
    }

    /// <summary><i>Cała domena</i>: back to the domain.</summary>
    [RelayCommand(CanExecute = nameof(CanUseWholeDomain))]
    private Task WholeDomainAsync()
    {
        BaseDn = null;
        return LoadAsync();
    }

    /// <summary><i>Otwórz konto</i> (Enter, double-click): the account's properties.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedAccount))]
    private Task OpenAccountAsync() =>
        SelectedRow is { } row ? Services.Ui.Dialogs.ShowPropertiesAsync(row.AccountDn) : Task.CompletedTask;

    /// <summary><i>Historia w bazie urzędu</i>: the CA database page with the account's requests (<c>DOMAIN\sAMAccountName</c>).</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedAccount))]
    private Task ShowHistoryAsync() =>
        SelectedRow is { } row ? CertificatePageActions.ShowHistoryAsync(this, Services, row.AccountDn, NavigateTo) : Task.CompletedTask;

    /// <summary><i>Wystaw ponownie…</i>: the wizard with the row's account.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedAccount))]
    private void Reissue()
    {
        if (SelectedRow is { } row)
        {
            NavigateTo(new PkiPageRequest(PkiPageKind.Issue) { People = [row.AccountDn] });
        }
    }

    /// <summary>A request's <c>SerialNumber</c>: the row of that certificate is selected (now, or when the read ends).</summary>
    protected override bool Apply(PkiPageRequest request)
    {
        if (request.SerialNumber is { Length: > 0 } serial)
        {
            _selectSerial = serial;
            SelectRequested();
        }

        return false;
    }

    protected override async Task LoadCoreAsync(IDirectorySession session, CancellationToken cancellationToken)
    {
        ClearRows();

        // A container chosen on another session may belong to another domain: then the page reads the whole domain again.
        if (BaseDn is { } scope && !IsInDomain(scope, session.Info.DefaultNamingContext))
        {
            BaseDn = null;
        }

        OnPropertyChanged(nameof(ScopeText));
        await foreach (var batch in Services.Inventory.ReadDirectoryAsync(BaseDn, cancellationToken).ConfigureAwait(true))
        {
            AppendRows([.. batch.Select(r => new DirectoryCertificateRowViewModel(r, Localizer))]);
            ReportStage(L.CertificatesInventory.DirectoryStage, AllRows.Count);
        }

        SortRows();
        UpdateCounts();
        SelectRequested();
    }

    protected override void OnLoadInterrupted() => UpdateCounts();

    protected override string CountsText() => Localizer.Format(
        L.CertificatesInventory.DirectorySummary,
        AllRows.Count,
        AllRows.Select(r => r.AccountDn).Distinct(StringComparer.OrdinalIgnoreCase).Count());

    protected override int Compare(DirectoryCertificateRowViewModel left, DirectoryCertificateRowViewModel right)
    {
        var order = base.Compare(left, right);
        return order != 0 ? order : string.Compare(left.Account, right.Account, StringComparison.CurrentCultureIgnoreCase);
    }

    protected override void OnSelectionChanged() => RefreshCommands();

    protected override void RefreshCommands()
    {
        ChooseScopeCommand.NotifyCanExecuteChanged();
        WholeDomainCommand.NotifyCanExecuteChanged();
        OpenAccountCommand.NotifyCanExecuteChanged();
        ShowHistoryCommand.NotifyCanExecuteChanged();
        ReissueCommand.NotifyCanExecuteChanged();
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        OnPropertyChanged(nameof(ScopeText));
    }

    private static bool IsInDomain(string dn, string domain) =>
        DistinguishedName.TryParse(dn, out var scope) && DistinguishedName.TryParse(domain, out var root)
        && (scope == root || scope.IsDescendantOf(root));

    private void SelectRequested()
    {
        if (_selectSerial is { } serial && SelectFirst(r => r.SerialNumber.Length > 0 && string.Equals(Digits(r.SerialNumber), Digits(serial), StringComparison.OrdinalIgnoreCase)))
        {
            _selectSerial = null;
        }

        // The CA writes a serial number with leading zeros, the certificate's summary may not.
        static string Digits(string serialNumber) => serialNumber.Trim().TrimStart('0');
    }

    private bool CanRead() => HasSession;

    private bool CanUseWholeDomain() => HasSession && BaseDn is not null;

    private bool HasSelectedAccount() => HasSession && SelectedRow is not null;
}
