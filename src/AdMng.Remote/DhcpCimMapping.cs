using System.Globalization;
using AdMng.Core.Dhcp;

namespace AdMng.Remote;

/// <summary>
/// The embedded instances of the DHCP provider (<c>DhcpServerv4*</c>) as property bags → the records of
/// <see cref="AdMng.Core.Dhcp"/>. A missing or unknown value is null, or kept as text; an instance without its key (scope
/// id, option id, address) is dropped. Pure functions, tested on every platform.
/// </summary>
internal static class DhcpCimMapping
{
    /// <summary>A DMTF interval <c>ddddddddHHMMSS.mmmmmm:000</c> is this long.</summary>
    private const int IntervalLength = 25;

    public static DhcpScope? Scope(IReadOnlyDictionary<string, object?> bag)
    {
        ArgumentNullException.ThrowIfNull(bag);
        var state = CimMapping.Text(bag, "State");
        return Key(bag, "ScopeId") is { } id
            ? new DhcpScope
            {
                ScopeId = id,
                Name = CimMapping.Text(bag, "Name"),
                Description = CimMapping.Text(bag, "Description"),
                SubnetMask = CimMapping.Text(bag, "SubnetMask"),
                StartRange = CimMapping.Text(bag, "StartRange"),
                EndRange = CimMapping.Text(bag, "EndRange"),
                SuperscopeName = CimMapping.Text(bag, "SuperscopeName"),
                LeaseDuration = Duration(CimMapping.Value(bag, "LeaseDuration")),
                State = string.Equals(state, "Active", StringComparison.OrdinalIgnoreCase) ? DhcpScopeState.Active
                    : string.Equals(state, "Inactive", StringComparison.OrdinalIgnoreCase) ? DhcpScopeState.Inactive
                    : DhcpScopeState.Unknown,
                StateText = state,
                Type = CimMapping.Text(bag, "Type"),
            }
            : null;
    }

    public static DhcpScopeStatistics? Statistics(IReadOnlyDictionary<string, object?> bag)
    {
        ArgumentNullException.ThrowIfNull(bag);
        return Key(bag, "ScopeId") is { } id
            ? new DhcpScopeStatistics
            {
                ScopeId = id,
                AddressesFree = CimMapping.ToLong(CimMapping.Value(bag, "AddressesFree")),
                AddressesInUse = CimMapping.ToLong(CimMapping.Value(bag, "AddressesInUse")),
                ReservedAddresses = CimMapping.ToLong(CimMapping.Value(bag, "ReservedAddress")),
                PendingOffers = CimMapping.ToLong(CimMapping.Value(bag, "PendingOffers")),
                PercentageInUse = Number(CimMapping.Value(bag, "PercentageInUse")),
            }
            : null;
    }

    public static DhcpOptionValue? Option(IReadOnlyDictionary<string, object?> bag)
    {
        ArgumentNullException.ThrowIfNull(bag);
        return CimMapping.ToInt(CimMapping.Value(bag, "OptionId")) is { } id
            ? new DhcpOptionValue
            {
                OptionId = id,
                Name = CimMapping.Text(bag, "Name"),
                Type = CimMapping.Text(bag, "Type"),
                Values = Strings(CimMapping.Value(bag, "Value")),
                VendorClass = CimMapping.Text(bag, "VendorClass"),
                UserClass = CimMapping.Text(bag, "UserClass"),
                PolicyName = CimMapping.Text(bag, "PolicyName"),
            }
            : null;
    }

    public static DhcpLease? Lease(IReadOnlyDictionary<string, object?> bag)
    {
        ArgumentNullException.ThrowIfNull(bag);
        return Key(bag, "IPAddress") is { } address
            ? new DhcpLease
            {
                IPAddress = address,
                ScopeId = CimMapping.Text(bag, "ScopeId"),
                ClientId = CimMapping.Text(bag, "ClientId"),
                HostName = CimMapping.Text(bag, "HostName"),
                AddressState = CimMapping.Text(bag, "AddressState"),
                LeaseExpiry = Expiry(CimMapping.Value(bag, "LeaseExpiryTime")),
                ClientType = CimMapping.Text(bag, "ClientType"),
                Description = CimMapping.Text(bag, "Description"),
            }
            : null;
    }

    public static DhcpReservation? Reservation(IReadOnlyDictionary<string, object?> bag)
    {
        ArgumentNullException.ThrowIfNull(bag);
        return Key(bag, "IPAddress") is { } address
            ? new DhcpReservation
            {
                IPAddress = address,
                ScopeId = CimMapping.Text(bag, "ScopeId"),
                ClientId = CimMapping.Text(bag, "ClientId"),
                Name = CimMapping.Text(bag, "Name"),
                Description = CimMapping.Text(bag, "Description"),
                Type = CimMapping.Text(bag, "Type"),
            }
            : null;
    }

    /// <summary>A CIM interval: <see cref="TimeSpan"/> (as MI .NET returns it) or DMTF text; null for anything else.</summary>
    public static TimeSpan? Duration(object? value)
    {
        if (value is TimeSpan span)
        {
            return span >= TimeSpan.Zero ? span : null;
        }

        if (value is not string { Length: IntervalLength } text || text[14] != '.' || text[21] != ':'
            || !int.TryParse(text.AsSpan(0, 8), NumberStyles.None, CultureInfo.InvariantCulture, out var days)
            || !int.TryParse(text.AsSpan(8, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var hours)
            || !int.TryParse(text.AsSpan(10, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
            || !int.TryParse(text.AsSpan(12, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            || days > TimeSpan.MaxValue.Days - 1)
        {
            return null;
        }

        return new TimeSpan(days, hours, minutes, seconds);
    }

    /// <summary>
    /// When a lease ends; null for none. The provider writes no time, or a time at the start or the end of the calendar, for
    /// a lease without an end.
    /// </summary>
    public static DateTimeOffset? Expiry(object? value)
    {
        if (value is DateTime time && (time.Year <= 1601 || time.Year >= 9999))
        {
            return null;
        }

        var expiry = CimMapping.ToDateTime(value);
        return expiry is { Year: <= 1601 or >= 9999 } ? null : expiry;
    }

    /// <summary>A CIM string array (or one string).</summary>
    public static IReadOnlyList<string> Strings(object? value) => value switch
    {
        null => [],
        string text => [text],
        IEnumerable<string> many => [.. many],
        System.Collections.IEnumerable items => [.. items.Cast<object?>().Select(item => Convert.ToString(item, CultureInfo.InvariantCulture) ?? string.Empty)],
        _ => [Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty],
    };

    /// <summary>A CIM real, or a whole number.</summary>
    private static double? Number(object? value) => value switch
    {
        float single => double.IsFinite(single) ? single : null,
        double number => double.IsFinite(number) ? number : null,
        _ => CimMapping.ToLong(value),
    };

    private static string? Key(IReadOnlyDictionary<string, object?> bag, string name) =>
        CimMapping.Text(bag, name)?.Trim() is { Length: > 0 } key ? key : null;
}
