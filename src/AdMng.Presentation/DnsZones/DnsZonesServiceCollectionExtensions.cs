using AdMng.Core.Csv;
using AdMng.Core.DnsZones.Changes;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.Presentation.DnsZones;

/// <summary>DI registration of the DNS (Track N) presentation services.</summary>
public static class DnsZonesServiceCollectionExtensions
{
    /// <summary>
    /// The DNS services and document factory of one connection window (scoped: its session, dialogs and shell), used by the
    /// shell's <i>Strefy DNS</i> command (docs/dev/n-dns-dhcp.md 5.3), and the planner of the record changes (a singleton:
    /// pure, it takes the session per call). The record windows come from the window's dialog service when it implements
    /// <see cref="IDnsDialogs"/> (or a host registration made before this call).
    /// </summary>
    public static IServiceCollection AddAdMngDnsZones(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(sp => new DnsRecordPlanner(sp.GetRequiredService<TimeProvider>()));
        services.TryAddScoped<IDnsDialogs>(sp => sp.GetRequiredService<IDialogService>() as IDnsDialogs ?? new UnavailableDnsDialogs());
        services.TryAddScoped(sp => new DnsZonesServices(
            sp.GetRequiredService<DialogServices>(),
            sp.GetRequiredService<ICsvCodec>(),
            sp.GetRequiredService<BatchEngines>(),
            sp.GetRequiredService<IDnsDialogs>(),
            sp.GetRequiredService<DnsRecordPlanner>()));
        services.TryAddScoped(sp => new DnsViewModelFactory(sp.GetRequiredService<DnsZonesServices>()));
        return services;
    }

    /// <summary>A host without the record windows: nothing is shown, every window answers "cancelled".</summary>
    private sealed class UnavailableDnsDialogs : IDnsDialogs
    {
        public Task<bool> ShowRecordEditorAsync(DnsRecordEditorViewModel editor) => Task.FromResult(false);

        public Task<bool> ShowPlanPreviewAsync(ChangePlanPreviewViewModel preview) => Task.FromResult(false);
    }
}
