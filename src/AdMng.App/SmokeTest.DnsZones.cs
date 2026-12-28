using AdMng.App.DnsZones;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.Views;
using AdMng.Core.DnsZones;
using AdMng.Core.DnsZones.Changes;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.DnsZones;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App;

/// <summary>Track N (docs/dev/n-dns-dhcp.md 5.3, n2-dns-writes.md 7): the DNS documents and the record editor in the smoke test.</summary>
internal static partial class SmokeTest
{
    /// <summary>
    /// The zone list, the records of a zone, a record search and the security review as tabs of the (disconnected) main window:
    /// nothing is read, each view says "not connected" and <i>Narzędzia → Strefy DNS…</i> and <i>Przegląd bezpieczeństwa
    /// DNS…</i> are disabled; the record changes of a records tab are off. The documents over the fake directory are covered by
    /// the UI tests.
    /// </summary>
    private static async Task RenderDnsAsync(MainWindow main, IServiceProvider services)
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

            if (records.AddRecordCommand.CanExecute(null) || records.ChangeRecordCommand.CanExecute(null)
                || records.DeleteRecordCommand.CanExecute(null) || records.AddRecordDisabledReason is null)
            {
                throw new InvalidOperationException("A DNS records document of a disconnected window should not change records.");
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

        await RenderDnsRecordEditorAsync(services).ConfigureAwait(true);
    }

    /// <summary>
    /// The record editor without a directory: a new record of a sample zone for every type (the fields of each are laid out
    /// and the empty form cannot be confirmed), a filled one that can, and a change of an MX record (name and type fixed).
    /// Nothing is read or written.
    /// </summary>
    private static async Task RenderDnsRecordEditorAsync(IServiceProvider services)
    {
        var windows = services.GetRequiredService<IWindowService>();
        var dialogs = services.GetRequiredService<DialogServices>();
        var zone = new DnsZone
        {
            Dn = "DC=contoso.test,CN=MicrosoftDNS,DC=DomainDnsZones,DC=contoso,DC=test",
            Name = "contoso.test",
            Kind = DnsZoneKind.Forward,
            Partition = new DnsPartition
            {
                NamingContextDn = "DC=DomainDnsZones,DC=contoso,DC=test",
                Kind = DnsPartitionKind.Domain,
                Status = DnsPartitionStatus.Read,
            },
        };

        var add = (DnsRecordEditorWindow)windows.CreateWindow(new DnsRecordEditorViewModel(dialogs, zone, 3600));
        UiTestSupport.ShowOffScreen(add);
        foreach (var type in add.ViewModel.Types)
        {
            add.ViewModel.SelectedType = type;
            await UiTestSupport.WaitForIdleAsync(rounds: 1).ConfigureAwait(true);
            if (add.ViewModel.OkCommand.CanExecute(null))
            {
                throw new InvalidOperationException($"An empty {type} record should not be confirmable.");
            }
        }

        add.ViewModel.SelectedType = DnsRecordType.A;
        add.ViewModel.Name = "waw-pc050";
        add.ViewModel.AddressText = "192.0.2.50";
        await UiTestSupport.WaitForIdleAsync(rounds: 1).ConfigureAwait(true);
        if (!add.ViewModel.OkCommand.CanExecute(null) || add.ViewModel.FullName != "waw-pc050.contoso.test" || add.NameBox.IsReadOnly)
        {
            throw new InvalidOperationException("The DNS record editor did not accept a new A record.");
        }

        var record = DnsRecordParser.Parse(DnsRecordEncoder.Encode(new DnsMxSpec(10, "poczta.contoso.test."), new DnsRecordHeader { TtlSeconds = 3600 }));
        var node = new DnsNode { Dn = "DC=@," + zone.Dn, Name = "@", FullName = zone.Name, Records = [record] };
        var spec = DnsRecordSpec.TryDecode(record) ?? throw new InvalidOperationException("A sample MX record did not decode.");
        var change = (DnsRecordEditorWindow)windows.CreateWindow(new DnsRecordEditorViewModel(dialogs, zone, node, record, spec));
        UiTestSupport.ShowOffScreen(change);
        await UiTestSupport.WaitForIdleAsync(rounds: 1).ConfigureAwait(true);
        if (!change.NameBox.IsReadOnly || change.TypeBox.IsEnabled || change.PreferenceBox.Text != "10"
            || change.TargetBox.Text != "poczta.contoso.test." || !change.ViewModel.OkCommand.CanExecute(null))
        {
            throw new InvalidOperationException("The DNS record editor did not show the MX record to change.");
        }
    }
}
