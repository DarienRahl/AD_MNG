using AdMng.Core.Batch.Creation;

namespace AdMng.Core.MailAddresses;

/// <summary>
/// How far the uniqueness of new addresses is checked (docs/dev/p3-mail-addresses.md 5), the same rule as bulk creation
/// (<see cref="UniquenessScope"/>): the planner searches accordingly and the view model says so.
/// </summary>
public static class MailAddressScope
{
    /// <summary>
    /// One domain: its naming context covers the forest. Several domains: the whole forest through the global catalog when
    /// there is a reader of it, else the domain only. A forest that could not be read (null) counts as the domain only.
    /// </summary>
    public static UniquenessScope For(ForestInfo? forest, bool hasForestReader) => forest switch
    {
        { DomainCount: 1 } => UniquenessScope.ForestSingleDomain,
        { DomainCount: > 1 } when hasForestReader => UniquenessScope.Forest,
        _ => UniquenessScope.Domain,
    };
}
