namespace AdMng.Core.Dhcp;

/// <summary>
/// One value of <c>dhcpServers</c> on a <c>dHCPClass</c> object, in the form MS-DHCPE documents:
/// <c>i&lt;IPv4&gt;$rcn=&lt;object&gt;$f&lt;flags&gt;$s&lt;server name&gt;$</c>. <see cref="ToString"/> carries no value.
/// </summary>
public sealed record DhcpServerValue
{
    /// <summary>The address MS-DHCPE writes for a server that only has IPv6. It is not an address of the server.</summary>
    public const string Ipv6OnlyAddress = "255.0.0.1";

    /// <summary>The IPv4 address; null when there is none, it is not one, or it is the IPv6 placeholder.</summary>
    public string? Address { get; init; }

    /// <summary>The name of the object the value was written for (<c>rcn=</c>).</summary>
    public string? ObjectName { get; init; }

    /// <summary>The server name, without a trailing dot.</summary>
    public string? ServerName { get; init; }

    /// <summary>The value holds the IPv6 placeholder instead of an address.</summary>
    public bool IsIpv6Only { get; init; }

    /// <summary>The value as it was read (printable).</summary>
    public required string Raw { get; init; }

    /// <summary>Neither an address nor a name (nor the placeholder): the value says nothing about a server.</summary>
    public bool IsUnreadable => Address is null && ServerName is null && !IsIpv6Only;

    public override string ToString() => nameof(DhcpServerValue);
}

/// <summary>Reads <c>dhcpServers</c> values.</summary>
public static class DhcpServerValues
{
    /// <summary>
    /// The fields of one value: split at <c>$</c> and named by their first letter (case ignored, the first of a letter
    /// wins, unknown ones are ignored). Never throws: a value that is not in the form just has no fields.
    /// </summary>
    public static DhcpServerValue Parse(string? value)
    {
        var text = value ?? string.Empty;
        string? address = null;
        string? objectName = null;
        string? serverName = null;
        var ipv6Only = false;
        var seen = new HashSet<char>();
        foreach (var field in text.Split('$'))
        {
            if (field.Length == 0 || !seen.Add(char.ToLowerInvariant(field[0])))
            {
                continue;
            }

            var rest = field[1..].Trim();
            switch (char.ToLowerInvariant(field[0]))
            {
                case 'i':
                    if (rest == DhcpServerValue.Ipv6OnlyAddress)
                    {
                        ipv6Only = true;
                    }
                    else if (DhcpAddresses.TryParse(rest, out _))
                    {
                        address = rest;
                    }

                    break;
                case 'r':
                    objectName = DhcpText.Clean(rest.StartsWith("cn=", StringComparison.OrdinalIgnoreCase) ? rest[3..] : rest);
                    break;
                case 's':
                    serverName = DhcpText.Clean(rest.TrimEnd('.'));
                    break;
            }
        }

        // A name that is an address (the attribute may hold either, MS-ADA1) is one.
        if (serverName is not null && DhcpAddresses.TryParse(serverName, out _))
        {
            address ??= serverName;
            serverName = null;
        }

        return new DhcpServerValue
        {
            Address = address,
            ObjectName = objectName,
            ServerName = serverName,
            IsIpv6Only = ipv6Only,
            Raw = DhcpText.Clean(text) ?? string.Empty,
        };
    }
}
