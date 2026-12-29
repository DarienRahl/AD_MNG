using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.Views.Pki;
using AdMng.Core.Pki;
using AdMng.Core.PrivilegedAccess;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Pki;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Pki.Repair;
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

        await RenderPkiRepairAsync(services, pki).ConfigureAwait(true);
    }

    /// <summary>
    /// P3 (docs/dev/p3-pki-remediation.md 5): the repair dialog of a hand-made finding about a template, in a disconnected
    /// window – it says that there is no connection, offers nothing and plans nothing. The repairs, the plan preview and the
    /// write over the fake directory are covered by the UI tests.
    /// </summary>
    private static async Task RenderPkiRepairAsync(IServiceProvider services, PkiServices pki)
    {
        const string Configuration = "CN=Configuration,DC=contoso,DC=test";
        var template = new CertificateTemplate
        {
            Dn = "CN=Stacje VPN,CN=Certificate Templates,CN=Public Key Services,CN=Services," + Configuration,
            ObjectGuid = Guid.NewGuid(),
            Cn = "Stacje VPN",
        };
        var options = new PrivilegedAccessOptions();
        var groups = new GroupGraph([]);
        var expansion = new PkiEnrollmentExpansion(new Dictionary<string, TemplateRights>(StringComparer.OrdinalIgnoreCase), [], 0, groups, options, [])
        {
            Classifier = new PrincipalClassifier(null, null, options, groups, []),
        };
        var finding = new PkiFinding(
            PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth, PkiFindingSeverity.Critical, PkiFindingArea.Template, template.ObjectGuid,
            [template.Cn]);
        var snapshot = PkiSnapshot.Empty(Configuration, DateTimeOffset.UtcNow) with { Templates = [template] };

        var window = (PkiRepairWindow)services.GetRequiredService<IWindowService>()
            .CreateWindow(new PkiRepairViewModel(pki, snapshot, expansion, finding));
        UiTestSupport.ShowOffScreen(window);
        await window.Initialization.ConfigureAwait(true);
        await UiTestSupport.WaitForIdleAsync(rounds: 2).ConfigureAwait(true);
        if (window.ViewModel.Choices.Count > 0 || window.ViewModel.PrepareCommand.CanExecute(null)
            || window.ViewModel.Status.Current.Kind != PageStatusKind.Error)
        {
            throw new InvalidOperationException("The repair dialog of a disconnected window should only say that there is no connection.");
        }
    }
}
