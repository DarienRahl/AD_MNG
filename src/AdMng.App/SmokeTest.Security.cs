using System.Windows;
using AdMng.App.Infrastructure;
using AdMng.App.SecurityView;

namespace AdMng.App;

/// <summary>The Security tab of phase 5 (docs/dev/p5-security-view.md) in the smoke test.</summary>
internal static partial class SmokeTest
{
    /// <summary>
    /// The tab needs a directory, so the disconnected property sheet has no pages: its view is loaded by itself, without a
    /// view model, so that the published program finds every resource and template the view names. The UI tests render the
    /// tab with its entries over the fake directory.
    /// </summary>
    private static async Task RenderSecurityViewAsync()
    {
        var window = new Window { Content = new SecurityPageView(), Width = 640, Height = 754 };
        UiTestSupport.ShowOffScreen(window);
        await UiTestSupport.WaitForIdleAsync(rounds: 2).ConfigureAwait(true);
    }
}
