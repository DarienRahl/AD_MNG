using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.Views;
using AdMng.Presentation.Dialogs;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App;

/// <summary>"Paste a list" and the basket (docs/dev/p3-paste-list.md) in the smoke test.</summary>
internal static partial class SmokeTest
{
    /// <summary>
    /// Disconnected: the paste list window with a two-column list typed (the column picker and rows "not checked"; nothing can
    /// be looked up) and the basket window, which says "not connected". Found and ambiguous rows need a directory: the UI
    /// tests render them over the fake one.
    /// </summary>
    private static async Task RenderPasteListAsync(MainWindow main, IServiceProvider services)
    {
        if (main.Shell.ShowPasteListCommand.CanExecute(null)
            || main.Shell.ShowBasketCommand.CanExecute(null)
            || main.Shell.AddToBasketCommand.CanExecute(null))
        {
            throw new InvalidOperationException("The basket commands of a disconnected window should wait for a connection.");
        }

        var windows = services.GetRequiredService<IWindowService>();
        var factory = services.GetRequiredService<IDialogViewModelFactory>();
        var paste = factory.CreatePasteList();
        var pasteWindow = (PasteListWindow)windows.CreateWindow(paste);
        UiTestSupport.ShowOffScreen(pasteWindow);
        paste.Text = "sAMAccountName\tsn\njan.kowalski\tKowalski\nzaneta.szymanska\tSzymańska";

        // The list is read off the UI thread.
        for (var attempt = 0; attempt < 50 && paste.Rows.Count == 0; attempt++)
        {
            await UiTestSupport.WaitForIdleAsync(rounds: 1).ConfigureAwait(true);
        }

        var basket = factory.CreateBasket();
        var basketWindow = (BasketWindow)windows.CreateWindow(basket);
        UiTestSupport.ShowOffScreen(basketWindow);
        await UiTestSupport.WaitForIdleAsync(rounds: 2).ConfigureAwait(true);
        if (paste.Rows.Count != 2 || !paste.IsTable || paste.FindCommand.CanExecute(null) || basket.EditInBatchCommand.CanExecute(null))
        {
            throw new InvalidOperationException("A paste list or basket window without a session should only show the list.");
        }
    }
}
