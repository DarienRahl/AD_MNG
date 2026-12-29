using AdMng.Core.Csv;
using AdMng.Core.Directory;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.Pki.Requests;
using AdMng.Core.Pki.Tls;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.Presentation.Pki;

/// <summary>DI registration of the AD CS (P1) presentation services.</summary>
public static class PkiServiceCollectionExtensions
{
    /// <summary>
    /// The window's snapshot service, PKI services and document factory (scoped: the session, dialogs and shell of one
    /// connection window) and the HTTP check (singleton: stateless). The DC LDAPS probe comes from the host
    /// (<c>AddAdMngPkiApp()</c> registers <c>SslStreamTlsProbe</c>; Presentation registers no fallback) and is consumed
    /// through <c>GetService</c>, so without it the LDAPS tab says <i>niedostępne</i>.
    /// <para><see cref="CertificateFeatures"/> (singleton) is the code's switch of what the stage offers, <c>.sig</c> files
    /// among it; a host that registers its own instance first wins.</para>
    /// <para>P2a + P4a (docs/dev/p-certificate-services.md 3.4, 3.12): the services of the <i>Certyfikaty</i> window, scoped like the
    /// window – the issuance state, the CA sessions, the per-session lookups, the CA work, the inventory and the issuance – over the
    /// App's CA client, issuer, key-file store and writer and agent store (singletons of <c>AddAdMngPkiApp()</c>, consumed through
    /// <c>GetService</c>: without them the services say what is not available; P2b: the issuer of server certificates of
    /// <i>Wystaw certyfikat…</i> too); the fallbacks <see cref="UnavailablePkiNavigator"/>
    /// and <see cref="UnavailableCertificateDialogs"/>, which the App replaces (item E); and <see cref="CertificatesServices"/>, the window's
    /// services and the factory of its <see cref="CertificatesViewModel"/>.</para>
    /// </summary>
    public static IServiceCollection AddAdMngPki(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IPkiHealthProbe, PkiHealthProbe>();
        services.TryAddSingleton(CertificateFeatures.Default);
        services.TryAddScoped(sp => new PkiSnapshotService(
            sp.GetRequiredService<DialogServices>(),
            sp.GetService<IDomainControllerTlsProbe>(),
            sp.GetService<IPkiHealthProbe>()));
        services.TryAddScoped<IPkiSnapshotService>(sp => sp.GetRequiredService<PkiSnapshotService>());
        services.TryAddScoped(sp => new PkiServices(
            sp.GetRequiredService<DialogServices>(),
            sp.GetRequiredService<ICsvCodec>(),
            sp.GetRequiredService<IPkiSnapshotService>(),
            sp.GetService<IDomainControllerTlsProbe>(),
            sp.GetService<IPkiHealthProbe>(),
            sp.GetService<BatchEngines>()));
        services.TryAddScoped(sp => new PkiViewModelFactory(sp.GetRequiredService<PkiServices>()));

        services.TryAddScoped<IPkiNavigator, UnavailablePkiNavigator>();
        services.TryAddScoped<ICertificateDialogs, UnavailableCertificateDialogs>();
        services.TryAddScoped(sp => new CaSessionCache(sp.GetService<ICertificateAuthorityClient>()));
        services.TryAddScoped(sp => new CertificateLookups(
            sp.GetRequiredService<DialogServices>(),
            sp.GetRequiredService<IPkiSnapshotService>(),
            sp.GetService<IDirectoryConnector>()));
        services.TryAddScoped(sp => new CaDatabaseService(
            sp.GetRequiredService<DialogServices>(),
            sp.GetRequiredService<IPkiSnapshotService>(),
            sp.GetRequiredService<CaSessionCache>(),
            sp.GetService<IKeyFileStore>()));
        services.TryAddScoped<ICaDatabaseService>(sp => sp.GetRequiredService<CaDatabaseService>());
        services.TryAddScoped(sp => new IssuanceSession(sp.GetRequiredService<DialogServices>(), sp.GetRequiredService<ICaDatabaseService>()));
        services.TryAddScoped<IIssuanceSession>(sp => sp.GetRequiredService<IssuanceSession>());
        services.TryAddScoped(sp => new CertificateInventoryService(
            sp.GetRequiredService<DialogServices>(),
            sp.GetRequiredService<IPkiSnapshotService>(),
            sp.GetRequiredService<ICaDatabaseService>(),
            sp.GetRequiredService<CertificateLookups>(),
            sp.GetService<IKeyFileStore>(),
            sp.GetService<IEnrollmentAgentStore>(),
            sp.GetRequiredService<CertificateFeatures>()));
        services.TryAddScoped<ICertificateInventoryService>(sp => sp.GetRequiredService<CertificateInventoryService>());
        services.TryAddScoped(sp => new IssuanceService(
            sp.GetRequiredService<DialogServices>(),
            sp.GetRequiredService<IPkiSnapshotService>(),
            sp.GetRequiredService<IssuanceSession>(),
            sp.GetRequiredService<CaDatabaseService>(),
            sp.GetRequiredService<ICertificateInventoryService>(),
            sp.GetRequiredService<CertificateLookups>(),
            sp.GetService<ICertificateIssuer>(),
            sp.GetService<IEnrollmentAgentStore>(),
            sp.GetService<IKeyFileStore>(),
            sp.GetService<IKeyFileWriter>(),
            sp.GetRequiredService<CertificateFeatures>()));
        services.TryAddScoped<IIssuanceService>(sp => sp.GetRequiredService<IssuanceService>());
        services.TryAddScoped(sp => new CertificatesServices(
            sp.GetRequiredService<DialogServices>(),
            sp.GetRequiredService<PkiServices>(),
            sp.GetRequiredService<IIssuanceService>(),
            sp.GetRequiredService<IIssuanceSession>(),
            sp.GetRequiredService<ICaDatabaseService>(),
            sp.GetRequiredService<ICertificateInventoryService>(),
            sp.GetRequiredService<ICertificateDialogs>(),
            sp.GetRequiredService<IPkiNavigator>(),
            sp.GetRequiredService<CertificateLookups>(),
            sp.GetRequiredService<BatchEngines>(),
            sp.GetService<IObjectLocator>(),
            sp.GetRequiredService<CertificateFeatures>(),
            sp.GetService<IKeyFileStore>(),
            sp.GetService<IServerCertificateIssuer>()));
        return services;
    }
}
