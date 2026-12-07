using System.Reflection;
using AdMng.Watchdog.Client;
using AdMng.Watchdog.Contracts;
using AdMng.Watchdog.Core;
using AdMng.Watchdog.Keytab;
using AdMng.Watchdog.Service.Hosting;

namespace AdMng.Watchdog.Service.Tests.Hosting;

/// <summary>
/// The file properties of the service's assemblies name the service (ADR-0011, RN-D6 of docs/dev/rename-sternik-ad.md):
/// the projects that ship only in the Debian package set "Sternik Watchdog"; the contracts and the client, which ship with
/// the desktop program too, keep its "Sternik AD". Company and copyright name the repository until the owner decides on it.
/// </summary>
public sealed class ProductNameTests
{
    [Fact]
    public void TheServicesOwnAssemblies_NameTheService()
    {
        Assert.Equal("Sternik Watchdog", Product(typeof(ServiceVersion).Assembly));
        Assert.Equal("Sternik Watchdog", Product(typeof(KeytabTool).Assembly));
        Assert.Equal("Sternik Watchdog", Product(typeof(WatchdogCoreServiceCollectionExtensions).Assembly));
        Assert.Equal("AdMng.Watchdog", typeof(ServiceVersion).Assembly.GetName().Name);
        Assert.Equal("admng-watchdog-keytab", typeof(KeytabTool).Assembly.GetName().Name);
    }

    [Fact]
    public void TheAssembliesSharedWithTheDesktop_NameTheProgram()
    {
        foreach (var assembly in new[] { typeof(WatchdogRoutes).Assembly, typeof(IWatchdogClient).Assembly })
        {
            Assert.Equal("Sternik AD", Product(assembly));
            Assert.Equal("AD_MNG", assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company);
            Assert.Equal("AD_MNG contributors", assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright);
        }
    }

    private static string? Product(Assembly assembly) => assembly.GetCustomAttribute<AssemblyProductAttribute>()?.Product;
}
