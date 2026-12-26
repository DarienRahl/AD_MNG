using AdMng.App.Infrastructure;
using AdMng.Presentation.Pki;
using AdMng.Presentation.Pki.Certificates;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App;

/// <summary>P1 (docs/dev/p-certificate-services.md 2.10): the W6 documents in the smoke test.</summary>
internal static partial class SmokeTest
{
    /// <summary>
    /// W6: <i>Przegląd bezpieczeństwa AD CS</i> and <i>Gotowość na silne mapowanie i NTAuth</i> as pages of the <i>Certyfikaty</i>
    /// window of the (disconnected) connection – both views with their "not connected" state (no check runs and no domain
    /// controller is probed without a session; a check over the fake directory is covered by the UI tests), on the snapshot
    /// service of the connection's scope.
    /// </summary>
    private static async Task RenderPkiSecurityAsync(IServiceProvider services)
    {
        var pki = services.GetRequiredService<PkiServices>();
        foreach (var kind in (PkiPageKind[])[PkiPageKind.SecurityReview, PkiPageKind.Readiness])
        {
            var window = await OpenCertificatesAsync(services, kind).ConfigureAwait(true);
            var document = window.ViewModel.CurrentPage as PkiDocumentBase
                ?? throw new InvalidOperationException($"The PKI document {kind} did not open.");
            await document.LoadAsync().ConfigureAwait(true);
            await UiTestSupport.WaitForIdleAsync(rounds: 2).ConfigureAwait(true);
            if (!ReferenceEquals(document.Pki.Snapshot, pki.Snapshot))
            {
                throw new InvalidOperationException($"The PKI document {kind} does not use the services of its connection window.");
            }

            if (document.IsLoading || document.Error is null)
            {
                throw new InvalidOperationException($"The PKI document {kind} of a disconnected window should wait for a connection.");
            }
        }
    }
}
