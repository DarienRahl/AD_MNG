using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.Presentation.PasteList;

/// <summary>Registration of "Paste a list" and the basket (docs/dev/p3-paste-list.md 8).</summary>
public static class PasteListServiceCollectionExtensions
{
    /// <summary>
    /// The basket of one connection window (scoped: its session and changes) and the view models of the two windows. Nothing
    /// shows them yet: no command, menu or factory method opens them.
    /// </summary>
    public static IServiceCollection AddAdMngPasteList(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<BasketService>();
        services.TryAddTransient<PasteListViewModel>();
        services.TryAddTransient<BasketViewModel>();
        return services;
    }
}
