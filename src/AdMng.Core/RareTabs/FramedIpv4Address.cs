using System.Globalization;

namespace AdMng.Core.RareTabs;

/// <summary>
/// An IPv4 address as <c>msRADIUSFramedIPAddress</c> holds it (docs/dev/p6-aduc-tabs.md 3.1): a signed 32-bit integer
/// with the first octet in the high byte (10.0.0.1 is 167772161, 192.168.1.1 is -1062731519).
/// </summary>
public readonly record struct FramedIpv4Address
{
    private readonly uint _value;

    private FramedIpv4Address(uint value)
    {
        _value = value;
    }

    /// <summary>The integer as the directory holds it.</summary>
    public int StoredValue => unchecked((int)_value);

    public static FramedIpv4Address FromStored(int stored) => new(unchecked((uint)stored));

    /// <summary>The address of an attribute value, or null when there is none or it is not an integer.</summary>
    public static FramedIpv4Address? FromStored(string? value) =>
        int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var stored) ? FromStored(stored) : null;

    /// <summary>
    /// Parses dotted decimal text: exactly four parts of one to three ASCII digits, each 0 to 255 (leading zeros are read
    /// as decimal); surrounding white space is ignored. Shorter forms such as <c>10.1</c> are not accepted.
    /// </summary>
    public static bool TryParse(string? text, out FramedIpv4Address address)
    {
        address = default;
        var parts = text?.Trim().Split('.');
        if (parts is not { Length: 4 })
        {
            return false;
        }

        uint value = 0;
        foreach (var part in parts)
        {
            if (part.Length is 0 or > 3 || !uint.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var octet) || octet > 255)
            {
                return false;
            }

            value = (value << 8) | octet;
        }

        address = new FramedIpv4Address(value);
        return true;
    }

    /// <summary>Dotted decimal text.</summary>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{_value >> 24}.{(_value >> 16) & 0xFF}.{(_value >> 8) & 0xFF}.{_value & 0xFF}");
}
