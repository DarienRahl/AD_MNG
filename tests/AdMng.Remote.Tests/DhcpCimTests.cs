using System.Reflection;
using AdMng.Core.Computers.Remote;
using AdMng.Core.Dhcp;
using AdMng.Testing;

namespace AdMng.Remote.Tests;

public class DhcpCimTests
{
    private const string Namespace = "root/Microsoft/Windows/DHCP";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Dictionary<string, object?> Bag(params (string Name, object? Value)[] values) =>
        values.ToDictionary(v => v.Name, v => v.Value, StringComparer.OrdinalIgnoreCase);

    /// <summary>The fake CIM layer: records every call and answers with the rows given for it.</summary>
    private sealed class FakeCim : ICimStaticMethods
    {
        public List<(string Namespace, string Class, string Method, string Input)> Calls { get; } = [];

        public Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>> Rows { get; } = [];

        public Exception? Failure { get; set; }

        /// <summary>Holds every call until it is set (the MI calls block).</summary>
        public ManualResetEventSlim? Gate { get; set; }

        public int Disposed { get; private set; }

        public IReadOnlyList<IReadOnlyDictionary<string, object?>> Invoke(
            string namespaceName,
            string className,
            string methodName,
            IReadOnlyList<CimInput> input,
            CancellationToken cancellationToken)
        {
            Calls.Add((namespaceName, className, methodName, string.Join(", ", input.Select(i => $"{i.Name}={i.Value} ({i.Value.GetType().Name})"))));
            Gate?.Wait(cancellationToken);
            return Failure is null ? Rows.GetValueOrDefault(className) ?? [] : throw Failure;
        }

        public void Dispose() => Disposed++;
    }

    private static DhcpCimSession Session(FakeCim cim) => new(cim);

    [Fact]
    public async Task EveryQuestion_IsOneGetMethodOfTheProvider_WithItsInputs()
    {
        var cim = new FakeCim();
        var session = Session(cim);

        await session.GetScopesAsync(Ct);
        await session.GetScopeStatisticsAsync(Ct);
        await session.GetOptionsAsync(null, Ct);
        await session.GetOptionsAsync("192.0.2.0", Ct);
        await session.GetLeasesAsync("192.0.2.0", allStates: false, Ct);
        await session.GetLeasesAsync("192.0.2.0", allStates: true, Ct);
        await session.GetReservationsAsync("192.0.2.0", Ct);

        Assert.Equal(
            [
                ("PS_DhcpServerv4Scope", "Get", ""),
                ("PS_DhcpServerv4ScopeStatistics", "Get", ""),
                ("PS_DhcpServerv4OptionValue", "Get", "All=True (Boolean)"),
                ("PS_DhcpServerv4OptionValue", "Get", "ScopeId=192.0.2.0 (String), All=True (Boolean)"),
                ("PS_DhcpServerv4Lease", "GetByScopeId", "ScopeId=192.0.2.0 (String)"),
                ("PS_DhcpServerv4Lease", "GetByScopeId", "ScopeId=192.0.2.0 (String), AllLeases=True (Boolean)"),
                ("PS_DhcpServerv4Reservation", "GetByScopeId", "ScopeId=192.0.2.0 (String)"),
            ],
            cim.Calls.Select(c => (c.Class, c.Method, c.Input)));
        Assert.All(cim.Calls, c => Assert.Equal(Namespace, c.Namespace));

        // The provider works on the server the session is to.
        Assert.DoesNotContain(cim.Calls, c => c.Input.Contains("ComputerName", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ABlockingCall_DoesNotBlockTheCaller()
    {
        using var gate = new ManualResetEventSlim();
        var cim = new FakeCim { Gate = gate };

        var scopes = Session(cim).GetScopesAsync(Ct);

        // The call is held in the fake: the caller has its task back and the gate can still be opened.
        Assert.False(scopes.IsCompleted);
        gate.Set();
        Assert.Empty(await scopes);
    }

    [Fact]
    public void OnlyReads_Exist()
    {
        var methods = typeof(IDhcpServerSession).GetMethods(BindingFlags.Public | BindingFlags.Instance).Select(m => m.Name).ToList();

        Assert.NotEmpty(methods);
        Assert.All(methods, name => Assert.StartsWith("Get", name, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Dispose_ClosesTheSessionOnce_ThenNothingIsAsked()
    {
        var cim = new FakeCim();
        var session = Session(cim);

        await session.DisposeAsync();
        await session.DisposeAsync();

        Assert.Equal(1, cim.Disposed);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => session.GetScopesAsync(Ct));
        Assert.Empty(cim.Calls);
    }

    [Fact]
    public async Task Failures_AndCancellation_ComeThrough()
    {
        var cim = new FakeCim { Failure = new RemoteActionException(RemoteErrorKind.AccessDenied) };
        var session = Session(cim);

        var error = await Assert.ThrowsAsync<RemoteActionException>(() => session.GetScopesAsync(Ct));

        Assert.Equal(RemoteErrorKind.AccessDenied, error.Kind);
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.GetScopesAsync(cancel.Token));
        Assert.Single(cim.Calls);
    }

    [Fact]
    public async Task Scopes_AndStatistics_FromTheMiValueTypes()
    {
        var cim = new FakeCim
        {
            Rows =
            {
                ["PS_DhcpServerv4Scope"] =
                [
                    Bag(("ScopeId", "192.0.2.0"), ("Name", "Biuro Kraków"), ("Description", ""), ("SubnetMask", "255.255.255.0"),
                        ("StartRange", "192.0.2.10"), ("EndRange", "192.0.2.199"), ("SuperscopeName", null), ("LeaseDuration", TimeSpan.FromDays(8)),
                        ("State", "Active"), ("Type", "Dhcp")),
                    Bag(("ScopeId", "198.51.100.0"), ("State", "InActive"), ("LeaseDuration", "00000001123000.000000:000")),
                    Bag(("ScopeId", "203.0.113.0"), ("State", "Failover"), ("LeaseDuration", "junk")),
                    Bag(("Name", "no scope id")),
                ],
                ["PS_DhcpServerv4ScopeStatistics"] =
                [
                    Bag(("ScopeId", "192.0.2.0"), ("AddressesFree", 10u), ("AddressesInUse", 90u), ("ReservedAddress", 2u), ("PendingOffers", 0u), ("PercentageInUse", 90.0f)),
                    Bag(("ScopeId", "198.51.100.0"), ("PercentageInUse", float.NaN)),
                    Bag(("AddressesFree", 10u)),
                ],
            },
        };
        var session = Session(cim);

        var scopes = await session.GetScopesAsync(Ct);
        var statistics = await session.GetScopeStatisticsAsync(Ct);

        Assert.Equal(["192.0.2.0", "198.51.100.0", "203.0.113.0"], scopes.Select(s => s.ScopeId));
        var first = scopes[0];
        Assert.Equal(("Biuro Kraków", (string?)null, "255.255.255.0", "192.0.2.10", "192.0.2.199"), (first.Name, first.Description, first.SubnetMask, first.StartRange, first.EndRange));
        Assert.Equal((TimeSpan.FromDays(8), DhcpScopeState.Active, "Dhcp"), (first.LeaseDuration!.Value, first.State, first.Type));
        Assert.Equal((DhcpScopeState.Inactive, new TimeSpan(1, 12, 30, 0)), (scopes[1].State, scopes[1].LeaseDuration!.Value));
        Assert.Equal((DhcpScopeState.Unknown, "Failover", (TimeSpan?)null), (scopes[2].State, scopes[2].StateText, scopes[2].LeaseDuration));

        Assert.Equal(2, statistics.Count);
        Assert.Equal((10L, 90L, 2L, 0L, 90d), (statistics[0].AddressesFree, statistics[0].AddressesInUse, statistics[0].ReservedAddresses, statistics[0].PendingOffers, statistics[0].PercentageInUse!.Value));
        Assert.Null(statistics[1].PercentageInUse);
    }

    [Fact]
    public async Task Options_KeepEveryValue()
    {
        var cim = new FakeCim
        {
            Rows =
            {
                ["PS_DhcpServerv4OptionValue"] =
                [
                    Bag(("OptionId", 6u), ("Name", "DNS Servers"), ("Type", "IPv4Address"), ("Value", new[] { "192.0.2.10", "192.0.2.11" }), ("VendorClass", ""), ("UserClass", ""), ("PolicyName", "")),
                    Bag(("OptionId", 15u), ("Value", "contoso.test")),
                    Bag(("OptionId", 3u), ("Value", null), ("Name", "Router")),
                    Bag(("OptionId", "51"), ("Value", new object[] { 691200u })),
                    Bag(("Name", "no id")),
                ],
            },
        };

        var options = await Session(cim).GetOptionsAsync(null, Ct);

        Assert.Equal([6, 15, 3, 51], options.Select(o => o.OptionId));
        Assert.Equal(["192.0.2.10", "192.0.2.11"], options[0].Values);
        Assert.Null(options[0].VendorClass);
        Assert.Equal(["contoso.test"], options[1].Values);
        Assert.Empty(options[2].Values);
        Assert.Equal(["691200"], options[3].Values);
    }

    [Fact]
    public async Task Leases_AndReservations_FromTheMiValueTypes()
    {
        var expiry = new DateTime(2026, 12, 29, 8, 15, 0, DateTimeKind.Utc);
        var cim = new FakeCim
        {
            Rows =
            {
                ["PS_DhcpServerv4Lease"] =
                [
                    Bag(("IPAddress", "192.0.2.101"), ("ScopeId", "192.0.2.0"), ("ClientId", "00-15-5d-01-02-03"), ("HostName", "laptop-łukasz"),
                        ("AddressState", "Active"), ("LeaseExpiryTime", expiry), ("ClientType", "Dhcp"), ("Description", "")),
                    Bag(("IPAddress", "192.0.2.102"), ("LeaseExpiryTime", "20261229091500.000000+060")),
                    Bag(("IPAddress", "192.0.2.103"), ("LeaseExpiryTime", DateTime.MinValue)),
                    Bag(("IPAddress", "192.0.2.104"), ("LeaseExpiryTime", DateTime.MaxValue)),
                    Bag(("IPAddress", "192.0.2.105"), ("LeaseExpiryTime", "16010101000000.000000+000")),
                    Bag(("IPAddress", "192.0.2.106"), ("LeaseExpiryTime", null)),
                    Bag(("HostName", "no address")),
                ],
                ["PS_DhcpServerv4Reservation"] =
                [
                    Bag(("IPAddress", "192.0.2.150"), ("ScopeId", "192.0.2.0"), ("ClientId", "00-1a-2b-3c-4d-5e"), ("Name", "drukarka-kadry"), ("Description", "Parter"), ("Type", "Both")),
                    Bag(("Name", "no address")),
                ],
            },
        };
        var session = Session(cim);

        var leases = await session.GetLeasesAsync("192.0.2.0", allStates: true, Ct);
        var reservation = Assert.Single(await session.GetReservationsAsync("192.0.2.0", Ct));

        Assert.Equal(6, leases.Count);
        var lease = leases[0];
        Assert.Equal(("192.0.2.101", "192.0.2.0", "00-15-5d-01-02-03", "laptop-łukasz", "Active", "Dhcp", (string?)null),
            (lease.IPAddress, lease.ScopeId, lease.ClientId, lease.HostName, lease.AddressState, lease.ClientType, lease.Description));
        Assert.Equal(new DateTimeOffset(expiry), lease.LeaseExpiry);
        Assert.Equal(new DateTimeOffset(2026, 12, 29, 9, 15, 0, TimeSpan.FromHours(1)), leases[1].LeaseExpiry);
        Assert.All(leases.Skip(2), l => Assert.Null(l.LeaseExpiry));

        Assert.Equal(("192.0.2.150", "drukarka-kadry", "Parter", "Both", "00-1a-2b-3c-4d-5e"),
            (reservation.IPAddress, reservation.Name, reservation.Description, reservation.Type, reservation.ClientId));
    }

    [Theory]
    [InlineData("192.0.2.10")]
    [InlineData("fe80::1")]
    [InlineData("not a host")]
    [InlineData("")]
    public async Task TheClient_RefusesAnAddressOrABadName(string host)
    {
        var session = new FakeDirectoryBuilder().Session;

        var ex = await Assert.ThrowsAsync<RemoteActionException>(() => new CimDhcpClient().ConnectAsync(host, session, new RemoteOptions(), Ct));

        Assert.Equal(RemoteErrorKind.NotSupported, ex.Kind);
    }

    [Fact]
    public async Task TheClient_IsNotSupportedOffWindows()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Checks the guard of the other platforms.");
        var session = new FakeDirectoryBuilder().Session;

        var ex = await Assert.ThrowsAsync<RemoteActionException>(
            () => new CimDhcpClient().ConnectAsync("dhcp01.contoso.test", session, new RemoteOptions(), Ct));

        Assert.Equal(RemoteErrorKind.NotSupported, ex.Kind);
    }
}
