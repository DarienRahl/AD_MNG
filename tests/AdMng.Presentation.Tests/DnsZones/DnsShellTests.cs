using AdMng.Core.DnsZones;
using AdMng.Presentation.DnsZones;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.Connections;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.DnsZones;

/// <summary>
/// The DNS entry points of the main window (Track N, stages N1 and N1b, docs/dev/n-dns-dhcp.md 5.3): <c>tools.dns</c>, one
/// tab for the zone list, a records tab per zone and one search tab; <c>tools.dnsReview</c>, one tab for the security review;
/// and what the tabs say without a session.
/// </summary>
public sealed class DnsShellTests
{
    private static ConnectionScopeHost CreateHost(out SampleDns sample)
    {
        var builder = new FakeDirectoryBuilder();
        builder.AddSampleCompany();
        sample = builder.AddSampleDns();
        return new ConnectionScopeHost(domains: [builder.Build()]);
    }

    [Fact]
    public async Task ToolsDns_NeedsAConnection_ThenOpensTheZoneListOnce()
    {
        await using var host = CreateHost(out _);
        await using var window = host.CreateConnection();
        var shell = window.Get<ShellViewModel>();

        Assert.True(shell.IsDnsAvailable);
        Assert.False(shell.ShowDnsZonesCommand.CanExecute(null));
        var descriptor = shell.CommandPalette.Find("tools.dns")!;
        Assert.Same(shell.ShowDnsZonesCommand, descriptor.Command);

        await window.ConnectAsync();
        await shell.InitializeAsync();
        await B2Harness.WaitUntilAsync(() => shell.ShowDnsZonesCommand.CanExecute(null));
        shell.ShowDnsZonesCommand.Execute(null);
        var zones = Assert.IsType<DnsZonesDocumentViewModel>(shell.SelectedTab);
        await B2Harness.WaitUntilAsync(() => !zones.IsLoading && zones.Rows.Count == 7);

        Assert.Equal(PageStatusKind.Idle, zones.Status.Current.Kind);
        shell.ShowDnsZonesCommand.Execute(null);
        Assert.Same(zones, shell.SelectedTab);
        Assert.Single(shell.DnsDocuments);
        Assert.Contains(zones.Status, shell.StatusParts);
        Assert.Same(zones.Status, shell.FrontStatus);
    }

    [Fact]
    public async Task AZoneAndASearch_OpenRecordsTabs_OnePerZoneAndOneSearch()
    {
        await using var host = CreateHost(out var sample);
        await using var window = host.CreateConnection();
        await window.ConnectAsync();
        var shell = window.Get<ShellViewModel>();
        await shell.InitializeAsync();
        var zones = shell.OpenDnsZones()!;
        await B2Harness.WaitUntilAsync(() => !zones.IsLoading && zones.Rows.Count == 7);

        zones.SelectedRow = zones.Rows.Single(r => r.Name == "contoso.test");
        zones.OpenZoneCommand.Execute(null);
        var forward = Assert.IsType<DnsRecordsDocumentViewModel>(shell.SelectedTab);
        await B2Harness.WaitUntilAsync(() => !forward.IsLoading && forward.Rows.Count == 14);
        Assert.Equal("DNS records of contoso.test", forward.Title);

        // The name without records makes the status line say so; the summary is the records.
        Assert.Contains("Records: 14", forward.LoadedText, StringComparison.Ordinal);
        Assert.Equal(PageStatusKind.Attention, forward.Status.Current.Kind);

        shell.SelectedTab = zones;
        zones.OpenZoneCommand.Execute(null);
        Assert.Same(forward, shell.SelectedTab);

        zones.RecordAddressText = "192.0.2.10";
        zones.SearchRecordsCommand.Execute(null);
        var search = Assert.IsType<DnsRecordsDocumentViewModel>(shell.SelectedTab);
        Assert.NotSame(forward, search);
        await B2Harness.WaitUntilAsync(() => !search.IsLoading && search.Rows.Count == 4);

        zones.RecordAddressText = string.Empty;
        zones.SelectedRecordType = zones.RecordTypeOptions.Single(o => o.Type == DnsRecordType.CNAME);
        zones.SearchRecordsCommand.Execute(null);
        Assert.Same(search, shell.SelectedTab);
        await B2Harness.WaitUntilAsync(() => !search.IsLoading && search.Rows.Count == 1);

        shell.OpenDnsRecords(DnsRecordsRequest.ForZone(sample.ReverseZone, "2.0.192.in-addr.arpa"));
        Assert.Equal(3, shell.Documents.OfType<DnsRecordsDocumentViewModel>().Count());
    }

    [Fact]
    public async Task ToolsDnsReview_NeedsAConnection_ThenChecksInOneTab_WhoseRecordsOpenInTheShell()
    {
        var builder = new FakeDirectoryBuilder();
        builder.AddSampleCompany();
        builder.AddSampleDnsReview();
        await using var host = new ConnectionScopeHost(domains: [builder.Build()]);
        await using var window = host.CreateConnection();
        var shell = window.Get<ShellViewModel>();

        Assert.False(shell.ShowDnsReviewCommand.CanExecute(null));
        var descriptor = shell.CommandPalette.Find("tools.dnsReview")!;
        Assert.Same(shell.ShowDnsReviewCommand, descriptor.Command);
        Assert.Equal(string.Empty, descriptor.Shortcut);

        await window.ConnectAsync();
        await shell.InitializeAsync();
        await B2Harness.WaitUntilAsync(() => shell.ShowDnsReviewCommand.CanExecute(null));
        shell.ShowDnsReviewCommand.Execute(null);
        var review = Assert.IsType<DnsReviewDocumentViewModel>(shell.SelectedTab);
        await B2Harness.WaitUntilAsync(() => !review.IsLoading && review.Rows.Count > 0);

        // A second use of the command selects the tab; the check is not run again.
        shell.ShowDnsReviewCommand.Execute(null);
        Assert.Same(review, shell.SelectedTab);
        Assert.Single(shell.DnsDocuments);
        Assert.Contains(review.Status, shell.StatusParts);

        review.SelectedRow = review.Rows.First(r => r.CanShowRecords);
        review.ShowRecordsCommand.Execute(null);
        var records = Assert.IsType<DnsRecordsDocumentViewModel>(shell.SelectedTab);
        Assert.Equal(review.SelectedRow!.ZoneDn, records.Request.ZoneDn);
    }

    [Fact]
    public async Task WithoutASession_TheTabsSayNotConnected_AndClosingTheWindowStopsTheRequests()
    {
        await using var host = CreateHost(out var sample);
        var window = host.CreateConnection();
        var services = window.Get<DnsZonesServices>();
        var shell = window.Get<ShellViewModel>();

        var zones = shell.OpenDnsZones()!;
        var records = shell.OpenDnsRecords(DnsRecordsRequest.ForZone(sample.ForwardZone, "contoso.test"))!;
        var search = shell.OpenDnsRecords(DnsRecordsRequest.ForSearch(new DnsSearchQuery { Text = "crm" }))!;
        var review = shell.OpenDnsReview()!;

        Assert.All(new DnsDocumentBase[] { zones, records, search, review }, document => Assert.True(document.HasError));
        Assert.Empty(records.Rows);

        await window.DisposeAsync();
        Assert.False(services.RequestDocument(DnsRecordsRequest.ForZone(sample.ForwardZone, "contoso.test")));
    }
}
