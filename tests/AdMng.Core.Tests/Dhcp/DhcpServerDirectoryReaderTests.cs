using AdMng.Core.Dhcp;
using AdMng.Core.Directory;
using AdMng.Testing;

namespace AdMng.Core.Tests.Dhcp;

public class DhcpServerDirectoryReaderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<DhcpServerList> ReadAsync(FakeDirectoryBuilder builder, Func<CancellationToken, Task<IDirectoryReader?>>? catalog = null) =>
        DhcpServerDirectoryReader.ReadAsync(builder.Session, catalog, 100, Ct);

    private static AuthorizedDhcpServer Named(DhcpServerList list, string name) =>
        list.Servers.Single(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));

    [Fact]
    public async Task ListsTheServers_MergedByName_WithTheirComputers()
    {
        var builder = new FakeDirectoryBuilder();
        var sample = builder.AddSampleDhcp();

        var list = await ReadAsync(builder);

        Assert.Equal(
            ["dc01.contoso.test", "dhcp-magazyn.contoso.test", "dhcp01.contoso.test", "dhcp01.oddzial.contoso.test", "dhcp02.contoso.test", null],
            list.Servers.Select(s => s.Name));
        Assert.False(list.IsContainerMissing);
        Assert.Equal(0, list.UnreadableValues);
        Assert.False(list.IsComputerLookupFailed);
        Assert.False(list.IsCatalogUnavailable);

        var dhcp01 = Named(list, "dhcp01.contoso.test");
        Assert.Equal(["192.0.2.10", "192.0.2.13"], dhcp01.Addresses);
        Assert.Equal([sample.RootDn, sample.ServerDn], dhcp01.ListedIn.Order(StringComparer.Ordinal).ToList(), StringComparer.OrdinalIgnoreCase);
        Assert.Equal((DhcpComputerState.Found, sample.Dhcp01Dn), (dhcp01.ComputerState, dhcp01.ComputerDn));
        Assert.Equal("dhcp01.contoso.test", dhcp01.HostName);

        var controller = Named(list, "dc01.contoso.test");
        Assert.Equal((DhcpComputerState.DomainController, builder.DomainControllerDn), (controller.ComputerState, controller.ComputerDn));
        Assert.Equal((DhcpComputerState.Disabled, sample.Dhcp02Dn), (Named(list, "dhcp02.contoso.test").ComputerState, Named(list, "dhcp02.contoso.test").ComputerDn));
        Assert.Equal(DhcpComputerState.Missing, Named(list, "dhcp-magazyn.contoso.test").ComputerState);

        // Another domain and no global catalog: never "missing".
        Assert.Equal(DhcpComputerState.NotChecked, Named(list, "dhcp01.oddzial.contoso.test").ComputerState);

        var unnamed = list.Servers[^1];
        Assert.Equal((DhcpComputerState.NoName, (string?)null), (unnamed.ComputerState, unnamed.HostName));
        Assert.Equal(["192.0.2.99"], unnamed.Addresses);
    }

    [Fact]
    public async Task ReadsOneLevelOfNetServices_AndAsksForTwoAttributes()
    {
        var builder = new FakeDirectoryBuilder();
        builder.AddSampleDhcp();
        var searches = new List<FakeOperation>();
        builder.Session.BeforeOperation = operation =>
        {
            if (operation.Kind == FakeOperationKind.Search)
            {
                searches.Add(operation);
            }
        };

        await ReadAsync(builder);

        Assert.Equal($"CN=NetServices,CN=Services,CN=Configuration,DC=contoso,DC=test", searches[0].DistinguishedName);
        Assert.Empty(builder.Session.Writes);

        // One computer search for the named servers, in the domain.
        Assert.Equal(2, searches.Count);
        Assert.Equal(builder.DomainDn, searches[1].DistinguishedName);
    }

    [Fact]
    public async Task AnAddressAlone_JoinsTheServerThatHasIt()
    {
        var builder = new FakeDirectoryBuilder();
        builder.AddDhcpObject(
            "DhcpRoot",
            FakeDirectoryBuilder.DhcpServersValue("192.0.2.10", serverName: null),
            FakeDirectoryBuilder.DhcpServersValue("192.0.2.10", "dhcp01.contoso.test"),
            "s192.0.2.20$");

        var list = await ReadAsync(builder);

        Assert.Equal(2, list.Servers.Count);
        Assert.Equal("dhcp01.contoso.test", list.Servers[0].Name);
        Assert.Equal(["192.0.2.10"], list.Servers[0].Addresses);
        Assert.Equal((DhcpComputerState.NoName, "192.0.2.20"), (list.Servers[1].ComputerState, Assert.Single(list.Servers[1].Addresses)));
    }

    [Fact]
    public async Task AServerObjectWithoutValues_IsStillListed_AnAddressAsNameIsAnAddress()
    {
        var builder = new FakeDirectoryBuilder();
        builder.AddDhcpObject("dhcp-bez-wartości.contoso.test");
        builder.AddDhcpObject("192.0.2.30", "garbage", "i255.0.0.1$");

        var list = await ReadAsync(builder);

        Assert.Equal(1, list.UnreadableValues);
        Assert.Equal(2, list.Servers.Count);
        Assert.Equal("dhcp-bez-wartości.contoso.test", list.Servers[0].Name);
        Assert.Empty(list.Servers[0].Addresses);

        // A name with letters outside ASCII is no DNS host name: it cannot be opened and is not looked up.
        Assert.Null(list.Servers[0].HostName);
        Assert.Equal(DhcpComputerState.NotChecked, list.Servers[0].ComputerState);
        Assert.Null(list.Servers[1].Name);
        Assert.Equal(["192.0.2.30"], list.Servers[1].Addresses);
    }

    [Fact]
    public async Task ASingleLabelName_IsNeverMissing()
    {
        var builder = new FakeDirectoryBuilder();
        builder.AddDhcpObject("DhcpRoot", FakeDirectoryBuilder.DhcpServersValue("192.0.2.10", "dhcpsrv"));

        var server = Assert.Single((await ReadAsync(builder)).Servers);

        Assert.Equal(("dhcpsrv", DhcpComputerState.NotChecked), (server.Name, server.ComputerState));
    }

    [Fact]
    public async Task TheGlobalCatalog_FindsNamesOfOtherDomains_OnlyWhenReady()
    {
        var builder = new FakeDirectoryBuilder();
        builder.AddSampleDhcp();
        builder.AddDhcpObject("dhcp09.oddzial.contoso.test");
        var child = new FakeDirectoryBuilder("oddzial.contoso.test", guidNamespace: 1);
        var found = child.AddComputer("DHCP01");
        var catalog = new FakeGlobalCatalogReader(builder.Session, child.Session);
        var opened = 0;
        Task<IDirectoryReader?> Open(CancellationToken ct)
        {
            opened++;
            return Task.FromResult<IDirectoryReader?>(catalog);
        }

        var notReady = await ReadAsync(builder, Open);
        Assert.Equal(0, opened);
        Assert.Equal(DhcpComputerState.NotChecked, Named(notReady, "dhcp09.oddzial.contoso.test").ComputerState);

        builder.Session.Info = builder.Session.Info with { IsGlobalCatalogReady = true };
        var list = await ReadAsync(builder, Open);

        Assert.Equal(1, opened);
        var other = Named(list, "dhcp01.oddzial.contoso.test");
        Assert.Equal((DhcpComputerState.Found, found), (other.ComputerState, other.ComputerDn));
        Assert.Equal(DhcpComputerState.Missing, Named(list, "dhcp09.oddzial.contoso.test").ComputerState);
        Assert.Equal(DhcpComputerState.Missing, Named(list, "dhcp-magazyn.contoso.test").ComputerState);
        Assert.False(list.IsCatalogUnavailable);
    }

    [Fact]
    public async Task ACatalogThatFails_LeavesOtherDomainsNotChecked()
    {
        var builder = new FakeDirectoryBuilder();
        builder.AddSampleDhcp();
        builder.Session.Info = builder.Session.Info with { IsGlobalCatalogReady = true };

        var list = await ReadAsync(builder, _ => throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "No global catalog."));

        Assert.True(list.IsCatalogUnavailable);
        Assert.Equal(DhcpComputerState.NotChecked, Named(list, "dhcp01.oddzial.contoso.test").ComputerState);
        Assert.Equal(DhcpComputerState.Missing, Named(list, "dhcp-magazyn.contoso.test").ComputerState);
        Assert.Equal(DhcpComputerState.Found, Named(list, "dhcp01.contoso.test").ComputerState);
    }

    [Fact]
    public async Task AComputerLookupThatFails_KeepsTheList()
    {
        var builder = new FakeDirectoryBuilder();
        builder.AddSampleDhcp();
        builder.Session.FailNext(FakeOperationKind.Search, builder.DomainDn, DirectoryErrorKind.AccessDenied);

        var list = await ReadAsync(builder);

        Assert.True(list.IsComputerLookupFailed);
        Assert.Equal(6, list.Servers.Count);
        Assert.All(list.Servers, s => Assert.True(s.ComputerState is DhcpComputerState.NotChecked or DhcpComputerState.NoName));
    }

    [Fact]
    public async Task WithoutTheContainer_TheListIsEmptyWithANote()
    {
        var list = await ReadAsync(new FakeDirectoryBuilder());

        Assert.True(list.IsContainerMissing);
        Assert.Empty(list.Servers);
    }

    [Fact]
    public async Task AccessDeniedToTheContainer_IsAnError()
    {
        var builder = new FakeDirectoryBuilder();
        builder.AddSampleDhcp();
        builder.Session.FailNext(FakeOperationKind.Search, null, DirectoryErrorKind.AccessDenied);

        var error = await Assert.ThrowsAsync<DirectoryException>(() => ReadAsync(builder));

        Assert.Equal(DirectoryErrorKind.AccessDenied, error.Kind);
    }

    [Fact]
    public async Task ValuesBeyondTheRangeLimit_AreAllRead()
    {
        var builder = new FakeDirectoryBuilder();
        builder.AddDhcpObject("DhcpRoot", [.. Enumerable.Range(1, 7).Select(i => FakeDirectoryBuilder.DhcpServersValue($"192.0.2.{i}", $"dhcp{i:00}.contoso.test"))]);
        builder.Session.MaxValueRange = 3;

        var list = await ReadAsync(builder);

        Assert.Equal(7, list.Servers.Count);
    }

    [Fact]
    public async Task TheNames_AreEscapedInTheFilter()
    {
        var builder = new FakeDirectoryBuilder();
        builder.AddDhcpObject("DhcpRoot", "sa*)(objectClass=*)(x.contoso.test$");

        var server = Assert.Single((await ReadAsync(builder)).Servers);

        // Not a host name: nothing is searched with it.
        Assert.Null(server.HostName);
        Assert.Equal(DhcpComputerState.NotChecked, server.ComputerState);
    }

    [Fact]
    public async Task Cancellation_IsHonoured()
    {
        var builder = new FakeDirectoryBuilder();
        builder.AddSampleDhcp();
        using var cancel = new CancellationTokenSource();
        builder.Session.BeforeOperation = _ => cancel.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => DhcpServerDirectoryReader.ReadAsync(builder.Session, null, 100, cancel.Token));
    }

    [Fact]
    public async Task ToString_CarriesNoValue()
    {
        var builder = new FakeDirectoryBuilder();
        builder.AddSampleDhcp();

        var list = await ReadAsync(builder);

        Assert.DoesNotContain("contoso", list.ToString() + string.Concat(list.Servers), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("192.0.2", string.Concat(list.Servers), StringComparison.Ordinal);
        Assert.Equal("6 authorised DHCP servers", list.ToString());
    }
}
