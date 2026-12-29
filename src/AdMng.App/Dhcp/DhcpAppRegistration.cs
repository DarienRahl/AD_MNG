using AdMng.Core.Dhcp;
using AdMng.Remote;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.App.Dhcp;

/// <summary>DI registration of the DHCP reads of the App (Track N, stage N4, docs/dev/n4-dhcp-read.md 6).</summary>
public static class DhcpAppRegistration
{
    /// <summary>
    /// The read-only CIM client of DHCP servers (WinRM, as the computer actions), application-wide and stateless: a session
    /// to one server is opened per read and belongs to the tab that opened it. Call after <c>AddAdMngPresentation</c>, which
    /// registers the documents.
    /// </summary>
    public static IServiceCollection AddAdMngDhcpApp(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IDhcpClient, CimDhcpClient>();
        return services;
    }
}
