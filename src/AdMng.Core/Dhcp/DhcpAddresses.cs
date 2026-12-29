using System.Globalization;

namespace AdMng.Core.Dhcp;

/// <summary>IPv4 addresses as DHCP writes them (dotted quad): strict parsing and ordering by number.</summary>
public static class DhcpAddresses
{
    /// <summary>Orders addresses by number; anything else follows them in text order; null comes last.</summary>
    public static IComparer<string?> Comparer { get; } = Comparer<string?>.Create(Compare);

    /// <summary>
    /// A dotted quad: four decimal parts of 0–255, nothing else. (<c>IPAddress.TryParse</c> also reads "10" or "1.2" as
    /// an address, which an operator who types part of one does not mean.)
    /// </summary>
    public static bool TryParse(string? text, out uint number)
    {
        number = 0;
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        var parts = 0;
        foreach (var range in text.AsSpan().Split('.'))
        {
            var part = text.AsSpan()[range];
            if (++parts > 4 || part.Length is 0 or > 3 || !byte.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var octet))
            {
                number = 0;
                return false;
            }

            number = (number << 8) | octet;
        }

        if (parts == 4)
        {
            return true;
        }

        number = 0;
        return false;
    }

    /// <summary>Numeric order of two addresses (see <see cref="Comparer"/>).</summary>
    public static int Compare(string? left, string? right)
    {
        var first = TryParse(left, out var a);
        var second = TryParse(right, out var b);
        return (first, second) switch
        {
            (true, true) => a.CompareTo(b),
            (true, false) => -1,
            (false, true) => 1,
            _ => left is null ? (right is null ? 0 : 1) : right is null ? -1 : string.Compare(left, right, StringComparison.OrdinalIgnoreCase),
        };
    }
}
