namespace AdMng.Core.MailAddresses;

/// <summary>
/// One <c>proxyAddresses</c> value, <c>type:address</c> (docs/dev/p3-mail-addresses.md 3). An upper-case type (<c>SMTP:</c>)
/// marks the primary address of that type, a lower-case one (<c>smtp:</c>) a secondary address. It holds an address, so
/// <see cref="ToString"/> names the type only.
/// </summary>
/// <param name="Prefix">The type as stored (<c>SMTP</c>, <c>smtp</c>, <c>X500</c> …); empty for a value without a type.</param>
/// <param name="Address">The text after the colon, unchanged.</param>
public sealed record ProxyAddress(string Prefix, string Address)
{
    /// <summary>The prefix of the primary SMTP address.</summary>
    public const string PrimarySmtpPrefix = "SMTP";

    /// <summary>The prefix of a secondary SMTP address.</summary>
    public const string SecondarySmtpPrefix = "smtp";

    /// <summary>The stored value: exactly the text <see cref="Parse"/> was given.</summary>
    public string Value => Prefix.Length == 0 ? Address : $"{Prefix}:{Address}";

    /// <summary>The type in upper case (<c>SMTP</c>, <c>X500</c>, <c>SIP</c> …).</summary>
    public string Type => Prefix.ToUpperInvariant();

    /// <summary>The primary address of its type (no lower-case letter in the prefix).</summary>
    public bool IsPrimary => Prefix.Length > 0 && Prefix.All(c => !char.IsLetter(c) || char.IsUpper(c));

    /// <summary>An SMTP address, primary or secondary (<c>smtp</c> in any case).</summary>
    public bool IsSmtp => Prefix.Equals(SecondarySmtpPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Splits a value at its first colon; a value without a type (no colon, or a leading one) has an empty prefix.</summary>
    public static ProxyAddress Parse(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var colon = value.IndexOf(':', StringComparison.Ordinal);
        return colon <= 0 ? new ProxyAddress(string.Empty, value) : new ProxyAddress(value[..colon], value[(colon + 1)..]);
    }

    /// <summary>The type and whether it is primary; never the address.</summary>
    public override string ToString() => $"ProxyAddress({Type}{(IsPrimary ? ", primary" : string.Empty)})";
}
