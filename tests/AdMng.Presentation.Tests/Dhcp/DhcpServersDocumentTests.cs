using System.Globalization;
using AdMng.Core.Dhcp;
using AdMng.Presentation.Dhcp;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Dhcp;

/// <summary>
/// The authorised DHCP servers of Track N, stage N4 (docs/dev/n4-dhcp-read.md 5): the list from AD without contacting any
/// server, opening, the check of the servers (answers, failures, at most four at a time, Stop), findings, filter, export,
/// session and language.
/// </summary>
public sealed class DhcpServersDocumentTests
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    private static DhcpServerRowViewModel Row(DhcpServersDocumentViewModel document, string name) =>
        document.Rows.Single(r => r.Server.Name == name);

    [Fact]
    public async Task ListsTheAuthorisedServers_WithoutContactingAnyServer()
    {
        var harness = await DhcpHarness.CreateAsync();
        using var document = await harness.OpenServersAsync();

        Assert.Equal(
            ["dc01.contoso.test", "dhcp-magazyn.contoso.test", "dhcp01.contoso.test", "dhcp01.oddzial.contoso.test", "dhcp02.contoso.test", "(no name)"],
            document.Rows.Select(r => r.Name));
        var dhcp01 = Row(document, DhcpHarness.Server);
        Assert.Equal("192.0.2.10, 192.0.2.13", dhcp01.AddressesText);
        Assert.Equal("Computer found", dhcp01.ComputerText);
        Assert.Contains("DhcpRoot", dhcp01.ListedInText, StringComparison.Ordinal);
        Assert.Equal("Not checked", dhcp01.StatusText);
        Assert.Equal("–", dhcp01.ScopeCountText);
        Assert.Equal("Domain controller", Row(document, "dc01.contoso.test").ComputerText);
        Assert.Equal("Account disabled", Row(document, "dhcp02.contoso.test").ComputerText);
        Assert.Equal("No computer object", Row(document, "dhcp-magazyn.contoso.test").ComputerText);
        Assert.Equal("Not checked", Row(document, "dhcp01.oddzial.contoso.test").ComputerText);

        var finding = Assert.Single(document.Findings);
        Assert.Equal(DhcpFindingKind.ServerWithoutComputer, finding.Kind);
        Assert.Equal("dhcp-magazyn.contoso.test is authorised in Active Directory but has no computer object.", finding.Text);
        Assert.Equal("Authorised servers: 6", document.LoadedText);
        Assert.StartsWith("Press “Check servers”", document.CheckHintText, StringComparison.Ordinal);
        Assert.False(document.HasNotes);
        Assert.False(document.HasError);
        Assert.Equal(EmptyListState.None, document.EmptyState);

        Assert.Empty(harness.Client.Connections);
        Assert.Empty(harness.Session.Writes);
        Assert.Equal("DHCP servers", document.Title);
    }

    [Fact]
    public async Task OpeningAServer_AsksForItsTab_AndAnEntryWithoutAName_CannotBeOpened()
    {
        var harness = await DhcpHarness.CreateAsync();
        using var document = await harness.OpenServersAsync();

        Assert.False(document.OpenServerCommand.CanExecute(null));
        document.SelectedRow = document.Rows[^1];
        Assert.False(document.OpenServerCommand.CanExecute(null));
        Assert.StartsWith("Active Directory gives only an address", document.OpenHintText, StringComparison.Ordinal);

        document.SelectedRow = Row(document, DhcpHarness.Server);
        Assert.Equal(string.Empty, document.OpenHintText);
        Assert.True(document.OpenServerCommand.CanExecute(null));
        document.OpenServerCommand.Execute(null);

        var request = Assert.IsType<DhcpServerRequest>(Assert.Single(harness.Requests));
        Assert.Equal(DhcpHarness.Server, request.HostName);
        Assert.Empty(harness.Client.Connections);
    }

    [Fact]
    public async Task CheckServers_AsksEveryServer_AndShowsWhatEachSaid_WithTheFindings()
    {
        var harness = await DhcpHarness.CreateAsync();
        using var document = await harness.OpenServersAsync();
        Assert.True(document.CheckServersCommand.CanExecute(null));

        await document.CheckServersCommand.ExecuteAsync(null);

        var dhcp01 = Row(document, DhcpHarness.Server);
        Assert.Equal(("Answers", "4", "2"), (dhcp01.StatusText, dhcp01.ScopeCountText, dhcp01.NearlyFullText));
        Assert.Equal("Answers", Row(document, "dhcp-magazyn.contoso.test").StatusText);
        Assert.Equal("Access denied.", Row(document, "dc01.contoso.test").StatusText);
        Assert.Contains("DHCP Users", Row(document, "dc01.contoso.test").StatusHintText, StringComparison.Ordinal);
        Assert.Equal("The server does not answer.", Row(document, "dhcp02.contoso.test").StatusText);
        Assert.Equal("The DHCP server cannot be read from here.", Row(document, "dhcp01.oddzial.contoso.test").StatusText);
        Assert.Equal("Not checked", document.Rows[^1].StatusText);

        // The worst first (then by server name): a full scope and a silent server, then warnings, then the disabled scope.
        Assert.Equal(
            [
                DhcpFindingKind.ScopeFull, DhcpFindingKind.ServerNotAnswering, DhcpFindingKind.ServerWithoutComputer,
                DhcpFindingKind.ScopeNearlyFull, DhcpFindingKind.ScopeDisabled,
            ],
            document.Findings.Select(f => f.Kind));
        Assert.Contains(document.Findings, f => f.Text == "dhcp01.contoso.test: Scope 198.51.100.0 (Goście) is full: no free address.");
        Assert.Contains(document.Findings, f => f.Text == "dhcp01.contoso.test: Scope 192.0.2.0 (Biuro Kraków) is nearly full: 90% in use, free addresses: 10.");

        Assert.Equal(PageStatusKind.Attention, document.Status.Current.Kind);
        Assert.Equal("Servers checked: 5, answered: 2, did not answer: 1, other errors: 2.", document.Status.Current.Message);
        Assert.False(document.IsChecking);
        Assert.Equal(string.Empty, document.CheckHintText);
        Assert.Equal(0, harness.Client.OpenSessions);
        Assert.Equal(5, harness.Client.Connections.Count);
        Assert.Empty(harness.Session.Writes);
    }

    [Fact]
    public async Task CheckServers_AsksAtMostFourAtATime()
    {
        var harness = await DhcpHarness.CreateAsync();
        for (var i = 0; i < 6; i++)
        {
            var name = $"dhcp{i + 10}.contoso.test";
            harness.B2.Builder.AddDhcpObject(name, FakeDirectoryBuilder.DhcpServersValue($"192.0.2.{i + 40}", name));
            harness.Client.Servers[name] = new FakeDhcpServer();
        }

        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = 0;
        var most = 0;
        harness.Client.BeforeConnect = async (_, cancellationToken) =>
        {
            var now = Interlocked.Increment(ref running);
            InterlockedMax(ref most, now);
            await release.Task.WaitAsync(cancellationToken);
            Interlocked.Decrement(ref running);
        };
        using var document = await harness.OpenServersAsync();

        var check = document.CheckServersCommand.ExecuteAsync(null);
        await B2Harness.WaitUntilAsync(() => harness.Client.Connections.Count == 4);
        Assert.True(document.IsChecking);
        Assert.False(document.CheckServersCommand.CanExecute(null));
        Assert.Equal(PageStatusKind.Working, document.Status.Current.Kind);
        Assert.Equal(4, document.Rows.Count(r => r.Check == DhcpServerCheck.Checking));

        release.SetResult();
        await check;

        Assert.Equal(4, most);
        Assert.Equal(11, harness.Client.Connections.Count);
        Assert.Equal(0, harness.Client.OpenSessions);
    }

    [Fact]
    public async Task Stop_EndsTheCheckAtOnce_AndServersNotAskedAreNotChecked()
    {
        var harness = await DhcpHarness.CreateAsync();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Client.BeforeConnect = async (_, _) => await release.Task;
        using var document = await harness.OpenServersAsync();

        var check = document.CheckServersCommand.ExecuteAsync(null);
        await B2Harness.WaitUntilAsync(() => harness.Client.Connections.Count == 4);
        document.StopCommand.Execute(null);
        await check;

        Assert.False(document.IsChecking);
        Assert.All(document.Rows, r => Assert.Equal(DhcpServerCheck.NotChecked, r.Check));
        Assert.Equal(PageStatusKind.Attention, document.Status.Current.Kind);
        Assert.StartsWith("The check was stopped after 0 of 5 servers.", document.Status.Current.Message, StringComparison.Ordinal);
        Assert.True(document.CheckServersCommand.CanExecute(null));

        // The connections that could not be interrupted arrive late and are closed.
        release.SetResult();
        await B2Harness.WaitUntilAsync(() => harness.Client.OpenSessions == 0);
    }

    [Fact]
    public async Task WithoutAClient_TheListStillWorks_AndEveryServerSaysItCannotBeRead()
    {
        var harness = await DhcpHarness.CreateAsync(withClient: false);
        using var document = await harness.OpenServersAsync();
        Assert.Equal(6, document.Rows.Count);

        await document.CheckServersCommand.ExecuteAsync(null);

        Assert.All(document.Rows.Where(r => r.CanOpen), r => Assert.Equal("The DHCP server cannot be read from here.", r.StatusText));
        Assert.Empty(harness.Client.Connections);
    }

    [Fact]
    public async Task TheSearchText_NarrowsTheList_AndTheExportWritesWhatIsShown()
    {
        var harness = await DhcpHarness.CreateAsync();
        using var document = await harness.OpenServersAsync();
        document.SelectedRow = Row(document, DhcpHarness.Server);

        document.SearchText = "magazyn";
        Assert.Equal(["dhcp-magazyn.contoso.test"], document.Rows.Select(r => r.Name));
        Assert.Equal("Shown: 1 of 6", document.FilterText);
        Assert.Null(document.SelectedRow);

        using var file = DhcpHarness.CsvFile();
        harness.B2.Files.NextSavePath = file.Path;
        await document.ExportCsvCommand.ExecuteAsync(null);
        var lines = await File.ReadAllLinesAsync(file.Path, TestContext.Current.CancellationToken);
        Assert.Equal(2, lines.Length);
        Assert.StartsWith("Server", lines[0], StringComparison.Ordinal);
        Assert.StartsWith("dhcp-magazyn.contoso.test", lines[1], StringComparison.Ordinal);
        Assert.Contains("DHCP servers – contoso.test_", harness.B2.Files.LastDefaultFileName, StringComparison.Ordinal);

        document.SearchText = "nie-ma-takiego";
        Assert.Empty(document.Rows);
        Assert.Equal("No server matches the filter.", document.EmptyState.Message);
        document.ClearFiltersCommand.Execute(null);
        Assert.Equal(6, document.Rows.Count);
        Assert.Equal(string.Empty, document.FilterText);
    }

    [Fact]
    public async Task AForestWithoutNetServices_SaysSo()
    {
        var harness = await DhcpHarness.CreateAsync(addSample: false);
        using var document = await harness.OpenServersAsync();

        Assert.Empty(document.Rows);
        var note = Assert.Single(document.Notes);
        Assert.Contains("CN=NetServices", note, StringComparison.Ordinal);
        Assert.Equal("No DHCP server is authorised in Active Directory.", document.EmptyState.Message);
        Assert.False(document.CheckServersCommand.CanExecute(null));
    }

    [Fact]
    public async Task AGlobalCatalog_IsOpenedForNamesOfOtherDomains_AndClosedAfterTheRead()
    {
        var harness = await DhcpHarness.CreateAsync();
        var catalog = new FakeDomainControllerSession(harness.Session, "dc01.contoso.test");
        harness.B2.Connector.GlobalCatalogSession = catalog;
        await harness.B2.ReconnectAsync(new FakeDomainControllerSession(
            harness.Session, "dc01.contoso.test", info => info with { IsGlobalCatalogReady = true }));

        using var document = await harness.OpenServersAsync();

        Assert.Equal(1, harness.B2.Connector.GlobalCatalogConnectCount);
        Assert.True(catalog.IsDisposed);
        Assert.Equal("No computer object", Row(document, "dhcp01.oddzial.contoso.test").ComputerText);
    }

    [Fact]
    public async Task ASessionChange_ReadsAdAgain_AndContactsNoServer()
    {
        var harness = await DhcpHarness.CreateAsync();
        using var document = await harness.OpenServersAsync();
        await document.CheckServersCommand.ExecuteAsync(null);
        var connections = harness.Client.Connections.Count;

        await harness.ReconnectAsync();
        await B2Harness.WaitUntilAsync(() => !document.IsLoading && document.Rows.Count == 6);

        Assert.All(document.Rows, r => Assert.Equal(DhcpServerCheck.NotChecked, r.Check));
        Assert.False(document.IsConnectionChanged);
        Assert.Equal(connections, harness.Client.Connections.Count);
    }

    [Fact]
    public async Task ALanguageSwitch_RewritesTheTexts_WithoutReadingAgain()
    {
        var harness = await DhcpHarness.CreateAsync();
        using var document = await harness.OpenServersAsync();
        await document.CheckServersCommand.ExecuteAsync(null);
        var connections = harness.Client.Connections.Count;

        harness.B2.Localizer.SetCulture(Polish);

        Assert.Equal("Serwery DHCP", document.Title);
        Assert.Equal("Odpowiada", Row(document, DhcpHarness.Server).StatusText);
        Assert.Equal("Odmowa dostępu.", Row(document, "dc01.contoso.test").StatusText);
        Assert.Equal("Brak obiektu komputera", Row(document, "dhcp-magazyn.contoso.test").ComputerText);
        Assert.Contains(document.Findings, f => f.Text == "dhcp02.contoso.test nie odpowiada.");
        Assert.Equal("Autoryzowane serwery: 6", document.LoadedText);
        Assert.Equal(connections, harness.Client.Connections.Count);
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int seen;
        while (value > (seen = Volatile.Read(ref target)))
        {
            Interlocked.CompareExchange(ref target, value, seen);
        }
    }
}
