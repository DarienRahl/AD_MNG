using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.SecurityView;

/// <summary>
/// The object a SID names. It holds directory values: memory only, and <see cref="ToString"/> shows none.
/// </summary>
public sealed record ResolvedPrincipal
{
    /// <summary>The SID.</summary>
    public required string Sid { get; init; }

    /// <summary>The <c>name</c> of the object.</summary>
    public required string Name { get; init; }

    /// <summary><c>sAMAccountName</c>, when there is one.</summary>
    public string? AccountName { get; init; }

    /// <summary>
    /// The domain: <c>BUILTIN</c> for the built-in groups, the NetBIOS name of the window's domain (its DNS name when that is
    /// not known), the DNS name of another domain of the forest.
    /// </summary>
    public required string Domain { get; init; }

    public ObjectKind Kind { get; init; }

    /// <summary>A group, not an account.</summary>
    public bool IsGroup => Kind == ObjectKind.Group;

    public required string DistinguishedName { get; init; }

    /// <summary>Found in the global catalog, not in the window's domain.</summary>
    public bool FoundInCatalog { get; init; }

    /// <summary>The type name only.</summary>
    public override string ToString() => nameof(ResolvedPrincipal);
}

/// <summary>
/// The names of one lookup. A SID that is not in <see cref="Names"/> stays a SID. It holds directory values: memory only,
/// and <see cref="ToString"/> shows counts.
/// </summary>
public sealed record PrincipalNames
{
    /// <summary>The names by SID (case-insensitive).</summary>
    public required IReadOnlyDictionary<string, ResolvedPrincipal> Names { get; init; }

    /// <summary>A search of the window's domain failed (the other names are still here).</summary>
    public bool DomainLookupFailed { get; init; }

    /// <summary>The global catalog could not be opened or searched.</summary>
    public bool CatalogLookupFailed { get; init; }

    /// <summary>
    /// The SIDs of other domains that the window's domain did not have and the global catalog can be asked for
    /// (<see cref="PrincipalNameResolver.ResolveCatalogAsync"/>); empty after that.
    /// </summary>
    public IReadOnlyList<string> CatalogSids { get; init; } = [];

    /// <summary>The number of names only.</summary>
    public override string ToString() => $"{nameof(PrincipalNames)} ({Names.Count} names)";
}

/// <summary>
/// Names the SIDs of an access list (docs/dev/p5-security-view.md section 3): one <c>objectSid</c> OR search of the window's
/// domain per <see cref="BatchSize"/> SIDs, and the same on the global catalog of the same DC for the SIDs of other domains
/// that were not found. Only domain SIDs and built-in groups (<c>S-1-5-21-…</c>, <c>S-1-5-32-…</c>) are searched: other
/// well-known SIDs have no object and are named by the program. A foreign security principal object is not a name. Read only.
/// </summary>
public sealed class PrincipalNameResolver
{
    /// <summary>SIDs per search.</summary>
    public const int BatchSize = 50;

    private const string DomainSidPrefix = "S-1-5-21-";
    private const string BuiltinSidPrefix = "S-1-5-32-";

    private static readonly string[] Attributes = [Attr.ObjectSid, Attr.Name, Attr.SamAccountName, Attr.ObjectClass];

    private readonly IDirectoryReader _domain;
    private readonly Func<CancellationToken, Task<IDirectoryReader?>>? _openCatalog;

    /// <param name="domain">The window's session.</param>
    /// <param name="openCatalog">
    /// Gives a reader of the global catalog of the same DC (rule 4), or null without one. Called at most once per lookup,
    /// only when a SID of another domain was not found and the DC reports <c>isGlobalCatalogReady</c>. The caller owns the
    /// session it opens.
    /// </param>
    public PrincipalNameResolver(IDirectoryReader domain, Func<CancellationToken, Task<IDirectoryReader?>>? openCatalog = null)
    {
        ArgumentNullException.ThrowIfNull(domain);
        _domain = domain;
        _openCatalog = openCatalog;
    }

    /// <summary>The SID names an object the directory may hold: a domain SID or a built-in group.</summary>
    public static bool NeedsLookup(string? sid) =>
        sid is not null
        && (sid.StartsWith(DomainSidPrefix, StringComparison.OrdinalIgnoreCase)
            || sid.StartsWith(BuiltinSidPrefix, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Names the SIDs: <see cref="ResolveDomainAsync"/>, then <see cref="ResolveCatalogAsync"/>. A failed search is reported in
    /// the result, never thrown.
    /// </summary>
    /// <param name="sids">The SIDs (others than <see cref="NeedsLookup"/> are ignored).</param>
    /// <param name="domainSid">The SID of the window's domain (<see cref="SecurityViewReading.DomainSid"/>), or null.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    public async Task<PrincipalNames> ResolveAsync(IEnumerable<string> sids, string? domainSid, CancellationToken cancellationToken)
    {
        var names = await ResolveDomainAsync(sids, domainSid, cancellationToken).ConfigureAwait(false);
        return await ResolveCatalogAsync(names, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The names the window's domain has. The first of two steps, so that they can be shown while the global catalog, which may
    /// be slow or blocked, is asked: <see cref="PrincipalNames.CatalogSids"/> says whether there is anything to ask it.
    /// </summary>
    /// <param name="sids">The SIDs (others than <see cref="NeedsLookup"/> are ignored).</param>
    /// <param name="domainSid">The SID of the window's domain (<see cref="SecurityViewReading.DomainSid"/>), or null.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    public async Task<PrincipalNames> ResolveDomainAsync(IEnumerable<string> sids, string? domainSid, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sids);
        var wanted = sids.Where(NeedsLookup).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var names = new Dictionary<string, ResolvedPrincipal>(StringComparer.OrdinalIgnoreCase);
        var failed = false;
        foreach (var batch in wanted.Chunk(BatchSize))
        {
            try
            {
                await SearchAsync(_domain, _domain.Info.DefaultNamingContext, batch, names, inCatalog: false, cancellationToken).ConfigureAwait(false);
            }
            catch (DirectoryException)
            {
                cancellationToken.ThrowIfCancellationRequested(); // a failure after Stop is the stop
                failed = true;
            }
        }

        var others = _openCatalog is not null && _domain.Info.IsGlobalCatalogReady == true
            ? wanted.Where(sid => !names.ContainsKey(sid) && IsOfAnotherDomain(sid, domainSid)).ToList()
            : [];
        return new PrincipalNames { Names = names, DomainLookupFailed = failed, CatalogSids = others };
    }

    /// <summary>
    /// Adds what the global catalog knows of <see cref="PrincipalNames.CatalogSids"/>; the catalog is not opened when there
    /// are none. The second step after <see cref="ResolveDomainAsync"/> of the same resolver.
    /// </summary>
    public async Task<PrincipalNames> ResolveCatalogAsync(PrincipalNames domainNames, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainNames);
        if (_openCatalog is null || domainNames.CatalogSids.Count == 0)
        {
            return domainNames;
        }

        var names = new Dictionary<string, ResolvedPrincipal>(domainNames.Names, StringComparer.OrdinalIgnoreCase);
        var read = await SearchCatalogAsync(domainNames.CatalogSids, names, cancellationToken).ConfigureAwait(false);
        return domainNames with { Names = names, CatalogLookupFailed = !read, CatalogSids = [] };
    }

    private static bool IsOfAnotherDomain(string sid, string? domainSid) =>
        sid.StartsWith(DomainSidPrefix, StringComparison.OrdinalIgnoreCase)
        && (domainSid is null || !sid.StartsWith(domainSid + "-", StringComparison.OrdinalIgnoreCase));

    /// <summary>False when the catalog could not be opened or searched.</summary>
    private async Task<bool> SearchCatalogAsync(
        IReadOnlyList<string> sids, Dictionary<string, ResolvedPrincipal> names, CancellationToken cancellationToken)
    {
        try
        {
            if (await _openCatalog!(cancellationToken).ConfigureAwait(false) is not { } catalog)
            {
                return true;
            }

            // The empty base is the whole catalog; a server that refuses it gets the forest root (the bulk creation's rule).
            var baseDn = string.Empty;
            foreach (var batch in sids.Chunk(BatchSize))
            {
                try
                {
                    await SearchAsync(catalog, baseDn, batch, names, inCatalog: true, cancellationToken).ConfigureAwait(false);
                }
                catch (DirectoryException ex) when (baseDn.Length == 0 && ex.Kind is DirectoryErrorKind.NoSuchObject
                    or DirectoryErrorKind.UnwillingToPerform or DirectoryErrorKind.InvalidSyntax or DirectoryErrorKind.Referral)
                {
                    baseDn = catalog.Info.RootDomainNamingContext ?? catalog.Info.DefaultNamingContext;
                    await SearchAsync(catalog, baseDn, batch, names, inCatalog: true, cancellationToken).ConfigureAwait(false);
                }
            }

            return true;
        }
        catch (Exception ex) when (ex is DirectoryException or NotSupportedException or ObjectDisposedException)
        {
            // What a global catalog connection can fail with (IDirectoryConnector.ConnectGlobalCatalogAsync).
            cancellationToken.ThrowIfCancellationRequested();
            return false;
        }
    }

    private async Task SearchAsync(
        IDirectoryReader reader,
        string baseDn,
        IReadOnlyList<string> sids,
        Dictionary<string, ResolvedPrincipal> names,
        bool inCatalog,
        CancellationToken cancellationToken)
    {
        var search = new DirectorySearch
        {
            BaseDn = baseDn,
            Scope = SearchScope.Subtree,
            Filter = LdapFilter.Or(sids.Select(sid => LdapFilter.Equal(Attr.ObjectSid, sid))),
            Attributes = Attributes,
            PageSize = BatchSize,
        };
        await foreach (var found in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            if (found.ObjectSid is not { } sid || found.Kind == ObjectKind.ForeignSecurityPrincipal)
            {
                continue;
            }

            names.TryAdd(sid, new ResolvedPrincipal
            {
                Sid = sid,
                Name = found.Name,
                AccountName = found.GetString(Attr.SamAccountName),
                Domain = DomainOf(sid, found, inCatalog),
                Kind = found.Kind,
                DistinguishedName = found.DistinguishedName,
                FoundInCatalog = inCatalog,
            });
        }
    }

    private string DomainOf(string sid, DirectoryObject found, bool inCatalog)
    {
        if (sid.StartsWith(BuiltinSidPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return "BUILTIN";
        }

        if (inCatalog)
        {
            return found.Dn.DnsDomain;
        }

        return string.IsNullOrEmpty(_domain.Info.DomainNetBiosName) ? _domain.Info.DomainDnsName : _domain.Info.DomainNetBiosName;
    }
}
