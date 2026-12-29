using System.Globalization;
using AdMng.Core.Computers.Remote;
using AdMng.Core.Dhcp;
using AdMng.Presentation.Dhcp;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Tests.Dialogs;

namespace AdMng.Presentation.Tests.Dhcp;

/// <summary>
/// The tab of one DHCP server: scopes with utilisation, server and effective scope options, findings, the way to the leases,
/// failures, Stop, the session held for the tab, a session change and the export.
/// </summary>
public sealed class DhcpServerDocumentTests
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    private static DhcpScopeRowViewModel Scope(DhcpServerDocumentViewModel document, string id) =>
        document.Rows.Single(r => r.ScopeId == id);

    [Fact]
    public async Task ReadsTheScopesByAddress_WithUtilisationFindingsAndServerOptions()
    {
        var harness = await DhcpHarness.CreateAsync();
        using var document = await harness.OpenServerAsync();

        Assert.Equal("DHCP server dhcp01.contoso.test", document.Title);
        Assert.Equal(["10.20.30.0", "192.0.2.0", "198.51.100.0", "203.0.113.0"], document.Rows.Select(r => r.ScopeId));
        var office = Scope(document, "192.0.2.0");
        Assert.Equal("Biuro Kraków", office.Name);
        Assert.Equal("192.0.2.10 – 192.0.2.199", office.RangeText);
        Assert.Equal(("Active", "8 d", "90%", "90", "10"), (office.StateText, office.LeaseDurationText, office.UtilisationText, office.InUseText, office.FreeText));
        Assert.Equal((90d, true, "Nearly full"), (office.UtilisationValue, office.HasUtilisation, office.FindingText));
        Assert.Equal("Full", Scope(document, "198.51.100.0").FindingText);
        var disabled = Scope(document, "203.0.113.0");
        Assert.Equal(("Disabled", "Disabled", true), (disabled.StateText, disabled.FindingText, disabled.IsDisabled));
        Assert.False(Scope(document, "10.20.30.0").HasFinding);

        Assert.Equal(
            [DhcpFindingKind.ScopeFull, DhcpFindingKind.ScopeNearlyFull, DhcpFindingKind.ScopeDisabled],
            document.Findings.Select(f => f.Kind));
        Assert.Equal("Scope 198.51.100.0 (Goście) is full: no free address.", document.Findings[0].Text);

        // The main options first.
        Assert.Equal([6, 15, 42], document.ServerOptions.Select(o => o.OptionId));
        Assert.Equal("192.0.2.10, 192.0.2.11", document.ServerOptions[0].ValueText);
        Assert.Equal("Server", document.ServerOptions[0].OriginText);
        Assert.Empty(document.ScopeOptions);
        Assert.Equal("Select a scope to see its options.", document.ScopeOptionsText);

        Assert.Equal("Scopes: 4 · full: 1 · nearly full: 1 · disabled: 1", document.LoadedText);
        Assert.Equal(["dhcp01.contoso.test"], harness.Client.Connections);
        Assert.Equal(["scopes", "statistics", "options"], harness.Dhcp01.Calls);
        Assert.Equal(1, harness.Client.OpenSessions);
        Assert.False(document.HasError);
        Assert.Equal(EmptyListState.None, document.EmptyState);
        Assert.Empty(harness.Session.Writes);
    }

    [Fact]
    public async Task SelectingAScope_ReadsWhatItsClientsGet_OncePerScope()
    {
        var harness = await DhcpHarness.CreateAsync();
        using var document = await harness.OpenServerAsync();

        document.SelectedScope = Scope(document, "192.0.2.0");
        await B2Harness.WaitUntilAsync(() => document.ScopeOptions.Count > 0 && !document.IsReadingOptions);

        Assert.Equal(string.Empty, document.ScopeOptionsText);
        Assert.Equal([3, 6, 15, 42], document.ScopeOptions.Select(o => o.OptionId));
        Assert.Equal(["Scope", "Server", "Scope", "Server"], document.ScopeOptions.Select(o => o.OriginText));
        Assert.Equal("krakow.contoso.test", document.ScopeOptions.Single(o => o.OptionId == 15).ValueText);

        document.SelectedScope = Scope(document, "10.20.30.0");
        await B2Harness.WaitUntilAsync(() => !document.IsReadingOptions && document.ScopeOptions.Count == 3);
        document.SelectedScope = Scope(document, "192.0.2.0");
        await B2Harness.WaitUntilAsync(() => document.ScopeOptions.Count == 4);

        Assert.Equal(1, harness.Dhcp01.Calls.Count(c => c == "options 192.0.2.0"));
        Assert.Single(harness.Client.Connections);
    }

    [Fact]
    public async Task ALeaseTime_IsShownAsADuration()
    {
        var harness = await DhcpHarness.CreateAsync();
        harness.Dhcp01.ServerOptions.Add(new DhcpOptionValue { OptionId = 51, Name = "Lease", Values = ["691200"] });
        using var document = await harness.OpenServerAsync();

        Assert.Equal("8 d", document.ServerOptions.Single(o => o.OptionId == 51).ValueText);
    }

    [Fact]
    public async Task AValueOfAVendorClass_IsNeitherAMainOptionNorALeaseTime_AndNamesItsClass()
    {
        var harness = await DhcpHarness.CreateAsync();
        harness.Dhcp01.ServerOptions.Add(new DhcpOptionValue { OptionId = 51, VendorClass = "MSFT 5.0", Values = ["691200"] });
        using var document = await harness.OpenServerAsync();

        var vendor = document.ServerOptions.Single(o => o.OptionId == 51);

        Assert.Equal(("691200", "MSFT 5.0", false), (vendor.ValueText, vendor.ClassText, vendor.IsMain));
        Assert.Same(vendor, document.ServerOptions[^1]);
    }

    [Fact]
    public async Task AFailedOptionRead_SaysWhy_AndKeepsTheRest()
    {
        var harness = await DhcpHarness.CreateAsync();
        using var document = await harness.OpenServerAsync();
        harness.Dhcp01.Failure = RemoteErrorKind.Timeout;

        document.SelectedScope = Scope(document, "192.0.2.0");
        await B2Harness.WaitUntilAsync(() => !document.IsReadingOptions && document.ScopeOptionsText.Length > 0);

        Assert.StartsWith("Could not read the options of this scope. The server did not answer in time.", document.ScopeOptionsText, StringComparison.Ordinal);
        Assert.Empty(document.ScopeOptions);
        Assert.Equal(4, document.Rows.Count);
        Assert.False(document.HasError);
    }

    [Fact]
    public async Task ShowLeasesAndTheSearch_AskForTheirTabs()
    {
        var harness = await DhcpHarness.CreateAsync();
        using var document = await harness.OpenServerAsync();

        Assert.False(document.ShowLeasesCommand.CanExecute(null));
        Assert.False(document.SearchLeasesCommand.CanExecute(null));
        document.SelectedScope = Scope(document, "192.0.2.0");
        document.ShowLeasesCommand.Execute(null);
        document.LeaseSearchText = "   ";
        Assert.False(document.SearchLeasesCommand.CanExecute(null));
        document.LeaseSearchText = " 00-15-5d ";
        document.SearchLeasesCommand.Execute(null);

        var scope = Assert.IsType<DhcpLeasesRequest>(harness.Requests[0]);
        Assert.Equal((DhcpHarness.Server, "192.0.2.0", "Biuro Kraków", false), (scope.HostName, scope.ScopeId, scope.ScopeName, scope.IsSearch));
        var search = Assert.IsType<DhcpLeasesRequest>(harness.Requests[1]);
        Assert.Equal((true, "00-15-5d"), (search.IsSearch, search.SearchText));
        Assert.DoesNotContain("00-15", search.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheSearchText_NarrowsTheScopes_AndKeepsTheSelectionWhenItMatches()
    {
        var harness = await DhcpHarness.CreateAsync();
        using var document = await harness.OpenServerAsync();
        document.SelectedScope = Scope(document, "192.0.2.0");

        document.SearchText = "kraków";
        Assert.Equal(["192.0.2.0"], document.Rows.Select(r => r.ScopeId));
        Assert.Equal("Shown: 1 of 4", document.FilterText);
        Assert.Equal("192.0.2.0", document.SelectedScope?.ScopeId);

        document.SearchText = "brak-takiego";
        Assert.Null(document.SelectedScope);
        Assert.Equal("No scope matches the filter.", document.EmptyState.Message);
        document.ClearFiltersCommand.Execute(null);
        Assert.Equal(4, document.Rows.Count);
    }

    [Fact]
    public async Task AccessDenied_ShowsTheErrorWithAHint_AndRetryReadsAgain()
    {
        var harness = await DhcpHarness.CreateAsync();
        var controller = harness.Client.Servers["dc01.contoso.test"];
        using var document = await harness.OpenServerAsync("dc01.contoso.test");

        Assert.True(document.HasError);
        Assert.Contains("Access denied.", document.Error, StringComparison.Ordinal);
        Assert.Contains("DHCP Users", document.Error, StringComparison.Ordinal);
        Assert.Empty(document.Rows);
        Assert.Equal(PageStatusKind.Error, document.Status.Current.Kind);
        Assert.Equal("AccessDenied", document.Status.Current.Log.Code.ToString());
        Assert.DoesNotContain("dc01", document.Status.Current.Log.ToString(), StringComparison.Ordinal);
        Assert.Equal(EmptyListState.None, document.EmptyState);
        Assert.Equal(0, harness.Client.OpenSessions);

        controller.ConnectFailure = null;
        controller.AddScope("192.0.2.0", "Test", "192.0.2.10", "192.0.2.20", free: 5, used: 5);
        await document.RefreshAsync();
        Assert.False(document.HasError);
        Assert.Single(document.Rows);
    }

    [Fact]
    public async Task WithoutAClient_TheTabSaysItCannotRead()
    {
        var harness = await DhcpHarness.CreateAsync(withClient: false);
        using var document = await harness.OpenServerAsync();

        Assert.Contains("The DHCP server cannot be read from here.", document.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stop_LeavesTheTabWithAWayToReadAgain_AndClosesTheSession()
    {
        var harness = await DhcpHarness.CreateAsync();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Dhcp01.BeforeCall = async (_, cancellationToken) =>
        {
            started.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
        };
        using var document = harness.Factory.CreateServer(new DhcpServerRequest(DhcpHarness.Server));

        var load = document.LoadAsync();
        await started.Task;
        Assert.True(document.IsLoading);
        document.StopCommand.Execute(null);
        await load;

        Assert.False(document.IsLoading);
        Assert.False(document.IsComplete);
        Assert.Empty(document.Rows);
        Assert.Equal(PageStatusKind.Attention, document.Status.Current.Kind);
        Assert.Contains("was stopped", document.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal(0, harness.Client.OpenSessions);
    }

    [Fact]
    public async Task ASessionChange_DropsEverything_AndWaitsForRefresh()
    {
        var harness = await DhcpHarness.CreateAsync();
        using var document = await harness.OpenServerAsync();
        document.SelectedScope = Scope(document, "192.0.2.0");
        await B2Harness.WaitUntilAsync(() => document.ScopeOptions.Count > 0);

        await harness.ReconnectAsync();
        await B2Harness.WaitUntilAsync(() => document.IsConnectionChanged && harness.Client.OpenSessions == 0);

        Assert.Empty(document.Rows);
        Assert.Empty(document.ServerOptions);
        Assert.Empty(document.ScopeOptions);
        Assert.Empty(document.Findings);
        Assert.Null(document.SelectedScope);
        Assert.Equal(string.Empty, document.LoadedText);
        Assert.Equal(PageStatusKind.Attention, document.Status.Current.Kind);
        Assert.Equal("The connection of this window changed. No server is contacted until you press “Refresh”.", document.Status.Current.Message);
        Assert.Equal(["dhcp01.contoso.test"], harness.Client.Connections);
        document.LeaseSearchText = "telefon";
        Assert.False(document.SearchLeasesCommand.CanExecute(null));

        await document.RefreshAsync();
        Assert.True(document.SearchLeasesCommand.CanExecute(null));
        Assert.False(document.IsConnectionChanged);
        Assert.Equal(4, document.Rows.Count);
        Assert.Equal(2, harness.Client.Connections.Count);
    }

    [Fact]
    public async Task InAnotherForest_TheServerIsNotContacted_UntilItIsAskedForThere()
    {
        var harness = await DhcpHarness.CreateAsync();
        using var document = await harness.OpenServerAsync();

        await harness.ReconnectToAnotherForestAsync();
        await B2Harness.WaitUntilAsync(() => document.IsOtherForest && harness.Client.OpenSessions == 0);

        const string Message = "This server was opened from the list of another forest, so it is not contacted. Open it again from “DHCP servers”.";
        Assert.False(document.IsConnectionChanged);
        Assert.Equal((Message, Message), (document.Error, document.Status.Current.Message));
        document.LeaseSearchText = "telefon";
        Assert.False(document.SearchLeasesCommand.CanExecute(null));
        await document.RefreshAsync();
        Assert.True(document.IsOtherForest);
        Assert.Empty(document.Rows);
        Assert.Single(harness.Client.Connections);

        // Back in the forest that listed it, Refresh reads it.
        await harness.ReconnectAsync();
        await B2Harness.WaitUntilAsync(() => document.IsConnectionChanged);
        await document.RefreshAsync();
        Assert.False(document.IsOtherForest);
        Assert.Equal(4, document.Rows.Count);

        // Asked for from the list of the other forest, it belongs there.
        await harness.ReconnectToAnotherForestAsync();
        await B2Harness.WaitUntilAsync(() => document.IsOtherForest);
        await document.ReopenAsync();
        Assert.False(document.HasError);
        Assert.Equal(4, document.Rows.Count);
        Assert.Equal(3, harness.Client.Connections.Count);
    }

    [Fact]
    public async Task ADisconnect_SaysNotConnected_AndClosingTheTabClosesTheSession()
    {
        var harness = await DhcpHarness.CreateAsync();
        var document = await harness.OpenServerAsync();

        await harness.B2.Sessions.DisconnectAsync();
        await B2Harness.WaitUntilAsync(() => document.HasError && harness.Client.OpenSessions == 0);
        Assert.Empty(document.Rows);
        document.Dispose();

        var again = await DhcpHarness.CreateAsync();
        var open = await again.OpenServerAsync();
        Assert.Equal(1, again.Client.OpenSessions);
        open.Dispose();
        await B2Harness.WaitUntilAsync(() => again.Client.OpenSessions == 0);
    }

    [Fact]
    public async Task TheExport_WritesTheShownScopes()
    {
        var harness = await DhcpHarness.CreateAsync();
        using var document = await harness.OpenServerAsync();
        using var file = DhcpHarness.CsvFile();
        harness.B2.Files.NextSavePath = file.Path;

        await document.ExportCsvCommand.ExecuteAsync(null);

        var lines = await File.ReadAllLinesAsync(file.Path, TestContext.Current.CancellationToken);
        Assert.Equal(5, lines.Length);
        Assert.StartsWith("Scope", lines[0], StringComparison.Ordinal);
        Assert.Contains("Biuro Kraków", lines[2], StringComparison.Ordinal);
        Assert.Contains("DHCP scopes – dhcp01.contoso.test_", harness.B2.Files.LastDefaultFileName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALanguageSwitch_RewritesTheTexts()
    {
        var harness = await DhcpHarness.CreateAsync();
        using var document = await harness.OpenServerAsync();
        document.SelectedScope = Scope(document, "192.0.2.0");
        await B2Harness.WaitUntilAsync(() => document.ScopeOptions.Count > 0);

        harness.B2.Localizer.SetCulture(Polish);

        Assert.Equal("Serwer DHCP dhcp01.contoso.test", document.Title);
        Assert.Equal("Prawie pełny", Scope(document, "192.0.2.0").FindingText);
        Assert.Equal("Serwer", document.ServerOptions[0].OriginText);
        Assert.Contains("Zakres", document.ScopeOptions.Select(o => o.OriginText));
        Assert.StartsWith("Zakres 198.51.100.0 (Goście) jest pełny", document.Findings[0].Text, StringComparison.Ordinal);
        Assert.Equal("Zakresy: 4 · pełne: 1 · prawie pełne: 1 · wyłączone: 1", document.LoadedText);
        Assert.Single(harness.Client.Connections);
    }
}
