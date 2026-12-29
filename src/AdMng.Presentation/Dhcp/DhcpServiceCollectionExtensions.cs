using AdMng.Core.Csv;
using AdMng.Core.Dhcp;
using AdMng.Core.Directory;
using AdMng.Presentation.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.Presentation.Dhcp;

/// <summary>DI registration of the DHCP (Track N, stage N4) presentation services.</summary>
public static class DhcpServiceCollectionExtensions
{
    /// <summary>
    /// The DHCP services and document factory of one connection window (scoped), used by the shell's <i>Serwery DHCP</i>
    /// command (docs/dev/n4-dhcp-read.md 6). The CIM client is the host's (<see cref="IDhcpClient"/>, the App registers it);
    /// without one the list from AD works and server reads say "not supported".
    /// </summary>
    public static IServiceCollection AddAdMngDhcp(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped(sp => new DhcpServices(
            sp.GetRequiredService<DialogServices>(),
            sp.GetRequiredService<ICsvCodec>(),
            sp.GetService<IDirectoryConnector>(),
            sp.GetService<IDhcpClient>()));
        services.TryAddScoped(sp => new DhcpViewModelFactory(sp.GetRequiredService<DhcpServices>()));
        return services;
    }
}
