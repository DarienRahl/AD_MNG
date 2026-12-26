using AdMng.App.Infrastructure;
using AdMng.App.Permissions;
using AdMng.App.Services;
using AdMng.App.Views;
using AdMng.Presentation.Dialogs;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App;

/// <summary>The permission options of phase 5 (docs/dev/p5-acl.md) in the smoke test.</summary>
internal static partial class SmokeTest
{
    /// <summary>
    /// Disconnected: the window of the permission options says "not connected" and nothing can be applied; its command
    /// waits for a selection. The boxes of the property sheet tabs need a directory: the UI tests render them over the
    /// fake one (the bulk editor's operation is rendered with the other operations, disconnected).
    /// </summary>
    private static async Task RenderPermissionOptionsAsync(MainWindow main, IServiceProvider services)
    {
        if (main.Shell.ShowPermissionOptionsCommand.CanExecute(null))
        {
            throw new InvalidOperationException("The permission options of a disconnected window should wait for a selection.");
        }

        var windows = services.GetRequiredService<IWindowService>();
        var factory = services.GetRequiredService<IDialogViewModelFactory>();
        var window = (PermissionOptionsWindow)windows.CreateWindow(factory.CreatePermissionOptions(["CN=Jan Kowalski,OU=IT,DC=contoso,DC=test"]));
        UiTestSupport.ShowOffScreen(window);
        await UiTestSupport.WaitForIdleAsync(rounds: 2).ConfigureAwait(true);
        if (window.ViewModel.ApplyCommand.CanExecute(null) || window.ViewModel.RefreshCommand.CanExecute(null))
        {
            throw new InvalidOperationException("The permission options without a session should only say so.");
        }
    }
}
