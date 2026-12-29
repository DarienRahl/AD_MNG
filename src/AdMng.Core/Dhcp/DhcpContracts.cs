using AdMng.Core.Computers.Remote;
using AdMng.Core.Directory;

namespace AdMng.Core.Dhcp;

/// <summary>
/// Reads a DHCP server over CIM through WinRM with the WINDOW's credential (docs/dev/n4-dhcp-read.md 2.3): Kerberos only,
/// as for the computer actions of K1, and never stored. Nothing is ever changed on a server.
/// </summary>
public interface IDhcpClient
{
    /// <summary>
    /// Opens a session to <paramref name="hostName"/> with the credential of <paramref name="session"/>. The name must be a
    /// DNS host name (<see cref="HostNames.IsValid"/>), never an IP address: Kerberos needs the name.
    /// </summary>
    /// <exception cref="RemoteActionException">Not possible (kind says why).</exception>
    Task<IDhcpServerSession> ConnectAsync(string hostName, IDirectorySession session, RemoteOptions options, CancellationToken cancellationToken);
}

/// <summary>
/// An open session to one DHCP server, IPv4 only. Every call reads; every failure is a <see cref="RemoteActionException"/>.
/// </summary>
public interface IDhcpServerSession : IAsyncDisposable
{
    Task<IReadOnlyList<DhcpScope>> GetScopesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<DhcpScopeStatistics>> GetScopeStatisticsAsync(CancellationToken cancellationToken);

    /// <summary>The option values of the server (<paramref name="scopeId"/> null) or of one scope.</summary>
    Task<IReadOnlyList<DhcpOptionValue>> GetOptionsAsync(string? scopeId, CancellationToken cancellationToken);

    /// <summary>The leases of one scope: the active ones, or with <paramref name="allStates"/> every state.</summary>
    Task<IReadOnlyList<DhcpLease>> GetLeasesAsync(string scopeId, bool allStates, CancellationToken cancellationToken);

    Task<IReadOnlyList<DhcpReservation>> GetReservationsAsync(string scopeId, CancellationToken cancellationToken);
}

/// <summary>The state of a scope as the server writes it (<c>Active</c>, <c>Inactive</c>).</summary>
public enum DhcpScopeState
{
    Unknown,
    Active,
    Inactive,
}

/// <summary>An IPv4 scope. <see cref="ToString"/> carries no value.</summary>
public sealed record DhcpScope
{
    public required string ScopeId { get; init => field = DhcpText.Clean(value) ?? string.Empty; }

    public string? Name { get; init => field = DhcpText.Clean(value); }

    public string? Description { get; init => field = DhcpText.Clean(value); }

    public string? SubnetMask { get; init => field = DhcpText.Clean(value); }

    public string? StartRange { get; init => field = DhcpText.Clean(value); }

    public string? EndRange { get; init => field = DhcpText.Clean(value); }

    public string? SuperscopeName { get; init => field = DhcpText.Clean(value); }

    public TimeSpan? LeaseDuration { get; init; }

    public DhcpScopeState State { get; init; }

    /// <summary>The state as the server wrote it (shown when it is not a known one).</summary>
    public string? StateText { get; init => field = DhcpText.Clean(value); }

    /// <summary><c>Dhcp</c>, <c>Bootp</c> or <c>Both</c>.</summary>
    public string? Type { get; init => field = DhcpText.Clean(value); }

    public override string ToString() => nameof(DhcpScope);
}

/// <summary>The address counts of a scope. <see cref="ToString"/> carries no value.</summary>
public sealed record DhcpScopeStatistics
{
    public required string ScopeId { get; init => field = DhcpText.Clean(value) ?? string.Empty; }

    public long? AddressesFree { get; init; }

    public long? AddressesInUse { get; init; }

    public long? ReservedAddresses { get; init; }

    public long? PendingOffers { get; init; }

    public double? PercentageInUse { get; init; }

    /// <summary>
    /// How full the scope is, in percent: what the server says, else in use / (in use + free); null when neither tells.
    /// </summary>
    public double? Utilisation => PercentageInUse is { } percent && double.IsFinite(percent) && percent >= 0
        ? percent
        : AddressesInUse is { } used && AddressesFree is { } free && used >= 0 && free >= 0 && used + free > 0
            ? 100d * used / (used + free)
            : null;

    public override string ToString() => nameof(DhcpScopeStatistics);
}

/// <summary>One configured option. <see cref="ToString"/> carries only the number of values.</summary>
public sealed record DhcpOptionValue
{
    public required int OptionId { get; init; }

    public string? Name { get; init => field = DhcpText.Clean(value); }

    /// <summary>The data type as the server names it (<c>IPv4Address</c>, <c>String</c>, …).</summary>
    public string? Type { get; init => field = DhcpText.Clean(value); }

    public IReadOnlyList<string> Values { get; init => field = [.. value.Select(v => DhcpText.Clean(v) ?? string.Empty)]; } = [];

    public string? VendorClass { get; init => field = DhcpText.Clean(value); }

    public string? UserClass { get; init => field = DhcpText.Clean(value); }

    public string? PolicyName { get; init => field = DhcpText.Clean(value); }

    public override string ToString() => $"{nameof(DhcpOptionValue)} ({Values.Count} values)";
}

/// <summary>A lease as the server reports it. <see cref="ToString"/> carries no value.</summary>
public sealed record DhcpLease
{
    public required string IPAddress { get; init => field = DhcpText.Clean(value) ?? string.Empty; }

    public string? ScopeId { get; init => field = DhcpText.Clean(value); }

    /// <summary>The client identifier; for an Ethernet client the MAC address, e.g. <c>00-15-5d-01-02-03</c>.</summary>
    public string? ClientId { get; init => field = DhcpText.Clean(value); }

    /// <summary>The name the client gave itself (chosen by the client).</summary>
    public string? HostName { get; init => field = DhcpText.Clean(value); }

    /// <summary><c>Active</c>, <c>Offered</c>, <c>Declined</c>, <c>Expired</c>, <c>ActiveReservation</c>, <c>InactiveReservation</c>.</summary>
    public string? AddressState { get; init => field = DhcpText.Clean(value); }

    public DateTimeOffset? LeaseExpiry { get; init; }

    /// <summary><c>Dhcp</c>, <c>BootP</c>, <c>UnSpecified</c> or <c>None</c>.</summary>
    public string? ClientType { get; init => field = DhcpText.Clean(value); }

    public string? Description { get; init => field = DhcpText.Clean(value); }

    public override string ToString() => nameof(DhcpLease);
}

/// <summary>A reservation. <see cref="ToString"/> carries no value.</summary>
public sealed record DhcpReservation
{
    public required string IPAddress { get; init => field = DhcpText.Clean(value) ?? string.Empty; }

    public string? ScopeId { get; init => field = DhcpText.Clean(value); }

    public string? ClientId { get; init => field = DhcpText.Clean(value); }

    public string? Name { get; init => field = DhcpText.Clean(value); }

    public string? Description { get; init => field = DhcpText.Clean(value); }

    /// <summary><c>Dhcp</c>, <c>Bootp</c> or <c>Both</c>.</summary>
    public string? Type { get; init => field = DhcpText.Clean(value); }

    public override string ToString() => nameof(DhcpReservation);
}
