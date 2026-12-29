using AdMng.App.Infrastructure;
using AdMng.App.Pki;
using AdMng.App.Services;
using AdMng.App.Views.Pki;
using AdMng.Presentation.Pki.Certificates;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App;

/// <summary>P2a + P4a (docs/dev/p-certificate-services.md 3.13 item E): the <i>Certyfikaty</i> window in the smoke test.</summary>
internal static partial class SmokeTest
{
    /// <summary>
    /// The window's own pages of a disconnected connection - <i>Start</i>, <i>W katalogu</i>, <i>W folderze</i>, <i>W bazie urzędu</i>,
    /// the wizard, <i>Wystaw certyfikat…</i> and <i>Kontrole</i> (the P1 pages: <c>RenderPkiAsync</c>, <c>RenderPkiSecurityAsync</c>) - in the window the App's
    /// navigator opened: each waits for a connection and reads nothing (no directory, CA, certificate store or key file). The pages
    /// over the fake directory are covered by the UI tests.
    /// </summary>
    private static async Task RenderCertificatesAsync(IServiceProvider services)
    {
        var window = await OpenCertificatesAsync(services, PkiPageKind.Start).ConfigureAwait(true);
        foreach (var kind in (PkiPageKind[])[PkiPageKind.Start, PkiPageKind.InDirectory, PkiPageKind.InFolder, PkiPageKind.CaDatabase, PkiPageKind.Issue, PkiPageKind.Request, PkiPageKind.Checks])
        {
            await window.ViewModel.NavigateAsync(new PkiPageRequest(kind)).ConfigureAwait(true);
            window.UpdateLayout();
            await UiTestSupport.WaitForIdleAsync(rounds: 2).ConfigureAwait(true);
            if (window.ViewModel.CurrentPage is not CertificatesPageBase { HasSession: false, IsLoading: false })
            {
                throw new InvalidOperationException($"The page {kind} of a disconnected window should wait for a connection.");
            }
        }
    }

    /// <summary>
    /// The connection's <i>Certyfikaty</i> window on <paramref name="kind"/>'s page, opened (or activated and navigated) by the
    /// App's navigator, its first page read.
    /// </summary>
    private static async Task<CertificatesWindow> OpenCertificatesAsync(IServiceProvider services, PkiPageKind kind)
    {
        if (services.GetRequiredService<IPkiNavigator>() is not PkiNavigator { CanOpen: true } navigator)
        {
            throw new InvalidOperationException("The connection window has no navigator of the Certificates window.");
        }

        navigator.Open(new PkiPageRequest(kind));
        if (services.GetRequiredService<IWindowService>().FindOpen(ToolWindows.CertificatesKey) is not CertificatesWindow window
            || window.ViewModel.CurrentKind != kind)
        {
            throw new InvalidOperationException($"The Certificates window did not open on {kind}.");
        }

        await window.Initialization.ConfigureAwait(true);
        return window;
    }
}
