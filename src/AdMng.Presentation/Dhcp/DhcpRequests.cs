using AdMng.Core.Computers.Remote;

namespace AdMng.Presentation.Dhcp;

/// <summary>
/// A DHCP tab the views ask the shell to open (docs/dev/n4-dhcp-read.md 5): a server or its leases. The names are those of
/// the authorised server list, never an address. <see cref="ToString"/> carries no value.
/// </summary>
public abstract class DhcpDocumentRequest
{
    private protected DhcpDocumentRequest(string hostName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hostName);
        HostName = HostNames.Normalize(hostName);
    }

    /// <summary>The DNS host name of the server (lower case, no trailing dot).</summary>
    public string HostName { get; }

    /// <summary>The kind only.</summary>
    public override string ToString() => GetType().Name;
}

/// <summary>The scopes and options of one server.</summary>
public sealed class DhcpServerRequest : DhcpDocumentRequest
{
    public DhcpServerRequest(string hostName)
        : base(hostName)
    {
    }
}

/// <summary>The leases and reservations of one scope, or a search over all scopes of one server.</summary>
public sealed class DhcpLeasesRequest : DhcpDocumentRequest
{
    private DhcpLeasesRequest(string hostName, string? scopeId, string? scopeName, string searchText)
        : base(hostName)
    {
        ScopeId = scopeId;
        ScopeName = scopeName;
        SearchText = searchText;
    }

    /// <summary>The scope, null for a search over all scopes.</summary>
    public string? ScopeId { get; }

    /// <summary>The name of the scope as the server tab read it.</summary>
    public string? ScopeName { get; }

    /// <summary>What a search looks for (empty for a scope): a host name, an IP address or a MAC address.</summary>
    public string SearchText { get; }

    public bool IsSearch => ScopeId is null;

    /// <summary>Every lease and reservation of one scope.</summary>
    public static DhcpLeasesRequest ForScope(string hostName, string scopeId, string? scopeName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scopeId);
        return new DhcpLeasesRequest(hostName, scopeId, scopeName, string.Empty);
    }

    /// <summary>A search over every scope; an empty search text is refused, so that nothing reads every lease by accident.</summary>
    public static DhcpLeasesRequest ForSearch(string hostName, string searchText)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(searchText);
        return new DhcpLeasesRequest(hostName, null, null, searchText.Trim());
    }
}
