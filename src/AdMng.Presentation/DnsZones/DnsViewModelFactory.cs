using AdMng.Presentation.Shell;

namespace AdMng.Presentation.DnsZones;

/// <summary>
/// Creates the DNS documents of one connection window (scoped, docs/dev/n-dns-dhcp.md 5.2): the zone list, the records
/// documents and the security review (N1b; nothing opens it yet). <see cref="Matches"/> tells the shell whether an open tab is the document a request names: one tab per zone,
/// and one search tab per window that takes another search through <see cref="DnsRecordsDocumentViewModel.ApplyAsync"/>.
/// </summary>
public sealed class DnsViewModelFactory(DnsZonesServices services)
{
    /// <summary>The window's DNS services.</summary>
    public DnsZonesServices Services { get; } = services ?? throw new ArgumentNullException(nameof(services));

    /// <summary>A new zone list (not loaded yet: the shell calls its <c>LoadAsync</c>).</summary>
    public DnsZonesDocumentViewModel CreateZones() => new(Services);

    /// <summary>A new records document for <paramref name="request"/> (not loaded yet).</summary>
    public DnsRecordsDocumentViewModel CreateRecords(DnsRecordsRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new DnsRecordsDocumentViewModel(Services, request);
    }

    /// <summary>A new DNS security review (not loaded yet; docs/dev/n1b-dns-security.md 4.2).</summary>
    public DnsReviewDocumentViewModel CreateReview() => new(Services);

    /// <summary>The open tab <paramref name="document"/> is where <paramref name="request"/> belongs.</summary>
    public static bool Matches(IShellDocument document, DnsRecordsRequest request)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(request);
        return document is DnsRecordsDocumentViewModel records
            && (request.IsSearch
                ? records.Request.IsSearch
                : !records.Request.IsSearch && string.Equals(records.Request.ZoneDn, request.ZoneDn, StringComparison.OrdinalIgnoreCase));
    }
}
