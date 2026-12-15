using AdMng.Core.Directory;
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
    public static Task<IReadOnlyDictionary<string, RequesterAccount>> ResolveAsync(
        IDirectoryReader reader,
        string configurationDn,
        IReadOnlyCollection<string> requesterNames,
        CancellationToken cancellationToken) =>
        throw new NotImplementedException("P4a B: CaRequesterResolver.ResolveAsync (3.5, 3.6).");
}
