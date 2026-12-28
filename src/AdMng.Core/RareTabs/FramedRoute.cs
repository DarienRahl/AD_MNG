using System.Globalization;

namespace AdMng.Core.RareTabs;

/// <summary>
/// One value of <c>msRADIUSFramedRoute</c> (docs/dev/p6-aduc-tabs.md 3.1): <c>destination/prefix gateway metric</c>.
/// A value that does not have that form is kept as it is: <see cref="IsParsed"/> is false and <see cref="Text"/> is the value.
/// </summary>
public sealed record FramedRoute
{
    /// <summary>The metric of a new route (ADUC's default).</summary>
    public const int DefaultMetric = 1;

    private FramedRoute(string text)
    {
        Text = text;
    }

    /// <summary>The stored value (written back unchanged).</summary>
    public string Text { get; }

    /// <summary>Null when the value does not parse.</summary>
    public FramedIpv4Address? Destination { get; private init; }

    public int PrefixLength { get; private init; }

    /// <summary>Null when the value does not parse.</summary>
    public FramedIpv4Address? Gateway { get; private init; }

    public int Metric { get; private init; }

    public bool IsParsed => Destination is not null;

    /// <summary>Reads a stored value. Never fails: an unknown form is kept as text.</summary>
    public static FramedRoute Parse(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var route = new FramedRoute(value);
        if (value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) is not [var target, var gatewayText, var metricText]
            || target.Split('/') is not [var destinationText, var prefixText]
            || !FramedIpv4Address.TryParse(destinationText, out var destination)
            || !int.TryParse(prefixText, NumberStyles.None, CultureInfo.InvariantCulture, out var prefix)
            || prefix > 32
            || !FramedIpv4Address.TryParse(gatewayText, out var gateway)
            || !int.TryParse(metricText, NumberStyles.None, CultureInfo.InvariantCulture, out var metric))
        {
            return route;
        }

        return route with { Destination = destination, PrefixLength = prefix, Gateway = gateway, Metric = metric };
    }

    /// <summary>A new route, formatted as ADUC writes it.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The prefix is not 0 to 32, or the metric is negative.</exception>
    public static FramedRoute Create(FramedIpv4Address destination, int prefixLength, FramedIpv4Address gateway, int metric = DefaultMetric)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(prefixLength);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(prefixLength, 32);
        ArgumentOutOfRangeException.ThrowIfNegative(metric);
        var text = string.Create(CultureInfo.InvariantCulture, $"{destination}/{prefixLength} {gateway} {metric}");
        return new FramedRoute(text) { Destination = destination, PrefixLength = prefixLength, Gateway = gateway, Metric = metric };
    }

    public override string ToString() => Text;
}
