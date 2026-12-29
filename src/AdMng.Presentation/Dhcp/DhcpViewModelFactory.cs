using AdMng.Presentation.Shell;

namespace AdMng.Presentation.Dhcp;

/// <summary>
/// Creates the DHCP documents of one connection window (scoped, docs/dev/n4-dhcp-read.md 5). <see cref="Matches"/> tells the
/// shell whether an open tab is the document a request names: one tab per server, one tab per scope, and one search tab per
/// server that takes another search through <see cref="DhcpLeasesDocumentViewModel.ApplyAsync"/>.
/// </summary>
public sealed class DhcpViewModelFactory(DhcpServices services)
{
    /// <summary>The window's DHCP services.</summary>
    public DhcpServices Services { get; } = services ?? throw new ArgumentNullException(nameof(services));

    /// <summary>A new server list (not loaded yet: the shell calls its <c>LoadAsync</c>).</summary>
    public DhcpServersDocumentViewModel CreateServers() => new(Services);

    /// <summary>A new server tab (not loaded yet).</summary>
    public DhcpServerDocumentViewModel CreateServer(DhcpServerRequest request) => new(Services, request);

    /// <summary>A new leases tab (not loaded yet).</summary>
    public DhcpLeasesDocumentViewModel CreateLeases(DhcpLeasesRequest request) => new(Services, request);

    /// <summary>The open tab <paramref name="document"/> is where <paramref name="request"/> belongs.</summary>
    public static bool Matches(IShellDocument document, DhcpDocumentRequest request)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(request);
        return request switch
        {
            DhcpServerRequest server => document is DhcpServerDocumentViewModel tab && Same(tab.Request.HostName, server.HostName),
            DhcpLeasesRequest leases => document is DhcpLeasesDocumentViewModel tab
                && Same(tab.Request.HostName, leases.HostName)
                && (leases.IsSearch ? tab.Request.IsSearch : !tab.Request.IsSearch && Same(tab.Request.ScopeId, leases.ScopeId)),
            _ => false,
        };
    }

    private static bool Same(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
