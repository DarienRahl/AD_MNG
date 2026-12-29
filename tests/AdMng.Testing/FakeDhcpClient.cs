using AdMng.Core.Computers.Remote;
using AdMng.Core.Dhcp;
using AdMng.Core.Directory;

namespace AdMng.Testing;

/// <summary>
/// The data of one fake DHCP server and what was asked of it. Like the real provider, only active leases are returned
/// unless every state is asked for.
/// </summary>
public sealed class FakeDhcpServer
{
    private readonly Lock _gate = new();
    private readonly List<string> _calls = [];

    public List<DhcpScope> Scopes { get; } = [];

    public List<DhcpScopeStatistics> Statistics { get; } = [];

    public List<DhcpOptionValue> ServerOptions { get; } = [];

    public Dictionary<string, List<DhcpOptionValue>> ScopeOptions { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, List<DhcpLease>> Leases { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, List<DhcpReservation>> Reservations { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Connecting fails with this kind.</summary>
    public RemoteErrorKind? ConnectFailure { get; set; }

    /// <summary>Every read fails with this kind.</summary>
    public RemoteErrorKind? Failure { get; set; }

    /// <summary>The lease and reservation reads of a scope fail with its kind.</summary>
    public Dictionary<string, RemoteErrorKind> ScopeFailures { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Awaited before every read (argument: the call as recorded), to hold or cancel it.</summary>
    public Func<string, CancellationToken, Task>? BeforeCall { get; set; }

    /// <summary>The reads in order: <c>scopes</c>, <c>statistics</c>, <c>options [scope]</c>, <c>leases scope [all]</c>, <c>reservations scope</c>.</summary>
    public IReadOnlyList<string> Calls
    {
        get
        {
            lock (_gate)
            {
                return [.. _calls];
            }
        }
    }

    /// <summary>Four scopes (nearly full, full, disabled, mostly free) with options, leases and reservations with Polish names.</summary>
    public static FakeDhcpServer Sample()
    {
        var server = new FakeDhcpServer();
        var expiry = new DateTimeOffset(2026, 12, 29, 8, 0, 0, TimeSpan.Zero);
        server.AddScope("192.0.2.0", "Biuro Kraków", "192.0.2.10", "192.0.2.199", free: 10, used: 90, description: "Piętro 2, pokoje księgowości");
        server.AddScope("198.51.100.0", "Goście", "198.51.100.100", "198.51.100.149", free: 0, used: 50);
        server.AddScope("203.0.113.0", "Drukarki stare", "203.0.113.10", "203.0.113.50", free: 41, used: 0, state: DhcpScopeState.Inactive);
        server.AddScope("10.20.30.0", "Magazyn Łódź", "10.20.30.20", "10.20.30.219", free: 160, used: 40);
        server.ServerOptions.AddRange(
        [
            new DhcpOptionValue { OptionId = 15, Name = "DNS Domain Name", Type = "String", Values = ["contoso.test"] },
            new DhcpOptionValue { OptionId = 6, Name = "DNS Servers", Type = "IPv4Address", Values = ["192.0.2.10", "192.0.2.11"] },
            new DhcpOptionValue { OptionId = 42, Name = "NTP Servers", Type = "IPv4Address", Values = ["192.0.2.10"] },
        ]);
        server.ScopeOptions["192.0.2.0"] =
        [
            new DhcpOptionValue { OptionId = 3, Name = "Router", Type = "IPv4Address", Values = ["192.0.2.1"] },
            new DhcpOptionValue { OptionId = 15, Name = "DNS Domain Name", Type = "String", Values = ["krakow.contoso.test"] },
        ];
        server.Leases["192.0.2.0"] =
        [
            Lease("192.0.2.101", "192.0.2.0", "laptop-łukasz.contoso.test", "00-15-5d-01-02-03", "Active", expiry),
            Lease("192.0.2.102", "192.0.2.0", "pc-kadry.contoso.test", "00-15-5d-0a-0b-0c", "ActiveReservation", null),
            Lease("192.0.2.110", "192.0.2.0", "telefon-zosi", "3c-22-fb-11-22-33", "Expired", expiry.AddDays(-30)),
            Lease("192.0.2.12", "192.0.2.0", "pc-stażysta", "d4-be-d9-44-55-66", "Active", expiry),
        ];
        server.Reservations["192.0.2.0"] =
        [
            Reservation("192.0.2.102", "192.0.2.0", "pc-kadry", "00-15-5d-0a-0b-0c", "Kadry"),
            Reservation("192.0.2.150", "192.0.2.0", "drukarka-księgowość", "00-1a-2b-3c-4d-5e", "Drukarka przy oknie"),
        ];
        server.Leases["198.51.100.0"] = [Lease("198.51.100.100", "198.51.100.0", "telefon-gościa", "aa-bb-cc-dd-ee-ff", "Active", expiry)];
        server.Leases["10.20.30.0"] = [Lease("10.20.30.20", "10.20.30.0", "skaner-1", "00-80-77-12-34-56", "Active", expiry)];
        return server;
    }

    /// <summary>A scope with its statistics.</summary>
    public FakeDhcpServer AddScope(
        string scopeId,
        string name,
        string start,
        string end,
        long free,
        long used,
        DhcpScopeState state = DhcpScopeState.Active,
        string? description = null)
    {
        Scopes.Add(new DhcpScope
        {
            ScopeId = scopeId,
            Name = name,
            Description = description,
            SubnetMask = "255.255.255.0",
            StartRange = start,
            EndRange = end,
            LeaseDuration = TimeSpan.FromDays(8),
            State = state,
            StateText = state.ToString(),
            Type = "Dhcp",
        });
        Statistics.Add(new DhcpScopeStatistics
        {
            ScopeId = scopeId,
            AddressesFree = free,
            AddressesInUse = used,
            ReservedAddresses = 0,
            PendingOffers = 0,
            PercentageInUse = free + used == 0 ? 0 : 100d * used / (free + used),
        });
        return this;
    }

    public static DhcpLease Lease(string address, string scopeId, string? hostName, string? clientId, string state, DateTimeOffset? expiry) => new()
    {
        IPAddress = address,
        ScopeId = scopeId,
        HostName = hostName,
        ClientId = clientId,
        AddressState = state,
        LeaseExpiry = expiry,
        ClientType = "Dhcp",
    };

    public static DhcpReservation Reservation(string address, string scopeId, string name, string clientId, string? description = null) => new()
    {
        IPAddress = address,
        ScopeId = scopeId,
        Name = name,
        ClientId = clientId,
        Description = description,
        Type = "Both",
    };

    internal async Task<IReadOnlyList<T>> ReadAsync<T>(string call, string? scopeId, Func<IEnumerable<T>> items, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            _calls.Add(call);
        }

        if (BeforeCall is { } before)
        {
            await before(call, cancellationToken).ConfigureAwait(false);
        }

        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();
        if (Failure is { } failure)
        {
            throw new RemoteActionException(failure);
        }

        if (scopeId is not null && ScopeFailures.TryGetValue(scopeId, out var scopeFailure))
        {
            throw new RemoteActionException(scopeFailure);
        }

        return [.. items()];
    }
}

/// <summary>
/// <see cref="IDhcpClient"/> over <see cref="FakeDhcpServer"/>s by host name; a host without one does not answer. Refuses
/// what the real client refuses (an address or no host name).
/// </summary>
public sealed class FakeDhcpClient : IDhcpClient
{
    private readonly Lock _gate = new();
    private readonly List<string> _connections = [];
    private int _open;

    public Dictionary<string, FakeDhcpServer> Servers { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The hosts connected to, in order (also those that failed).</summary>
    public IReadOnlyList<string> Connections
    {
        get
        {
            lock (_gate)
            {
                return [.. _connections];
            }
        }
    }

    /// <summary>Sessions opened and not yet disposed.</summary>
    public int OpenSessions => Volatile.Read(ref _open);

    /// <summary>Awaited before every connection (argument: the host), to hold or cancel it.</summary>
    public Func<string, CancellationToken, Task>? BeforeConnect { get; set; }

    public async Task<IDhcpServerSession> ConnectAsync(string hostName, IDirectorySession session, RemoteOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(options);
        if (!HostNames.IsValid(hostName))
        {
            throw new RemoteActionException(RemoteErrorKind.NotSupported);
        }

        var host = HostNames.Normalize(hostName);
        lock (_gate)
        {
            _connections.Add(host);
        }

        if (BeforeConnect is { } before)
        {
            await before(host, cancellationToken).ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!Servers.TryGetValue(host, out var server))
        {
            throw new RemoteActionException(RemoteErrorKind.Unreachable);
        }

        if (server.ConnectFailure is { } failure)
        {
            throw new RemoteActionException(failure);
        }

        Interlocked.Increment(ref _open);
        return new Session(this, server);
    }

    private sealed class Session(FakeDhcpClient client, FakeDhcpServer server) : IDhcpServerSession
    {
        private int _disposed;

        public Task<IReadOnlyList<DhcpScope>> GetScopesAsync(CancellationToken cancellationToken) =>
            Read("scopes", null, () => server.Scopes, cancellationToken);

        public Task<IReadOnlyList<DhcpScopeStatistics>> GetScopeStatisticsAsync(CancellationToken cancellationToken) =>
            Read("statistics", null, () => server.Statistics, cancellationToken);

        public Task<IReadOnlyList<DhcpOptionValue>> GetOptionsAsync(string? scopeId, CancellationToken cancellationToken) =>
            Read(
                scopeId is null ? "options" : $"options {scopeId}",
                null,
                () => scopeId is null ? server.ServerOptions : server.ScopeOptions.GetValueOrDefault(scopeId) ?? [],
                cancellationToken);

        public Task<IReadOnlyList<DhcpLease>> GetLeasesAsync(string scopeId, bool allStates, CancellationToken cancellationToken) =>
            Read(
                allStates ? $"leases {scopeId} all" : $"leases {scopeId}",
                scopeId,
                () => (server.Leases.GetValueOrDefault(scopeId) ?? []).Where(lease => allStates
                    || lease.AddressState is null or "Active" or "ActiveReservation"),
                cancellationToken);

        public Task<IReadOnlyList<DhcpReservation>> GetReservationsAsync(string scopeId, CancellationToken cancellationToken) =>
            Read($"reservations {scopeId}", scopeId, () => server.Reservations.GetValueOrDefault(scopeId) ?? [], cancellationToken);

        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                Interlocked.Decrement(ref client._open);
            }

            return ValueTask.CompletedTask;
        }

        private Task<IReadOnlyList<T>> Read<T>(string call, string? scopeId, Func<IEnumerable<T>> items, CancellationToken cancellationToken)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            return server.ReadAsync(call, scopeId, items, cancellationToken);
        }
    }
}
