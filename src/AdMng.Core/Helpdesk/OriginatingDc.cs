using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;

namespace AdMng.Core.Helpdesk;

/// <summary>The domain controller of one originating write.</summary>
/// <param name="Name">The name of its server object (<c>DC02</c>).</param>
/// <param name="Site">The name of its site, null when not known.</param>
public sealed record OriginatingDc(string Name, string? Site)
{
    /// <summary>The server name only.</summary>
    public override string ToString() => Name;
}

/// <summary>
/// Names of originating DCs: from the DSA DN in the replication metadata (no read), or - when the metadata gives only the
/// invocation ID - by one search of the NTDS Settings objects below <c>CN=Sites</c> of the configuration.
/// </summary>
public static class OriginatingDcResolver
{
    private const string InvocationIdAttribute = "invocationId";
    private const string NtdsSettingsClass = "nTDSDSA";

    /// <summary>Invocation IDs in one search filter.</summary>
    private const int Chunk = 50;

    /// <summary>
    /// The DC of <c>CN=NTDS Settings,CN=&lt;server&gt;,CN=Servers,CN=&lt;site&gt;,CN=Sites,…</c>, null for any other DN (the
    /// deleted object of a demoted DC, for example).
    /// </summary>
    public static OriginatingDc? FromDsaDn(string? dsaDn)
    {
        if (dsaDn is null || !DistinguishedName.TryParse(dsaDn, out var dn))
        {
            return null;
        }

        var rdns = dn.Rdns;
        return rdns.Count > 4
            && string.Equals(rdns[2].Value, "Servers", StringComparison.OrdinalIgnoreCase)
            && string.Equals(rdns[4].Value, "Sites", StringComparison.OrdinalIgnoreCase)
            ? new OriginatingDc(RecycleBin.RemoveDeletedMarker(rdns[1].Value), rdns[3].Value)
            : null;
    }

    /// <summary>
    /// The DCs whose NTDS Settings object has one of <paramref name="invocationIds"/>, by invocation ID; an ID nobody has (a
    /// demoted or restored DC) is not in the result.
    /// </summary>
    public static async Task<IReadOnlyDictionary<Guid, OriginatingDc>> ResolveAsync(
        IDirectoryReader reader,
        IEnumerable<Guid> invocationIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(invocationIds);
        var wanted = invocationIds.Distinct().ToList();
        var found = new Dictionary<Guid, OriginatingDc>();
        if (wanted.Count == 0 || !DistinguishedName.TryParse(reader.Info.ConfigurationNamingContext, out var configuration) || configuration.IsRoot)
        {
            return found;
        }

        var sites = configuration.Child("CN", "Sites").ToString();
        foreach (var chunk in wanted.Chunk(Chunk))
        {
            var search = new DirectorySearch
            {
                BaseDn = sites,
                Scope = SearchScope.Subtree,
                Filter = LdapFilter.And(
                    LdapFilter.Equal(Attr.ObjectClass, NtdsSettingsClass),
                    LdapFilter.Or(chunk.Select(id => LdapFilter.EqualGuid(InvocationIdAttribute, id)))),
                Attributes = [InvocationIdAttribute],
            };
            await foreach (var settings in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
            {
                if (settings.GetBytes(InvocationIdAttribute) is { Length: 16 } bytes && FromDsaDn(settings.DistinguishedName) is { } dc)
                {
                    found[AdConvert.GuidFromBytes(bytes)] = dc;
                }
            }
        }

        return found;
    }
}
