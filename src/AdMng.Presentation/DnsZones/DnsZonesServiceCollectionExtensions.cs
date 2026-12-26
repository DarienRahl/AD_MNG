using AdMng.Core.Csv;
using AdMng.Presentation.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.Presentation.DnsZones;

/// <summary>DI registration of the DNS (Track N) presentation services.</summary>
public static class DnsZonesServiceCollectionExtensions
{
    /// <summary>
    /// The DNS services and document factory of one connection window (scoped: its session, dialogs and shell). Registering
    /// them shows nothing: the shell and the views come later (docs/dev/n-dns-dhcp.md 5.3).
    /// </summary>
    public static IServiceCollection AddAdMngDnsZones(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped(sp => new DnsZonesServices(sp.GetRequiredService<DialogServices>(), sp.GetRequiredService<ICsvCodec>()));
        services.TryAddScoped(sp => new DnsViewModelFactory(sp.GetRequiredService<DnsZonesServices>()));
        return services;
    }
}
