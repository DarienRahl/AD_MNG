using AdMng.App.Services;
using AdMng.App.Views.Pki;
using AdMng.CertificateAuthority;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.Pki.Requests;
using AdMng.Core.Pki.Tls;
using AdMng.Directory.Pki;
using AdMng.Pki;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Pki.Repair;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.App.Pki;

/// <summary>DI registration of AD CS (P1, docs/dev/p-certificate-services.md 2.6; P2a + P4a, 3.8) in the WPF application.</summary>
public static class PkiAppRegistration
{
    /// <summary>
    /// The DC LDAPS / GC-LDAPS handshake probe of <c>AdMng.Directory</c> (<see cref="SslStreamTlsProbe"/>: stateless, one for
    /// the application) – a plain <c>AddSingleton</c>: Presentation registers no fallback and consumes the probe through
    /// <c>GetService</c>. P2a + P4a: the CA client (<c>AdMng.CertificateAuthority</c>), the key-file store and writer, the
    /// enrollment-agent store, the issuer and (P2b, docs/dev/p2b-certificate-issuance.md) the issuer of server certificates
    /// (<c>AdMng.Pki</c>) – stateless singletons; the executor of every connection window
    /// takes the client and the issuers through its optional constructor parameters, and the per-connection services of the
    /// <i>Certyfikaty</i> window (scoped, Presentation) consume them. The window's dialogs are the dialog service of the connection
    /// window and its navigator is <see cref="PkiNavigator"/> (both scoped), which replace Presentation's fallbacks. P3
    /// (docs/dev/p3-pki-remediation.md 5): the repair dialog's window; the dialog service implements its dialogs
    /// (<see cref="IPkiRepairDialogs"/>, found by type). Called from <c>AppHost</c> after <c>AddAdMngPresentation()</c>.
    /// </summary>
    public static IServiceCollection AddAdMngPkiApp(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IDomainControllerTlsProbe, SslStreamTlsProbe>();
        services.AddSingleton<ICertificateAuthorityClient, CertificateAuthorityClient>();
        services.AddSingleton<IKeyFileStore, LocalKeyFileStore>();
        services.AddSingleton<IKeyFileWriter>(sp => new KeyFileWriter(sp.GetRequiredService<IKeyFileStore>()));
        services.AddSingleton<IEnrollmentAgentStore, EnrollmentAgentStore>();
        services.AddSingleton<ICertificateIssuer>(sp => new CertificateIssuer(
            sp.GetRequiredService<IEnrollmentAgentStore>(),
            sp.GetRequiredService<IKeyFileWriter>(),
            sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IServerCertificateIssuer>(sp => new ServerCertificateIssuer(
            sp.GetRequiredService<IKeyFileStore>(),
            sp.GetRequiredService<TimeProvider>()));
        services.Replace(ServiceDescriptor.Scoped<ICertificateDialogs>(sp => sp.GetRequiredService<DialogService>()));
        services.Replace(ServiceDescriptor.Scoped<IPkiNavigator, PkiNavigator>());
        services.AddWindow<PkiRepairViewModel, PkiRepairWindow>();
        return services;
    }
}
