using System.Windows;
using AdMng.App.Views.Pki;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Pki.Certificates;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.Services;

/// <summary>The <i>Certyfikaty</i> window of a connection window (docs/dev/p-certificate-services.md 3.4): one per connection window.</summary>
public sealed partial class ToolWindows
{
    /// <summary>Singleton key of the <i>Certyfikaty</i> window (one per connection window).</summary>
    public const string CertificatesKey = "tools:certificates";

    /// <summary>
    /// The <i>Certyfikaty</i> window on <paramref name="request"/>'s page (<i>Start</i> when null). An open one is activated, and
    /// navigated when a page is asked for. The window is created from the connection's scope, so it shares the connection's
    /// session, services and issuance state.
    /// </summary>
    public Window ShowCertificates(PkiPageRequest? request = null)
    {
        var open = _windows.FindOpen(CertificatesKey);
        var window = ShowSingleton(CertificatesKey, () => _services.GetRequiredService<CertificatesServices>().CreateWindow(request));
        if (request is not null && ReferenceEquals(window, open) && window is CertificatesWindow { ViewModel: { IsDisposed: false } viewModel })
        {
            viewModel.NavigateAsync(request).Forget();
        }

        return window;
    }
}
