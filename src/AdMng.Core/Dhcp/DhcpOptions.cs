namespace AdMng.Core.Dhcp;

/// <summary>Where an effective option value comes from.</summary>
public enum DhcpOptionOrigin
{
    Server,
    Scope,
}

/// <summary>An option as a client of a scope gets it. <see cref="ToString"/> carries no value.</summary>
public sealed record DhcpEffectiveOption(DhcpOptionValue Option, DhcpOptionOrigin Origin)
{
    public override string ToString() => $"{nameof(DhcpEffectiveOption)} ({Origin})";
}

/// <summary>Which options come first, and what a scope's clients get.</summary>
public static class DhcpOptions
{
    public const int Router = 3;

    public const int DnsServers = 6;

    public const int DnsDomain = 15;

    public const int LeaseTime = 51;

    /// <summary>The options shown first, in this order.</summary>
    public static IReadOnlyList<int> Main { get; } = [Router, DnsServers, DnsDomain, LeaseTime];

    /// <summary>A number of the standard option space that comes first (see <see cref="IsStandard"/>).</summary>
    public static bool IsMain(int optionId) => Main.Contains(optionId);

    /// <summary>
    /// The value is of the standard option space, where the numbers mean what the constants above say (the values of user
    /// classes and policies are too). A vendor class has numbers of its own.
    /// </summary>
    public static bool IsStandard(DhcpOptionValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return string.IsNullOrEmpty(value.VendorClass);
    }

    /// <summary>
    /// The main options first (router, DNS servers, DNS domain, lease time), then the rest by number; the values of vendor
    /// classes come last, class by class.
    /// </summary>
    public static IReadOnlyList<DhcpOptionValue> Order(IEnumerable<DhcpOptionValue> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return Order(values, value => value);
    }

    /// <summary>
    /// The server's values, each replaced by the scope's value of the same option and the same vendor class, user class and
    /// policy, in the order of <see cref="Order(IEnumerable{DhcpOptionValue})"/>.
    /// </summary>
    public static IReadOnlyList<DhcpEffectiveOption> Effective(IEnumerable<DhcpOptionValue> server, IEnumerable<DhcpOptionValue> scope)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(scope);
        var effective = new Dictionary<(int, string, string, string), DhcpEffectiveOption>();
        foreach (var value in server)
        {
            effective[Key(value)] = new DhcpEffectiveOption(value, DhcpOptionOrigin.Server);
        }

        foreach (var value in scope)
        {
            effective[Key(value)] = new DhcpEffectiveOption(value, DhcpOptionOrigin.Scope);
        }

        return Order(effective.Values, option => option.Option);
    }

    private static IReadOnlyList<T> Order<T>(IEnumerable<T> items, Func<T, DhcpOptionValue> value) =>
        [.. items
            .OrderBy(item => value(item).VendorClass, StringComparer.OrdinalIgnoreCase) // no class (standard) first
            .ThenBy(item => Rank(value(item)))
            .ThenBy(item => value(item).OptionId)
            .ThenBy(item => value(item).UserClass, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => value(item).PolicyName, StringComparer.OrdinalIgnoreCase)];

    private static (int, string, string, string) Key(DhcpOptionValue value) => (
        value.OptionId,
        value.VendorClass?.ToUpperInvariant() ?? string.Empty,
        value.UserClass?.ToUpperInvariant() ?? string.Empty,
        value.PolicyName?.ToUpperInvariant() ?? string.Empty);

    private static int Rank(DhcpOptionValue value)
    {
        for (var i = 0; IsStandard(value) && i < Main.Count; i++)
        {
            if (Main[i] == value.OptionId)
            {
                return i;
            }
        }

        return Main.Count;
    }
}
