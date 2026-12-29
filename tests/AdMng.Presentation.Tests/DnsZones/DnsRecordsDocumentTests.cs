using System.Collections.Specialized;
using System.Globalization;
using System.Net;
using AdMng.Core.Directory;
using AdMng.Core.DnsZones;
using AdMng.Presentation.DnsZones;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.DnsZones;

/// <summary>The records documents of Track N, stage N1: rows, filters, batches, Stop, search, export, session and language.</summary>
public sealed class DnsRecordsDocumentTests
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    [Fact]
    public async Task AZone_ShowsItsRecords_WithStateAndOwner()
    {
        var harness = await DnsHarness.CreateAsync();
        using var document = await harness.OpenZoneAsync(harness.Sample.ForwardZone, "contoso.test");

        Assert.Equal(14, document.Rows.Count);
        Assert.Equal("DNS records of contoso.test", document.Title);
        Assert.False(document.IsSearch);
        Assert.Equal("Records: 14, stale: 1, deleted: 1", document.LoadedText);
        Assert.False(document.HasError);

        var stale = document.Rows.Single(r => r.Name == "waw-pc001");
        Assert.True(stale.IsStale);
        Assert.Equal("Stale", stale.StateText);
        Assert.Equal("A", stale.TypeText);
        Assert.Equal("192.0.2.21", stale.DataText);
        Assert.Equal("00:20:00", stale.TtlText);
        Assert.NotEqual("static", stale.TimestampText);
        Assert.NotEqual(string.Empty, stale.ScavengeableFromText);
        Assert.Equal(harness.Sample.ComputerSid, stale.OwnerText);

        var fresh = document.Rows.Single(r => r.Name == "waw-pc002");
        Assert.False(fresh.IsStale);
        Assert.Equal(string.Empty, fresh.StateText);

        var deleted = document.Rows.Single(r => r.Name == "stary-serwer");
        Assert.True(deleted.IsDeleted);
        Assert.Equal("Deleted record", deleted.TypeText);
        Assert.Equal("Deleted", deleted.StateText);
        Assert.StartsWith("Deleted ", deleted.DataText, StringComparison.Ordinal);
        Assert.Equal(string.Empty, deleted.TtlText);

        var text = document.Rows.Single(r => r.Name == "notatki");
        Assert.Equal("static", text.TimestampText);
        Assert.Equal(string.Empty, text.ScavengeableFromText);
        Assert.Equal("drukarka-łódź.contoso.test", document.Rows.Single(r => r.Type == DnsRecordType.CNAME).FullName);
        Assert.DoesNotContain(document.Rows, r => r.Name == "pusty");
    }

    [Fact]
    public async Task OwnerSids_BecomeNames()
    {
        var harness = await DnsHarness.CreateAsync();
        var sid = harness.Session.GetValues(harness.B2.Company.JanKowalski, Core.ActiveDirectory.Attr.ObjectSid)[0];
        harness.Builder.AddDnsNode(harness.Sample.ForwardZone, "kowalski-laptop", [FakeDnsData.A("192.0.2.60")], ownerSid: sid);
        harness.Builder.AddDnsNode(harness.Sample.ForwardZone, "system", [FakeDnsData.A("192.0.2.61")], ownerSid: "S-1-5-18");
        using var document = await harness.OpenZoneAsync(harness.Sample.ForwardZone, "contoso.test");

        var login = harness.Session.GetValues(harness.B2.Company.JanKowalski, Core.ActiveDirectory.Attr.SamAccountName)[0];
        Assert.EndsWith(@"\" + login, document.Rows.Single(r => r.Name == "kowalski-laptop").OwnerText, StringComparison.Ordinal);
        Assert.Equal(harness.B2.Localizer[L.GroupPolicy.TrusteeSystem], document.Rows.Single(r => r.Name == "system").OwnerText);
        Assert.Equal("–", document.Rows.First(r => r.Name == "dc01").OwnerText);
    }

    [Fact]
    public async Task Rows_AreOrdered_TheZoneFirstThenByNameWithNumbersByValue()
    {
        var harness = await DnsHarness.CreateAsync();
        harness.Builder.AddDnsNode(harness.Sample.ReverseZone, "3", [FakeDnsData.Ptr("trzeci.contoso.test")]);
        using var document = await harness.OpenZoneAsync(harness.Sample.ReverseZone, "2.0.192.in-addr.arpa");

        Assert.Equal(["@", "@", "3", "10", "21", "25"], document.Rows.Select(r => r.Name));
    }

    [Fact]
    public async Task Filters_NarrowTheRows_AndClearShowsAll()
    {
        var harness = await DnsHarness.CreateAsync();
        using var document = await harness.OpenZoneAsync(harness.Sample.ForwardZone, "contoso.test");

        document.StaleOnly = true;
        Assert.Equal(["waw-pc001"], document.Rows.Select(r => r.Name));
        Assert.Equal("Shown: 1 of 14", document.FilterText);
        document.StaleOnly = false;

        document.DeletedOnly = true;
        Assert.Equal(["stary-serwer"], document.Rows.Select(r => r.Name));
        document.DeletedOnly = false;

        document.SelectedType = document.TypeOptions.Single(o => o.Type == DnsRecordType.A);
        Assert.Equal(["@", "dc01", "poczta", "waw-pc001", "waw-pc002"], document.Rows.Select(r => r.Name));
        document.SelectedType = document.TypeOptions[0];

        document.AddressText = "192.0.2.10";
        Assert.Equal(["@", "dc01"], document.Rows.Select(r => r.Name));
        document.AddressText = "192.0.2";
        Assert.Equal(5, document.Rows.Count);
        document.AddressText = "2001:db8::25";
        Assert.Equal(["poczta"], document.Rows.Select(r => r.Name));
        document.AddressText = string.Empty;

        document.SearchText = "waw-pc001";
        Assert.Equal(["drukarka-łódź", "waw-pc001"], document.Rows.Select(r => r.Name));
        document.SearchText = "zażółć";
        Assert.Equal(["notatki"], document.Rows.Select(r => r.Name));
        document.SearchText = "brak-takiego";
        Assert.Equal("No record matches the filters.", document.EmptyState.Message);

        document.ClearFiltersCommand.Execute(null);
        Assert.Equal(14, document.Rows.Count);
        Assert.Equal(string.Empty, document.FilterText);
        Assert.Equal(EmptyListState.None, document.EmptyState);
    }

    [Fact]
    public async Task AReverseZone_FindsThePtrRecordOfAnAddress()
    {
        var harness = await DnsHarness.CreateAsync();
        using var document = await harness.OpenZoneAsync(harness.Sample.ReverseZone, "2.0.192.in-addr.arpa");

        document.AddressText = "192.0.2.10";

        var row = Assert.Single(document.Rows);
        Assert.Equal("10", row.Name);
        Assert.Equal(DnsRecordType.PTR, row.Type);
    }

    [Fact]
    public async Task TypeOptions_AreTheTypesRead_InNameOrder()
    {
        var harness = await DnsHarness.CreateAsync();
        using var document = await harness.OpenZoneAsync(harness.Sample.ForwardZone, "contoso.test");

        Assert.Equal(
            ["All types", "A", "AAAA", "CNAME", "Deleted record", "MX", "NS", "SOA", "SRV", "TXT"],
            document.TypeOptions.Select(o => o.Name));
        Assert.Equal(document.TypeOptions[0], document.SelectedType);
    }

    [Fact]
    public async Task ALargeZone_ArrivesInBatches()
    {
        var harness = await DnsHarness.CreateAsync();
        await harness.Services.Settings.UpdateAsync(s => s.PageSize = 100, TestContext.Current.CancellationToken);
        AddHosts(harness, 200);
        var document = harness.Factory.CreateRecords(DnsRecordsRequest.ForZone(harness.Sample.LegacyZone, "stara-firma.test"));
        using var _ = document;

        var notifications = await DnsHarness.NotificationsAsync(document.Rows, document.LoadAsync);

        Assert.True(notifications.Count >= 3, $"{notifications.Count} notifications");
        Assert.All(notifications, a => Assert.Equal(NotifyCollectionChangedAction.Reset, a));
        Assert.Equal(201, document.Rows.Count);
        Assert.Equal("host001", document.Rows[0].Name);
        Assert.Equal("www", document.Rows[^1].Name);
        Assert.True(harness.B2.Dispatcher.BackgroundInvokeCount >= 2);
    }

    [Fact]
    public async Task Stop_KeepsWhatWasRead_AndSaysSo()
    {
        var harness = await DnsHarness.CreateAsync();
        AddHosts(harness, 200);
        using var document = harness.Factory.CreateRecords(DnsRecordsRequest.ForZone(harness.Sample.LegacyZone, "stara-firma.test"));
        document.Rows.CollectionChanged += (_, _) =>
        {
            if (document.IsLoading && document.Status.CancelCommand.CanExecute(null))
            {
                document.Status.CancelCommand.Execute(null);
            }
        };

        await document.LoadAsync();

        Assert.InRange(document.Rows.Count, 1, 200);
        Assert.False(document.IsLoading);
        Assert.False(document.IsComplete);
        Assert.False(document.HasError);
        Assert.Equal(PageStatusKind.Attention, document.Status.Current.Kind);
        Assert.Contains("was stopped", document.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal("Refresh", document.Status.Current.Action!.Label);
        Assert.Equal(EmptyListState.None, document.EmptyState);
    }

    [Fact]
    public async Task ARefresh_ReadsAgain_AndDropsWhatWasShown()
    {
        var harness = await DnsHarness.CreateAsync();
        using var document = await harness.OpenZoneAsync(harness.Sample.CustomZone, "aplikacje.test");
        Assert.Single(document.Rows);

        harness.Builder.AddDnsNode(harness.Sample.CustomZone, "nowy", [FakeDnsData.A("192.0.2.41")]);
        var notifications = await DnsHarness.NotificationsAsync(document.Rows, document.RefreshAsync);

        Assert.Equal(["crm", "nowy"], document.Rows.Select(r => r.Name));
        Assert.Equal(NotifyCollectionChangedAction.Reset, notifications[0]);
    }

    [Fact]
    public async Task Disconnecting_DropsTheRecords()
    {
        var harness = await DnsHarness.CreateAsync();
        using var document = await harness.OpenZoneAsync(harness.Sample.ForwardZone, "contoso.test");
        document.SelectedRow = document.Rows[0];

        await harness.B2.Sessions.DisconnectAsync();

        Assert.Empty(document.Rows);
        Assert.Null(document.SelectedRow);
        Assert.Equal(string.Empty, document.SelectionText);
        Assert.Equal(harness.B2.Localizer[L.Errors.NotConnected], document.Error);
        Assert.Single(document.TypeOptions);
    }

    [Fact]
    public async Task ADeletedZone_IsAnError()
    {
        var harness = await DnsHarness.CreateAsync();
        var gone = "DC=brak.test," + harness.Sample.CustomZone[(harness.Sample.CustomZone.IndexOf(',', StringComparison.Ordinal) + 1)..];
        using var document = await harness.OpenZoneAsync(gone, "brak.test");

        Assert.True(document.HasError);
        Assert.Empty(document.Rows);
        Assert.Equal(PageStatusKind.Error, document.Status.Current.Kind);
        Assert.Equal("DNS records of brak.test", document.Title);
    }

    [Fact]
    public async Task ATruncatedName_IsMarked()
    {
        var harness = await DnsHarness.CreateAsync();
        harness.Session.MaxValueRange = 1;
        using var document = await harness.OpenZoneAsync(harness.Sample.ForwardZone, "contoso.test");

        Assert.Contains(document.Rows, r => r is { Name: "poczta", IsTruncated: true });
        Assert.Contains("Not all records read", document.Rows.First(r => r.Name == "poczta").StateText, StringComparison.Ordinal);
        Assert.Equal(PageStatusKind.Attention, document.Status.Current.Kind);
        Assert.Contains("more than 1,500 records: 2", document.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASearchThatMissesBeyondTheFirstRange_SaysNamesWereReadInPart()
    {
        var harness = await DnsHarness.CreateAsync();
        harness.Session.MaxValueRange = 1;
        using var document = await harness.OpenRecordsAsync(
            DnsRecordsRequest.ForSearch(new DnsSearchQuery { Address = IPAddress.Parse("2001:db8::25") }));

        Assert.Empty(document.Rows);
        Assert.Equal(PageStatusKind.Attention, document.Status.Current.Kind);
        Assert.Contains("more than 1,500 records: ", document.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NamesWithoutReadableRecords_AreSaid_AndNotListed()
    {
        var harness = await DnsHarness.CreateAsync();
        using var zone = await harness.OpenZoneAsync(harness.Sample.ForwardZone, "contoso.test");
        using var search = await harness.OpenRecordsAsync(DnsRecordsRequest.ForSearch(new DnsSearchQuery { Text = "pusty" }));
        using var clean = await harness.OpenZoneAsync(harness.Sample.ReverseZone, "2.0.192.in-addr.arpa");

        Assert.DoesNotContain(zone.Rows, r => r.Name == "pusty");
        Assert.Contains("Names without readable records: 1.", zone.Status.Current.Message, StringComparison.Ordinal);
        Assert.Empty(search.Rows);
        Assert.Contains("Names without readable records: 1.", search.Status.Current.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("readable", clean.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AZoneASearchCouldNotRead_IsNotCountedAsSearched()
    {
        var harness = await DnsHarness.CreateAsync();
        harness.Session.FailNext(FakeOperationKind.Search, harness.Sample.ForwardZone, DirectoryErrorKind.AccessDenied);
        using var document = harness.Factory.CreateRecords(DnsRecordsRequest.ForSearch(new DnsSearchQuery { Text = "waw" }));
        string? firstStage = null;
        harness.Session.BeforeOperation = _ => firstStage ??= document.ProgressText;

        await document.LoadAsync();

        Assert.Contains("DNS partitions and zones", firstStage, StringComparison.Ordinal);
        Assert.Equal("Records found: 0; zones searched: 5 of 6", document.LoadedText);
        Assert.Equal(PageStatusKind.Attention, document.Status.Current.Kind);
        Assert.Contains("Zones that could not be read: 1.", document.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASearch_FindsAnAddressInEveryZone_AndSaysWhatItCouldNotSearch()
    {
        var harness = await DnsHarness.CreateAsync();
        var query = new DnsSearchQuery { Address = IPAddress.Parse("192.0.2.10") };
        using var document = await harness.OpenRecordsAsync(DnsRecordsRequest.ForSearch(query));

        Assert.True(document.IsSearch);
        Assert.Equal("DNS record search", document.Title);
        Assert.Equal(
            ["2.0.192.in-addr.arpa:10", "_msdcs.contoso.test:gc", "contoso.test:@", "contoso.test:dc01"],
            document.Rows.Select(r => $"{r.ZoneName}:{r.Name}").Order(StringComparer.Ordinal));
        Assert.Equal("Records found: 4; zones searched: 6 of 6", document.LoadedText);
        Assert.Equal(PageStatusKind.Attention, document.Status.Current.Kind);
        Assert.Contains("did not give: 1", document.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnotherSearch_ReplacesTheResults()
    {
        var harness = await DnsHarness.CreateAsync();
        using var document = await harness.OpenRecordsAsync(
            DnsRecordsRequest.ForSearch(new DnsSearchQuery { Address = IPAddress.Parse("192.0.2.10") }));
        var next = DnsRecordsRequest.ForSearch(new DnsSearchQuery { Type = DnsRecordType.CNAME });
        Assert.True(DnsViewModelFactory.Matches(document, next));

        // Filters of the old results would hide the new ones.
        document.SelectedType = document.TypeOptions.Single(o => o.Type == DnsRecordType.A);
        document.SearchText = "dc01";

        await document.ApplyAsync(next);

        Assert.Equal(string.Empty, document.SearchText);
        Assert.Null(document.SelectedType!.Type);

        Assert.Same(next, document.Request);
        var row = Assert.Single(document.Rows);
        Assert.Equal("drukarka-łódź", row.Name);
        Assert.Equal("Records found: 1; zones searched: 6 of 6", document.LoadedText);
    }

    [Fact]
    public async Task ASearchWithNothing_SaysNothingFound()
    {
        var harness = await DnsHarness.CreateAsync();
        using var document = await harness.OpenRecordsAsync(DnsRecordsRequest.ForSearch(new DnsSearchQuery { Text = "brak-takiego" }));

        Assert.Empty(document.Rows);
        Assert.Equal("Nothing found.", document.EmptyState.Message);
        Assert.Equal("Records found: 0; zones searched: 6 of 6", document.LoadedText);
    }

    [Fact]
    public async Task Export_WritesTheShownRows_WithFormulaProtection()
    {
        var harness = await DnsHarness.CreateAsync();
        harness.Builder.AddDnsNode(harness.Sample.CustomZone, "=HIPERŁĄCZE", [FakeDnsData.Txt("@cmd")]);
        using var document = await harness.OpenZoneAsync(harness.Sample.CustomZone, "aplikacje.test");
        using var file = DnsHarness.CsvFile();
        harness.B2.Files.NextSavePath = file.Path;

        await document.ExportCsvCommand.ExecuteAsync(null);

        var lines = await File.ReadAllLinesAsync(file.Path, TestContext.Current.CancellationToken);
        Assert.Equal(3, lines.Length);
        Assert.StartsWith("Zone,Name,Full name,Type,Data,TTL,Time stamp,Can be scavenged from,State,Owner", lines[0], StringComparison.Ordinal);
        Assert.Contains(lines, l => l.StartsWith("aplikacje.test,'=HIPERŁĄCZE,", StringComparison.Ordinal) && l.Contains("TXT", StringComparison.Ordinal));
        Assert.StartsWith("DNS records – aplikacje.test_", harness.B2.Files.LastDefaultFileName, StringComparison.Ordinal);

        document.SearchText = "crm";
        await document.ExportCsvCommand.ExecuteAsync(null);
        Assert.Equal(2, (await File.ReadAllLinesAsync(file.Path, TestContext.Current.CancellationToken)).Length);
    }

    [Fact]
    public async Task ALanguageSwitch_RewritesTheTexts_WithoutReadingAgain()
    {
        var harness = await DnsHarness.CreateAsync();
        using var document = await harness.OpenZoneAsync(harness.Sample.ForwardZone, "contoso.test");
        document.SelectedType = document.TypeOptions.Single(o => o.Type == DnsRecordType.A);
        var operations = harness.Session.Operations.Count;

        harness.B2.Localizer.SetCulture(Polish);

        Assert.Equal(operations, harness.Session.Operations.Count);
        Assert.Equal("Rekordy DNS strefy contoso.test", document.Title);
        Assert.Equal("Rekordy: 14, przedawnione: 1, usunięte: 1", document.LoadedText);
        Assert.Equal("Pokazane: 5 z 14", document.FilterText);
        Assert.Equal(DnsRecordType.A, document.SelectedType!.Type);
        Assert.Equal("Wszystkie typy", document.TypeOptions[0].Name);
        Assert.Equal("Przedawniony", document.Rows.Single(r => r.Name == "waw-pc001").StateText);
    }

    [Fact]
    public async Task Disposing_DropsTheRecords_AndStopsFollowingTheSession()
    {
        var harness = await DnsHarness.CreateAsync();
        var document = await harness.OpenZoneAsync(harness.Sample.ForwardZone, "contoso.test");

        document.Dispose();

        Assert.Empty(document.Rows);
        var operations = harness.Session.Operations.Count;
        await harness.B2.Sessions.DisconnectAsync();
        Assert.Equal(operations, harness.Session.Operations.Count);
        Assert.False(document.HasError);
    }

    /// <summary>Hosts <c>host001</c>… in the legacy zone (which has <c>www</c>).</summary>
    private static void AddHosts(DnsHarness harness, int count)
    {
        for (var i = 1; i <= count; i++)
        {
            var name = string.Create(CultureInfo.InvariantCulture, $"host{i:000}");
            harness.Builder.AddDnsNode(harness.Sample.LegacyZone, name, [FakeDnsData.A($"198.51.100.{(i % 250) + 1}")]);
        }
    }
}
