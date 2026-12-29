using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;

namespace AdMng.Core.Reports;

/// <summary>
/// How many accounts have each group as their primary group. Those accounts are not in the group's <c>member</c>
/// attribute, they point at the group with <c>primaryGroupID</c> (a RID of the domain), so the direct members of a group
/// need this one scan of the domain (docs/dev/p4-reports.md 3.1). Counts per RID only: no name and no DN is kept.
/// </summary>
public sealed class PrimaryGroupCounts
{
    private readonly Dictionary<uint, int> _counts;
    private readonly string _domainSidPrefix;

    private PrimaryGroupCounts(Dictionary<uint, int> counts, string domainSidPrefix, int accounts)
    {
        _counts = counts;
        _domainSidPrefix = domainSidPrefix;
        Accounts = accounts;
    }

    /// <summary>The number of accounts counted.</summary>
    public int Accounts { get; }

    /// <summary>The accounts whose primary group has the RID.</summary>
    public int Of(uint rid) => _counts.GetValueOrDefault(rid);

    /// <summary>
    /// The RID of a group of this domain (<c>S-1-5-21-…</c>), null for a group that is nobody's primary group: one of
    /// CN=Builtin (<c>S-1-5-32-…</c>) or without a SID.
    /// </summary>
    public uint? RidOf(string? groupSid) =>
        groupSid is not null && groupSid.StartsWith(_domainSidPrefix, StringComparison.OrdinalIgnoreCase) ? AdConvert.GetRid(groupSid) : null;

    /// <summary>
    /// Reads the domain SID (a base read of the domain head) and counts <c>primaryGroupID</c> of every account of the
    /// domain (one paged search that asks for this attribute only).
    /// </summary>
    /// <param name="reader">The session.</param>
    /// <param name="pageSize">LDAP page size.</param>
    /// <param name="progress">The number of accounts read so far.</param>
    /// <param name="cancellationToken">Stops the read; there is no result then.</param>
    /// <exception cref="DirectoryException">A read failed.</exception>
    public static async Task<PrimaryGroupCounts> ReadAsync(
        IDirectoryReader reader, int pageSize, IProgress<int>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        var head = await reader.GetAsync(reader.Info.DefaultNamingContext, [Attr.ObjectSid], cancellationToken).ConfigureAwait(false);
        var prefix = head?.ObjectSid is { } domainSid ? domainSid + "-" : "S-1-5-21-";

        var counts = new Dictionary<uint, int>();
        var accounts = 0;
        var search = new DirectorySearch
        {
            BaseDn = reader.Info.DefaultNamingContext,
            Scope = SearchScope.Subtree,
            Filter = LdapFilter.Present(Attr.PrimaryGroupId),
            Attributes = [Attr.PrimaryGroupId],
            PageSize = pageSize,
        };
        await foreach (var account in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (account.GetInt64(Attr.PrimaryGroupId) is { } rid and > 0 and <= uint.MaxValue)
            {
                counts[(uint)rid] = counts.GetValueOrDefault((uint)rid) + 1;
                if (++accounts % pageSize == 0)
                {
                    progress?.Report(accounts);
                }
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        progress?.Report(accounts);
        return new PrimaryGroupCounts(counts, prefix, accounts);
    }

    /// <summary>Counts only.</summary>
    public override string ToString() => $"PrimaryGroupCounts({_counts.Count} groups, {Accounts} accounts)";
}
