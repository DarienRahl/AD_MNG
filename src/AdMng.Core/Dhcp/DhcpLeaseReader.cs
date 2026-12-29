using System.Runtime.CompilerServices;
using AdMng.Core.Computers.Remote;

namespace AdMng.Core.Dhcp;

/// <summary>One address of a scope: its lease, its reservation or both. <see cref="ToString"/> carries no value.</summary>
public sealed record DhcpClientEntry
{
    public required string IPAddress { get; init; }

    public required string ScopeId { get; init; }

    public DhcpLease? Lease { get; init; }

    public DhcpReservation? Reservation { get; init; }

    /// <summary>The name the client gave itself.</summary>
    public string? HostName => Lease?.HostName;

    /// <summary>The name of the reservation (chosen by an administrator).</summary>
    public string? ReservationName => Reservation?.Name;

    public string? ClientId => Lease?.ClientId ?? Reservation?.ClientId;

    /// <summary>Null for a reservation without a lease.</summary>
    public string? AddressState => Lease?.AddressState;

    public DateTimeOffset? LeaseExpiry => Lease?.LeaseExpiry;

    public string? Description => Lease?.Description ?? Reservation?.Description;

    public bool IsReserved => Reservation is not null || Lease?.AddressState?.EndsWith("Reservation", StringComparison.OrdinalIgnoreCase) == true;

    public override string ToString() => nameof(DhcpClientEntry);
}

/// <summary>
/// What one scope gave a lease read: its entries, or why it was skipped. <see cref="ToString"/> carries only the number.
/// </summary>
public sealed record DhcpLeaseBatch
{
    public required string ScopeId { get; init; }

    /// <summary>Ordered by address; only those the query matches.</summary>
    public IReadOnlyList<DhcpClientEntry> Entries { get; init; } = [];

    /// <summary>The scope could not be read (deleted meanwhile, for example): it is counted and the read goes on.</summary>
    public RemoteErrorKind? Failure { get; init; }

    public override string ToString() => $"{nameof(DhcpLeaseBatch)} ({Entries.Count} entries)";
}

/// <summary>Reads leases and reservations scope by scope, so that a list over all scopes fills as it goes.</summary>
public static class DhcpLeaseReader
{
    /// <summary>
    /// A failure of one scope only. Anything else (the connection, authentication, rights, a missing provider) would fail
    /// for every scope and ends the read.
    /// </summary>
    public static bool IsScopeFailure(RemoteErrorKind kind) => kind == RemoteErrorKind.Failed;

    /// <summary>One batch per scope of <paramref name="scopeIds"/>, in their order.</summary>
    /// <param name="session">The open session.</param>
    /// <param name="scopeIds">One scope, or all of them.</param>
    /// <param name="allStates">Every lease state instead of the active leases only.</param>
    /// <param name="query">What to keep (null or empty: everything).</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="RemoteActionException">The connection or the rights failed.</exception>
    public static async IAsyncEnumerable<DhcpLeaseBatch> ReadAsync(
        IDhcpServerSession session,
        IReadOnlyList<string> scopeIds,
        bool allStates,
        DhcpLeaseQuery? query,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(scopeIds);
        foreach (var scopeId in scopeIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return await ReadScopeAsync(session, scopeId, allStates, query, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Merges the leases and reservations of a scope by address, ordered by address.</summary>
    public static IReadOnlyList<DhcpClientEntry> Merge(string scopeId, IEnumerable<DhcpLease> leases, IEnumerable<DhcpReservation> reservations)
    {
        ArgumentNullException.ThrowIfNull(scopeId);
        ArgumentNullException.ThrowIfNull(leases);
        ArgumentNullException.ThrowIfNull(reservations);
        var entries = new Dictionary<string, DhcpClientEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var lease in leases)
        {
            entries.TryAdd(lease.IPAddress, new DhcpClientEntry { IPAddress = lease.IPAddress, ScopeId = scopeId, Lease = lease });
        }

        foreach (var reservation in reservations)
        {
            if (!entries.TryGetValue(reservation.IPAddress, out var entry))
            {
                entries.Add(reservation.IPAddress, new DhcpClientEntry { IPAddress = reservation.IPAddress, ScopeId = scopeId, Reservation = reservation });
            }
            else if (entry.Reservation is null)
            {
                entries[reservation.IPAddress] = entry with { Reservation = reservation };
            }
        }

        return [.. entries.Values.OrderBy(entry => entry.IPAddress, DhcpAddresses.Comparer)];
    }

    private static async Task<DhcpLeaseBatch> ReadScopeAsync(
        IDhcpServerSession session,
        string scopeId,
        bool allStates,
        DhcpLeaseQuery? query,
        CancellationToken cancellationToken)
    {
        try
        {
            var leases = await session.GetLeasesAsync(scopeId, allStates, cancellationToken).ConfigureAwait(false);
            var reservations = await session.GetReservationsAsync(scopeId, cancellationToken).ConfigureAwait(false);
            var entries = Merge(scopeId, leases, reservations);
            return new DhcpLeaseBatch { ScopeId = scopeId, Entries = query is null ? entries : [.. entries.Where(query.Matches)] };
        }
        catch (RemoteActionException ex) when (IsScopeFailure(ex.Kind))
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new DhcpLeaseBatch { ScopeId = scopeId, Failure = ex.Kind };
        }
    }
}
