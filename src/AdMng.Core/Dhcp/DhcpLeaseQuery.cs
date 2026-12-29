namespace AdMng.Core.Dhcp;

/// <summary>Client identifiers as servers write them: the MAC address with any separators, or other text.</summary>
public static class DhcpClientIds
{
    /// <summary>
    /// The hex digits in upper case without the separators <c>-</c>, <c>:</c>, <c>.</c> and space; null when there is any
    /// other character or no digit at all.
    /// </summary>
    public static string? Normalize(string? clientId)
    {
        if (string.IsNullOrEmpty(clientId))
        {
            return null;
        }

        var digits = new char[clientId.Length];
        var count = 0;
        foreach (var c in clientId)
        {
            if (char.IsAsciiHexDigit(c))
            {
                digits[count++] = char.ToUpperInvariant(c);
            }
            else if (c is not ('-' or ':' or '.' or ' '))
            {
                return null;
            }
        }

        return count == 0 ? null : new string(digits, 0, count);
    }
}

/// <summary>
/// What the operator typed into the one search box (docs/dev/n4-dhcp-read.md 4). <see cref="ToString"/> carries no value.
/// <list type="bullet">
/// <item>The host name or reservation name contains the text (case ignored).</item>
/// <item>A full IPv4 address matches that address; other digits and dots match the start of an address.</item>
/// <item>Hex digits with <c>:</c>, <c>-</c>, space or <c>.</c>, at least four of them, also match the MAC address,
/// separators ignored. A text of digits and dots only does so when it cannot begin an IPv4 address (a group of more than
/// three digits, or more than four groups).</item>
/// </list>
/// </summary>
public sealed class DhcpLeaseQuery
{
    /// <summary>Fewer hex digits would match almost every MAC address.</summary>
    private const int MinMacDigits = 4;

    private readonly string _text;
    private readonly uint? _address;
    private readonly string? _addressStart;
    private readonly string? _mac;

    private DhcpLeaseQuery(string text)
    {
        _text = text;
        if (text.Length == 0)
        {
            return;
        }

        var digitsAndDots = text.All(c => char.IsAsciiDigit(c) || c == '.');
        if (DhcpAddresses.TryParse(text, out var address))
        {
            _address = address;
            return;
        }

        if (digitsAndDots && CanBeginAddress(text))
        {
            _addressStart = text;
        }
        else if (DhcpClientIds.Normalize(text) is { Length: >= MinMacDigits } mac)
        {
            _mac = mac;
        }
    }

    /// <summary>No text: everything matches.</summary>
    public bool IsEmpty => _text.Length == 0;

    /// <summary>The query of the typed text, trimmed.</summary>
    public static DhcpLeaseQuery Parse(string? text) => new(text?.Trim() ?? string.Empty);

    public bool Matches(DhcpClientEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (IsEmpty || Contains(entry.HostName) || Contains(entry.ReservationName))
        {
            return true;
        }

        if (_address is { } wanted && DhcpAddresses.TryParse(entry.IPAddress, out var address) && address == wanted)
        {
            return true;
        }

        if (_addressStart is not null && entry.IPAddress.StartsWith(_addressStart, StringComparison.Ordinal))
        {
            return true;
        }

        return _mac is not null
            && (Matches(entry.Lease?.ClientId) || Matches(entry.Reservation?.ClientId));
    }

    public override string ToString() => nameof(DhcpLeaseQuery);

    /// <summary>At most four groups of at most three digits (a trailing dot adds none): <c>10.20</c>, not <c>001122</c>.</summary>
    private static bool CanBeginAddress(string digitsAndDots)
    {
        var groups = digitsAndDots.Split('.', StringSplitOptions.RemoveEmptyEntries);
        return groups.Length <= 4 && groups.All(group => group.Length <= 3);
    }

    private bool Contains(string? name) => name?.Contains(_text, StringComparison.OrdinalIgnoreCase) == true;

    private bool Matches(string? clientId) => DhcpClientIds.Normalize(clientId)?.Contains(_mac!, StringComparison.Ordinal) == true;
}
