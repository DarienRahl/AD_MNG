using AdMng.App.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.DnsZones;
using AdMng.Presentation.DnsZones;

namespace AdMng.App;

/// <summary>Track N (docs/dev/n-dns-dhcp.md 5.3): the DNS documents in the smoke test.</summary>
internal static partial class SmokeTest
{
    /// <summary>
    /// The zone list, the records of a zone, a record search and the security review as tabs of the (disconnected) main window:
    /// nothing is read, each view says "not connected" and <i>Narzędzia → Strefy DNS…</i> and <i>Przegląd bezpieczeństwa
    /// DNS…</i> are disabled. The documents over the fake directory are covered by the UI tests.
    /// </summary>
    private static async Task RenderDnsAsync(MainWindow main)
    {
        var shell = main.Shell;
        if (!shell.IsDnsAvailable || shell.ShowDnsZonesCommand.CanExecute(null) || shell.ShowDnsReviewCommand.CanExecute(null))
        {
            throw new InvalidOperationException("Tools → DNS zones and DNS security review need the DNS services and a connection.");
        }

        var zones = shell.OpenDnsZones() ?? throw new InvalidOperationException("The DNS zone list did not open.");
        await UiTestSupport.WaitForIdleAsync().ConfigureAwait(true);
        foreach (var request in new[]
        {
            DnsRecordsRequest.ForZone("DC=contoso.test,CN=MicrosoftDNS,DC=DomainDnsZones,DC=contoso,DC=test", "contoso.test"),
            DnsRecordsRequest.ForSearch(new DnsSearchQuery { Text = "waw-pc001" }),
        })
        {
            var records = shell.OpenDnsRecords(request) ?? throw new InvalidOperationException("A DNS records document did not open.");
            await UiTestSupport.WaitForIdleAsync().ConfigureAwait(true);
            if (!records.HasError || records.Rows.Count > 0)
            {
                throw new InvalidOperationException("A DNS records document of a disconnected window should wait for a connection.");
            }
        }

        if (!zones.HasError || zones.Rows.Count > 0)
        {
            throw new InvalidOperationException("The DNS zone list of a disconnected window should wait for a connection.");
        }

        var review = shell.OpenDnsReview() ?? throw new InvalidOperationException("The DNS security review did not open.");
        await UiTestSupport.WaitForIdleAsync().ConfigureAwait(true);
        if (!review.HasError || review.Rows.Count > 0 || review.IsLoading)
        {
            throw new InvalidOperationException("The DNS security review of a disconnected window should wait for a connection.");
        }
    }
}
