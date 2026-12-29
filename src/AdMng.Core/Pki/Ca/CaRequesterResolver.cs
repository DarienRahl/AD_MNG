using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Pki.Inventory;

namespace AdMng.Core.Pki.Ca;

/// <summary>
/// Resolves CA requesters (<c>Request.RequesterName</c>, <c>DOMAIN\name</c>) to accounts (docs/dev/p-certificate-services.md
/// 3.5, 3.6) – the one implementation that the CA planner (<see cref="CertificateAuthorityPlanner"/>: the step's object and
/// <see cref="CaIssueCodes.RequesterUnresolved"/>) and <i>Kontrole</i> (<see cref="PkiCheckInput.Requesters"/>, resolved by C's
/// <c>CertificateInventoryService</c>) share, so that both treat another domain, a deleted or a renamed account alike. The
/// NetBIOS name goes through the <c>crossRef</c> objects of <c>CN=Partitions</c> (<c>nETBIOSName</c> → <c>nCName</c>, read once
/// per call), the account through <c>sAMAccountName</c> below that domain; every filter is built with <c>LdapFilter</c>
/// (rule 3), the names of one domain in batches (an OR per search). Read only, through the reader the caller gives (rule 4:
/// the window's session, or the global-catalog session of the same DC). Nothing is kept.
/// </summary>
public static class CaRequesterResolver
{
    /// <summary>The <c>crossRef</c> attribute with the domain's NetBIOS name.</summary>
    public const string NetBiosNameAttribute = "nETBIOSName";

    /// <summary>The <c>crossRef</c> attribute with the naming context it describes.</summary>
    public const string NamingContextAttribute = "nCName";

    /// <summary>The account names per search (one OR of <c>sAMAccountName</c> equalities).</summary>
    internal const int BatchSize = 100;

    /// <summary>
    /// The accounts of <paramref name="requesterNames"/>, keyed by the requester name as given (case-insensitive). A name whose
    /// domain is known and whose account is not found maps to a <see cref="RequesterAccount"/> with a null DN (deleted, renamed);
    /// a name that cannot be resolved here – not <c>DOMAIN\name</c>, an unknown NetBIOS name, a domain whose objects the reader
    /// cannot search (another domain of the forest through a reader that is no global catalog) – is missing from the map (not
    /// resolved). A computer account (<c>name$</c>) resolves like a user. Directory errors propagate
    /// (<see cref="DirectoryException"/>); the token ends the reads (rule 6).
    /// </summary>
    /// <param name="reader">The window's session or the GC session of the same DC.</param>
    /// <param name="configurationDn">The configuration naming context (the <c>crossRef</c> objects).</param>
    /// <param name="requesterNames">The requester names (duplicates allowed).</param>
    /// <param name="cancellationToken">Ends the reads.</param>
    public static async Task<IReadOnlyDictionary<string, RequesterAccount>> ResolveAsync(
        IDirectoryReader reader,
        string configurationDn,
        IReadOnlyCollection<string> requesterNames,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentException.ThrowIfNullOrWhiteSpace(configurationDn);
        ArgumentNullException.ThrowIfNull(requesterNames);
        cancellationToken.ThrowIfCancellationRequested();

        var result = new Dictionary<string, RequesterAccount>(StringComparer.OrdinalIgnoreCase);

        // DOMAIN -> (account name -> the requester names as given, every spelling).
        var wanted = new Dictionary<string, Dictionary<string, List<string>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var requester in requesterNames.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!TrySplit(requester, out var domain, out var account))
            {
                continue;
            }

            if (!wanted.TryGetValue(domain, out var accounts))
            {
                accounts = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                wanted.Add(domain, accounts);
            }

            if (!accounts.TryGetValue(account, out var spellings))
            {
                spellings = [];
                accounts.Add(account, spellings);
            }

            spellings.Add(requester);
        }

        if (wanted.Count == 0)
        {
            return result;
        }

        var domains = await ReadDomainsAsync(reader, configurationDn, [.. wanted.Keys], cancellationToken).ConfigureAwait(false);
        foreach (var (netBios, accounts) in wanted)
        {
            if (!domains.TryGetValue(netBios, out var domainDn) || !CanSearch(reader, domainDn))
            {
                // An unknown NetBIOS name, or another domain through a reader that is no GC: not resolved (missing from the map).
                continue;
            }

            var found = await ReadAccountsAsync(reader, domainDn, [.. accounts.Keys], cancellationToken).ConfigureAwait(false);
            foreach (var (account, spellings) in accounts)
            {
                var resolved = found.TryGetValue(account, out var hit) ? hit : new RequesterAccount(null, false);
                foreach (var spelling in spellings)
                {
                    result.TryAdd(spelling, resolved);
                }
            }
        }

        return result;
    }

    /// <summary><c>DOMAIN\name</c> with both parts non-empty and no second backslash.</summary>
    internal static bool TrySplit(string requester, out string domain, out string account)
    {
        domain = string.Empty;
        account = string.Empty;
        var text = requester.Trim();
        var separator = text.IndexOf('\\', StringComparison.Ordinal);
        if (separator <= 0 || separator == text.Length - 1 || text.IndexOf('\\', separator + 1) >= 0)
        {
            return false;
        }

        domain = text[..separator].Trim();
        account = text[(separator + 1)..].Trim();
        return domain.Length > 0 && account.Length > 0;
    }

    /// <summary>The naming context of each NetBIOS name found among the <c>crossRef</c> objects (one search).</summary>
    private static async Task<Dictionary<string, string>> ReadDomainsAsync(IDirectoryReader reader, string configurationDn, IReadOnlyList<string> netBiosNames, CancellationToken cancellationToken)
    {
        var domains = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var search = new DirectorySearch
        {
            BaseDn = DistinguishedName.Parse(configurationDn).Child("CN", "Partitions").ToString(),
            Scope = SearchScope.OneLevel,
            Filter = LdapFilter.And(
                LdapFilter.Equal(Attr.ObjectClass, "crossRef"),
                LdapFilter.Or(netBiosNames.Select(n => LdapFilter.Equal(NetBiosNameAttribute, n)))),
            Attributes = [NetBiosNameAttribute, NamingContextAttribute],
        };
        await foreach (var crossRef in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            if (crossRef.GetString(NetBiosNameAttribute) is { Length: > 0 } netBios
                && crossRef.GetString(NamingContextAttribute) is { Length: > 0 } namingContext
                && DistinguishedName.TryParse(namingContext, out _))
            {
                domains.TryAdd(netBios, namingContext);
            }
        }

        return domains;
    }

    /// <summary>The reader's own domain, or any domain through a global catalog (rule 4: no referral is followed).</summary>
    private static bool CanSearch(IDirectoryReader reader, string domainDn) =>
        reader.Info.IsGlobalCatalog || DistinguishedName.AreEqual(reader.Info.DefaultNamingContext, domainDn);

    /// <summary>The accounts of one domain by <c>sAMAccountName</c>, in batches.</summary>
    private static async Task<Dictionary<string, RequesterAccount>> ReadAccountsAsync(IDirectoryReader reader, string domainDn, IReadOnlyList<string> accounts, CancellationToken cancellationToken)
    {
        var found = new Dictionary<string, RequesterAccount>(StringComparer.OrdinalIgnoreCase);
        foreach (var batch in accounts.Chunk(BatchSize))
        {
            var search = new DirectorySearch
            {
                BaseDn = domainDn,
                Scope = SearchScope.Subtree,
                Filter = LdapFilter.And(
                    LdapFilter.Equal(Attr.ObjectClass, "user"),
                    LdapFilter.Or(batch.Select(a => LdapFilter.Equal(Attr.SamAccountName, a)))),
                Attributes = [Attr.SamAccountName, Attr.UserAccountControl],
            };
            await foreach (var account in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
            {
                if (account.GetString(Attr.SamAccountName) is { Length: > 0 } name)
                {
                    found.TryAdd(name, new RequesterAccount(account.DistinguishedName, account.IsDisabled));
                }
            }
        }

        return found;
    }
}
