using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.Pki.Requests;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Errors;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Session;
using AdMng.Presentation.Settings;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// What the <i>Certyfikaty</i> window and its pages use (docs/dev/p-certificate-services.md 3.4; scoped – one per connection window,
/// like every service it holds): the window's UI services, the P1 services (the snapshot shared with the property tabs, the CSV
/// codec, the probes), the issuance, the issuance state, the CA work, the inventory, the window's dialogs and the navigator, and the
/// per-session lookups (the operator's account). <see cref="CreateWindow"/> is the window's factory (item E opens the window
/// through it, from the connection's scope).
/// </summary>
public sealed class CertificatesServices
{
    /// <param name="ui">The connection window's UI services.</param>
    /// <param name="pki">The P1 services of the connection window (the snapshot, the CSV codec, the probes).</param>
    /// <param name="issuance">The issuance services.</param>
    /// <param name="issuanceSession">The issuance state of the connection (the window's close reminder).</param>
    /// <param name="ca">The CA work.</param>
    /// <param name="inventory">The inventory (<i>W katalogu</i>, <i>W folderze</i>, <i>Kontrole</i>).</param>
    /// <param name="dialogs">The window's dialogs (the folder picker, <i>Otwórz folder</i>).</param>
    /// <param name="navigator">Opens the connection's window (pages that send the operator elsewhere use the window itself).</param>
    /// <param name="lookups">The per-session lookups (the operator's account for the agent certificate of <i>Start</i>).</param>
    /// <param name="engines">The change engines of the plan previews (CA actions of <i>W bazie urzędu</i>).</param>
    /// <param name="locator">Shows an object in the connection window's tree (<i>Pokaż w drzewie</i>); null: not offered.</param>
    /// <param name="features">What the program offers (the code's switch); null: <see cref="CertificateFeatures.Default"/>.</param>
    /// <param name="files">The file system of request files and <c>.pfx</c> files (<i>Wystaw certyfikat…</i>); null: not offered.</param>
    /// <param name="serverIssuer">The issuer of server certificates (its <c>Zapisz plik .pfx ponownie…</c>); null: not offered.</param>
    public CertificatesServices(
        DialogServices ui,
        PkiServices pki,
        IIssuanceService issuance,
        IIssuanceSession issuanceSession,
        ICaDatabaseService ca,
        ICertificateInventoryService inventory,
        ICertificateDialogs dialogs,
        IPkiNavigator navigator,
        CertificateLookups lookups,
        BatchEngines engines,
        IObjectLocator? locator = null,
        CertificateFeatures? features = null,
        IKeyFileStore? files = null,
        IServerCertificateIssuer? serverIssuer = null)
    {
        Ui = ui ?? throw new ArgumentNullException(nameof(ui));
        Pki = pki ?? throw new ArgumentNullException(nameof(pki));
        Issuance = issuance ?? throw new ArgumentNullException(nameof(issuance));
        IssuanceSession = issuanceSession ?? throw new ArgumentNullException(nameof(issuanceSession));
        Ca = ca ?? throw new ArgumentNullException(nameof(ca));
        Inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
        Dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        Navigator = navigator ?? throw new ArgumentNullException(nameof(navigator));
        Lookups = lookups ?? throw new ArgumentNullException(nameof(lookups));
        Engines = engines ?? throw new ArgumentNullException(nameof(engines));
        Locator = locator;
        Features = features ?? CertificateFeatures.Default;
        Files = files;
        ServerIssuer = serverIssuer;
    }

    /// <summary>Session, dialogs, settings, clock, clipboard and the change pipeline of the connection window.</summary>
    public DialogServices Ui { get; }

    /// <summary>The P1 services of the connection window (the window hosts the P1 documents over a copy of its own, see <see cref="CertificatesViewModel"/>).</summary>
    public PkiServices Pki { get; }

    public IIssuanceService Issuance { get; }

    public IIssuanceSession IssuanceSession { get; }

    public ICaDatabaseService Ca { get; }

    public ICertificateInventoryService Inventory { get; }

    public ICertificateDialogs Dialogs { get; }

    public IPkiNavigator Navigator { get; }

    public CertificateLookups Lookups { get; }

    /// <summary>The change engines of the plan previews.</summary>
    public BatchEngines Engines { get; }

    /// <summary>The connection's object locator, null in hosts without one.</summary>
    public IObjectLocator? Locator { get; }

    /// <summary>What the program offers of the certificates stage (<see cref="CertificateFeatures.SigFiles"/>).</summary>
    public CertificateFeatures Features { get; }

    /// <summary>The file system of the request and <c>.pfx</c> files, null in hosts without one.</summary>
    public IKeyFileStore? Files { get; }

    /// <summary>The issuer of server certificates, null in hosts without one.</summary>
    public IServerCertificateIssuer? ServerIssuer { get; }

    /// <summary>The host can scan key-file folders (it has a key-file store).</summary>
    public bool CanScanFolders => Inventory.CanScanFolders;

    public ILocalizer Localizer => Ui.Localizer;

    public ISessionManager Sessions => Ui.Sessions;

    public ISettingsStore Settings => Ui.Settings;

    public ErrorTranslator Errors => Ui.Errors;

    public TimeProvider Time => Ui.Time;

    public IUiDispatcher Dispatcher => Ui.Dispatcher;

    /// <summary>The connection window's lifetime: reads stop when it closes.</summary>
    public CancellationToken Lifetime => Ui.Connection?.Lifetime ?? CancellationToken.None;

    /// <summary>The expiry threshold of the inventory pages (<c>CertificateExpiryWarningDays</c>).</summary>
    public int WarningDays => Ui.Settings.Current.Pki.CertificateExpiryWarningDays;

    /// <summary>A new <i>Certyfikaty</i> window on <paramref name="request"/>'s page (<i>Start</i> when null); not initialized yet.</summary>
    public CertificatesViewModel CreateWindow(PkiPageRequest? request = null) => new(this, request);

    /// <summary>The type only.</summary>
    public override string ToString() => nameof(CertificatesServices);
}
