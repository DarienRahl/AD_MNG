using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.Presentation.Delegation;

/// <summary>Registration of the delegation review and the Delegate Control wizard (docs/dev/p6-delegation.md 7).</summary>
public static class DelegationServiceCollectionExtensions
{
    /// <summary>
    /// The view models of the two windows (one per window). The windows are created through
    /// <see cref="Dialogs.IDialogViewModelFactory.CreateDelegateControl"/> and
    /// <see cref="Dialogs.IDialogViewModelFactory.CreateDelegationReview"/>; the dialogs (<see cref="IDelegationDialogs"/>)
    /// are the host's dialog service, found by type.
    /// </summary>
    public static IServiceCollection AddAdMngDelegation(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddTransient<DelegateControlViewModel>();
        services.TryAddTransient<DelegationReviewViewModel>();
        return services;
    }
}
