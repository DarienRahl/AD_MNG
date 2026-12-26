namespace AdMng.Core.MailAddresses;

/// <summary>
/// The <c>proxyAddresses</c> of one object as an immutable list with the rules of docs/dev/p3-mail-addresses.md 3: the
/// operations touch <c>smtp:</c> and <c>SMTP:</c> values only, every other value stays byte for byte and in its place,
/// addresses are compared without case and a stored spelling is not rewritten for case alone. It holds addresses, so
/// <see cref="ToString"/> prints counts and types only.
/// </summary>
public sealed class MailAddressList
{
    private readonly ProxyAddress[] _addresses;

    private MailAddressList(ProxyAddress[] addresses)
    {
        _addresses = addresses;
    }

    /// <summary>A list without values.</summary>
    public static MailAddressList Empty { get; } = new([]);

    /// <summary>The list of the stored values.</summary>
    public static MailAddressList From(IEnumerable<string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return new MailAddressList([.. values.Select(ProxyAddress.Parse)]);
    }

    /// <summary>The parsed values, in their order.</summary>
    public IReadOnlyList<ProxyAddress> Addresses => _addresses;

    /// <summary>The values as they are to be written.</summary>
    public IReadOnlyList<string> Values => [.. _addresses.Select(a => a.Value)];

    /// <summary>The number of values.</summary>
    public int Count => _addresses.Length;

    /// <summary>Any <c>smtp:</c> or <c>SMTP:</c> value.</summary>
    public bool HasSmtp => _addresses.Any(a => a.IsSmtp);

    /// <summary>The address of the first <c>SMTP:</c> value; null without one.</summary>
    public string? PrimarySmtp => _addresses.FirstOrDefault(a => a.IsSmtp && a.IsPrimary)?.Address;

    /// <summary>The number of <c>SMTP:</c> values: exactly one in a consistent list with SMTP values.</summary>
    public int PrimarySmtpCount => _addresses.Count(a => a.IsSmtp && a.IsPrimary);

    /// <summary>The addresses of the SMTP values, primary and secondary.</summary>
    public IEnumerable<string> SmtpAddresses => _addresses.Where(a => a.IsSmtp).Select(a => a.Address);

    /// <summary>An SMTP value (primary or secondary) holds the address (compared without case).</summary>
    public bool Contains(string address)
    {
        ArgumentNullException.ThrowIfNull(address);
        return _addresses.Any(a => a.IsSmtp && MailAddressRules.SameAddress(a.Address, address));
    }

    /// <summary>Appends <c>smtp:address</c>; the list itself when an SMTP value holds the address already.</summary>
    public MailAddressList AddAlias(string address)
    {
        ArgumentException.ThrowIfNullOrEmpty(address);
        return Contains(address) ? this : new MailAddressList([.. _addresses, new ProxyAddress(ProxyAddress.SecondarySmtpPrefix, address)]);
    }

    /// <summary>Removes the secondary SMTP values of the address; a primary one stays.</summary>
    public MailAddressList RemoveAlias(string address)
    {
        ArgumentNullException.ThrowIfNull(address);
        return Without(a => a.IsSmtp && !a.IsPrimary && MailAddressRules.SameAddress(a.Address, address));
    }

    /// <summary>
    /// Makes <paramref name="address"/> the one <c>SMTP:</c> value: an SMTP value that holds it is promoted in its place (its
    /// spelling stays), otherwise it is appended. Every other <c>SMTP:</c> value becomes <c>smtp:</c> in its place, or is
    /// removed when <paramref name="keepOld"/> is false.
    /// </summary>
    public MailAddressList SetPrimary(string address, bool keepOld)
    {
        ArgumentException.ThrowIfNullOrEmpty(address);

        // The value to promote: an SMTP value of the address, the primary one first.
        var promoted = Array.FindIndex(_addresses, a => a.IsSmtp && a.IsPrimary && MailAddressRules.SameAddress(a.Address, address));
        if (promoted < 0)
        {
            promoted = Array.FindIndex(_addresses, a => a.IsSmtp && MailAddressRules.SameAddress(a.Address, address));
        }

        var result = new List<ProxyAddress>(_addresses.Length + 1);
        for (var i = 0; i < _addresses.Length; i++)
        {
            var current = _addresses[i];
            if (i == promoted)
            {
                result.Add(current.Prefix == ProxyAddress.PrimarySmtpPrefix ? current : current with { Prefix = ProxyAddress.PrimarySmtpPrefix });
            }
            else if (current.IsSmtp && current.IsPrimary)
            {
                if (keepOld)
                {
                    result.Add(current with { Prefix = ProxyAddress.SecondarySmtpPrefix });
                }
            }
            else
            {
                result.Add(current);
            }
        }

        if (promoted < 0)
        {
            result.Add(new ProxyAddress(ProxyAddress.PrimarySmtpPrefix, address));
        }

        return new MailAddressList([.. result]);
    }

    /// <summary>Removes the secondary SMTP values of the domain (compared without case); a primary one in it stays.</summary>
    public MailAddressList RemoveDomain(string domain)
    {
        ArgumentNullException.ThrowIfNull(domain);
        return Without(a => a.IsSmtp && !a.IsPrimary && MailAddressRules.IsInDomain(a.Address, domain));
    }

    /// <summary>The number of values and primaries and the types; never an address.</summary>
    public override string ToString() =>
        $"MailAddressList({Count} values, {PrimarySmtpCount} primary SMTP, types: {string.Join(", ", _addresses.Select(a => a.Type).Distinct(StringComparer.Ordinal))})";

    private MailAddressList Without(Func<ProxyAddress, bool> remove) =>
        _addresses.Any(remove) ? new MailAddressList([.. _addresses.Where(a => !remove(a))]) : this;
}
