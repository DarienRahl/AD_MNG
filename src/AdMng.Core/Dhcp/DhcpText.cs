using AdMng.Core.DnsZones;

namespace AdMng.Core.Dhcp;

/// <summary>
/// The texts of a DHCP answer or of the authorisation objects. Others choose them (a client names itself), so whatever
/// could act on the screen or in a file is written as <c>\DDD</c> (<see cref="DnsText.Printable"/>).
/// </summary>
internal static class DhcpText
{
    /// <summary>The printable form; null for no text.</summary>
    public static string? Clean(string? value) => string.IsNullOrEmpty(value) ? null : DnsText.Printable(value);
}
