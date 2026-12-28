using AdMng.App.Helpdesk;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.Views;
using AdMng.Presentation.Dialogs;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App;

/// <summary>The helpdesk windows of phase 5 (docs/dev/p5-helpdesk.md) in the smoke test.</summary>
internal static partial class SmokeTest
{
    /// <summary>
    /// Disconnected: the BitLocker recovery key search (with a typed key ID that is not one, so that its note shows) and
    /// the password policies window - "not connected", nothing to search or read. The property sheet tabs (History, LAPS,
    /// BitLocker, Password policy) need a directory: the UI tests render them over the fake one.
    /// </summary>
    private static async Task RenderHelpdeskAsync(MainWindow main, IServiceProvider services)
    {
        if (main.Shell.ShowBitLockerSearchCommand.CanExecute(null) || main.Shell.ShowPasswordPoliciesCommand.CanExecute(null))
        {
            throw new InvalidOperationException("The helpdesk windows of a disconnected window should wait for a connection.");
        }

        var windows = services.GetRequiredService<IWindowService>();
        var factory = services.GetRequiredService<IDialogViewModelFactory>();
        var search = factory.CreateBitLockerSearch();
        search.KeyIdText = "4A1B2C3";
        var searchWindow = (BitLockerSearchWindow)windows.CreateWindow(search);
        UiTestSupport.ShowOffScreen(searchWindow);
        var policiesWindow = (PasswordPoliciesWindow)windows.CreateWindow(factory.CreatePasswordPolicies());
        UiTestSupport.ShowOffScreen(policiesWindow);
        await UiTestSupport.WaitForIdleAsync(rounds: 2).ConfigureAwait(true);
        if (search.InputError is null || search.SearchCommand.CanExecute(null) || policiesWindow.ViewModel.RefreshCommand.CanExecute(null))
        {
            throw new InvalidOperationException("A helpdesk window without a session should only say so.");
        }
    }
}
