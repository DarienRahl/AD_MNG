using System.Globalization;
using AdMng.Core.Computers.Remote;
using AdMng.Core.Csv;
using AdMng.Presentation.Dhcp;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Dhcp;

/// <summary>
/// The leases tab: one scope, or a search over all scopes of a server. Active leases or all states, the filter, streamed
/// scopes, failing scopes, Stop, session change and the export with formula protection.
/// </summary>
public sealed class DhcpLeasesDocumentTests
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    private static DhcpLeasesRequest Office => DhcpLeasesRequest.ForScope(DhcpHarness.Server, "192.0.2.0", "Biuro Kraków");

    private static DhcpLeasesRequest Search(string text) => DhcpLeasesRequest.ForSearch(DhcpHarness.Server, text);

    [Fact]
    public async Task AScope_ShowsItsActiveLeasesAndReservations_ByAddressNumber()
    {
        var harness = await DhcpHarness.CreateAsync();
        using var document = await harness.OpenLeasesAsync(Office);

        Assert.Equal("Leases 192.0.2.0 – dhcp01.contoso.test", document.Title);
        Assert.Equal("Scope 192.0.2.0 (Biuro Kraków)", document.Heading);
        Assert.Equal(["192.0.2.12", "192.0.2.101", "192.0.2.102", "192.0.2.150"], document.Rows.Select(r => r.IPAddress));
        var laptop = document.Rows[1];
        Assert.Equal(("laptop-łukasz.contoso.test", "00-15-5d-01-02-03", "Active"), (laptop.HostName, laptop.ClientId, laptop.StateText));
        Assert.NotEqual("–", laptop.ExpiryText);
        Assert.False(laptop.IsReserved);
        Assert.Equal(("Reservation, active", "Yes", "pc-kadry"), (document.Rows[2].StateText, document.Rows[2].ReservedText, document.Rows[2].ReservationName));
        var printer = document.Rows[3];
        Assert.Equal(("Reservation without a lease", "Drukarka przy oknie", "–"), (printer.StateText, printer.Description, printer.ExpiryText));

        Assert.Equal("Addresses: 4 · reserved: 2", document.LoadedText);
        Assert.Equal(["leases 192.0.2.0", "reservations 192.0.2.0"], harness.Dhcp01.Calls);
        Assert.Equal(0, harness.Client.OpenSessions);
        Assert.Equal(string.Empty, document.FilterText);
        Assert.Empty(harness.Session.Writes);
    }

    [Fact]
    public async Task AllStates_ReadsAgain_AndShowsTheExpiredLease()
    {
        var harness = await DhcpHarness.CreateAsync();
        using var document = await harness.OpenLeasesAsync(Office);

        document.AllStates = true;
        await B2Harness.WaitUntilAsync(() => !document.IsLoading && document.Rows.Count == 5);

        Assert.Equal("Expired", document.Rows.Single(r => r.IPAddress == "192.0.2.110").StateText);
        Assert.Contains("leases 192.0.2.0 all", harness.Dhcp01.Calls);
        Assert.Equal(2, harness.Client.Connections.Count);
    }

    [Fact]
    public async Task TheFilter_MatchesAMacWithOtherSeparators_AndAName()
    {
        var harness = await DhcpHarness.CreateAsync();
        using var document = await harness.OpenLeasesAsync(Office);

        document.SearchText = "00:15:5D:01";
        Assert.Equal(["192.0.2.101"], document.Rows.Select(r => r.IPAddress));
        Assert.Equal("Shown: 1 of 4", document.FilterText);

        document.SearchText = "stażysta";
        Assert.Equal(["192.0.2.12"], document.Rows.Select(r => r.IPAddress));
        document.SearchText = "nic";
        Assert.Equal("No address matches the filter.", document.EmptyState.Message);
        document.ClearFiltersCommand.Execute(null);
        Assert.Equal(4, document.Rows.Count);
    }

    [Fact]
    public async Task ASearch_ReadsEveryScopeByAddress_AndKeepsOnlyWhatMatches()
    {
        var harness = await DhcpHarness.CreateAsync();
        using var document = await harness.OpenLeasesAsync(Search("telefon"));

        Assert.Equal("DHCP search – dhcp01.contoso.test", document.Title);
        Assert.Equal("Search for “telefon” in all scopes", document.Heading);

        // The expired phone is not asked for; the active one of the guests' scope is found.
        var row = Assert.Single(document.Rows);
        Assert.Equal(("198.51.100.100", "198.51.100.0 (Goście)", "telefon-gościa"), (row.IPAddress, row.ScopeText, row.HostName));
        Assert.Equal("Found: 1 · scopes searched: 4 of 4", document.LoadedText);
        Assert.Equal(
            ["scopes", "leases 10.20.30.0", "reservations 10.20.30.0", "leases 192.0.2.0", "reservations 192.0.2.0", "leases 198.51.100.0",
                "reservations 198.51.100.0", "leases 203.0.113.0", "reservations 203.0.113.0"],
            harness.Dhcp01.Calls);
        Assert.Equal(0, harness.Client.OpenSessions);
    }

    [Fact]
    public async Task AnotherSearch_TakesTheSameTab()
    {
        var harness = await DhcpHarness.CreateAsync();
        using var document = await harness.OpenLeasesAsync(Search("telefon"));
        document.SearchText = "gość";

        await document.ApplyAsync(Search("198.51.100.100"));

        Assert.Equal(string.Empty, document.SearchText);
        Assert.Equal("Search for “198.51.100.100” in all scopes", document.Heading);
        Assert.Equal(["198.51.100.100"], document.Rows.Select(r => r.IPAddress));

        await document.ApplyAsync(Search("nie-ma"));
        Assert.Empty(document.Rows);
        Assert.Equal("No lease or reservation of this server matches the search.", document.EmptyState.Message);

        // A scope tab takes no search.
        using var scope = await harness.OpenLeasesAsync(Office);
        await scope.ApplyAsync(Search("telefon"));
        Assert.Equal(4, scope.Rows.Count);
    }

    [Fact]
    public async Task ASearch_SkipsAScopeThatFails_AndSaysSo()
    {
        var harness = await DhcpHarness.CreateAsync();
        harness.Dhcp01.ScopeFailures["192.0.2.0"] = RemoteErrorKind.Failed;
        using var document = await harness.OpenLeasesAsync(Search("telefon"));

        Assert.Single(document.Rows);
        Assert.Equal("Found: 1 · scopes searched: 3 of 4", document.LoadedText);
        Assert.Equal(PageStatusKind.Attention, document.Status.Current.Kind);
        Assert.Equal("Scopes that could not be read: 1.", document.Status.Current.Message);
        Assert.False(document.HasError);
    }

    [Fact]
    public async Task AScopeTab_WhoseScopeFails_ShowsTheError()
    {
        var harness = await DhcpHarness.CreateAsync();
        harness.Dhcp01.ScopeFailures["192.0.2.0"] = RemoteErrorKind.Failed;
        using var document = await harness.OpenLeasesAsync(Office);

        Assert.True(document.HasError);
        Assert.StartsWith("Reading the DHCP server failed.", document.Error, StringComparison.Ordinal);
        Assert.Empty(document.Rows);
        Assert.Equal(string.Empty, document.LoadedText);
        Assert.Equal(PageStatusKind.Error, document.Status.Current.Kind);
        Assert.Equal(0, harness.Client.OpenSessions);
        Assert.Equal(EmptyListState.None, document.EmptyState);
    }

    [Fact]
    public async Task AFailureOfTheConnectionOrTheRights_EndsTheSearch()
    {
        var harness = await DhcpHarness.CreateAsync();
        harness.Dhcp01.ScopeFailures["192.0.2.0"] = RemoteErrorKind.AccessDenied;
        using var document = await harness.OpenLeasesAsync(Search("telefon"));

        Assert.True(document.HasError);
        Assert.Contains("Access denied.", document.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheRowsArriveScopeByScope_AndStopKeepsWhatWasRead()
    {
        var harness = await DhcpHarness.CreateAsync();
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Dhcp01.BeforeCall = async (call, cancellationToken) =>
        {
            if (call == "leases 192.0.2.0")
            {
                reached.TrySetResult();
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
        };
        using var document = harness.Factory.CreateLeases(Search("skaner"));

        var load = document.LoadAsync();
        await reached.Task;
        await B2Harness.WaitUntilAsync(() => document.Rows.Count == 1);
        Assert.True(document.IsLoading);
        Assert.Contains("scopes read: 1 of 4", document.ProgressText, StringComparison.Ordinal);

        document.StopCommand.Execute(null);
        await load;

        Assert.False(document.IsLoading);
        Assert.False(document.IsComplete);
        Assert.Equal(["10.20.30.20"], document.Rows.Select(r => r.IPAddress));
        Assert.Contains("was stopped", document.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal(0, harness.Client.OpenSessions);
    }

    [Fact]
    public async Task ASessionChange_DropsTheLeases_AndNoBoxOrFilterConnectsAgain()
    {
        var harness = await DhcpHarness.CreateAsync();
        using var document = await harness.OpenLeasesAsync(Office);

        await harness.ReconnectAsync();
        await B2Harness.WaitUntilAsync(() => document.IsConnectionChanged);

        Assert.Empty(document.Rows);
        Assert.Equal(string.Empty, document.LoadedText);
        document.AllStates = true;
        document.SearchText = "laptop";
        Assert.Single(harness.Client.Connections);
        Assert.True(document.IsConnectionChanged);
        Assert.Equal(EmptyListState.None, document.EmptyState);

        await document.RefreshAsync();
        Assert.Single(document.Rows);
        Assert.Equal(2, harness.Client.Connections.Count);
    }

    [Fact]
    public async Task InAnotherForest_NoBoxOrRefreshContactsTheServer_ANewSearchFromThereDoes()
    {
        var harness = await DhcpHarness.CreateAsync();
        using var scope = await harness.OpenLeasesAsync(Office);
        using var search = await harness.OpenLeasesAsync(Search("telefon"));

        await harness.ReconnectToAnotherForestAsync();
        await B2Harness.WaitUntilAsync(() => scope.IsOtherForest && search.IsOtherForest);

        scope.AllStates = true;
        await scope.RefreshAsync();
        await search.RefreshAsync();
        Assert.True(scope.HasError);
        Assert.Empty(scope.Rows);
        Assert.Empty(search.Rows);
        Assert.Equal(2, harness.Client.Connections.Count);

        await search.ApplyAsync(Search("laptop"));
        Assert.False(search.IsOtherForest);
        Assert.Single(search.Rows);
        Assert.Equal(3, harness.Client.Connections.Count);
    }

    [Fact]
    public async Task TheExport_WritesHostNamesAsText_NeverAsFormulas()
    {
        var harness = await DhcpHarness.CreateAsync();
        harness.Dhcp01.Leases["192.0.2.0"].Add(FakeDhcpServer.Lease("192.0.2.13", "192.0.2.0", "=HYPERLINK(\"x\")", "00-11-22-33-44-55", "Active", null));
        using var document = await harness.OpenLeasesAsync(Office);
        using var file = DhcpHarness.CsvFile();
        harness.B2.Files.NextSavePath = file.Path;

        await document.ExportCsvCommand.ExecuteAsync(null);

        CsvTable table;
        using (var reader = new StreamReader(file.Path))
        {
            table = new CsvCodec().Read(reader);
        }

        Assert.Equal(5, table.Rows.Count);
        Assert.DoesNotContain(table.Rows.SelectMany(r => r), cell => cell.StartsWith('='));
        Assert.Contains(table.Rows.SelectMany(r => r), cell => cell.Contains("HYPERLINK", StringComparison.Ordinal));
        Assert.Contains("DHCP leases – 192.0.2.0_", harness.B2.Files.LastDefaultFileName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALanguageSwitch_RewritesTheTexts()
    {
        var harness = await DhcpHarness.CreateAsync();
        using var document = await harness.OpenLeasesAsync(Office);

        harness.B2.Localizer.SetCulture(Polish);

        Assert.Equal("Dzierżawy 192.0.2.0 – dhcp01.contoso.test", document.Title);
        Assert.Equal("Zakres 192.0.2.0 (Biuro Kraków)", document.Heading);
        Assert.Equal("Aktywna", document.Rows[1].StateText);
        Assert.Equal("Rezerwacja bez dzierżawy", document.Rows[3].StateText);
        Assert.Equal("Adresy: 4 · zarezerwowane: 2", document.LoadedText);
        Assert.Single(harness.Client.Connections);
    }
}
