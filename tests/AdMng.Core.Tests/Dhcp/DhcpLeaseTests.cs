using AdMng.Core.Computers.Remote;
using AdMng.Core.Dhcp;
using AdMng.Testing;

namespace AdMng.Core.Tests.Dhcp;

public class DhcpLeaseTests
{
    private static readonly string[] AllScopes = ["192.0.2.0", "198.51.100.0", "203.0.113.0", "10.20.30.0"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(IDhcpServerSession Session, FakeDhcpServer Server)> ConnectAsync(FakeDhcpServer? server = null)
    {
        server ??= FakeDhcpServer.Sample();
        var client = new FakeDhcpClient();
        client.Servers["dhcp01.contoso.test"] = server;
        var session = await client.ConnectAsync("dhcp01.contoso.test", new FakeDirectoryBuilder().Session, new RemoteOptions(), Ct);
        return (session, server);
    }

    private static async Task<List<DhcpLeaseBatch>> ReadAsync(
        IDhcpServerSession session,
        IReadOnlyList<string> scopes,
        bool allStates = false,
        string? search = null)
    {
        var batches = new List<DhcpLeaseBatch>();
        await foreach (var batch in DhcpLeaseReader.ReadAsync(session, scopes, allStates, DhcpLeaseQuery.Parse(search), Ct))
        {
            batches.Add(batch);
        }

        return batches;
    }

    [Fact]
    public async Task OneScope_MergesLeasesAndReservationsByAddress_OrderedByNumber()
    {
        var (session, server) = await ConnectAsync();

        var batch = Assert.Single(await ReadAsync(session, ["192.0.2.0"]));

        Assert.Null(batch.Failure);
        Assert.Equal(["192.0.2.12", "192.0.2.101", "192.0.2.102", "192.0.2.150"], batch.Entries.Select(e => e.IPAddress));
        Assert.All(batch.Entries, e => Assert.Equal("192.0.2.0", e.ScopeId));

        var kadry = batch.Entries[2];
        Assert.Equal(("pc-kadry.contoso.test", "pc-kadry", "ActiveReservation", true), (kadry.HostName, kadry.ReservationName, kadry.AddressState, kadry.IsReserved));
        Assert.Equal("Kadry", kadry.Description);

        var printer = batch.Entries[3];
        Assert.Null(printer.Lease);
        Assert.Equal((null, "drukarka-księgowość", "00-1a-2b-3c-4d-5e", true), (printer.HostName, printer.ReservationName, printer.ClientId, printer.IsReserved));
        Assert.Null(printer.LeaseExpiry);
        Assert.False(batch.Entries[1].IsReserved);
        Assert.Equal(["leases 192.0.2.0", "reservations 192.0.2.0"], server.Calls);
    }

    [Fact]
    public async Task AllStates_AlsoReturnsTheOtherLeases()
    {
        var (session, server) = await ConnectAsync();

        var batch = Assert.Single(await ReadAsync(session, ["192.0.2.0"], allStates: true));

        Assert.Contains(batch.Entries, e => e.HostName == "telefon-zosi" && e.AddressState == "Expired");
        Assert.Equal("leases 192.0.2.0 all", server.Calls[0]);
    }

    [Fact]
    public async Task OverAllScopes_OneBatchPerScope_AsItGoes()
    {
        var (session, server) = await ConnectAsync();
        var seen = new List<string>();

        await foreach (var batch in DhcpLeaseReader.ReadAsync(session, AllScopes, false, null, Ct))
        {
            seen.Add($"{batch.ScopeId}: {server.Calls.Count} calls");
        }

        Assert.Equal(["192.0.2.0: 2 calls", "198.51.100.0: 4 calls", "203.0.113.0: 6 calls", "10.20.30.0: 8 calls"], seen);
    }

    [Theory]
    [InlineData("łukasz", "192.0.2.101")]
    [InlineData("ŁUKASZ", "192.0.2.101")]
    [InlineData("księgowość", "192.0.2.150")] // the reservation name
    [InlineData("192.0.2.102", "192.0.2.102")] // a full address is that address only
    [InlineData("192.0.2.1.", "")]
    [InlineData("192.0.2.10.", "")]
    [InlineData("10.20", "10.20.30.20")] // the start of an address
    [InlineData("00-15-5D-01", "192.0.2.101")]
    [InlineData("00:15:5d:0a", "192.0.2.102")]
    [InlineData("0015.5d0a", "192.0.2.102")]
    [InlineData("001a2b3c", "192.0.2.150")]
    [InlineData("008077123456", "10.20.30.20")] // digits that cannot begin an address are a MAC address
    [InlineData("0080.7712", "10.20.30.20")]
    [InlineData("7712", "10.20.30.20")]
    [InlineData("aa bb cc", "198.51.100.100")]
    [InlineData("  skaner  ", "10.20.30.20")]
    [InlineData("nie-ma-takiego", "")]
    public async Task TheSearch_MatchesNamesAddressesAndMacs(string search, string expected)
    {
        var (session, _) = await ConnectAsync();

        var found = (await ReadAsync(session, AllScopes, search: search)).SelectMany(b => b.Entries).Select(e => e.IPAddress);

        Assert.Equal(expected.Length == 0 ? [] : expected.Split(','), found);
    }

    [Fact]
    public async Task AFullAddress_IsOnlyItself_AShorterOneIsAStart()
    {
        var (session, _) = await ConnectAsync();

        // "192.0.2.10" is a full address (no such lease) although 192.0.2.101 and 192.0.2.102 start with it.
        Assert.Empty((await ReadAsync(session, AllScopes, search: "192.0.2.10")).SelectMany(b => b.Entries));
        Assert.Equal(4, (await ReadAsync(session, AllScopes, search: "192.0.2")).Sum(b => b.Entries.Count));
    }

    [Theory]
    [InlineData("0015", true)] // four digits cannot begin an address
    [InlineData("001500", true)]
    [InlineData("0015.0000", true)]
    [InlineData("0.0.1.5.0", true)] // more than four groups
    [InlineData("001", false)]
    [InlineData("15.0000", true)] // a long group
    [InlineData("15.00.00", false)] // can begin an address: not a MAC
    [InlineData("15.00.00.", false)]
    [InlineData("abc", false)] // fewer than four hex digits
    [InlineData("abcd", true)]
    [InlineData("00-15", true)]
    [InlineData("pc-dom", false)] // not hex
    public void TheSearch_OnlyTreatsEnoughHexDigitsAsAMac(string search, bool mac)
    {
        var entry = new DhcpClientEntry
        {
            IPAddress = "192.0.2.5",
            ScopeId = "192.0.2.0",
            Lease = new DhcpLease { IPAddress = "192.0.2.5", ClientId = "ab-cd-00-15-00-00" },
        };

        Assert.Equal(mac, DhcpLeaseQuery.Parse(search).Matches(entry));
    }

    [Theory]
    [InlineData("00-15-5d-01-02-03", "00155D010203")]
    [InlineData("00:15:5D:01:02:03", "00155D010203")]
    [InlineData("0015.5d01.0203", "00155D010203")]
    [InlineData("00 15 5d 01 02 03", "00155D010203")]
    [InlineData("not a mac", null)]
    [InlineData("---", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ClientIds_Normalize(string? clientId, string? expected) => Assert.Equal(expected, DhcpClientIds.Normalize(clientId));

    [Fact]
    public async Task AScopeThatFails_IsSkipped_AndTheReadGoesOn()
    {
        var server = FakeDhcpServer.Sample();
        server.ScopeFailures["198.51.100.0"] = RemoteErrorKind.Failed;
        var (session, _) = await ConnectAsync(server);

        var batches = await ReadAsync(session, AllScopes);

        Assert.Equal(4, batches.Count);
        Assert.Equal((RemoteErrorKind.Failed, 0), (batches[1].Failure!.Value, batches[1].Entries.Count));
        Assert.Single(batches[3].Entries);
    }

    [Theory]
    [InlineData(RemoteErrorKind.Unreachable)]
    [InlineData(RemoteErrorKind.AccessDenied)]
    [InlineData(RemoteErrorKind.AuthenticationFailed)]
    [InlineData(RemoteErrorKind.Timeout)]
    [InlineData(RemoteErrorKind.WinRmNotAvailable)]
    [InlineData(RemoteErrorKind.NotSupported)]
    public async Task AFailureOfTheConnectionOrTheRights_EndsTheRead(RemoteErrorKind kind)
    {
        var server = FakeDhcpServer.Sample();
        server.ScopeFailures["198.51.100.0"] = kind;
        var (session, _) = await ConnectAsync(server);
        var scopes = new List<string>();

        var error = await Assert.ThrowsAsync<RemoteActionException>(async () =>
        {
            await foreach (var batch in DhcpLeaseReader.ReadAsync(session, AllScopes, false, null, Ct))
            {
                scopes.Add(batch.ScopeId);
            }
        });

        Assert.Equal(kind, error.Kind);
        Assert.Equal(["192.0.2.0"], scopes);
    }

    [Fact]
    public async Task Stop_EndsTheReadBetweenScopes()
    {
        var (session, server) = await ConnectAsync();
        using var cancel = new CancellationTokenSource();
        var batches = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in DhcpLeaseReader.ReadAsync(session, AllScopes, false, null, cancel.Token))
            {
                batches++;
                await cancel.CancelAsync();
            }
        });

        Assert.Equal(1, batches);
        Assert.Equal(2, server.Calls.Count);
    }

    [Fact]
    public async Task Stop_WhileAScopeIsRead_IsNotAFailedScope()
    {
        var server = FakeDhcpServer.Sample();
        using var cancel = new CancellationTokenSource();
        server.BeforeCall = async (call, _) =>
        {
            await cancel.CancelAsync();
            throw new RemoteActionException(RemoteErrorKind.Failed);
        };
        var (session, _) = await ConnectAsync(server);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var batch in DhcpLeaseReader.ReadAsync(session, AllScopes, false, null, cancel.Token))
            {
                Assert.Fail(batch.ScopeId);
            }
        });
    }

    [Fact]
    public void Merge_KeepsTheFirstOfARepeatedAddress()
    {
        var entries = DhcpLeaseReader.Merge(
            "192.0.2.0",
            [FakeDhcpServer.Lease("192.0.2.5", "192.0.2.0", "a", "01", "Active", null), FakeDhcpServer.Lease("192.0.2.5", "192.0.2.0", "b", "02", "Active", null)],
            [FakeDhcpServer.Reservation("192.0.2.5", "192.0.2.0", "r1", "01"), FakeDhcpServer.Reservation("192.0.2.5", "192.0.2.0", "r2", "01")]);

        var entry = Assert.Single(entries);
        Assert.Equal(("a", "r1"), (entry.HostName, entry.ReservationName));
    }
}
