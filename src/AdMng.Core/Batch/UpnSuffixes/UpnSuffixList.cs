using AdMng.Core.Batch.Creation;
using AdMng.Core.Directory;

namespace AdMng.Core.Batch.UpnSuffixes;

/// <summary>
/// The suffixes a UPN can be changed to (docs/dev/p3-wizards.md 4, 6): the DNS names of all domains of the forest and the
/// <c>uPNSuffixes</c> of <c>CN=Partitions</c>. Suffixes set on single OUs are not read.
/// </summary>
public static class UpnSuffixList
{
    private const string UpnSuffixesAttribute = "uPNSuffixes";

    /// <summary>
    /// The window's domain first, then the other domains, then the <c>uPNSuffixes</c>; each group by name, without
    /// repetitions.
    /// </summary>
    /// <exception cref="DirectoryException">The partitions container cannot be read.</exception>
    public static async Task<IReadOnlyList<string>> ReadAsync(IDirectoryReader reader, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var forest = await ForestScope.ReadAsync(reader, cancellationToken).ConfigureAwait(false);
        var partitions = await reader.GetAsync(ForestScope.PartitionsDn(reader.Info), [UpnSuffixesAttribute], cancellationToken)
            .ConfigureAwait(false);
        var own = reader.Info.DomainDnsName;
        var domains = forest.DomainDnsNames.Where(n => !string.Equals(n, own, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase);
        var suffixes = (partitions?.GetStrings(UpnSuffixesAttribute) ?? [])
            .Select(UpnSuffixRules.Normalize)
            .Where(s => s.Length > 0)
            .Order(StringComparer.OrdinalIgnoreCase);
        return [.. new[] { own }.Concat(domains).Concat(suffixes).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];
    }
}
