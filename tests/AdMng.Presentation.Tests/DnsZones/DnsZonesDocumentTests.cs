using System.Globalization;
using System.Net;
using AdMng.Core.DnsZones;
using AdMng.Presentation.DnsZones;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.DnsZones;

/// <summary>The zone list of Track N, stage N1: rows, partition notes, filter, search form, export, session and language.</summary>
public sealed class DnsZonesDocumentTests
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    [Fact]
    public async Task ListsTheZonesOfEveryPartition_WithTheirSettings()
    {
        var harness = await DnsHarness.CreateAsync();
        using var document = await harness.OpenZonesAsync();

        Assert.Equal(
            [
                "2.0.192.in-addr.arpa", "aplikacje.test", "contoso.test", "partner.test", "RootDNSServers", "stara-firma.test",
                "_msdcs.contoso.test",
            ],
            document.Rows.Select(r => r.Name));
        var forward = document.Rows.Single(r => r.Name == "contoso.test");
        Assert.Equal("Forward lookup", forward.KindText);
        Assert.Equal("DomainDnsZones.contoso.test (domain partition)", forward.PartitionText);
        Assert.Equal("Secure only", forward.UpdatesText);
        Assert.Equal("On (no-refresh 7 d, refresh 7 d)", forward.AgingText);
        Assert.Equal("192.0.2.10", forward.ScavengingServersText);
        Assert.Equal(string.Empty, forward.ForwardersText);
        Assert.Contains("Domain Admins", forward.OwnerText, StringComparison.Ordinal);
        Assert.True(forward.CanOpen);

        var forwarder = document.Rows.Single(r => r.Name == "partner.test");
        Assert.Equal(DnsZoneKind.ConditionalForwarder, forwarder.Kind);
        Assert.Equal("198.51.100.53, 2001:db8::53", forwarder.ForwardersText);
        Assert.False(forwarder.CanOpen);
        Assert.Equal("Off", forwarder.AgingText);
        Assert.Equal("–", forwarder.UpdatesText);

        var reverse = document.Rows.Single(r => r.Name == "2.0.192.in-addr.arpa");
        Assert.Equal("Reverse lookup", reverse.KindText);
        Assert.Equal("Nonsecure and secure", reverse.UpdatesText);

        Assert.Equal("Zones: 7, partitions not read: 1", document.LoadedText);
        Assert.False(document.HasError);
        Assert.False(document.IsLoading);
        Assert.Equal("DNS zones", document.Title);
    }

    [Fact]
    public async Task APartitionTheDcDoesNotHold_NamesTheDomainControllersThatDo()
    {
        var harness = await DnsHarness.CreateAsync();
        using var document = await harness.OpenZonesAsync();

        var note = Assert.Single(document.PartitionNotes);
        Assert.Equal(DnsPartitionStatus.NotHeld, note.Status);
        Assert.Contains("DomainDnsZones.oddzial.contoso.test", note.Text, StringComparison.Ordinal);
        Assert.Contains(harness.Session.Info.Server, note.Text, StringComparison.Ordinal);
        Assert.Contains("DC02, DC03", note.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACustomPartitionTheDcDoesNotHold_IsNotedButNotCountedAsADnsOne()
    {
        var harness = await DnsHarness.CreateAsync();
        harness.Builder.AddDnsCrossRef(
            "5f7ad2c0-1111-4f53-a111-000000000006", $"DC=Telefonia,{harness.Builder.DomainDn}", replicas: ["DC02"]);
        using var document = await harness.OpenZonesAsync();

        Assert.Equal(2, document.PartitionNotes.Count);
        var unknown = Assert.Single(document.PartitionNotes, n => n.Text.Contains("Telefonia", StringComparison.Ordinal));
        Assert.EndsWith("It may or may not hold DNS zones.", unknown.Text, StringComparison.Ordinal);
        var known = Assert.Single(document.PartitionNotes, n => n.Text.Contains("oddzial", StringComparison.Ordinal));
        Assert.DoesNotContain("may or may not", known.Text, StringComparison.Ordinal);
        Assert.Equal("Zones: 7, partitions not read: 1", document.LoadedText);

        using var search = await harness.OpenRecordsAsync(DnsRecordsRequest.ForSearch(new DnsSearchQuery { Text = "crm" }));
        Assert.Contains("did not give: 1.", search.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheSearchText_NarrowsTheList_AndSaysWhenNothingMatches()
    {
        var harness = await DnsHarness.CreateAsync();
        using var document = await harness.OpenZonesAsync();
        document.SelectedRow = document.Rows.Single(r => r.Name == "contoso.test");

        document.SearchText = "partner";
        Assert.Equal(["partner.test"], document.Rows.Select(r => r.Name));
        Assert.Equal("Shown: 1 of 7", document.FilterText);
        Assert.Null(document.SelectedRow);

        document.SearchText = "nie-ma-takiej";
        Assert.Empty(document.Rows);
        Assert.Equal("No zone matches the search.", document.EmptyState.Message);

        document.ClearFiltersCommand.Execute(null);
        Assert.Equal(7, document.Rows.Count);
        Assert.Equal(string.Empty, document.FilterText);
        Assert.Equal(EmptyListState.None, document.EmptyState);
    }

    [Fact]
    public async Task OpenZone_AsksForTheRecords_AndNotForAForwarder()
    {
        var harness = await DnsHarness.CreateAsync();
        using var document = await harness.OpenZonesAsync();

        Assert.False(document.OpenZoneCommand.CanExecute(null));
        document.SelectedRow = document.Rows.Single(r => r.Name == "partner.test");
        Assert.False(document.OpenZoneCommand.CanExecute(null));

        document.SelectedRow = document.Rows.Single(r => r.Name == "contoso.test");
        Assert.True(document.OpenZoneCommand.CanExecute(null));
        document.OpenZoneCommand.Execute(null);

        var request = Assert.Single(harness.Requests);
        Assert.False(request.IsSearch);
        Assert.Equal(harness.Sample.ForwardZone, request.ZoneDn);
        Assert.Equal("contoso.test", request.ZoneName);
    }

    [Fact]
    public async Task TheSearchForm_AsksForASearch_OnlyWithSomethingToLookFor()
    {
        var harness = await DnsHarness.CreateAsync();
        using var document = await harness.OpenZonesAsync();

        Assert.False(document.SearchRecordsCommand.CanExecute(null));
        Assert.Equal("Enter a name, an IP address or a record type to search for.", document.SearchHintText);

        document.RecordAddressText = "192.0.2";
        Assert.False(document.SearchRecordsCommand.CanExecute(null));
        Assert.Equal("Enter a whole IPv4 or IPv6 address.", document.SearchHintText);

        document.RecordAddressText = "192.0.2.10";
        Assert.True(document.SearchRecordsCommand.CanExecute(null));
        Assert.Equal(string.Empty, document.SearchHintText);
        document.SearchRecordsCommand.Execute(null);

        document.RecordAddressText = string.Empty;
        document.RecordNameText = " poczta ";
        document.SelectedRecordType = document.RecordTypeOptions.Single(o => o.Type == DnsRecordType.AAAA);
        document.SearchRecordsCommand.Execute(null);

        Assert.Equal(2, harness.Requests.Count);
        Assert.All(harness.Requests, r => Assert.True(r.IsSearch));
        Assert.Equal(IPAddress.Parse("192.0.2.10"), harness.Requests[0].Query!.Address);
        Assert.Equal(" poczta ", harness.Requests[1].Query!.Text);
        Assert.Equal(DnsRecordType.AAAA, harness.Requests[1].Query!.Type);
        Assert.Contains(document.RecordTypeOptions, o => o.Name == "Deleted record" && o.Type == DnsRecordType.Tombstone);
    }

    [Fact]
    public async Task Export_WritesTheShownRows_WithFormulaProtection()
    {
        var harness = await DnsHarness.CreateAsync();
        var container = harness.Sample.ForwardZone[(harness.Sample.ForwardZone.IndexOf(',', StringComparison.Ordinal) + 1)..];
        harness.Builder.AddDnsZone(container, "=SUMA(A1)", [FakeDnsData.Property(0x01, 1u)]);
        using var document = await harness.OpenZonesAsync();
        using var file = DnsHarness.CsvFile();
        harness.B2.Files.NextSavePath = file.Path;

        await document.ExportCsvCommand.ExecuteAsync(null);

        var lines = await File.ReadAllLinesAsync(file.Path, TestContext.Current.CancellationToken);
        Assert.Equal(1 + document.Rows.Count, lines.Length);
        Assert.StartsWith("Name,Kind,Partition,Dynamic updates", lines[0], StringComparison.Ordinal);
        Assert.Contains(lines, l => l.StartsWith("'=SUMA(A1),", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("partner.test,Conditional forwarder,", StringComparison.Ordinal));
        Assert.StartsWith("DNS zones – contoso.test_", harness.B2.Files.LastDefaultFileName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_Cancelled_WritesNothing_AndAFailureIsShown()
    {
        var harness = await DnsHarness.CreateAsync();
        using var document = await harness.OpenZonesAsync();

        harness.B2.Files.NextSavePath = null;
        await document.ExportCsvCommand.ExecuteAsync(null);
        Assert.Empty(harness.B2.Notifications.Items);

        harness.B2.Files.NextSavePath = Path.Combine(Path.GetTempPath(), $"admng-missing-{Guid.NewGuid():N}", "x.csv");
        await document.ExportCsvCommand.ExecuteAsync(null);
        Assert.Single(harness.B2.Dialogs.Errors);
    }

    [Fact]
    public async Task Disconnecting_DropsTheZones_AndReconnectingReadsAgain()
    {
        var harness = await DnsHarness.CreateAsync();
        using var document = await harness.OpenZonesAsync();
        Assert.NotEmpty(document.Rows);

        await harness.B2.Sessions.DisconnectAsync();

        Assert.Empty(document.Rows);
        Assert.Empty(document.PartitionNotes);
        Assert.Equal(harness.B2.Localizer[L.Errors.NotConnected], document.Error);
        Assert.Equal(string.Empty, document.LoadedText);
        Assert.False(document.IsLoading);
        Assert.Equal(PageStatusKind.Error, document.Status.Current.Kind);

        var other = new FakeDirectoryBuilder();
        await harness.B2.ReconnectAsync(other.Session);
        await B2Harness.WaitUntilAsync(() => !document.IsLoading && !document.HasError);

        Assert.Empty(document.Rows);
        Assert.Equal("No DNS zones are stored in Active Directory.", document.EmptyState.Message);
    }

    [Fact]
    public async Task ALanguageSwitch_RewritesTheTexts_WithoutReadingAgain()
    {
        var harness = await DnsHarness.CreateAsync();
        using var document = await harness.OpenZonesAsync();
        var searches = harness.Session.Operations.Count;

        harness.B2.Localizer.SetCulture(Polish);

        Assert.Equal(searches, harness.Session.Operations.Count);
        Assert.Equal("Strefy DNS", document.Title);
        Assert.Equal("Wyszukiwanie do przodu", document.Rows.Single(r => r.Name == "contoso.test").KindText);
        Assert.Equal("Włączone (bez odświeżania 7 d, odświeżanie 7 d)", document.Rows.Single(r => r.Name == "contoso.test").AgingText);
        Assert.StartsWith("DomainDnsZones.oddzial.contoso.test (partycja domeny): kontroler ", Assert.Single(document.PartitionNotes).Text, StringComparison.Ordinal);
        Assert.Equal("Strefy: 7, niewczytane partycje: 1", document.LoadedText);
        Assert.Equal("Wszystkie typy", document.SelectedRecordType!.Name);
    }

    [Fact]
    public async Task AFailedRead_SaysSoWithRetry()
    {
        var harness = await DnsHarness.CreateAsync();
        harness.Session.BeforeOperation = operation =>
        {
            if (operation.DistinguishedName.StartsWith("CN=Partitions", StringComparison.Ordinal))
            {
                throw new Core.Directory.DirectoryException(Core.Directory.DirectoryErrorKind.ServerUnavailable, "down");
            }
        };
        using var document = await harness.OpenZonesAsync();

        Assert.True(document.HasError);
        Assert.Empty(document.Rows);
        Assert.Equal(EmptyListState.None, document.EmptyState);
        Assert.Equal(PageStatusKind.Error, document.Status.Current.Kind);
        Assert.Equal(harness.B2.Localizer[L.Common.Retry], document.Status.Current.Action!.Label);

        harness.Session.BeforeOperation = null;
        await document.RefreshAsync();

        Assert.False(document.HasError);
        Assert.Equal(7, document.Rows.Count);
    }
}
