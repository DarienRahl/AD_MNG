using AdMng.Core.Computers.Remote;

namespace AdMng.Core.Dhcp;

/// <summary>What AD knows about the computer of an authorised server.</summary>
public enum DhcpComputerState
{
    /// <summary>The entry has only an address.</summary>
    NoName,

    /// <summary>
    /// Not looked up: the read failed, the name cannot be a DNS host name of this domain, or it belongs to another domain
    /// and there is no global catalog.
    /// </summary>
    NotChecked,

    /// <summary>An enabled computer object.</summary>
    Found,

    /// <summary>An enabled computer object that is a domain controller.</summary>
    DomainController,

    /// <summary>Only disabled computer objects.</summary>
    Disabled,

    /// <summary>No computer object has this DNS host name.</summary>
    Missing,
}

/// <summary>
/// One authorised DHCP server, merged from the <c>dHCPClass</c> objects that name it. <see cref="ToString"/> carries no value.
/// </summary>
public sealed record AuthorizedDhcpServer
{
    /// <summary>The server name, printable and without a trailing dot; null when AD gives only an address.</summary>
    public string? Name { get; init; }

    /// <summary>The IPv4 addresses, ordered by number (the IPv6 placeholder is not one).</summary>
    public IReadOnlyList<string> Addresses { get; init; } = [];

    /// <summary>The DNs of the objects the server is listed in.</summary>
    public IReadOnlyList<string> ListedIn { get; init; } = [];

    public DhcpComputerState ComputerState { get; init; } = DhcpComputerState.NotChecked;

    /// <summary>The computer object, when one was found.</summary>
    public string? ComputerDn { get; init; }

    /// <summary>
    /// The DNS host name to connect to; null when the server cannot be opened (no name, or a name that is no DNS host name).
    /// </summary>
    public string? HostName => Name is not null && HostNames.IsValid(Name) ? HostNames.Normalize(Name) : null;

    public override string ToString() => $"Authorised DHCP server ({Addresses.Count} addresses, listed in {ListedIn.Count} objects)";
}

/// <summary>The authorised servers and what could not be told about them. <see cref="ToString"/> carries no value.</summary>
public sealed record DhcpServerList
{
    /// <summary>Ordered by name; servers without a name follow, by address.</summary>
    public IReadOnlyList<AuthorizedDhcpServer> Servers { get; init; } = [];

    /// <summary>The forest has no <c>CN=NetServices</c> container.</summary>
    public bool IsContainerMissing { get; init; }

    /// <summary>The number of <c>dhcpServers</c> values with neither an address nor a name.</summary>
    public int UnreadableValues { get; init; }

    /// <summary>The computer objects of the domain could not be read: their state is "not checked".</summary>
    public bool IsComputerLookupFailed { get; init; }

    /// <summary>The global catalog could not be opened or searched: names of other domains are "not checked".</summary>
    public bool IsCatalogUnavailable { get; init; }

    public override string ToString() => $"{Servers.Count} authorised DHCP servers";
}
