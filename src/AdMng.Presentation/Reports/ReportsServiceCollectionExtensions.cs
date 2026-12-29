using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.Presentation.Reports;

/// <summary>Registration of the read-only reports of phase 4 (docs/dev/p4-reports.md 5).</summary>
public static class ReportsServiceCollectionExtensions
{
    /// <summary>
    /// The view models of the three reports (one per window). They need the window's basket service, so "Paste a list" is
    /// registered before them.
    /// </summary>
    public static IServiceCollection AddAdMngReports(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddTransient<LargeGroupsViewModel>();
        services.TryAddTransient<ContainerCountsViewModel>();
        services.TryAddTransient<MembershipReportViewModel>();
        return services;
    }
}
