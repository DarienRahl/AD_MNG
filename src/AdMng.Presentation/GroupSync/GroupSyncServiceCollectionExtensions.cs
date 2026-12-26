using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.Presentation.GroupSync;

/// <summary>Registration of the group synchronisation (docs/dev/p3-group-sync.md 11).</summary>
public static class GroupSyncServiceCollectionExtensions
{
    /// <summary>
    /// The view model of the window (one per window). It needs the window's basket service (the list it hosts), so
    /// "Paste a list" is registered before it. The window is created through
    /// <see cref="Dialogs.IDialogViewModelFactory.CreateGroupSync"/>.
    /// </summary>
    public static IServiceCollection AddAdMngGroupSync(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddTransient<GroupSyncViewModel>();
        return services;
    }
}
