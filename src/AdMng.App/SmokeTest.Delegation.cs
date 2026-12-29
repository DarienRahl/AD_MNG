using AdMng.App.Delegation;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.Views;
using AdMng.Presentation.Dialogs;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App;

/// <summary>The delegation windows of phase 6 (docs/dev/p6-delegation.md 8) in the smoke test.</summary>
internal static partial class SmokeTest
{
    /// <summary>
    /// Disconnected: the Delegate Control wizard and the delegation review - "not connected", nothing to read, plan or remove -
    /// and their commands wait for an OU or the domain. The rows and the plan need a directory: the UI tests render them over
    /// the fake one.
    /// </summary>
    private static async Task RenderDelegationAsync(MainWindow main, IServiceProvider services)
    {
        if (main.Shell.ShowDelegateControlCommand.CanExecute(null) || main.Shell.ShowDelegationReviewCommand.CanExecute(null))
        {
            throw new InvalidOperationException("The delegation commands of a disconnected window should wait for a connection.");
        }

        var windows = services.GetRequiredService<IWindowService>();
        var factory = services.GetRequiredService<IDialogViewModelFactory>();
        var wizard = (DelegateControlWindow)windows.CreateWindow(factory.CreateDelegateControl("OU=IT,DC=contoso,DC=test"));
        UiTestSupport.ShowOffScreen(wizard);
        var review = (DelegationReviewWindow)windows.CreateWindow(factory.CreateDelegationReview());
        UiTestSupport.ShowOffScreen(review);
        await UiTestSupport.WaitForIdleAsync(rounds: 2).ConfigureAwait(true);
        if (wizard.ViewModel.AddPrincipalsCommand.CanExecute(null) || wizard.ViewModel.NextCommand.CanExecute(null))
        {
            throw new InvalidOperationException("The Delegate Control wizard without a session should only say so.");
        }

        if (review.ViewModel.ReviewCommand.CanExecute(null) || review.ViewModel.RemoveSelectedCommand.CanExecute(null)
            || review.ViewModel.PickRootCommand.CanExecute(null))
        {
            throw new InvalidOperationException("The delegation review without a session should only say so.");
        }
    }
}
